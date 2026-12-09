"""Independent synthetic ledger and reference vectors for the forward audit."""
from datetime import date, time, datetime, timedelta, UTC
import hashlib
import json
from pathlib import Path
import statistics
import sys
import unittest

BASE = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(BASE / "scripts"))
from replay import audit, psr, TRIALS, PREVIOUS_DAILY_SHARPE, TRIAL_VARIANCE

DAY = timedelta(days=1)
START = date(2032, 1, 1)


def stamp(day, seconds=0):
    return (datetime.combine(day,time.min,UTC) + timedelta(seconds=seconds)).isoformat()


class FlatTape:
    """Closed candles with constant closes and changing opens. Hand-written flat ledger."""
    def __init__(self, days):
        self.events, self.hashes = [], []
        for lag in range(61,0,-1):
            self.candle(START-lag*DAY)
        for i in range(days):
            day = START+i*DAY
            price = self.price(day)
            common = {"target":0,"status":"on_time","input_sha256":self.hashes[-61:]}
            self.add(day,"signal",dict(common))
            self.add(day,"decision_receipt",{
                "accepted":True,"lower_utc":stamp(day,2),"upper_utc":stamp(day,3),
                "clock_evidence":{"source":"https://data-api.binance.vision/api/v3/time",
                                  "round_trip_seconds":0.1,"server_utc":stamp(day)}})
            self.add(day,"decision",{**common,"decided_at":stamp(day,3)})
            self.add(day,"opening",{"price":price,"collected_at":stamp(day,4)})
            if i:
                self.mark(day-DAY,price,False)
            self.add(day,"portfolio",{"cash":"250","quantity":"0","equity":"250",
                                      "price":price,"side":"NONE","cost":"0","fees":"0"})
            self.candle(day)
        if days == 1096:
            self.mark(START+1095*DAY,"100",True)

    def add(self, day,kind,payload):
        self.events.append({"seq":len(self.events)+1,"day":day.isoformat(),
                            "kind":kind,"payload":payload})

    def candle(self,day):
        core = {"day":day.isoformat(),"o":self.price(day),"h":"111","l":"90","c":"100","v":"10",
                "close_time_ms":int(datetime.combine(day+DAY,time.min,UTC).timestamp()*1000)-1}
        h = hashlib.sha256(json.dumps(core,sort_keys=True,separators=(",",":")).encode()).hexdigest()
        self.hashes.append(h)
        self.add(day,"candle",{**core,"sha256":h,"collected_at":stamp(day+DAY,1)})

    @staticmethod
    def price(day):
        return str(100+(day-START).days%10)

    def mark(self,day,price,final):
        self.add(day,"mark",{"cash":"250","quantity":"0","equity":"250","return":"0",
                             "fees":"0","cost":"0","price":price,"final":final})

    def event(self,day,kind):
        return next(e for e in self.events if e["day"] == day.isoformat() and e["kind"] == kind)


class LedgerVerification(unittest.TestCase):
    def test_open_checkpoint_remains_descriptive(self):
        tape = FlatTape(3)
        report = audit(tape.events,START,as_of=stamp(START+2*DAY,8),through=START+DAY)
        self.assertEqual("EM_ANDAMENTO",report["status"],report)
        self.assertEqual(2,report["strategy"]["valued_days"])
        self.assertEqual(250,report["strategy"]["equity"])
        # Paid exactly one buy, no artificial exit/re-entry while still holding.
        self.assertAlmostEqual(250*102/(100*1.0015),report["hold"]["equity"])
        self.assertEqual(1,report["hold"]["buys"])
        self.assertEqual(0,report["hold"]["sells"])
        self.assertIsNone(report["final_statistics"])

    def test_balance_and_position_mismatches_cannot_pass(self):
        for field, new, gate in [("quantity","1","O1"),("cash","249.99","O2"),
                                 ("cost","1.4","O2")]:
            with self.subTest(field=field):
                tape = FlatTape(2)
                tape.event(START,"portfolio")["payload"][field] = new
                report = audit(tape.events, START, as_of=stamp(START+DAY,8))
                self.assertFalse(report["operational"][gate])
                self.assertEqual("INVALIDADO",report["status"])
                self.assertIsNone(report["final_statistics"])

    def test_reject_late_unproven_or_altered_signal(self):
        for failure in ["late", "sha", "opening_before_decision", "raw_price", "premature_candle", "clock"]:
            with self.subTest(failure=failure):
                tape = FlatTape(2)
                if failure == "late":
                    tape.event(START,"decision_receipt")["payload"]["upper_utc"] = stamp(START,60)
                elif failure == "sha":
                    tape.event(START,"signal")["payload"]["input_sha256"] = ["a"*64]*61
                elif failure == "opening_before_decision":
                    tape.event(START,"opening")["seq"] = 1
                elif failure == "raw_price":
                    tape.event(START-DAY,"candle")["payload"]["c"] = "98"
                elif failure == "premature_candle":
                    tape.event(START-DAY,"candle")["payload"]["collected_at"] = stamp(START-DAY,200)
                else:
                    tape.event(START,"decision_receipt")["payload"]["clock_evidence"]["source"] = "local"
                report = audit(tape.events,START,as_of=stamp(START+DAY,8))
                self.assertEqual("INVALIDADO",report["status"])
                self.assertFalse(report["operational"]["O3"])

    def test_exact_boundaries_for_operational_incidents(self):
        tape = FlatTape(31)
        days = [START+2*i*DAY for i in range(15)]
        for day in days:
            tape.add(day,"incident",{"reason":"documented market collection outage"})
        partial = audit(tape.events, START, as_of=stamp(START+30*DAY,10),through=days[13])
        self.assertEqual(14,partial["operational"]["missing_or_fault_days"])
        self.assertTrue(partial["operational"]["O3"])
        finished = audit(tape.events,START,as_of=stamp(START+30*DAY,10),through=days[14])
        self.assertEqual("INVALIDADO",finished["status"])
        self.assertEqual(1,finished["operational"]["max_consecutive_fault_days"])
        self.assertFalse(finished["operational"]["O3"])

    def test_voluntary_termination_remains_final_after_months_of_inactivity(self):
        tape = FlatTape(2)
        tape.add(START+DAY,"stop",{"status":"ENCERRADO SEM VEREDITO"})
        report = audit(tape.events,START,as_of=stamp(START+100*DAY))
        self.assertEqual("ENCERRADO SEM VEREDITO",report["status"])
        self.assertEqual(0,report["operational"]["missing_or_fault_days"])
        self.assertIsNone(report["final_statistics"])

    def test_final_requires_all_days_and_operational_validity(self):
        tape = FlatTape(1096)
        last = START+1095*DAY
        partial = audit(tape.events, START, as_of=stamp(last+DAY,10),through=last-DAY)
        self.assertIsNone(partial["final_statistics"])
        report = audit(tape.events,START,as_of=stamp(last+DAY,10))
        self.assertEqual("REPROVADO",report["status"],report["operational"])
        self.assertEqual(1096,report["strategy"]["valued_days"])
        self.assertEqual(1,report["hold"]["sells"])
        self.assertIsNone(report["final_statistics"]["psr_vs_fixed_hold"])
        self.assertEqual(159,report["final_statistics"]["trial_count"])
        self.assertFalse(report["final_statistics"]["gates"]["C4"])
        self.assertAlmostEqual(250 / 1.0015 * .9985, report["hold"]["equity"])
        tape.events.pop()  # official final mark never arrived
        incomplete = audit(tape.events,START,as_of=stamp(last+DAY,10))
        self.assertEqual("PENDENTE",incomplete["status"])
        self.assertIsNone(incomplete["final_statistics"])

    def test_preregistered_psr_vector_and_variance(self):
        r = [.03,.01,-.05,.07,-.01,.04,-.02,.002,.006]
        self.assertAlmostEqual(.730118208258143,psr(r,.03),places=14)
        self.assertAlmostEqual(.5,psr(r,statistics.mean(r)/statistics.stdev(r)))
        self.assertIsNone(psr([.01]*9,0))
        bundle = BASE.parent/"tsmom60-preregistered/results/dev/trials-158.json"
        raw = bundle.read_bytes()
        self.assertEqual("1d1aeea2338663503b4a34f82164da2ae2b245450510a7b7bdf378c9c43f687b",
                         hashlib.sha256(raw).hexdigest())
        rows = json.loads(raw)
        self.assertEqual(158,len({r["trial_id"] for r in rows}))
        scores = [row["daily_sharpe"] for row in rows] + [PREVIOUS_DAILY_SHARPE]
        self.assertEqual(TRIALS,len(scores))
        self.assertEqual(TRIAL_VARIANCE,statistics.pvariance(scores))


if __name__ == "__main__":
    unittest.main()
