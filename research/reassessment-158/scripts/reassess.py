"""Apply unchanged calibrated necessary gates without mixing financial/statistical windows."""
from pathlib import Path
import sys
ROOT = Path(__file__).resolve().parents[1]
REV = ROOT.parent / "dsr-calibration-v2"
sys.path.insert(0, str(REV / "scripts"))
import argparse
import json
import math
import pandas as pd
from revision import validate_lock as parent_lock, boundary, digest, write_json

STUDY = ROOT.parent / "strategy-study"
WEEKLY = ROOT.parent / "btc-weekly-momentum"


def read(path):
    return json.loads(path.read_text(encoding="utf-8"))


def inputs():
    return [REV / n for n in ("freeze.json", "results/dev/trial-scores.json", "results/dev/report.json")] + [
        WEEKLY / "results/dev/registry.json", WEEKLY / "results/dev/report.json",
        STUDY / "results/dev-v2/guide-trials.json", STUDY / "results/dev-v2/fixed-trials.json", STUDY / "results/dev-v2/report.json"]


def hashes():
    files = [ROOT / "PROTOCOL.md", ROOT / "requirements.txt"] + sorted((ROOT / "scripts").glob("*.py")) + sorted((ROOT / "tests").glob("*.py")) + inputs()
    return {p.relative_to(ROOT.parent).as_posix(): digest(p) for p in files}


def lock():
    if parent_lock() != "6349c5279264bf4040da8da5451537a8e72c49eef97eb31490b40a69b14be8de":
        raise ValueError("Calibrated parent changed")
    if read(ROOT / "freeze.json")["files"] != hashes():
        raise ValueError("Publish an amendment BEFORE reclassification")
    return digest(ROOT / "freeze.json")


def finite_fields(row, names):
    if any(not isinstance(row[n], (int, float)) or isinstance(row[n], bool) or not math.isfinite(row[n]) for n in names):
        raise ValueError("Missing/nonfinite metric")


def financial_gates(metrics, hold):
    finite_fields(metrics, ("return", "sharpe", "max_drawdown"))
    finite_fields(hold, ("sharpe", "max_drawdown"))
    if metrics["max_drawdown"] > 0 or hold["max_drawdown"] > 0:
        raise ValueError("Invalid drawdown sign")
    return {"net_return_positive": metrics["return"] > 0, "sharpe_above_paired_hold": metrics["sharpe"] > hold["sharpe"],
            "drawdown_smaller_than_paired_hold": metrics["max_drawdown"] > hold["max_drawdown"]}


def statistical_gates(score, accepted):
    finite_fields(score, ("combined_DSR_guard", "global_confidence_conservative"))
    if any(not 0 <= score[n] <= 1 for n in ("combined_DSR_guard", "global_confidence_conservative")):
        raise ValueError("Score is outside probability range")
    return {"calibration_accepted_for_research": accepted, "group_calculable": score["group_status"] == "CALCULABLE",
            "DSR_guard_at_least_0_95": score["combined_DSR_guard"] >= .95,
            "global_confidence_at_least_0_975": score["global_confidence_conservative"] >= .975}


def decision(stat, financial, eligible_role, same_window, original_robustness=True):
    if not all(stat.values()):
        return "REJECT_STATISTICAL"
    if not all(financial.values()):
        return "REJECT_FINANCIAL"
    if not original_robustness:
        return "REJECT_ORIGINAL_ROBUSTNESS"
    if not eligible_role:
        return "DIAGNOSTIC_ONLY"
    if not same_window:
        return "REQUIRES_MATCHED_WINDOW_VALIDATION"
    return "PASS_DEVELOPMENT_RESEARCH_ONLY"


def load_financial():
    guides = [r for r in read(STUDY / "results/dev-v2/guide-trials.json")["rows"] if r["status"] == "COMPLETED"]
    fixed = read(STUDY / "results/dev-v2/fixed-trials.json")
    adaptive = read(STUDY / "results/dev-v2/report.json")["walkforward"]
    weekly = read(WEEKLY / "results/dev/report.json")["cases"]
    result = {}
    for row in guides + fixed + adaptive + weekly:
        key = row["trial_id"]
        if key in result:
            raise ValueError("Duplicate financial record")
        hold = row["hold"] if "hold" in row else {"return": row["hold_return"], "sharpe": row["hold_sharpe"], "max_drawdown": row["hold_max_drawdown"]}
        result[key] = row, hold
    if len(result) != 158:
        raise ValueError("Expected every original financial record")
    return result


def generate():
    freeze = lock()
    report = read(REV / "results/dev/report.json")
    accepted = report["adoption"]["conditional_calibration_accepted"]
    if not accepted or len(report["validations"]) != 14 or not all(r["passes_FWER_limit"] and r["FWER_upper_95"] <= .05 for r in report["validations"]) or not report["degeneracy_quality"]["passes_degeneracy_limit"] or report["degeneracy_quality"]["rate_upper_95"] > .001:
        raise ValueError("Revised calibrator is not accepted under its frozen requirements")
    if report["holdout_opened"] or report["real_money_enabled"] or report["testnet_enabled"] or report["office_agents_daily_budget_usd"] != 10 or report["research_ai_calls"] != 0:
        raise ValueError("Operational boundaries changed")
    registry = read(WEEKLY / "results/dev/registry.json")
    records = registry["historical_records_unchanged"] + registry["new_records"]
    score_rows = read(REV / "results/dev/trial-scores.json")
    scores = {r["trial_id"]: r for r in score_rows}
    financial = load_financial()
    ids = {r["trial_id"] for r in records}
    if len(records) != 158 or len(ids) != 158 or len(score_rows) != 158 or ids != set(scores) or ids != set(financial):
        raise ValueError("Omitted/duplicated/foreign trial")
    common_start = pd.Timestamp(report["common_start"])
    common_end = pd.Timestamp(report["common_last_day"]) + pd.Timedelta(days=1)
    rows = []
    weekly_robustness = read(WEEKLY / "results/dev/report.json")["decision"]["robustness_veto_pass"]
    for record in sorted(records, key=lambda r: r["trial_id"]):
        key = record["trial_id"]
        score, (source, hold) = scores[key], financial[key]
        metrics = {field: source[field] for field in ("return", "sharpe", "max_drawdown")}
        for field, value in metrics.items():
            if not math.isclose(value, record["metrics"][field], rel_tol=1e-12, abs_tol=1e-12):
                raise ValueError("Original financial snapshot differs from registry")
        stat = statistical_gates(score, accepted)
        fin = financial_gates(metrics, hold)
        if record["interval"] not in ("1h", "1d"):
            raise ValueError("Unknown execution interval")
        interval = pd.Timedelta(hours=1) if record["interval"] == "1h" else pd.Timedelta(days=1)
        same = pd.Timestamp(record["first_open"]) == common_start and pd.Timestamp(record["last_open"]) + interval == common_end
        eligible = record["kind"] == "adaptive-walkforward" or (key == "weekly:L60" and record["kind"] == "candidate")
        robust = weekly_robustness if key == "weekly:L60" else True
        status = decision(stat, fin, eligible, same, robust)
        rows.append({"trial_id": key, "symbol": record["symbol"], "kind": record["kind"], "group": score["group"],
                     "calibrated_common_window_DSR_guard": score["combined_DSR_guard"],
                     "calibrated_common_window_global_confidence": score["global_confidence_conservative"],
                     "statistical_gates": stat, "financial_original_window_gates": fin,
                     "original_window": {"first_open": record["first_open"], "end_exclusive": str(pd.Timestamp(record["last_open"]) + interval)},
                     "financial_original_window": metrics, "paired_hold_original_window": hold,
                     "financial_and_calibration_windows_match": same, "eligible_research_role": eligible,
                     "original_additional_robustness_pass": robust,
                     "statistical_gates_pass": all(stat.values()), "financial_gates_pass": all(fin.values()),
                     "necessary_gates_pass": all(stat.values()) and all(fin.values()), "assessment": status,
                     "real_money_eligible": False, "original_result_overwritten": False})
    ranked = sorted(rows, key=lambda r: (-r["calibrated_common_window_global_confidence"], -r["calibrated_common_window_DSR_guard"], r["trial_id"]))
    group_rows = []
    for group in sorted({r["group"] for r in rows}):
        subset = [r for r in rows if r["group"] == group]
        group_rows.append({"group": group, "trials": len(subset), "statistical_passes": sum(r["statistical_gates_pass"] for r in subset),
                           "original_financial_passes": sum(r["financial_gates_pass"] for r in subset),
                           "complete_research_passes": sum(r["assessment"] == "PASS_DEVELOPMENT_RESEARCH_ONLY" for r in subset)})
    summary = {"procedure": "reassessment-158-v1", "freeze_sha256": freeze, "calibration": "dsr-tail-negative-degeneracy-v2",
               "trials": 158, "groups": len(group_rows), "statistical_window": {"start": str(common_start), "end_exclusive": str(common_end)},
               "local_DSR_passes": sum(r["statistical_gates"]["DSR_guard_at_least_0_95"] for r in rows),
               "global_confidence_passes": sum(r["statistical_gates"]["global_confidence_at_least_0_975"] for r in rows),
               "both_statistical_passes": sum(r["statistical_gates_pass"] for r in rows),
               "original_financial_three_gate_passes": sum(r["financial_gates_pass"] for r in rows),
               "necessary_gates_passes": sum(r["necessary_gates_pass"] for r in rows),
               "complete_research_passes": sum(r["assessment"] == "PASS_DEVELOPMENT_RESEARCH_ONLY" for r in rows),
               "requires_matched_window_validation": sum(r["assessment"] == "REQUIRES_MATCHED_WINDOW_VALIDATION" for r in rows),
               "top_ten_statistical_trial_ids": [r["trial_id"] for r in ranked[:10]],
               "old_results_immutable": True, "new_strategies": 0, "new_independent_observations": 0,
               "holdout_opened": False, "real_money_enabled": False, "testnet_enabled": False,
               "office_agents_daily_budget_usd": 10, "research_ai_calls": 0}
    return summary, rows, group_rows, ranked[:10]


def output_path(value):
    path = (ROOT / value).resolve()
    if not path.is_relative_to(ROOT) or path == ROOT or "holdout" in str(path).lower() or path.parts[len(ROOT.parts)] not in ("results", ".cache"):
        raise ValueError("Output must stay in reassessment results/cache")
    path.mkdir(parents=True, exist_ok=True)
    return path


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", default="results/dev")
    args = parser.parse_args()
    boundary()
    summary, rows, groups, top = generate()
    out = output_path(args.output)
    for name, data in (("summary.json", summary), ("all-158.json", rows), ("groups.json", groups)):
        write_json(out / name, data)
    text = "# Reavaliação completa dos 158 ensaios\n\n"
    text += f"Passes estatísticos necessários: **{summary['both_statistical_passes']}/158**. Passes completos de pesquisa: **{summary['complete_research_passes']}/158**.\n\n"
    text += f"Guarda DSR >=0,95: {summary['local_DSR_passes']}; confiança global >=0,975: {summary['global_confidence_passes']}; os três gates financeiros originais: {summary['original_financial_three_gate_passes']}. Todas as comparações em precisão completa.\n\n"
    text += "Scores estatísticos são da janela comum 20/01/2022–31/12/2024. Financeiros originais conservam seus próprios períodos e custos/hold pareados. Não foram misturados para declarar PASS. Um checklist de todos os 158 registros está em all-158.json.\n\n"
    text += "| Grupo | Ensaios | Passes estatísticos | Três gates financeiros originais | Passes completos |\n|---|---:|---:|---:|---:|\n"
    for r in groups:
        text += f"| {r['group']} | {r['trials']} | {r['statistical_passes']} | {r['original_financial_passes']} | {r['complete_research_passes']} |\n"
    text += "\n## Maiores confianças globais — ranking descritivo\n\n| Ensaio | Guarda DSR | Confiança global | Avaliação |\n|---|---:|---:|---|\n"
    for r in top:
        text += f"| {r['trial_id']} | {r['calibrated_common_window_DSR_guard']:.6f} | {r['calibrated_common_window_global_confidence']:.6f} | {r['assessment']} |\n"
    text += "\nControles/sensibilidades não substituem a candidata; grades fixas já vistas não são validação de seleção. Aprovação condicional do calibrador não homologa estratégias. Nenhum parâmetro, seed ou critério foi alterado; nenhum novo backtest/trade ou observação independente. Holdout intacto, dinheiro real/Testnet desabilitados, teto US$10/dia UTC preservado, zero chamadas de IA e app local intacto.\n"
    (out / "RESULTADO.md").write_text(text, encoding="utf-8", newline="\n")
    print(json.dumps(summary, sort_keys=True))
