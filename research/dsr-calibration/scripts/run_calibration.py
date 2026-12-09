import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import argparse
import json
import numpy as np
import scipy
from calibration import (CAL_ROOT, WEEKLY, policy, validate_lock, groups_for, records, load_matrix,
                         analytic_statistics, bootstrap_sharpes, fit_selection, evaluate, validate_null,
                         synthetic_null, boundary, output_dir, write_json)


def group_maxima(z, labels):
    labels = np.array(labels)
    return np.column_stack([z[:, labels == group].max(axis=1) for group in sorted(set(labels))])


def adoption_status(validations, degeneracies):
    expected = {"conditional_empirical_block_null", *policy()["null_scenarios"]}
    passed = bool(degeneracies == 0 and len(validations) == 6 and {x["scenario"] for x in validations} == expected and all(x["passes_FWER_limit"] for x in validations))
    return {"status": "CONDITIONAL_PASS_RESEARCH_ONLY" if passed else "REJECT_CALIBRATION",
            "conditional_calibration_accepted": passed, "strategy_promotion_allowed": False,
            "legacy_weekly_status_preserved": "REJECT", "holdout_allowed": False, "real_money_enabled": False}


def run(output):
    boundary()
    freeze = validate_lock()
    p = policy()
    out = output_dir(output)
    groups = groups_for(records())
    ids, dates, x = load_matrix(p, groups)
    labels = [groups[key] for key in ids]
    unique = sorted(set(labels))
    if p["dsr_threshold"] != .95 or p["global_error_limit"] != .05:
        raise ValueError("Statistical thresholds cannot be loosened")
    sr, analytic_error = analytic_statistics(x)
    centered = x - x.mean(axis=0)
    cal, deg_cal = bootstrap_sharpes(centered, p["calibration_paths"], p["block_days"], p["calibration_seed"], p["batch_size"])
    bootstrap_error = cal.std(axis=0, ddof=1)
    error = np.maximum(analytic_error, bootstrap_error)
    if not np.isfinite(error).all() or (error <= 1e-12).any():
        raise ValueError("Invalid studentization")
    z_cal, z_observed = cal / error, sr / error
    model = fit_selection(z_cal, labels, p["monte_carlo_confidence"])
    group_dsr, global_confidence, statistical_pass = evaluate(z_observed, labels, model, p["dsr_threshold"])
    val, deg_val = bootstrap_sharpes(centered, p["validation_paths"], p["block_days"], p["validation_seed"], p["batch_size"])
    conditional_validation = {"scenario": "conditional_empirical_block_null", **validate_null(val / error, labels, model, p)}
    validations = [conditional_validation]
    samples = {"real_calibration": group_maxima(z_cal, labels), "real_validation": group_maxima(val / error, labels)}
    models = {"conditional_empirical_block_null": model["references"]}
    for index, scenario in enumerate(p["null_scenarios"]):
        a = synthetic_null(scenario, p["calibration_paths"], labels, p["synthetic_seed"] + 2 * index)
        b = synthetic_null(scenario, p["validation_paths"], labels, p["synthetic_seed"] + 2 * index + 1)
        fitted = fit_selection(a, labels, p["monte_carlo_confidence"])
        validation = {"scenario": scenario, **validate_null(b, labels, fitted, p)}
        validations.append(validation)
        samples[scenario + "_calibration"] = group_maxima(a, labels)
        samples[scenario + "_validation"] = group_maxima(b, labels)
        models[scenario] = fitted["references"]
    status = adoption_status(validations, deg_cal + deg_val)
    correlation = np.corrcoef(x, rowvar=False)
    group_info = []
    for group in unique:
        idx = np.flatnonzero(np.array(labels) == group)
        sub = correlation[np.ix_(idx, idx)]
        mean_corr = float(sub[np.triu_indices(len(idx), 1)].mean()) if len(idx) > 1 else 1.
        clipped = np.clip(mean_corr, 0., 1.)
        group_info.append({"group": group, "trials": len(idx), "mean_pairwise_correlation": mean_corr,
                           "linear_effective_N_heuristic_DIAGNOSTIC_ONLY": float(1 + (len(idx) - 1) * (1 - clipped)),
                           "effective_N_used_for_approval": False, **model["references"][group]})
    rows = []
    for i, key in enumerate(ids):
        rows.append({"trial_id": key, "group": labels[i], "common_window_days": len(dates),
                     "daily_sharpe": float(sr[i]), "analytic_PSR_standard_error": float(analytic_error[i]),
                     "bootstrap_standard_error": float(bootstrap_error[i]), "used_standard_error": float(error[i]),
                     "observed_studentized_sharpe": float(z_observed[i]), "group_calibrated_DSR_DIAGNOSTIC": float(group_dsr[i]),
                     "global_confidence_conservative": float(global_confidence[i]),
                     "passes_both_statistical_gates_in_common_window": bool(statistical_pass[i]),
                     "eligible_for_real_money": False, "legacy_approval_changed": False})
    parent = json.loads((WEEKLY / "results/dev/report.json").read_text(encoding="utf-8"))
    candidate = next(r for r in rows if r["trial_id"] == p["candidate_id"])
    report = {"protocol": p["protocol"], "freeze_sha256": freeze,
              "common_window_start": str(dates[0]), "common_window_last_day": str(dates[-1]),
              "common_window_days": len(dates), "registered_trials_preserved": len(ids), "groups": len(unique),
              "dsr_threshold_unchanged": .95, "global_FWER_limit": .05,
              "degenerate_bootstrap_draw_columns": deg_cal + deg_val,
              "candidate_common_window_diagnostic": candidate, "original_full_window_candidate_unchanged": parent["candidate"],
              "validations": validations, "adoption": status,
              "new_independent_market_observations": 0, "new_strategies": 0,
              "holdout_opened": False, "real_money_enabled": False, "testnet_enabled": False,
              "office_agents_daily_budget_usd": 10, "research_ai_calls": 0,
              "limitations": ["common-window calibration differs from original full evaluation window",
                              "conditional bootstrap assumes adequate block length and stationarity",
                              "synthetic statistic nulls do not validate empirical market-null estimation",
                              "development data already seen; no retrospective strategy promotion"]}
    write_json(out / "report.json", report)
    write_json(out / "trial-scores.json", rows)
    write_json(out / "group-references.json", group_info)
    write_json(out / "null-references.json", models)
    write_json(out / "matrix-metadata.json", {"trial_order": ids, "group_order": unique,
                                              "dates": [str(t) for t in dates], "shape": list(x.shape)})
    write_json(out / "environment.json", {"numpy": np.__version__, "scipy": scipy.__version__})
    np.savez_compressed(out / "null-group-maxima.npz", **samples)
    np.savez_compressed(out / "correlation.npz", correlation=correlation)
    np.savez_compressed(out / "bootstrap-checkpoints.npz", first_four_calibration_sharpes=cal[:4])
    text = "# Calibração do DSR por grupos e correlação\n\n"
    text += f"**Estado do método: {status['status']}.** Os resultados históricos e REJECT da semanal permanecem intactos.\n\n"
    text += f"Todos os {len(ids)} ensaios em {len(unique)} grupos; janela comum de {dates[0].date()} a {dates[-1].date()}, {len(dates)} dias já vistos. Não é o DSR original dos 1.764 dias nem evidência independente.\n\n"
    text += "| Validação nula | Algum falso positivo | Taxa | Limite superior 95% | Resultado |\n|---|---:|---:|---:|---|\n"
    for v in validations:
        text += f"| {v['scenario']} | {v['any_false_positives']}/{v['paths']} | {100*v['empirical_FWER']:.3f}% | {100*v['FWER_upper_95']:.3f}% | {'PASS' if v['passes_FWER_limit'] else 'REJECT'} |\n"
    text += f"\nSemanal L60 na janela comum: DSR de diagnóstico por grupo {candidate['group_calibrated_DSR_DIAGNOSTIC']:.6g}; confiança global conservadora {candidate['global_confidence_conservative']:.6g}; ambos >=0,95: {candidate['passes_both_statistical_gates_in_common_window']}. Nenhuma promoção de estratégia.\n"
    text += "\nReferências de seleção vêm do nulo conjunto reamostrado, não da diferença entre médias econômicas dos grupos. A correlação linear/N efetivo aproximado é somente diagnóstica. O máximo global inclui todos os 158 ensaios e correlações entre grupos, com limite binomial de Monte Carlo de 99%.\n"
    text += "\nScores novos são diagnósticos desta calibração. Os gates financeiros anteriores, dados completos e critérios não foram alterados. Nulos sintéticos verificam a camada estatística; a validação empírica é condicional aos retornos vistos, sem garantia de mercado futuro. Holdout intacto; dinheiro real/Testnet desabilitados; teto US$10/dia UTC e app local preservados; zero chamadas de IA.\n"
    (out / "RESULTADO.md").write_text(text, encoding="utf-8", newline="\n")
    print(json.dumps({"calibration": status["status"], "validations_passed": sum(v["passes_FWER_limit"] for v in validations),
                      "trial_count": len(ids), "groups": len(unique), "legacy_weekly_status": "REJECT", "holdout_opened": False}, sort_keys=True))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", default="results/dev")
    run(parser.parse_args().output)
