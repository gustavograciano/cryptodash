"""Reconcile grouped maxima, Monte Carlo bounds and decisions without selection helpers."""
import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import argparse
import json
import math
import numpy as np
from scipy.stats import beta, norm
from calibration import CAL_ROOT, WEEKLY, boundary, validate_lock, policy, groups_for, records, load_matrix
from verify import compare


def read(folder, name):
    return json.loads((folder / name).read_text(encoding="utf-8"))


def upper(k, n, confidence):
    return 1. if k == n else float(beta.isf(1 - confidence, k + 1, n - k))


def reconcile(folder):
    freeze = validate_lock()
    p = policy()
    groups = groups_for(records())
    ids, dates, matrix = load_matrix(p, groups)
    unique = sorted(set(groups.values()))
    report = read(folder, "report.json")
    rows = read(folder, "trial-scores.json")
    models = read(folder, "null-references.json")
    if report["freeze_sha256"] != freeze or report["registered_trials_preserved"] != 158 or report["groups"] != 18 or report["common_window_days"] != 1077:
        raise ValueError("Freeze/search/window mismatch")
    if [r["trial_id"] for r in rows] != ids or any(r["group"] != groups[r["trial_id"]] or r["eligible_for_real_money"] or r["legacy_approval_changed"] for r in rows):
        raise ValueError("Trial lost or approval changed")
    parent = read(WEEKLY / "results/dev", "report.json")
    compare(parent["candidate"], report["original_full_window_candidate_unchanged"], "original candidate")
    if report["holdout_opened"] or report["real_money_enabled"] or report["testnet_enabled"] or report["office_agents_daily_budget_usd"] != 10 or report["research_ai_calls"] != 0 or report["dsr_threshold_unchanged"] != .95 or report["global_FWER_limit"] != .05:
        raise ValueError("Operational/statistical constraints changed")
    samples = np.load(folder / "null-group-maxima.npz", allow_pickle=False)
    scenarios = ["conditional_empirical_block_null", *p["null_scenarios"]]
    validation_rows = []
    primary_model = None
    for scenario in scenarios:
        prefix = "real" if scenario == scenarios[0] else scenario
        a, b = samples[prefix + "_calibration"], samples[prefix + "_validation"]
        if a.shape != (5000, 18) or b.shape != (5000, 18) or not np.isfinite(a).all() or not np.isfinite(b).all():
            raise ValueError("Invalid/null sample shape")
        references = {}
        for j, group in enumerate(unique):
            values = a[:, j].tolist()
            mean = math.fsum(values) / len(values)
            se = math.sqrt(math.fsum((x - mean) ** 2 for x in values) / (len(values) - 1) / len(values))
            ref = max(0., mean + norm.ppf(p["monte_carlo_confidence"]) * se)
            references[group] = {"expected_maximum": mean, "MC_standard_error": se, "reference_upper": ref}
        compare(references, models[scenario], scenario + "/references")
        maxima = np.sort(a.max(axis=1))
        table = np.array([max((k + 1) / 5001, upper(k, 5000, .99)) for k in range(5001)])
        thresholds = np.array([references[g]["reference_upper"] for g in unique]) + norm.ppf(.95)
        counts = 5000 - np.searchsorted(maxima, b, side="left")
        any_false = ((b >= thresholds) & (1 - table[counts] >= .95)).any(axis=1)
        count = int(any_false.sum())
        bound = upper(count, 5000, .95)
        result = {"scenario": scenario, "paths": 5000, "any_false_positives": count, "empirical_FWER": count / 5000,
                  "FWER_upper_95": bound, "passes_FWER_limit": bound <= .05}
        validation_rows.append(result)
        if scenario == scenarios[0]:
            primary_model = references, maxima, table
    compare(validation_rows, report["validations"], "all null validations")
    references, maxima, table = primary_model
    for j, row in enumerate(rows):
        values = matrix[:, j].tolist()
        n = len(values)
        mean = math.fsum(values) / n
        centered = [x - mean for x in values]
        m2, m3, m4 = (math.fsum(x ** k for x in centered) / n for k in (2, 3, 4))
        sr = mean / math.sqrt(m2 * n / (n - 1))
        skew = math.sqrt(n * (n - 1)) / (n - 2) * m3 / m2 ** 1.5
        kurt = (n - 1) / ((n - 2) * (n - 3)) * ((n + 1) * (m4 / m2 ** 2 - 3) + 6) + 3
        analytic_se = math.sqrt((1 - skew * sr + (kurt - 1) * sr * sr / 4) / (n - 1))
        compare(sr, row["daily_sharpe"], row["trial_id"] + "/SR")
        compare(analytic_se, row["analytic_PSR_standard_error"], row["trial_id"] + "/analytic SE")
        error = max(analytic_se, row["bootstrap_standard_error"])
        compare(error, row["used_standard_error"], row["trial_id"] + "/SE floor")
        z = sr / error
        dsr = float(norm.cdf(z - references[row["group"]]["reference_upper"]))
        k = 5000 - np.searchsorted(maxima, z, side="left")
        confidence = 1 - table[k]
        compare(dsr, row["group_calibrated_DSR_DIAGNOSTIC"], row["trial_id"] + "/DSR group")
        compare(float(confidence), row["global_confidence_conservative"], row["trial_id"] + "/global guard")
        if row["passes_both_statistical_gates_in_common_window"] != bool(dsr >= .95 and confidence >= .95):
            raise ValueError("Calibrated gate changed")
    # Four actual-return checkpoints use direct resampled indices, not rolling prefix sums.
    x = matrix - matrix.mean(axis=0)
    rng = np.random.default_rng(p["calibration_seed"])
    length = math.ceil(len(x) / p["block_days"])
    starts = rng.integers(0, len(x), size=(4, length))
    reference = []
    for row in starts:
        indices = ((row[:, None] + np.arange(p["block_days"])) % len(x)).ravel()[:len(x)]
        draw = x[indices]
        reference.append(draw.mean(axis=0) / draw.std(axis=0, ddof=1))
    check = np.load(folder / "bootstrap-checkpoints.npz", allow_pickle=False)["first_four_calibration_sharpes"]
    np.testing.assert_allclose(np.array(reference), check, rtol=1e-9, atol=1e-12)
    correlation = np.load(folder / "correlation.npz", allow_pickle=False)["correlation"]
    np.testing.assert_allclose(correlation, np.corrcoef(matrix, rowvar=False), rtol=1e-9, atol=1e-12)
    accepted = report["degenerate_bootstrap_draw_columns"] == 0 and all(v["passes_FWER_limit"] for v in validation_rows)
    adoption = report["adoption"]
    if adoption["conditional_calibration_accepted"] != accepted or adoption["strategy_promotion_allowed"] or adoption["legacy_weekly_status_preserved"] != "REJECT" or adoption["status"] != ("CONDITIONAL_PASS_RESEARCH_ONLY" if accepted else "REJECT_CALIBRATION"):
        raise ValueError("Calibrator or legacy strategy promoted improperly")
    return {"trials_reconciled": len(rows), "groups_reconciled": len(unique), "null_scenarios_reconciled": len(validation_rows),
            "actual_data_bootstrap_checkpoints": 4, "original_weekly_status": "REJECT", "criteria_changed": False,
            "holdout_opened": False, "real_money_enabled": False, "daily_budget_usd": 10, "research_ai_calls": 0}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--results", default="results/dev")
    parser.add_argument("--compare-to")
    args = parser.parse_args()
    boundary()
    folder = (CAL_ROOT / args.results).resolve()
    if not folder.is_relative_to(CAL_ROOT) or "holdout" in str(folder).lower():
        raise ValueError("Invalid calibration verification path")
    result = reconcile(folder)
    if args.compare_to:
        other = (CAL_ROOT / args.compare_to).resolve()
        if not other.is_relative_to(CAL_ROOT) or "holdout" in str(other).lower():
            raise ValueError("Invalid replay reference")
        for name in ("report.json", "trial-scores.json", "group-references.json", "null-references.json", "matrix-metadata.json"):
            compare(read(folder, name), read(other, name), name)
        for name in ("null-group-maxima.npz", "bootstrap-checkpoints.npz", "correlation.npz"):
            a, b = np.load(folder / name, allow_pickle=False), np.load(other / name, allow_pickle=False)
            if set(a.files) != set(b.files):
                raise ValueError("Changed numeric evidence")
            for key in a.files:
                np.testing.assert_allclose(a[key], b[key], rtol=1e-9, atol=1e-12)
        result["replay_matches_committed_results"] = True
    print(json.dumps(result, sort_keys=True))
