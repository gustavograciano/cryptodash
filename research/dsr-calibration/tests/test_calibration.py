import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
import copy
import json
import tempfile
import unittest
from unittest.mock import patch
import numpy as np
from calibration import (policy, groups_for, bootstrap_sharpes, binomial_upper, fit_selection, evaluate,
                         validate_null, synthetic_null, output_dir, validate_lock)
from run_calibration import adoption_status


class Grouping(unittest.TestCase):
    def test_groups_depend_on_design_not_profit_or_sharpe(self):
        rows = [{"trial_id": "fixed", "symbol": "BTCUSDT", "kind": "daily-fixed", "configuration": {"variant": "tsmom:L60"}, "metrics": {"return": -10}},
                {"trial_id": "adaptive", "symbol": "BTCUSDT", "kind": "adaptive-walkforward", "configuration": {"family": "tsmom"}},
                {"trial_id": "weekly", "symbol": "BTCUSDT", "kind": "candidate", "configuration": {"lookback_days": 60}},
                {"trial_id": "guide", "symbol": "BTCUSDT", "kind": "guide-fixed", "configuration": {}}]
        a = groups_for(rows)
        rows[0]["metrics"]["return"] = 1000
        self.assertEqual(a, groups_for(rows))
        self.assertEqual(a["fixed"], a["adaptive"])
        self.assertEqual(a["weekly"], a["fixed"])
        self.assertNotEqual(a["guide"], a["fixed"])

    def test_duplicates_and_unknown_families_fail_closed(self):
        row = {"trial_id": "x", "symbol": "BTCUSDT", "kind": "daily-fixed", "configuration": {"variant": "unknown:x"}}
        self.assertRaises(ValueError, groups_for, [row])
        row["configuration"]["variant"] = "tsmom:L60"
        self.assertRaises(ValueError, groups_for, [row, row])


class Blocks(unittest.TestCase):
    def test_optimized_sums_equal_explicit_resampling_with_partial_and_full_blocks(self):
        for n in (28, 31):
            x = np.random.default_rng(8).normal(size=(n, 4)) / 100
            fast, deg = bootstrap_sharpes(x, 23, 7, 412, batch=5)
            rng = np.random.default_rng(412)
            starts = rng.integers(0, n, size=(23, int(np.ceil(n / 7))))
            expected = []
            for row in starts:
                indices = ((row[:, None] + np.arange(7)) % n).ravel()[:n]
                draw = x[indices]
                expected.append(draw.mean(axis=0) / draw.std(axis=0, ddof=1))
            np.testing.assert_allclose(fast, expected, rtol=1e-12, atol=1e-12)
            self.assertEqual(deg, 0)

    def test_shared_blocks_preserve_identical_and_negative_columns(self):
        x = np.arange(31, dtype=float) - 15
        draws, deg = bootstrap_sharpes(np.column_stack([x, x, -x]), 30, 7, 5)
        np.testing.assert_allclose(draws[:, 0], draws[:, 1])
        np.testing.assert_allclose(draws[:, 0], -draws[:, 2], atol=1e-12)
        self.assertEqual(deg, 0)

    def test_degeneracies_are_counted_not_resampled_away(self):
        draws, deg = bootstrap_sharpes(np.zeros((31, 2)), 20, 7, 9)
        self.assertEqual(deg, 40)
        np.testing.assert_array_equal(draws, np.zeros((20, 2)))
        self.assertRaises(ValueError, bootstrap_sharpes, np.ones((4, 2)), 20, 7, 9)


class Selection(unittest.TestCase):
    def test_binomial_upper_bound_matches_zero_event_closed_form_and_endpoints(self):
        self.assertAlmostEqual(binomial_upper(0, 5000, .99), 1 - .01 ** (1 / 5000), places=14)
        self.assertEqual(binomial_upper(5000, 5000, .99), 1.)
        self.assertGreater(binomial_upper(5, 5000, .99), binomial_upper(0, 5000, .99))
        self.assertRaises(ValueError, binomial_upper, -1, 20, .95)

    def test_exact_duplicate_trials_do_not_inflate_empirical_group_maximum(self):
        a = np.random.default_rng(13).normal(size=(500, 1))
        one = fit_selection(a, ["g"], .99)
        two = fit_selection(np.repeat(a, 2, axis=1), ["g", "g"], .99)
        self.assertEqual(one["references"], two["references"])
        np.testing.assert_array_equal(one["global_max_sorted"], two["global_max_sorted"])

    def test_global_guard_can_reject_a_case_that_passes_its_local_group(self):
        x = np.linspace(-2, 2, 500)
        model = fit_selection(np.column_stack([x, x + 5]), ["a", "b"], .99)
        dsr, confidence, passed = evaluate(np.array([2., -10.]), ["a", "b"], model)
        self.assertGreater(dsr[0], .95)
        self.assertLess(confidence[0], .95)
        self.assertFalse(passed[0])

    def test_adding_other_trials_never_improves_global_confidence(self):
        a = np.random.default_rng(41).normal(size=(500, 3))
        one = fit_selection(a[:, :1], ["g"], .99)
        all_cases = fit_selection(a, ["g", "other", "third"], .99)
        _, c1, _ = evaluate(np.array([2.]), ["g"], one)
        _, c2, _ = evaluate(np.array([2., 2., 2.]), ["g", "other", "third"], all_cases)
        self.assertLessEqual(c2[0], c1[0])

    def test_ties_count_against_a_candidate(self):
        model = fit_selection(np.zeros((500, 2)), ["g", "h"], .99)
        _, confidence, passed = evaluate(np.zeros(2), ["g", "h"], model)
        np.testing.assert_array_equal(confidence, [0., 0.])
        self.assertFalse(passed.any())

    def test_null_validation_detects_an_inflated_false_positive_rate(self):
        p = policy()
        model = fit_selection(np.random.default_rng(6).normal(size=(500, 2)), ["g", "h"], .99)
        good = validate_null(np.full((200, 2), -10.), ["g", "h"], model, p)
        bad = validate_null(np.full((200, 2), 10.), ["g", "h"], model, p)
        self.assertTrue(good["passes_FWER_limit"])
        self.assertFalse(bad["passes_FWER_limit"])
        self.assertEqual(bad["any_false_positives"], 200)


class Constraints(unittest.TestCase):
    def test_synthetic_signed_model_preserves_shared_seed_and_flips_only_signs(self):
        labels = ["a", "a", "b", "b"]
        a = synthetic_null("grouped_normal", 20, labels, 8)
        b = synthetic_null("signed_group_normal", 20, labels, 8)
        np.testing.assert_array_equal(a * np.array([1., -1., 1., -1.]), b)
        self.assertRaises(ValueError, synthetic_null, "chosen_after_results", 20, labels, 8)

    def test_any_failed_missing_or_degenerate_null_rejects_calibration(self):
        names = ["conditional_empirical_block_null", *policy()["null_scenarios"]]
        results = [{"scenario": n, "passes_FWER_limit": True} for n in names]
        self.assertTrue(adoption_status(results, 0)["conditional_calibration_accepted"])
        self.assertFalse(adoption_status(results, 1)["conditional_calibration_accepted"])
        self.assertFalse(adoption_status(results[:-1], 0)["conditional_calibration_accepted"])
        results[-1]["passes_FWER_limit"] = False
        self.assertFalse(adoption_status(results, 0)["conditional_calibration_accepted"])
        self.assertFalse(adoption_status(results, 0)["strategy_promotion_allowed"])
        self.assertEqual(adoption_status(results, 0)["legacy_weekly_status_preserved"], "REJECT")

    def test_outputs_cannot_overwrite_parent_or_access_sealed_paths(self):
        for name in ("../btc-weekly-momentum/results/dev", ".", "scripts", "holdout-LACRADO"):
            self.assertRaises(ValueError, output_dir, name)

    def test_source_changes_require_an_amendment_before_tests(self):
        p = policy()
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "freeze.json").write_text(json.dumps({"files": {"source": "old"}}), encoding="utf-8")
            with patch("calibration.CAL_ROOT", root), patch("calibration.policy", return_value=p), patch("calibration.validate_parent", return_value=p["parent_freeze_sha256"]), patch("calibration.frozen_files", return_value={"source": "changed"}):
                self.assertRaisesRegex(ValueError, "BEFORE", validate_lock)

    def test_thresholds_universe_and_all_registered_nulls_are_frozen(self):
        p = policy()
        self.assertEqual(p["dsr_threshold"], .95)
        self.assertEqual(p["global_error_limit"], .05)
        self.assertEqual(p["expected_trials"], 158)
        self.assertEqual(p["expected_groups"], 18)
        self.assertEqual(len(p["null_scenarios"]), 5)
        self.assertEqual(p["office_agents_daily_budget_usd"], 10)
        self.assertFalse(p["holdout_allowed"])
        self.assertFalse(p["real_money_enabled"])


if __name__ == "__main__":
    unittest.main()
