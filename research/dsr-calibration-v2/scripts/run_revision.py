import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import argparse
import json
import numpy as np
from revision import (ROOT, PARENT, policy, validate_lock, destination, groups_for, records, load_matrix,
                      parent_policy, analytic_statistics, robust_bootstrap, fit, evaluate, validation_summary,
                      generate_null, adoption, binomial_upper, boundary, write_json)


def run(output):
    boundary()
    freeze = validate_lock()
    p = policy()
    if p["dsr_threshold"] != .95 or p["global_error_limit"] != .05 or p["global_confidence_guard"] != .975:
        raise ValueError("Frozen statistical thresholds changed")
    out = destination(output)
    groups = groups_for(records())
    ids, dates, x = load_matrix(parent_policy(), groups)
    labels = [groups[key] for key in ids]
    legacy_rows = json.loads((PARENT / "results/dev/trial-scores.json").read_text(encoding="utf-8"))
    legacy = {r["trial_id"]: r for r in legacy_rows}
    sr, analytic_se = analytic_statistics(x)
    observed_sd = x.std(axis=0, ddof=1)
    centered = x - x.mean(axis=0)
    args = (p["calibration_paths"], p["block_days"], p["calibration_seed"], p["batch_size"], p["variance_error_bound_multiplier"])
    raw, linear, mask = robust_bootstrap(centered, observed_sd, *args)
    legacy_se = np.array([legacy[key]["used_standard_error"] for key in ids])
    linear_se = linear.std(axis=0, ddof=1)
    used_se = np.maximum.reduce([analytic_se, legacy_se, linear_se])
    if not np.isfinite(used_se).all() or (used_se <= 0).any():
        raise ValueError("Invalid observed standard error")
    model = fit(raw / used_se, labels, p)
    evidence = {"real_calibration_group_maxima": model["calibration_group_maxima"], "real_calibration_adverse": mask.any(axis=1)}
    checkpoints = {"calibration_raw": raw[:4].copy(), "calibration_linear": linear[:4].copy(), "calibration_degenerate": mask[:4].copy()}
    deg_events, deg_paths = int(mask.any(axis=1).sum()), len(raw)
    normal, empirical, local, global_conf, stat_pass = evaluate(sr / used_se, labels, model, p)
    del raw, linear, mask
    validations, references = [], {"conditional_empirical_block_null": model["references"]}
    for index, seed in enumerate(p["validation_seeds"]):
        batch = "AB"[index]
        raw, linear, mask = robust_bootstrap(centered, observed_sd, p["validation_paths_per_batch"], p["block_days"], seed, p["batch_size"], p["variance_error_bound_multiplier"])
        adverse = mask.any(axis=1)
        validation, eligible = validation_summary(raw / used_se, labels, model, p, adverse)
        validations.append({"scenario": "conditional_empirical_block_null", "batch": batch, **validation})
        evidence["real_validation_" + batch + "_eligible_max"] = eligible
        evidence["real_validation_" + batch + "_adverse"] = adverse
        checkpoints["validation_" + batch + "_raw"] = raw[:4].copy()
        checkpoints["validation_" + batch + "_linear"] = linear[:4].copy()
        checkpoints["validation_" + batch + "_degenerate"] = mask[:4].copy()
        deg_events += int(adverse.sum())
        deg_paths += len(adverse)
        del raw, linear, mask
    for index, scenario in enumerate(p["null_scenarios"]):
        seed = p["synthetic_seed"] + 3 * index
        a = generate_null(scenario, p["calibration_paths"], labels, seed)
        fitted = fit(a, labels, p)
        evidence[scenario + "_calibration_group_maxima"] = fitted["calibration_group_maxima"]
        references[scenario] = fitted["references"]
        del a
        for j, batch in enumerate("AB"):
            b = generate_null(scenario, p["validation_paths_per_batch"], labels, seed + j + 1)
            adverse = np.zeros(len(b), dtype=bool)
            validation, eligible = validation_summary(b, labels, fitted, p, adverse)
            validations.append({"scenario": scenario, "batch": batch, **validation})
            evidence[scenario + "_validation_" + batch + "_eligible_max"] = eligible
            evidence[scenario + "_validation_" + batch + "_adverse"] = adverse
            del b
    upper = binomial_upper(deg_events, deg_paths, p["validation_confidence"])
    quality = {"degenerate_empirical_path_events": deg_events, "empirical_paths": deg_paths,
               "rate": deg_events / deg_paths, "rate_upper_95": upper,
               "maximum_allowed_upper": p["maximum_degenerate_event_rate_upper"],
               "passes_degeneracy_limit": upper <= p["maximum_degenerate_event_rate_upper"]}
    status = adoption(validations, quality, model["references"], p)
    rows = []
    for i, key in enumerate(ids):
        rows.append({"trial_id": key, "group": labels[i], "group_status": model["references"][labels[i]]["status"],
                     "daily_sharpe_common_window": float(sr[i]), "analytic_standard_error": float(analytic_se[i]),
                     "legacy_v1_standard_error_floor": float(legacy_se[i]), "linear_bootstrap_standard_error": float(linear_se[i]),
                     "used_standard_error": float(used_se[i]), "normal_group_DSR_diagnostic": float(normal[i]),
                     "empirical_group_confidence": float(empirical[i]), "combined_DSR_guard": float(local[i]),
                     "global_confidence_conservative": float(global_conf[i]),
                     "passes_revised_statistical_gates_only": bool(stat_pass[i]), "strategy_promotion_allowed": False})
    candidate = next(r for r in rows if r["trial_id"] == p["candidate_id"])
    report = {"protocol": p["protocol"], "freeze_sha256": freeze, "parent_status_preserved": "REJECT_CALIBRATION",
              "legacy_weekly_status_preserved": "REJECT", "registered_trials": len(ids), "groups": len(set(labels)),
              "common_start": str(dates[0]), "common_last_day": str(dates[-1]), "common_days": len(dates),
              "dsr_threshold": .95, "global_confidence_guard": .975, "global_error_limit": .05,
              "validations": validations, "degeneracy_quality": quality, "adoption": status,
              "candidate_common_window_diagnostic": candidate,
              "no_new_market_observations": True, "new_strategies": 0, "holdout_opened": False,
              "real_money_enabled": False, "testnet_enabled": False, "office_agents_daily_budget_usd": 10, "research_ai_calls": 0}
    write_json(out / "report.json", report)
    write_json(out / "trial-scores.json", rows)
    write_json(out / "null-references.json", references)
    write_json(out / "matrix-metadata.json", {"trial_order": ids, "group_order": model["groups"]})
    np.savez_compressed(out / "null-evidence.npz", **evidence)
    np.savez_compressed(out / "bootstrap-checkpoints.npz", **checkpoints)
    text = "# Revisão da calibração: caudas, sinais negativos e degeneração\n\n"
    text += f"**Método: {status['status']}.** V1 e semanal originais continuam reprovadas, sem promoção retroativa.\n\n"
    text += f"Todos os {len(ids)} ensaios em {len(model['groups'])} grupos; {len(dates)} dias comuns já vistos. DSR mínimo 0,95; guarda global reforçada a 0,975; limite superior de erro permitido 5%.\n\n"
    text += "| Nulo | Lote | Eventos adversos | Taxa | Limite superior 95% | Estado |\n|---|---|---:|---:|---:|---|\n"
    for v in validations:
        text += f"| {v['scenario']} | {v['batch']} | {v['adversarial_false_positives_union']}/{v['paths']} | {100*v['empirical_FWER']:.3f}% | {100*v['FWER_upper_95']:.3f}% | {'PASS' if v['passes_FWER_limit'] else 'REJECT'} |\n"
    text += f"\nDegenerações empíricas: {deg_events}/{deg_paths}; limite superior 95% {100*upper:.4f}%, permitido <=0,1%. Grupos sem score: `{status['unscorable_groups']}`. Eles permanecem na penalização global.\n"
    text += f"\nSemanal L60 na janela comum: guarda DSR {candidate['combined_DSR_guard']:.6g}; confiança global {candidate['global_confidence_conservative']:.6g}; gates estatísticos: {candidate['passes_revised_statistical_gates_only']}. Scores diagnósticos, sem homologação de estratégia.\n"
    text += "\nAmostras degeneradas contam como adversas e não são descartadas. A aprovação condicional do método, se houver, só cobre grupos calculáveis sob os nulos testados, não rentabilidade futura. Holdout lacrado; dinheiro real/Testnet desabilitados; teto US$10/dia UTC preservado; zero chamadas de IA; app local intacto.\n"
    (out / "RESULTADO.md").write_text(text, encoding="utf-8", newline="\n")
    print(json.dumps({"calibration_status": status["status"], "validations_passed": sum(v["passes_FWER_limit"] for v in validations),
                      "validations_total": len(validations), "unscorable_groups": status["unscorable_groups"], "legacy_weekly_status": "REJECT", "holdout_opened": False}, sort_keys=True))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", default="results/dev")
    run(parser.parse_args().output)
