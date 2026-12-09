import hashlib
import json
import statistics
import sys
import tempfile
import unittest
from datetime import UTC, date, datetime, timedelta
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "scripts"))
from exchange_clock import ExchangeClock
from journal import Journal
from replay import TRIALS, TRIAL_VARIANCE
from service import anniversary, open_registered, publish_reports, read_clock, registration, session


class ServiceTests(unittest.TestCase):
    def test_server_clock_bounds_ignore_warped_local_time_and_expire(self):
        official = datetime(2026, 12, 10, tzinfo=UTC)
        slow_pc = official - timedelta(seconds=46)
        clock = ExchangeClock(int(official.timestamp()*1000), 10, 11, slow_pc, lambda: 12)
        lower, upper = clock.bounds()
        self.assertLess(lower, official+timedelta(seconds=1))
        self.assertGreater(upper, official+timedelta(seconds=2))
        self.assertEqual(clock.evidence()["local_received_utc"], slow_pc.isoformat())
        clock.monotonic = lambda: 105
        with self.assertRaises(ValueError):
            clock.upper()

    def test_one_transient_clock_failure_does_not_forfeit_a_day(self):
        with patch("service.ExchangeClock.sample", side_effect=[TimeoutError(), "good"]) as sample:
            with patch("service.time.sleep"):
                self.assertEqual(read_clock(), "good")
        self.assertEqual(sample.call_count, 2)

    def test_registration_loss_never_restarts_wallet(self):
        with tempfile.TemporaryDirectory() as folder:
            config = {"d0":"2026-12-10","freeze_sha256":"a"*64,"journal_dir":folder}
            with self.assertRaises(ValueError):
                open_registered(config)
            self.assertFalse((Path(folder)/"journal.sqlite3").exists())
            ledger = Journal(folder)
            ledger.append("registration", config["d0"], registration(config))
            self.assertEqual(len(open_registered(config).events()), 1)
            ledger.append("stop", config["d0"], {"status":"ENCERRADO SEM VEREDITO"})
            with patch("service.read_clock", side_effect=AssertionError("terminal contacted network")):
                self.assertEqual(session(config,ledger)["status"],"ENCERRADO SEM VEREDITO")

    def test_quarterly_and_final_dates(self):
        start = date(2026,12,10)
        self.assertEqual(anniversary(start,3),date(2027,3,10))
        self.assertEqual(anniversary(start,36)-start,timedelta(days=1096))

    def test_quarterly_reports_emitted_once_and_only_at_anniversary(self):
        start = date(2026,12,10)
        with tempfile.TemporaryDirectory() as folder:
            journal = Journal(folder)
            with patch("replay.audit", return_value={"status":"EM_ANDAMENTO","final_statistics":None}):
                publish_reports(journal,start,datetime(2027,3,9,23,59,tzinfo=UTC))
                self.assertEqual(journal.events(),[])
                for _ in range(2):
                    publish_reports(journal,start,datetime(2027,3,10,tzinfo=UTC))
            events = journal.events()
            self.assertEqual([(e["kind"],e["day"]) for e in events],[("checkpoint","2027-03-09")])

    def test_all_trial_ids_and_population_variance(self):
        raw = (ROOT/"TRIALS-159.json").read_bytes()
        self.assertEqual(hashlib.sha256(raw).hexdigest(),"01cbd7942d422515c23450356979483e666fe544046a418a4044400f8dc0cefe")
        rows = json.loads(raw)["trials"]
        self.assertEqual(len(rows), len({r["trial_id"] for r in rows}))
        self.assertEqual(len(rows), TRIALS)
        self.assertEqual(statistics.pvariance(r["daily_sharpe"] for r in rows), TRIAL_VARIANCE)
