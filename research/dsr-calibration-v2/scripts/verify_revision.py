import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import argparse
import json
import math
import numpy as np
from scipy.stats import beta, norm
from revision import ROOT, PARENT, policy, validate_lock, boundary, groups_for, records, load_matrix, parent_policy, generate_null
from verify import compare


def read(folder, name):
    return json.loads((folder / name).read_text(encoding="utf-8"))


def upper(k, n, confidence):
    return 1. if k == n else float(beta.isf(1 - confidence, k + 1, n - k))


def verify(folder):
    freeze = validate_lock()
    p = policy()
    groups = groups_for(records())
    ids, dates, matrix = load_matrix(parent_policy(), groups)
    unique = sorted(set(groups.values()))
    labels = [groups[key] for key in ids]
    report, rows, references = (read(folder, name) for name in ("report.json", "trial-scores.json", "null-references.json"))
    if report["freeze_sha256"] != freeze or report["registered_trials"] != 158 or report["groups"] != 18 or [r["trial_id"] for r in rows] != ids:
        raise ValueError("Immutable input/search mismatch")
    if report["holdout_opened"] or report["real_money_enabled"] or report["testnet_enabled"] or report["research_ai_calls"] != 0 or report["office_agents_daily_budget_usd"] != 10 or report["dsr_threshold"] != .95 or report["global_confidence_guard"] != .975 or report["global_error_limit"] != .05:
        raise ValueError("Safety/statistical gates changed")
    if read(PARENT / "results/dev", "report.json")["adoption"]["status"] != report["parent_status_preserved"] or report["legacy_weekly_status_preserved"] != "REJECT":
        raise ValueError("Legacy rejection changed")
    evidence = np.load(folder / "null-evidence.npz", allow_pickle=False)
    n = p["calibration_paths"]
    table = np.array([max((k + 1) / (n + 1), upper(k, n, .99)) for k in range(n + 1)])
    results = []
    real_sorted = real_refs = None
    for index, scenario in enumerate(["conditional_empirical_block_null", *p["null_scenarios"]]):
        prefix = "real" if index == 0 else scenario
        a = evidence[prefix + "_calibration_group_maxima"]
        if a.shape != (n, 18) or np.isnan(a).any() or np.isneginf(a).any():
            raise ValueError("Invalid calibration evidence")
        refs = {}
        for j, group in enumerate(unique):
            count = int(np.isposinf(a[:, j]).sum())
            if count:
                refs[group] = {"status": "UNSCORABLE", "degenerate_calibration_draws": count, "expected_maximum": None, "MC_standard_error": None, "reference_upper": None}
            else:
                values = a[:, j].tolist()
                mean = math.fsum(values) / n
                se = math.sqrt(math.fsum((x - mean) ** 2 for x in values) / (n - 1) / n)
                refs[group] = {"status": "CALCULABLE", "degenerate_calibration_draws": 0, "expected_maximum": mean, "MC_standard_error": se,
                               "reference_upper": max(0., mean + norm.ppf(.99) * se)}
        compare(refs, references[scenario], scenario + "/references")
        global_sorted = np.sort(a.max(axis=1))
        for j, batch in enumerate("AB"):
            eligible = evidence[prefix + "_validation_" + batch + "_eligible_max"]
            adverse = evidence[prefix + "_validation_" + batch + "_adverse"]
            if eligible.shape != (p["validation_paths_per_batch"],) or adverse.shape != eligible.shape or np.isnan(eligible).any() or adverse.dtype != bool:
                raise ValueError("Invalid validation evidence")
            if index:
                z = generate_null(scenario, len(eligible), labels, p["synthetic_seed"] + 3 * (index - 1) + j + 1)
                expected = np.full(len(z), -np.inf)
                for k, group in enumerate(unique):
                    if refs[group]["status"] == "UNSCORABLE":
                        continue
                    idx = np.flatnonzero(np.array(labels) == group)
                    values = z[:, idx]
                    counts = n - np.searchsorted(np.sort(a[:, k]), values, side="left")
                    allowed = (values >= refs[group]["reference_upper"] + norm.ppf(.95)) & (1 - table[counts] >= .95)
                    expected = np.maximum(expected, np.where(allowed, values, -np.inf).max(axis=1))
                np.testing.assert_allclose(expected, eligible, rtol=1e-9, atol=1e-12)
                if adverse.any():
                    raise ValueError("Unregistered synthetic numerical event")
            counts = n - np.searchsorted(global_sorted, eligible, side="left")
            statistical = 1 - table[counts] >= .975
            events = statistical | adverse
            count = int(events.sum())
            bound = upper(count, len(events), .95)
            results.append({"scenario": scenario, "batch": batch, "paths": len(events), "statistical_false_positives": int(statistical.sum()),
                            "degenerate_adverse_events": int(adverse.sum()), "adversarial_false_positives_union": count,
                            "empirical_FWER": count / len(events), "FWER_upper_95": bound, "passes_FWER_limit": bound <= .05})
        if index == 0:
            real_sorted, real_refs = global_sorted, refs
            if not np.array_equal(np.isposinf(a).any(axis=1), evidence["real_calibration_adverse"]):
                raise ValueError("Degeneracies dropped from null penalty")
    compare(results, report["validations"], "all 14 validations")
    degenerate = sum(int(evidence[key].sum()) for key in ("real_calibration_adverse", "real_validation_A_adverse", "real_validation_B_adverse"))
    total = 3 * n
    bound = upper(degenerate, total, .95)
    quality = {"degenerate_empirical_path_events": degenerate, "empirical_paths": total, "rate": degenerate / total,
               "rate_upper_95": bound, "maximum_allowed_upper": .001, "passes_degeneracy_limit": bound <= .001}
    compare(quality, report["degeneracy_quality"], "adverse path quality")
    legacy = {r["trial_id"]: r for r in read(PARENT / "results/dev", "trial-scores.json")}
    real_maxima = evidence["real_calibration_group_maxima"]
    for row in rows:
        key, group = row["trial_id"], row["group"]
        compare(legacy[key]["daily_sharpe"], row["daily_sharpe_common_window"], key + "/observed SR")
        compare(legacy[key]["analytic_PSR_standard_error"], row["analytic_standard_error"], key + "/analytic floor")
        compare(legacy[key]["used_standard_error"], row["legacy_v1_standard_error_floor"], key + "/floor")
        error = max(row["legacy_v1_standard_error_floor"], row["analytic_standard_error"], row["linear_bootstrap_standard_error"])
        compare(error, row["used_standard_error"], key + "/error")
        z = row["daily_sharpe_common_window"] / error
        ref = real_refs[group]
        normal = 0. if ref["status"] == "UNSCORABLE" else float(norm.cdf(z - ref["reference_upper"]))
        k = n - np.searchsorted(np.sort(real_maxima[:, unique.index(group)]), z, side="left")
        empirical = 1 - table[k]
        k_global = n - np.searchsorted(real_sorted, z, side="left")
        global_conf = 1 - table[k_global]
        compare(normal, row["normal_group_DSR_diagnostic"], key + "/normal DSR")
        compare(float(empirical), row["empirical_group_confidence"], key + "/empirical group")
        compare(min(normal, float(empirical)), row["combined_DSR_guard"], key + "/combined")
        compare(float(global_conf), row["global_confidence_conservative"], key + "/global")
        if row["strategy_promotion_allowed"] or row["group_status"] != ref["status"] or row["passes_revised_statistical_gates_only"] != bool(min(normal, empirical) >= .95 and global_conf >= .975):
            raise ValueError("Unscorable trial or strategy promoted")
    checkpoints = np.load(folder / "bootstrap-checkpoints.npz", allow_pickle=False)
    centered = matrix - matrix.mean(axis=0)
    for prefix, seed in [("calibration", p["calibration_seed"]), ("validation_A", p["validation_seeds"][0]), ("validation_B", p["validation_seeds"][1])]:
        starts = np.random.default_rng(seed).integers(0, len(matrix), size=(4, math.ceil(len(matrix) / p["block_days"])))
        raw, linear, masks = [], [], []
        for row in starts:
            idx = ((row[:, None] + np.arange(p["block_days"])) % len(matrix)).ravel()[:len(matrix)]
            draw = centered[idx]
            s, q = draw.sum(axis=0), (draw ** 2).sum(axis=0)
            square_mean = s ** 2 / len(draw)
            tol = p["variance_error_bound_multiplier"] * (len(draw) + p["block_days"]) * np.finfo(float).eps * (np.abs(q) + np.abs(square_mean))
            bad = q - square_mean <= tol
            raw.append(np.divide(draw.mean(axis=0), draw.std(axis=0, ddof=1), out=np.full(draw.shape[1], np.inf), where=~bad))
            linear.append(draw.mean(axis=0) / matrix.std(axis=0, ddof=1))
            masks.append(bad)
        np.testing.assert_allclose(raw, checkpoints[prefix + "_raw"], rtol=1e-9, atol=1e-12)
        np.testing.assert_allclose(linear, checkpoints[prefix + "_linear"], rtol=1e-9, atol=1e-12)
        np.testing.assert_array_equal(masks, checkpoints[prefix + "_degenerate"])
    blocked = [g for g, ref in real_refs.items() if ref["status"] == "UNSCORABLE"]
    accepted = all(v["passes_FWER_limit"] for v in results) and quality["passes_degeneracy_limit"] and len(blocked) < 18
    expected = "REJECT_CALIBRATION"
    if accepted:
        expected = "CONDITIONAL_PASS_RESEARCH_ONLY_WITH_UNSCORABLE_GROUPS" if blocked else "CONDITIONAL_PASS_RESEARCH_ONLY"
    if report["adoption"]["status"] != expected or report["adoption"]["conditional_calibration_accepted"] != accepted or report["adoption"]["unscorable_groups"] != blocked or report["adoption"]["strategy_promotion_allowed"]:
        raise ValueError("Method adopted without all fixed guards")
    return {"trials_reconciled": 158, "groups_reconciled": 18, "null_validations_reconciled": 14,
            "actual_return_checkpoints": 12, "calibration_status": expected, "legacy_weekly_status": "REJECT",
            "holdout_opened": False, "real_money_enabled": False, "daily_budget_usd": 10, "research_ai_calls": 0}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--results", default="results/dev")
    parser.add_argument("--compare-to")
    args = parser.parse_args()
    boundary()
    folder = (ROOT / args.results).resolve()
    if not folder.is_relative_to(ROOT) or "holdout" in str(folder).lower():
        raise ValueError("Invalid verification path")
    result = verify(folder)
    if args.compare_to:
        other = (ROOT / args.compare_to).resolve()
        if not other.is_relative_to(ROOT) or "holdout" in str(other).lower():
            raise ValueError("Invalid replay reference")
        for name in ("report.json", "trial-scores.json", "null-references.json", "matrix-metadata.json"):
            compare(read(folder, name), read(other, name), name)
        for name in ("null-evidence.npz", "bootstrap-checkpoints.npz"):
            a, b = np.load(folder / name, allow_pickle=False), np.load(other / name, allow_pickle=False)
            if set(a.files) != set(b.files):
                raise ValueError("Changed evidence arrays")
            for key in a.files:
                np.testing.assert_allclose(a[key], b[key], rtol=1e-9, atol=1e-12, equal_nan=False)
        result["replay_matches_committed_results"] = True
    print(json.dumps(result, sort_keys=True))
