import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
import copy
import math
import json
import subprocess
import tempfile
import unittest
from unittest.mock import patch
from decimal import Decimal
import numpy as np
import pandas as pd
from common import ROOT, read_policy, check_freeze
from data import validate, DataStore
from engine import simulate, reconcile
from metrics import stats, dsr, approved
from signals import execution_plan, guide_signal, variants
from walkforward import benchmark, choose, walkforward
from verify import compare

def bars(n=6, interval="1d", start="2024-01-01"):
    idx = pd.date_range(start, periods=n, freq="h" if interval == "1h" else "D", tz="UTC")
    return pd.DataFrame({"o": 100., "h": 101., "l": 99., "c": 100., "v": 10.}, index=idx)

def plan(d, *, interval="1d", enter=True, exit_=False, stop=90., target=np.nan):
    s = pd.DataFrame({"enter": enter, "exit": exit_, "stop": stop, "target": target, "nominal_r": 2.}, index=d.index)
    return execution_plan(d, s, interval, "test")

class Metrics(unittest.TestCase):
    def test_initial_and_constant_losses_have_drawdown_even_with_short_or_constant_series(self):
        self.assertAlmostEqual(stats([-.1] + [0.] * 31)["max_drawdown"], -.1)
        self.assertAlmostEqual(stats([-.1])["max_drawdown"], -.1)
        self.assertAlmostEqual(stats([-.01] * 32)["max_drawdown"], .99 ** 32 - 1)

    def test_dsr_degenerate_inputs_and_exact_gate(self):
        self.assertEqual(dsr([0.] * 40, 153, .1), 0.)
        self.assertEqual(dsr([.01] * 40, 153, .1), 0.)
        self.assertEqual(dsr([.01, -.02], 153, .1), 0.)
        self.assertRaises(ValueError, dsr, [.01] * 40, 0, .1)
        self.assertRaises(ValueError, dsr, [.01] * 40, 10, -1.)
        s = {"return": 1., "sharpe": 2., "max_drawdown": -.1}
        h = {"return": .5, "sharpe": 1., "max_drawdown": -.2}
        self.assertFalse(approved(s, h, .94999999))
        self.assertTrue(approved(s, h, .95))

    def test_dsr_reference_formula_and_daily_units(self):
        from statistics import NormalDist
        r = pd.Series([.02, -.01, .005, -.002, .003] * 100)
        n, variance = 153, .0001
        gamma = .5772156649015329
        sr = r.mean() / r.std()
        expected_max = math.sqrt(variance) * ((1 - gamma) * NormalDist().inv_cdf(1 - 1 / n) + gamma * NormalDist().inv_cdf(1 - 1 / (n * math.e)))
        z = (sr - expected_max) * math.sqrt(len(r) - 1) / math.sqrt(1 - r.skew() * sr + (r.kurt() + 2) * sr * sr / 4)
        self.assertAlmostEqual(dsr(r, n, variance), NormalDist().cdf(z), places=14)

class Ledger(unittest.TestCase):
    def setUp(self):
        self.p = read_policy()

    def test_next_open_and_all_entry_exit_costs_match_decimal_cash(self):
        d = bars(4)
        p = plan(d)
        p.loc[d.index[2]:, "enter"] = False
        p.loc[d.index[2], "exit"] = True
        r = simulate(d, p, self.p)
        buy, sell = r.fills
        self.assertEqual(buy["time"], str(d.index[1]))
        self.assertLess(pd.Timestamp(buy["decision_time"]), pd.Timestamp(buy["time"]))
        q = Decimal(str(buy["quantity"]))
        paid = q * Decimal("100") * Decimal("1.0005") * Decimal("1.001")
        received = q * Decimal("100") * Decimal("0.9995") * Decimal("0.999")
        self.assertAlmostEqual(r.final_cash, float(Decimal("250") - paid + received), places=10)
        self.assertAlmostEqual(buy["planned_entry_risk"], 2.5, places=10)
        self.assertGreater(buy["fee_quote"], 0)
        self.assertGreater(sell["fee_quote"], 0)
        reconcile(r)

    def test_initial_entry_and_terminal_liquidation_are_in_both_strategy_and_hold(self):
        d = bars(3)
        r = simulate(d, plan(d), self.p, start=d.index[1])
        h = benchmark(d, self.p, d.index[1], d.index[-1] + pd.Timedelta(days=1), "hold", "BTCUSDT")
        for result in (r, h):
            self.assertEqual([f["side"] for f in result.fills], ["BUY", "SELL"])
            self.assertEqual(result.fills[-1]["reason"], "TerminalLiquidation")
            self.assertEqual(result.final_quantity, 0)
            self.assertLess(result.final_cash, 250)

    def test_stop_first_and_planned_risk_include_costs(self):
        d = bars(3)
        d.loc[d.index[1], ["h", "l"]] = [120., 80.]
        p = plan(d, target=110.)
        p.loc[d.index[2], "enter"] = False
        r = simulate(d, p, self.p)
        self.assertEqual(r.fills[1]["reason"], "Stop")
        self.assertAlmostEqual(r.fills[1]["net_pnl"], -2.5, places=10)
        self.assertAlmostEqual(r.fills[1]["realized_net_r"], -1., places=10)
        self.assertLess(r.fills[0]["planned_net_r_at_entry"], 1.)  # nominal 2R is not promised as net R

    def test_gapped_stop_can_exceed_budget_and_blocks_further_daily_entries(self):
        d = bars(7, "1h")
        d.loc[d.index[2]:, ["o", "h", "l", "c"]] = [50., 51., 49., 50.]
        r = simulate(d, plan(d, interval="1h"), self.p, interval="1h")
        sell = r.fills[1]
        self.assertEqual(sell["reason"], "GapStop")
        self.assertEqual(sell["reference_price"], 50.)
        self.assertLess(sell["realized_net_r"], -1.)
        self.assertTrue(sell["daily_entry_lock"])
        self.assertGreater(r.rejects.get("DailyLossLimit", 0), 0)

    def test_remaining_daily_budget_prevents_another_full_one_percent_loss(self):
        d = bars(9, "1h")
        d.l = 80.
        r = simulate(d, plan(d, interval="1h"), self.p, interval="1h")
        losses = [f for f in r.fills if f["side"] == "SELL"]
        self.assertEqual(len(losses), 4)
        self.assertAlmostEqual(sum(f["net_pnl"] for f in losses), -7.5, places=9)
        self.assertLess(losses[-1]["planned_entry_risk"], 2.)
        self.assertGreater(r.rejects.get("DailyLossLimit", 0), 0)

    def test_no_reentry_at_open_after_gap_exit(self):
        d = bars(4)
        d.loc[d.index[2], ["o", "h", "l", "c"]] = [85., 86., 84., 85.]
        p = plan(d)
        p.loc[d.index[3], "enter"] = False
        r = simulate(d, p, self.p)
        self.assertEqual(len(r.fills), 2)
        self.assertEqual(r.fills[1]["reason"], "GapStop")

    def test_no_execution_volume_and_nonconsecutive_bar_cannot_create_entries(self):
        d = bars(4)
        d.v = 0.
        self.assertFalse(simulate(d, plan(d), self.p).fills)
        d = bars(6, "1h").drop(bars(6, "1h").index[2])
        p = plan(d, interval="1h")
        p["enter"] = False
        p.loc[d.index[2], "enter"] = True
        r = simulate(d, p, self.p, interval="1h")
        self.assertFalse(r.fills)
        self.assertEqual(r.rejects["UniverseOrMissingBar"], 1)

    def test_future_decision_and_missing_plan_are_rejected(self):
        d = bars(4)
        p = plan(d)
        p.loc[d.index[1], "decision_at"] = d.index[1]
        self.assertRaises(ValueError, simulate, d, p, self.p)
        self.assertRaises(ValueError, simulate, d, plan(d).iloc[:-1], self.p)

    def test_position_survives_model_change_with_original_stop_until_actual_exit(self):
        d = bars(4)
        d.loc[d.index[2], "l"] = 95.
        p = plan(d)
        p.loc[d.index[2]:, "variant"] = "other-model"
        p.loc[d.index[2]:, "stop"] = 99.
        r = simulate(d, p, self.p)
        self.assertEqual(len(r.fills), 2)
        self.assertEqual(r.fills[-1]["reason"], "TerminalLiquidation")

class Temporal(unittest.TestCase):
    def test_first_test_open_cannot_change_training_scores_or_selected_model(self):
        d = bars(62, start="2023-01-01")
        p = read_policy()
        outcomes = []
        for opening in (80., 120.):
            changed = d.copy()
            changed.loc[d.index[60], ["o", "h", "l"]] = [opening, max(opening, 101.), min(opening, 99.)]
            plans = {"long": plan(changed), "flat": plan(changed, enter=False)}
            outcomes.append(choose(changed, plans, p, d.index[0], d.index[60], "BTCUSDT"))
        self.assertEqual(outcomes[0], outcomes[1])

    def test_continuous_oos_executes_a_sale_when_next_selected_model_is_flat(self):
        d = bars(70)
        p = {**read_policy(), "warmup_days": 0, "train_days": 30, "test_days": 10}
        plans = {"long": plan(d), "flat": plan(d, enter=False, exit_=True)}
        def selected(*args):
            return ("long" if args[4] == d.index[30] else "flat"), {"long": 0., "flat": 0.}
        with patch("walkforward.choose", side_effect=selected):
            r, h, folds = walkforward(d, plans, p, "BTCUSDT", "switch")
        self.assertEqual(len(r.fills), 2)
        self.assertEqual(r.fills[1]["time"], str(d.index[40]))
        self.assertEqual(r.fills[1]["reason"], "SignalExit")
        self.assertGreater(r.fills[1]["fee_quote"], 0)
        self.assertTrue(all(pd.Timestamp(f["training_last_close"]) < pd.Timestamp(f["test_start"]) for f in folds))
        self.assertEqual(r.returns.index.tolist(), h.returns.index.tolist())

    def test_indicator_prefix_does_not_change_with_future_candles(self):
        d = bars(300, start="2023-01-01")
        d.c = 100 + np.sin(np.arange(300))
        d.h, d.l = 105., 95.
        future = d.copy()
        future.loc[d.index[250]:, ["o", "h", "l", "c"]] = [1000., 1100., 900., 1000.]
        a = guide_signal(d, 20, 1.5, 2.)
        b = guide_signal(future, 20, 1.5, 2.)
        pd.testing.assert_frame_equal(a.iloc[:250], b.iloc[:250])
        breadth = pd.Series(.5, index=d.index)
        av, bv = variants(d, breadth, read_policy()), variants(future, breadth, read_policy())
        for k in av:
            pd.testing.assert_series_equal(av[k].iloc[:250], bv[k].iloc[:250])

class Boundary(unittest.TestCase):
    def test_protocol_changes_require_a_new_freeze(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "freeze.json").write_text(json.dumps({"files": {"policy.json": "old"}}), encoding="utf-8")
            with patch("common.ROOT", root), patch("common.frozen_hashes", return_value={"policy.json": "changed"}):
                self.assertRaisesRegex(ValueError, "BEFORE", check_freeze)

    def test_replay_comparison_never_tolerates_a_changed_gate_or_selected_model(self):
        compare({"metric": 1.}, {"metric": 1. + 1e-12})
        self.assertRaises(ValueError, compare, {"PASS": True}, {"PASS": False})
        self.assertRaises(ValueError, compare, {"selected": "L30"}, {"selected": "L60"})
        self.assertRaises(ValueError, compare, {"DSR": .94}, {"DSR": .95})

    def test_future_invalid_ohlc_duplicates_and_path_traversal_are_rejected(self):
        self.assertRaises(ValueError, validate, bars(2, start="2024-12-31"), "1d")
        d = bars(2)
        d.loc[d.index[0], "h"] = 1.
        self.assertRaises(ValueError, validate, d, "1d")
        self.assertRaises(ValueError, validate, pd.concat([bars(2), bars(2)]), "1d")
        self.assertRaises(ValueError, DataStore().load, "../holdout", "1d")

    def test_offline_boundary_blocks_sealed_open_and_network_before_any_read(self):
        code = "import sys;sys.path.insert(0,sys.argv[1]);from common import boundary;boundary();open('holdout-LACRADO/sentinel','rb')"
        r = subprocess.run([sys.executable, "-I", "-c", code, str(ROOT / "scripts")], capture_output=True, text=True)
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("holdout is sealed", r.stderr)
        code = "import sys,socket;sys.path.insert(0,sys.argv[1]);from common import boundary;boundary();socket.getaddrinfo('example.com',443)"
        r = subprocess.run([sys.executable, "-I", "-c", code, str(ROOT / "scripts")], capture_output=True, text=True)
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("offline", r.stderr)

if __name__ == "__main__":
    unittest.main()
