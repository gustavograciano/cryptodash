"""Prospective paper lifecycle, using a synthetic Binance-shaped tape and UTC clock."""

from datetime import UTC, date, datetime, time, timedelta
from decimal import Decimal, localcontext
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))

from feed import candle_payload, start_ms
from journal import Journal
from replay import audit
from worker import cycle


DAY = timedelta(days=1)


class Clock:
    def __init__(self):
        self.stamp = None

    def set(self, day, seconds):
        self.stamp = datetime.combine(day, time.min, UTC) + timedelta(seconds=seconds)

    def bounds(self):
        return self.lower(), self.upper()

    def lower(self):
        return self.stamp - timedelta(milliseconds=3)

    def upper(self):
        return self.stamp + timedelta(milliseconds=3)

    def now(self):
        return self.stamp

    def evidence(self):
        return {"source": "https://data-api.binance.vision/api/v3/time",
                "server_utc": self.lower().isoformat(), "local_received_utc": self.now().isoformat(),
                "round_trip_seconds": 0.006}


class Tape:
    def __init__(self, test):
        self.test = test
        self.open_requests = []

    def open_price(self, day):
        return {self.test.d0: 151, self.test.d0 + DAY: 141}.get(day, 150)

    def closed(self, first, last):
        self.test.assertLess(last, self.test.clock.now().date())
        closes = {self.test.d0 - 61 * DAY: 100, self.test.d0 - 60 * DAY: 200,
                  self.test.d0 - DAY: 150, self.test.d0: 140}
        result = {}
        for offset in range((last - first).days + 1):
            day = first + offset * DAY
            opening, closing = self.open_price(day), closes.get(day, 150)
            row = [start_ms(day), str(opening), str(max(opening, closing) + 1),
                   str(min(opening, closing) - 1), str(closing), "100", start_ms(day + DAY) - 1,
                   "0", 0, "0", "0", "0"]
            result[day] = candle_payload(day, row, self.test.clock.now())
        return result

    def opening(self, day):
        # Independent read from a new SQLite connection. A premature fetch fails
        # this test even if the worker later journals signal before opening.
        events = self.test.journal.events()
        same_day = [e for e in events if e["day"] == day.isoformat()]
        self.test.assertTrue(any(e["kind"] == "decision" for e in same_day),
                             f"Opening requested before durable decision on {day}")
        self.open_requests.append(day)
        return {"price": str(self.open_price(day)), "collected_at": self.test.clock.now().isoformat()}

    def book(self):
        return {"bid": "149.99", "ask": "150.01", "observed_at": self.test.clock.now().isoformat()}


class LifecycleTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.d0 = date(2031, 2, 10)
        self.clock = Clock()
        self.journal = Journal(self.temp.name)
        self.tape = Tape(self)
        test_clock = self.clock

        class LocalUTC(datetime):
            @classmethod
            def now(cls, tz=None):
                return test_clock.now().astimezone(tz)

        patcher = patch("journal.datetime", LocalUTC)
        patcher.start()
        self.addCleanup(patcher.stop)

    def tick(self, day, seconds):
        self.clock.set(day, seconds)
        cycle(self.journal, self.d0, self.tape, self.clock)

    def test_two_boundaries_restart_and_independent_reconciliation(self):
        self.tick(self.d0, 5)
        first = self.journal.events()
        self.assertIn(self.d0, self.tape.open_requests)
        openings = list(self.tape.open_requests)
        self.journal = Journal(self.temp.name)
        self.tick(self.d0, 8)
        self.assertEqual(first, self.journal.events())
        self.assertEqual(openings, self.tape.open_requests)

        d1 = self.d0 + DAY
        self.tick(d1, 5)
        events = self.journal.events()
        reports = audit(events, self.d0, as_of=self.clock.now(), through=self.d0)
        self.assertTrue(all(reports["operational"][c] for c in ("O1", "O2", "O3")), reports)
        self.assertIsNone(reports["final_statistics"])
        self.assertEqual(1, reports["strategy"]["valued_days"])
        states = {e["day"]: e["payload"] for e in events if e["kind"] == "portfolio"}
        with localcontext() as context:
            context.prec = 45
            qty = Decimal(250) / (Decimal(151) * Decimal("1.0015"))
            realized = qty * Decimal(141) * Decimal("0.9985")
            self.assertAlmostEqual(reports["hold"]["equity"], float(qty * Decimal(141)), places=10)
            self.assertEqual(qty, Decimal(states[self.d0.isoformat()]["quantity"]))
            self.assertEqual(0, Decimal(states[d1.isoformat()]["quantity"]))
            self.assertLess(abs(Decimal(states[d1.isoformat()]["cash"]) - realized), Decimal("1e-38"))
        for day in (self.d0, d1):
            seq = {e["kind"]: e["seq"] for e in events if e["day"] == day.isoformat()}
            self.assertLess(seq["signal"], seq["decision"])
            self.assertLess(seq["decision"], seq["opening"])
        self.tick(d1 + DAY, 5)
        closed = audit(self.journal.events(), self.d0, as_of=self.clock.now(), through=d1)
        self.assertEqual(2, closed["strategy"]["valued_days"])
        self.assertAlmostEqual(closed["strategy"]["equity"], float(realized), places=10)
        self.assertAlmostEqual(closed["hold"]["equity"], float(qty * Decimal(150)), places=10)
        self.assertTrue(all(closed["operational"][c] for c in ("O1", "O2", "O3")), closed)

    def test_six_consecutive_missed_deadlines_invalidate_and_seventh_does_not_trade(self):
        self.tick(self.d0, 5)
        for i in range(1, 7):
            self.tick(self.d0 + i * DAY, 120)
        events = self.journal.events()
        invalidations = [e for e in events if e["kind"] == "invalidated"]
        self.assertEqual(1, len(invalidations))
        self.assertEqual((self.d0 + 6 * DAY).isoformat(), invalidations[0]["day"])
        self.journal = Journal(self.temp.name)
        self.tick(self.d0 + 7 * DAY, 5)
        self.assertEqual(events, self.journal.events())
        report = audit(events, self.d0, as_of=self.clock.now())
        self.assertEqual("INVALIDADO", report["status"])
        self.assertIsNone(report["final_statistics"])


if __name__ == "__main__":
    unittest.main()
