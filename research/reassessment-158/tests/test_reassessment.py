import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
import unittest
from reassess import financial_gates, statistical_gates, decision, output_path


class Reassessment(unittest.TestCase):
    def setUp(self):
        self.m = {"return": 1., "sharpe": 2., "max_drawdown": -.1}
        self.h = {"sharpe": 1., "max_drawdown": -.2}
        self.s = {"combined_DSR_guard": .95, "global_confidence_conservative": .975, "group_status": "CALCULABLE"}

    def test_exact_statistical_thresholds_are_preserved(self):
        self.assertTrue(all(statistical_gates(self.s, True).values()))
        self.assertFalse(all(statistical_gates({**self.s, "combined_DSR_guard": .949999999}, True).values()))
        self.assertFalse(all(statistical_gates({**self.s, "global_confidence_conservative": .974999999}, True).values()))

    def test_profit_does_not_rescue_a_failed_statistical_guard(self):
        stat = statistical_gates({**self.s, "global_confidence_conservative": .9}, True)
        self.assertEqual(decision(stat, financial_gates(self.m, self.h), True, True), "REJECT_STATISTICAL")

    def test_unscorable_group_or_unaccepted_method_cannot_pass(self):
        self.assertFalse(all(statistical_gates(self.s, False).values()))
        self.assertFalse(all(statistical_gates({**self.s, "group_status": "UNSCORABLE"}, True).values()))

    def test_strict_financial_comparisons_reject_zero_profit_or_equal_hold(self):
        self.assertFalse(all(financial_gates({**self.m, "return": 0.}, self.h).values()))
        self.assertFalse(all(financial_gates({**self.m, "sharpe": 1.}, self.h).values()))
        self.assertFalse(all(financial_gates({**self.m, "max_drawdown": -.2}, self.h).values()))

    def test_mismatched_periods_never_form_a_complete_pass(self):
        stat, fin = statistical_gates(self.s, True), financial_gates(self.m, self.h)
        self.assertEqual(decision(stat, fin, True, False), "REQUIRES_MATCHED_WINDOW_VALIDATION")
        self.assertEqual(decision(stat, fin, True, True), "PASS_DEVELOPMENT_RESEARCH_ONLY")

    def test_controls_and_in_sample_grids_cannot_be_promoted(self):
        self.assertEqual(decision(statistical_gates(self.s, True), financial_gates(self.m, self.h), False, True), "DIAGNOSTIC_ONLY")

    def test_original_weekly_robustness_veto_is_not_removed(self):
        self.assertEqual(decision(statistical_gates(self.s, True), financial_gates(self.m, self.h), True, True, False), "REJECT_ORIGINAL_ROBUSTNESS")

    def test_nonfinite_scores_and_invalid_drawdowns_fail_closed(self):
        self.assertRaises(ValueError, statistical_gates, {**self.s, "combined_DSR_guard": float("nan")}, True)
        self.assertRaises(ValueError, statistical_gates, {**self.s, "global_confidence_conservative": 1.1}, True)
        self.assertRaises(ValueError, financial_gates, {**self.m, "max_drawdown": .1}, self.h)

    def test_outputs_cannot_overwrite_parents_or_use_sealed_paths(self):
        for name in ("../dsr-calibration-v2/results/dev", ".", "scripts", "holdout-LACRADO"):
            self.assertRaises(ValueError, output_path, name)


if __name__ == "__main__":
    unittest.main()
