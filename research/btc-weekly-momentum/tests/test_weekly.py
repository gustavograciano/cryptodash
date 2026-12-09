import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
import copy
import json
import tempfile
import unittest
from unittest.mock import patch
import numpy as np
import pandas as pd
from experiment import EXP_ROOT, policy, make_plan, blocks_indices, bootstrap, requirements_gates, verdict, destination, validate_lock
from common import read_policy
from engine import simulate


def fixture(n=160):
    index = pd.date_range("2023-01-01", periods=n, freq="D", tz="UTC")
    close = 70 + np.arange(n) * .2
    return pd.DataFrame({"o": close, "h": close + 1, "l": close - 1, "c": close, "v": 100.}, index=index)


def candidate():
    return copy.deepcopy(policy()["cases"][0])


class Calendar(unittest.TestCase):
    def setUp(self):
        self.p = read_policy()

    def test_weekly_signals_use_sixty_daily_closes_and_only_monday_opens(self):
        d = fixture()
        plan = make_plan(d, candidate(), self.p)
        active = plan[plan.enter | plan.exit]
        self.assertGreater(len(active), 5)
        self.assertTrue((active.index.weekday == 0).all())
        for now, row in active.iterrows():
            before = d.index.get_loc(now) - 1
            positive = d.c.iloc[before] / d.c.iloc[before - 60] > 1
            self.assertEqual(bool(row.enter), positive)
            self.assertEqual(bool(row.exit), not positive)
            self.assertEqual(row.decision_at, now - pd.Timedelta(milliseconds=1))
        self.assertFalse(plan.enter.iloc[:61].any())

    def test_equal_momentum_means_flat_and_never_buy(self):
        d = fixture()
        d.loc[:, ["o", "c"]] = 100.
        d.h, d.l = 101., 99.
        p = make_plan(d, candidate(), self.p)
        self.assertFalse(p.enter.any())
        self.assertTrue(p.exit.any())

    def test_monday_prices_cannot_change_the_decision_known_at_that_open(self):
        d = fixture()
        a = make_plan(d, candidate(), self.p)
        monday = a[a.enter].index[1]
        changed = d.copy()
        changed.loc[monday:, ["o", "h", "l", "c"]] = [1000., 1100., 900., 1000.]
        b = make_plan(changed, candidate(), self.p)
        pd.testing.assert_frame_equal(a.loc[:monday], b.loc[:monday])

    def test_stop_executes_on_wednesday_and_reentry_waits_until_next_monday(self):
        d = fixture()
        plan = make_plan(d, candidate(), self.p)
        monday = plan[plan.enter].index[0]
        wednesday = monday + pd.Timedelta(days=2)
        d.loc[wednesday, "l"] = 40.
        plan = make_plan(d, candidate(), self.p)
        r = simulate(d, plan, self.p, start=monday, end=monday + pd.Timedelta(days=9))
        buys = [f for f in r.fills if f["side"] == "BUY"]
        stop = next(f for f in r.fills if f["reason"] == "Stop")
        self.assertEqual(pd.Timestamp(stop["time"]).normalize(), wednesday)
        self.assertEqual([pd.Timestamp(f["time"]) for f in buys], [monday, monday + pd.Timedelta(days=7)])

    def test_a_gap_below_stop_exits_at_next_observed_open_on_a_nondecision_day(self):
        d = fixture()
        p = make_plan(d, candidate(), self.p)
        monday = p[p.enter].index[0]
        tuesday = monday + pd.Timedelta(days=1)
        d.loc[tuesday, ["o", "h", "l", "c"]] = [40., 41., 39., 40.]
        r = simulate(d, make_plan(d, candidate(), self.p), self.p, start=monday, end=monday + pd.Timedelta(days=4))
        sell = r.fills[1]
        self.assertEqual(sell["reason"], "GapStop")
        self.assertEqual(pd.Timestamp(sell["time"]), tuesday)
        self.assertEqual(sell["reference_price"], 40.)
        self.assertLess(sell["realized_net_r"], -1.)

    def test_missing_or_zero_volume_sunday_cannot_defer_entry_to_tuesday(self):
        d = fixture()
        p = make_plan(d, candidate(), self.p)
        monday = p[p.enter].index[1]
        d.loc[monday - pd.Timedelta(days=1), "v"] = 0.
        p = make_plan(d, candidate(), self.p)
        self.assertFalse(p.loc[monday, "enter"])
        self.assertFalse(p.loc[monday, "exit"])
        d = d.drop(monday)
        p = make_plan(d, candidate(), self.p)
        self.assertFalse(p.loc[monday + pd.Timedelta(days=1), "enter"])

    def test_daily_matched_control_has_same_plan_except_the_decision_calendar(self):
        d = fixture()
        a = make_plan(d, candidate(), self.p)
        b = make_plan(d, policy()["cases"][1], self.p)
        pd.testing.assert_series_equal(a.stop, b.stop)
        pd.testing.assert_series_equal(a.decision_at, b.decision_at)
        self.assertTrue(b.enter.sum() > a.enter.sum())
        self.assertTrue((a.enter == (b.enter & (d.index.weekday == 0))).all())


class Resampling(unittest.TestCase):
    def test_circular_blocks_preserve_consecutive_days_and_sample_length(self):
        idx = blocks_indices(np.random.default_rng(7), 31, 9, 14)
        self.assertEqual(idx.shape, (9, 31))
        for offset in range(1, 31):
            if offset % 14:
                np.testing.assert_array_equal((idx[:, offset] - idx[:, offset - 1]) % 31, np.ones(9))

    def test_bootstrap_is_paired_reproducible_and_includes_initial_equity_drawdown(self):
        index = pd.date_range("2024-01-01", periods=40, tz="UTC")
        r = pd.Series(-.01, index=index)
        spec = {"paths": 40, "block_days": 14, "seed": 20261208, "batch_size": 10, "quantiles": [.05, .5, .95]}
        a = bootstrap(r, r, spec)
        self.assertEqual(a, bootstrap(r, r, spec))
        self.assertEqual(a["sharpe_difference"]["0.5"], 0.)
        self.assertAlmostEqual(a["strategy_drawdown_loss"]["0.95"], 1 - .99 ** 40)
        self.assertEqual(a["new_independent_observations"], 0)

    def test_unaligned_benchmark_is_rejected(self):
        r = pd.Series(.01, index=pd.date_range("2024-01-01", periods=40, tz="UTC"))
        self.assertRaises(ValueError, bootstrap, r, r.iloc[1:], policy()["bootstrap"])


class Boundaries(unittest.TestCase):
    def test_auxiliary_winner_never_rescues_a_failed_primary_dsr(self):
        s = {"return": 1., "sharpe": 2., "max_drawdown": -.1}
        h = {"return": .5, "sharpe": 1., "max_drawdown": -.2}
        gates = requirements_gates(s, h, .949999999, .95)
        self.assertEqual(verdict(gates, [10., 10., 10.])["status"], "REJECT")
        gates = requirements_gates(s, h, .95, .95)
        self.assertEqual(verdict(gates, [1., 1., -.01])["status"], "REJECT")
        self.assertTrue(verdict(gates, [1., 1., 1.])["candidate_for_separate_prospective_protocol"])
        self.assertFalse(verdict(gates, [1., 1., 1.])["real_money_enabled"])

    def test_cumulative_budget_and_single_promotable_candidate_are_fixed(self):
        p = policy()
        self.assertEqual(p["total_trials"], p["prior_trials"] + len(p["cases"]))
        self.assertEqual(p["total_trials"], 158)
        self.assertEqual([c["trial_id"] for c in p["cases"] if c["role"] == "candidate"], ["weekly:L60"])
        self.assertEqual(p["dsr_threshold"], .95)

    def test_output_cannot_escape_or_overwrite_parent_study_or_read_sealed_paths(self):
        for value in ("../strategy-study/results/dev-v2", "scripts", "holdout-LACRADO", "."):
            self.assertRaises(ValueError, destination, value)

    def test_implementation_changes_require_a_published_amendment(self):
        p = policy()
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "freeze.json").write_text(json.dumps({"files": {"source": "old"}}), encoding="utf-8")
            with patch("experiment.EXP_ROOT", root), patch("experiment.policy", return_value=p), patch("experiment.check_freeze", return_value=p["parent_freeze_sha256"]), patch("experiment.frozen_files", return_value={"source": "changed"}):
                self.assertRaisesRegex(ValueError, "BEFORE", validate_lock)


if __name__ == "__main__":
    unittest.main()
