import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import argparse
import json
from reassess import ROOT, REV, WEEKLY, read, lock, load_financial, boundary
from verify import compare


def verify(folder):
    freeze = lock()
    summary, rows, groups = (read(folder / n) for n in ("summary.json", "all-158.json", "groups.json"))
    registry = read(WEEKLY / "results/dev/registry.json")
    original = {r["trial_id"]: r for r in registry["historical_records_unchanged"] + registry["new_records"]}
    scores = {r["trial_id"]: r for r in read(REV / "results/dev/trial-scores.json")}
    financial = load_financial()
    if summary["freeze_sha256"] != freeze or len(rows) != 158 or len({r["trial_id"] for r in rows}) != 158 or set(original) != {r["trial_id"] for r in rows}:
        raise ValueError("Missing/duplicated/foreign reassessment record")
    for row in rows:
        key = row["trial_id"]
        s, (f, hold) = scores[key], financial[key]
        stat = {"calibration_accepted_for_research": True, "group_calculable": s["group_status"] == "CALCULABLE",
                "DSR_guard_at_least_0_95": s["combined_DSR_guard"] >= .95,
                "global_confidence_at_least_0_975": s["global_confidence_conservative"] >= .975}
        fin = {"net_return_positive": f["return"] > 0, "sharpe_above_paired_hold": f["sharpe"] > hold["sharpe"],
               "drawdown_smaller_than_paired_hold": f["max_drawdown"] > hold["max_drawdown"]}
        compare(stat, row["statistical_gates"], key + "/statistical")
        compare(fin, row["financial_original_window_gates"], key + "/financial")
        compare(s["combined_DSR_guard"], row["calibrated_common_window_DSR_guard"], key + "/local score")
        compare(s["global_confidence_conservative"], row["calibrated_common_window_global_confidence"], key + "/global score")
        compare({k: f[k] for k in ("return", "sharpe", "max_drawdown")}, row["financial_original_window"], key + "/financial metrics")
        compare(hold, row["paired_hold_original_window"], key + "/paired hold")
        if not all(stat.values()):
            expected = "REJECT_STATISTICAL"
        elif not all(fin.values()):
            expected = "REJECT_FINANCIAL"
        elif not row["original_additional_robustness_pass"]:
            expected = "REJECT_ORIGINAL_ROBUSTNESS"
        elif not row["eligible_research_role"]:
            expected = "DIAGNOSTIC_ONLY"
        elif not row["financial_and_calibration_windows_match"]:
            expected = "REQUIRES_MATCHED_WINDOW_VALIDATION"
        else:
            expected = "PASS_DEVELOPMENT_RESEARCH_ONLY"
        if row["assessment"] != expected or row["real_money_eligible"] or row["original_result_overwritten"]:
            raise ValueError("Gate failed or period mixed in an approval")
        if row["statistical_gates_pass"] != all(stat.values()) or row["financial_gates_pass"] != all(fin.values()):
            raise ValueError("Inconsistent flags")
    for group in groups:
        subset = [r for r in rows if r["group"] == group["group"]]
        compare(group, {"group": group["group"], "trials": len(subset), "statistical_passes": sum(r["statistical_gates_pass"] for r in subset),
                        "original_financial_passes": sum(r["financial_gates_pass"] for r in subset),
                        "complete_research_passes": sum(r["assessment"] == "PASS_DEVELOPMENT_RESEARCH_ONLY" for r in subset)}, "group aggregate")
    if len(groups) != 18 or sum(r["trials"] for r in groups) != 158:
        raise ValueError("A group was omitted")
    expected_counts = {"local_DSR_passes": sum(r["statistical_gates"]["DSR_guard_at_least_0_95"] for r in rows),
                       "global_confidence_passes": sum(r["statistical_gates"]["global_confidence_at_least_0_975"] for r in rows),
                       "both_statistical_passes": sum(r["statistical_gates_pass"] for r in rows),
                       "original_financial_three_gate_passes": sum(r["financial_gates_pass"] for r in rows),
                       "necessary_gates_passes": sum(r["statistical_gates_pass"] and r["financial_gates_pass"] for r in rows),
                       "complete_research_passes": sum(r["assessment"] == "PASS_DEVELOPMENT_RESEARCH_ONLY" for r in rows),
                       "requires_matched_window_validation": sum(r["assessment"] == "REQUIRES_MATCHED_WINDOW_VALIDATION" for r in rows)}
    for field, value in expected_counts.items():
        compare(value, summary[field], field)
    if summary["holdout_opened"] or summary["real_money_enabled"] or summary["testnet_enabled"] or summary["office_agents_daily_budget_usd"] != 10 or summary["research_ai_calls"] != 0:
        raise ValueError("Operational boundaries changed")
    return {"reassessed_trials": 158, "groups": 18, **expected_counts, "holdout_opened": False,
            "real_money_enabled": False, "daily_budget_usd": 10, "research_ai_calls": 0}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--results", default="results/dev")
    parser.add_argument("--compare-to")
    args = parser.parse_args()
    boundary()
    folder = (ROOT / args.results).resolve()
    if not folder.is_relative_to(ROOT) or "holdout" in str(folder).lower():
        raise ValueError("Invalid assessment path")
    result = verify(folder)
    if args.compare_to:
        other = (ROOT / args.compare_to).resolve()
        if not other.is_relative_to(ROOT) or "holdout" in str(other).lower():
            raise ValueError("Invalid replay reference")
        for name in ("summary.json", "all-158.json", "groups.json"):
            compare(read(folder / name), read(other / name), name)
        result["replay_matches_committed_results"] = True
    print(json.dumps(result, sort_keys=True))
