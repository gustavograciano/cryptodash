import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import argparse
import json
import numpy as np
import pandas as pd
from experiment import EXP_ROOT, STUDY, policy, boundary, validate_lock, destination, make_plan, bootstrap, requirements_gates, verdict
from common import Journal, digest, read_policy, write_json
from data import CUTOFF, DataStore
from engine import simulate
from metrics import stats, dsr
from runners import environment, read_returns, registry, table
from walkforward import benchmark


def history():
    entries = json.loads((STUDY / "results/dev-v2/trial-registry.json").read_text(encoding="utf-8"))
    a = read_returns(STUDY / "results/dev-v2/guide-returns.jsonl.gz")
    b = read_returns(STUDY / "results/dev-v2/families-returns.jsonl.gz")
    if set(a) & set(b):
        raise ValueError("Historical trial duplicated")
    returns = {**a, **b}
    if len(entries) != 153 or len(returns) != 153 or {x["trial_id"] for x in entries} != set(returns):
        raise ValueError("Cannot reset or omit the inherited 153 trials")
    for trial_id, r in returns.items():
        if r.index.has_duplicates or not r.index.is_monotonic_increasing or r.index[-1] >= CUTOFF:
            raise ValueError("Historical returns outside the frozen development boundary")
    return entries, returns


def accounting(result, initial):
    notional = sum(f["quantity"] * f["reference_price"] for f in result.fills)
    return {"traded_reference_notional": notional, "notional_over_initial_cash": notional / initial,
            "net_pnl": result.final_cash - initial,
            "gross_pnl_same_executed_quantities": result.final_cash - initial + result.fees + result.slippage,
            "fee_plus_slippage": result.fees + result.slippage}


def fold_metrics(returns, hold_returns, start, end, days):
    result = []
    t = start
    while t < end:
        until = min(end, t + pd.Timedelta(days=days))
        s, h = returns[(returns.index >= t) & (returns.index < until)], hold_returns[(hold_returns.index >= t) & (hold_returns.index < until)]
        if not s.index.equals(h.index) or not len(s):
            raise ValueError("Reporting fold mismatch")
        result.append({"first_open": str(t), "last_close": str(until - pd.Timedelta(milliseconds=1)),
                       "last_known_signal_close": str(t - pd.Timedelta(milliseconds=1)),
                       "selection": "none; fixed lookback and calendar", "portfolio_reset": False,
                       "strategy": stats(s), "hold": stats(h)})
        t = until
    return result


def run(output):
    boundary()
    freeze = validate_lock()
    p, inherited = policy(), read_policy()
    old_entries, old_returns = history()
    out = destination(output)
    store = DataStore()
    d = store.load(p["symbol"], p["interval"])
    start, end = pd.Timestamp(p["evaluation_start"]), pd.Timestamp(p["evaluation_end_exclusive"])
    if end != CUTOFF or start != pd.Timestamp("2020-03-04", tz="UTC") or p["total_trials"] != 158 or len(p["cases"]) != 5:
        raise ValueError("Frozen design boundary changed")
    results, controls, entries = {}, {}, []
    with Journal(out / "ledger.jsonl.gz") as ledger, Journal(out / "returns.jsonl.gz") as retlog:
        for multiplier in sorted({c["cost_multiplier"] for c in p["cases"]}):
            costs = {**inherited, "fee_rate": inherited["fee_rate"] * multiplier, "slippage_rate": inherited["slippage_rate"] * multiplier}
            h = benchmark(d, costs, start, end, f"control:hold:cost{multiplier}", p["symbol"])
            controls[multiplier] = h
            for fill in h.fills:
                ledger.append(fill)
            retlog.append({"trial_id": f"control:hold:cost{multiplier}", "dates": [str(t) for t in h.returns.index], "returns": h.returns.tolist()})
        for case in p["cases"]:
            trial_id, multiple = case["trial_id"], case["cost_multiplier"]
            costs = {**inherited, "fee_rate": inherited["fee_rate"] * multiple, "slippage_rate": inherited["slippage_rate"] * multiple}
            plan = make_plan(d, case, costs)
            r = simulate(d, plan, costs, start, end, trial_id=trial_id, symbol=p["symbol"])
            results[trial_id] = r
            if not r.returns.index.equals(controls[multiple].returns.index):
                raise ValueError("Strategy and benchmark dates differ")
            for fill in r.fills:
                ledger.append(fill)
            retlog.append({"trial_id": trial_id, "dates": [str(t) for t in r.returns.index], "returns": r.returns.tolist()})
            entries.append(registry(r, trial_id, p["symbol"], case["role"], case, "1d", digest(STUDY / "legacy/data/dev/BTCUSDT_1d.csv.gz")))
    all_returns = {**old_returns, **{key: r.returns for key, r in results.items()}}
    if len(all_returns) != p["total_trials"] or set(old_returns) & set(results):
        raise ValueError("Cumulative search budget was reset or a trial overwritten")
    variance = float(np.var([stats(r)["daily_sharpe"] for r in all_returns.values()], ddof=0))
    scores = {key: dsr(r, p["total_trials"], variance) for key, r in all_returns.items()}
    rows = []
    for case in p["cases"]:
        trial_id = case["trial_id"]
        r, h = results[trial_id], controls[case["cost_multiplier"]]
        summary = r.summary()
        gates = requirements_gates(summary, h.summary(), scores[trial_id], p["dsr_threshold"])
        rows.append({"trial_id": trial_id, "role": case["role"], "configuration": case, **summary,
                     **accounting(r, inherited["initial_cash"]), "hold": h.summary(), "DSR_primary": scores[trial_id],
                     "gates": gates, "all_primary_gates_pass": all(gates.values()), "eligible_for_real_money": False})
    candidate = next(r for r in rows if r["trial_id"] == p["candidate"])
    veto_returns = [r["return"] for r in rows if r["role"] == "diagnostic_only"]
    decision = verdict(candidate["gates"], veto_returns)
    base = results[p["candidate"]]
    hold = controls[1]
    boot = bootstrap(base.returns, hold.returns, p["bootstrap"])
    folds = fold_metrics(base.returns, hold.returns, start, end, p["reporting_fold_days"])
    years = [{"year": int(year), "strategy": stats(group), "hold": stats(hold.returns.loc[group.index])}
             for year, group in base.returns.groupby(base.returns.index.year)]
    with Journal(out / "equity.jsonl.gz") as curve:
        for key, r in {**results, **{f"control:hold:cost{k}": v for k, v in controls.items()}}.items():
            curve.append({"trial_id": key, "dates": [str(t) for t in r.equity.index], "equity": r.equity.tolist()})
    registry_data = {"historical_records_unchanged": old_entries, "new_records": entries,
                     "cumulative_trial_count": len(all_returns), "cumulative_DSR": scores,
                     "variance_daily_sharpe_all_158": variance, "raw_count_not_independence_estimate": True}
    report = {"protocol": p["protocol"], "freeze_sha256": freeze, "parent_freeze_sha256": p["parent_freeze_sha256"],
              "evaluation_start": str(start), "evaluation_end_exclusive": str(end), "already_seen_development": True,
              "prior_trials": len(old_entries), "new_trials": len(entries), "total_trials": len(all_returns),
              "variance_daily_sharpe_all_158": variance, "candidate": candidate, "cases": rows,
              "decision": decision, "api_calls": 0, "office_agents_daily_budget_usd": 10,
              "holdout_opened": False, "real_money_enabled": False, "testnet_enabled": False,
              "new_independent_observations": 0}
    write_json(out / "registry.json", registry_data)
    write_json(out / "report.json", report)
    write_json(out / "bootstrap.json", boot)
    write_json(out / "folds.json", folds)
    write_json(out / "years.json", years)
    write_json(out / "data-validation.json", store.checked)
    write_json(out / "environment.json", environment())
    columns = [(lambda r: r["trial_id"], "Caso"), (lambda r: f'{100*r["return"]:.2f}%', "Retorno"),
               (lambda r: f'{r["sharpe"]:.4f}', "Sharpe"), (lambda r: f'{100*r["max_drawdown"]:.2f}%', "DD"),
               (lambda r: r["trades"], "Trades"), (lambda r: f'{r["fee_plus_slippage"]:.2f}', "Taxa + slippage USDT"),
               (lambda r: f'{r["DSR_primary"]:.6g}', "DSR acumulado"),
               (lambda r: "PASS numérico" if r["all_primary_gates_pass"] else "REJECT", "Gates")]
    text = "# BTC momentum 60 dias — decisões semanais\n\n"
    text += f"**Resultado da candidata: {decision['status']}.** Desenvolvimento já visto; nenhum dado independente novo.\n\n"
    text += table(rows, columns)
    text += f"\nBusca acumulada: 153 anteriores +5 casos registrados =158; variância de TODOS os Sharpes diários {variance:.12g}; DSR mínimo 0,95. Nenhum auxiliar substitui a candidata.\n"
    text += f"\nHold pareado: retorno {100*candidate['hold']['return']:.2f}%, Sharpe {candidate['hold']['sharpe']:.4f}, DD {100*candidate['hold']['max_drawdown']:.2f}%. Hold integral; estratégia dimensionada por risco. Gates da candidata: `{candidate['gates']}`. Veto adicional de robustez satisfeito: {decision['robustness_veto_pass']}.\n"
    text += "\nRetornos são de 04/03/2020 a 31/12/2024, não rendimento diário nem resultado da carteira de R$1.500. Janelas de 182 dias são diagnósticas, sem seleção/reinício. Bootstrap usa retornos já líquidos, não cria evidência inédita e não substitui DSR. Limitações de dados de terceiros, candles, dependência e janelas heterogêneas permanecem.\n"
    text += "\nHoldout lacrado; dinheiro real e Testnet desabilitados; teto de IA US$10/dia UTC preservado; zero chamadas de IA; app local intacto. Nenhuma ativação prospectiva automática.\n"
    (out / "RESULTADO.md").write_text(text, encoding="utf-8", newline="\n")
    print(json.dumps({"candidate_status": decision["status"], "new_trials": 5, "cumulative_trials": 158,
                      "holdout_opened": False, "real_money_enabled": False, "research_ai_calls": 0}, sort_keys=True))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", default="results/dev")
    run(parser.parse_args().output)
