import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
import json
import tempfile
import unittest
from unittest.mock import patch
import numpy as np
from revision import policy, robust_bootstrap, fit, evaluate, validation_summary, generate_null, adoption, destination, validate_lock


class StableBootstrap(unittest.TestCase):
    def test_safe_bootstrap_matches_direct_resampling_and_linear_scale(self):
        for n in (28, 31):
            x = np.random.default_rng(10).normal(size=(n, 3)) / 100
            sd = x.std(axis=0, ddof=1)
            raw, linear, bad = robust_bootstrap(x, sd, 23, 7, 19, batch=5)
            starts = np.random.default_rng(19).integers(0, n, size=(23, int(np.ceil(n / 7))))
            a, b = [], []
            for row in starts:
                idx = ((row[:, None] + np.arange(7)) % n).ravel()[:n]
                draw = x[idx]
                a.append(draw.mean(axis=0) / draw.std(axis=0, ddof=1))
                b.append(draw.mean(axis=0) / sd)
            np.testing.assert_allclose(raw, a, rtol=1e-12, atol=1e-12)
            np.testing.assert_allclose(linear, b, rtol=1e-12, atol=1e-12)
            self.assertFalse(bad.any())

    def test_rare_variance_collapse_is_preserved_as_positive_infinity(self):
        x = np.zeros((14, 1))
        x[0] = 1.
        x -= x.mean(axis=0)
        raw, linear, bad = robust_bootstrap(x, x.std(axis=0, ddof=1), 300, 2, 7)
        self.assertTrue(bad.any())
        self.assertTrue((~bad).any())
        self.assertEqual(len(raw), 300)
        np.testing.assert_array_equal(np.isposinf(raw), bad)
        self.assertTrue(np.isfinite(linear).all())

    def test_zero_observed_variance_fails_instead_of_inventing_a_scale(self):
        self.assertRaises(ValueError, robust_bootstrap, np.zeros((14, 1)), np.zeros(1), 20, 2, 8)

    def test_identical_and_negative_columns_keep_exact_joint_indices(self):
        a = np.arange(31, dtype=float) - 15
        x = np.column_stack([a, a, -a])
        raw, linear, bad = robust_bootstrap(x, x.std(axis=0, ddof=1), 20, 7, 4)
        np.testing.assert_allclose(raw[:, 0], raw[:, 1])
        np.testing.assert_allclose(raw[:, 0], -raw[:, 2], atol=1e-12)
        np.testing.assert_allclose(linear[:, 0], -linear[:, 2], atol=1e-12)
        self.assertFalse(bad.any())


class ConservativeGates(unittest.TestCase):
    def test_degenerate_group_is_unscorable_and_stays_in_global_tail(self):
        p = policy()
        z = np.random.default_rng(3).normal(size=(500, 2))
        z[0, 0] = np.inf
        model = fit(z, ["bad", "good"], p)
        self.assertEqual(model["references"]["bad"]["status"], "UNSCORABLE")
        self.assertTrue(np.isposinf(model["global_sorted"][-1]))
        normal, empirical, combined, confidence, passed = evaluate(np.array([100., 100.]), ["bad", "good"], model, p)
        self.assertEqual(normal[0], 0.)
        self.assertEqual(combined[0], 0.)
        self.assertFalse(passed[0])
        self.assertTrue(passed[1])

    def test_empirical_group_guard_never_increases_normal_dsr(self):
        p = policy()
        z = np.random.default_rng(1).normal(size=(500, 3))
        model = fit(z, ["g", "g", "h"], p)
        normal, empirical, combined, _, _ = evaluate(np.array([1., 2., 3.]), ["g", "g", "h"], model, p)
        self.assertTrue((combined <= normal).all())
        self.assertTrue((combined <= empirical).all())

    def test_degenerate_validation_events_count_even_without_statistical_approval(self):
        p = policy()
        model = fit(np.random.default_rng(2).normal(size=(500, 2)), ["g", "h"], p)
        adverse = np.zeros(200, dtype=bool)
        adverse[:30] = True
        result, eligible = validation_summary(np.full((200, 2), -10.), ["g", "h"], model, p, adverse)
        self.assertEqual(result["statistical_false_positives"], 0)
        self.assertEqual(result["adversarial_false_positives_union"], 30)
        self.assertFalse(result["passes_FWER_limit"])

    def test_ties_and_infinite_null_mass_are_not_discarded(self):
        p = policy()
        z = np.zeros((500, 1))
        z[0] = np.inf
        model = fit(z, ["g"], p)
        _, _, _, confidence, passed = evaluate(np.array([0.]), ["g"], model, p)
        self.assertEqual(confidence[0], 0.)
        self.assertFalse(passed[0])

    def test_correlated_heavy_tail_combination_preserves_signs_without_clipping(self):
        labels = ["g", "g", "h", "h"]
        a = generate_null("grouped_t5", 100, labels, 10)
        b = generate_null("signed_group_t5", 100, labels, 10)
        np.testing.assert_array_equal(a * np.array([1., -1., 1., -1.]), b)
        self.assertRaises(ValueError, generate_null, "chosen_winner", 20, labels, 10)


class FrozenDecision(unittest.TestCase):
    def test_every_scenario_and_both_batches_are_required(self):
        p = policy()
        validations = [{"scenario": s, "batch": b, "passes_FWER_limit": True} for s in ["conditional_empirical_block_null", *p["null_scenarios"]] for b in "AB"]
        quality = {"passes_degeneracy_limit": True}
        refs = {"g": {"status": "CALCULABLE"}, "bad": {"status": "UNSCORABLE"}}
        self.assertTrue(adoption(validations, quality, refs, p)["conditional_calibration_accepted"])
        self.assertFalse(adoption(validations[:-1], quality, refs, p)["conditional_calibration_accepted"])
        validations[-1]["passes_FWER_limit"] = False
        self.assertFalse(adoption(validations, quality, refs, p)["conditional_calibration_accepted"])
        self.assertFalse(adoption(validations, quality, refs, p)["strategy_promotion_allowed"])

    def test_degeneracy_quality_failure_or_all_groups_blocked_rejects_method(self):
        p = policy()
        v = [{"scenario": s, "batch": b, "passes_FWER_limit": True} for s in ["conditional_empirical_block_null", *p["null_scenarios"]] for b in "AB"]
        self.assertFalse(adoption(v, {"passes_degeneracy_limit": False}, {"g": {"status": "CALCULABLE"}}, p)["conditional_calibration_accepted"])
        self.assertFalse(adoption(v, {"passes_degeneracy_limit": True}, {"g": {"status": "UNSCORABLE"}}, p)["conditional_calibration_accepted"])

    def test_no_threshold_is_relaxed_and_old_search_is_preserved(self):
        p = policy()
        self.assertEqual(p["dsr_threshold"], .95)
        self.assertGreater(p["global_confidence_guard"], .95)
        self.assertEqual(p["global_error_limit"], .05)
        self.assertEqual(p["expected_trials"], 158)
        self.assertEqual(p["expected_groups"], 18)
        self.assertEqual(len(p["validation_seeds"]), 2)
        self.assertFalse(p["real_money_enabled"])
        self.assertFalse(p["holdout_allowed"])

    def test_paths_cannot_overwrite_v1_or_access_sealed_data(self):
        for path in ("../dsr-calibration/results/dev", ".", "scripts", "holdout-LACRADO"):
            self.assertRaises(ValueError, destination, path)

    def test_source_mutation_requires_a_published_amendment(self):
        p = policy()
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "freeze.json").write_text(json.dumps({"files": {"source": "old"}}), encoding="utf-8")
            with patch("revision.ROOT", root), patch("revision.policy", return_value=p), patch("revision.validate_parent", return_value=p["parent_freeze_sha256"]), patch("revision.hashes", return_value={"source": "changed"}):
                self.assertRaisesRegex(ValueError, "BEFORE", validate_lock)


if __name__ == "__main__":
    unittest.main()
