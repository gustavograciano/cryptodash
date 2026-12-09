import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import json
import numpy as np
import pandas as pd
from common import Journal, write_json, digest, ROOT
from data import CUTOFF
from engine import simulate
from metrics import dsr, approved
from signals import breadth, variants, family_signal, execution_plan
from walkforward import benchmark, walkforward
from runners import setup, paired, registry, save_result, read_returns, table

def main():
    p, freeze, store, out = setup()
    guide = json.loads((out / "guide-registry.json").read_text(encoding="utf-8"))
    if guide["freeze_sha256"] != freeze:
        raise ValueError("Guide was generated from a different freeze")
    entries = list(guide["trials"])
    returns = read_returns(out / "guide-returns.jsonl.gz")
    fixed, adaptive, folds = [], [], []
    market_breadth = breadth(store)
    with Journal(out / "families-ledger.jsonl.gz") as ledger, Journal(out / "families-returns.jsonl.gz") as retlog:
        for sym in p["eligible_symbols"]:
            d = store.load(sym, "1d")
            v = variants(d, market_breadth, p)
            plans = {f"{fam}:{label}": execution_plan(d, family_signal(d, desired, p), "1d", f"{fam}:{label}") for (fam, label), desired in v.items()}
            start = d.index[0] + pd.Timedelta(days=p["warmup_days"])
            hold = benchmark(d, p, start, CUTOFF, f"control:fixed:{sym}", sym)
            for fill in hold.fills:
                ledger.append(fill)
            sha = store.manifest["dev"][f"data/dev/{sym}_1d.csv.gz"]["sha256"]
            for key, plan in plans.items():
                trial_id = f"daily:{sym}:{key}"
                r = simulate(d, plan, p, start, CUTOFF, trial_id=trial_id, symbol=sym)
                save_result(ledger, retlog, r, trial_id)
                returns[trial_id] = r.returns
                entries.append(registry(r, trial_id, sym, "daily-fixed", {"variant": key}, "1d", sha))
                fixed.append(paired({"trial_id": trial_id, "symbol": sym, "family": key.split(":")[0], "variant": key, **r.summary()}, hold))
            for family in sorted({k[0] for k in v}):
                trial_id = f"walkforward:{sym}:{family}"
                choices = {key: plan for key, plan in plans.items() if key.split(":")[0] == family}
                r, h, choices_log = walkforward(d, choices, p, sym, trial_id)
                save_result(ledger, retlog, r, trial_id)
                for fill in h.fills:
                    ledger.append(fill)
                returns[trial_id] = r.returns
                entries.append(registry(r, trial_id, sym, "adaptive-walkforward", {"family": family}, "1d", sha))
                adaptive.append(paired({"trial_id": trial_id, "symbol": sym, "family": family, "oos_first_open": str(r.equity.index[0]),
                                        "last_close": str(r.equity.index[-1] + pd.Timedelta(days=1) - pd.Timedelta(milliseconds=1)), **r.summary()}, h))
                folds.append({"trial_id": trial_id, "folds": choices_log})
    budget = p["dsr"]
    if len(fixed) != budget["expected_fixed_daily_trials"] or len(adaptive) != budget["expected_adaptive_trials"] or len(entries) != budget["expected_total"]:
        raise ValueError("Registered trial count differs from the frozen search budget")
    ids = [e["trial_id"] for e in entries]
    if len(set(ids)) != len(ids) or set(ids) != set(returns):
        raise ValueError("Trial registry is incomplete/duplicated")
    all_sr = [e["metrics"]["daily_sharpe"] for e in entries]
    fixed_entries = [e for e in entries if e["kind"] != "adaptive-walkforward"]
    daily_entries = [e for e in entries if e["kind"] == "daily-fixed"]
    variance = float(np.var(all_sr, ddof=0))
    legacy_var = float(np.var([e["metrics"]["daily_sharpe"] for e in fixed_entries], ddof=0))
    daily_var = float(np.var([e["metrics"]["daily_sharpe"] for e in daily_entries], ddof=0))
    guide_rows = json.loads((out / "guide-trials.json").read_text(encoding="utf-8"))["rows"]
    scored = {r["trial_id"]: r for r in guide_rows + fixed + adaptive if r.get("status") != "UNKNOWN"}
    for row in adaptive:
        r = returns[row["trial_id"]]
        primary = dsr(r, len(entries), variance)
        row["DSR_primary"] = primary
        row["DSR_fixed138_diagnostic_only"] = dsr(r, len(fixed_entries), legacy_var)
        row["DSR_daily57_variance_diagnostic_only"] = dsr(r, len(entries), daily_var)
        hold_metrics = {"sharpe": row["hold_sharpe"], "max_drawdown": row["hold_max_drawdown"]}
        row["PASS_development_only"] = approved(row, hold_metrics, primary, budget["threshold"])
        row["eligible_for_real_money"] = False
    for entry in entries:
        entry["DSR_primary"] = dsr(returns[entry["trial_id"]], len(entries), variance)
        row = scored[entry["trial_id"]]
        hold_metrics = {"sharpe": row["hold_sharpe"], "max_drawdown": row["hold_max_drawdown"]}
        entry["numerical_gates_pass_development_only"] = approved(row, hold_metrics, entry["DSR_primary"], budget["threshold"])
        entry["eligible_for_real_money"] = False
    scope_counts = {kind: sum(e["numerical_gates_pass_development_only"] for e in entries if e["kind"] == kind)
                    for kind in ("guide-fixed", "daily-fixed", "adaptive-walkforward")}
    baselines = [r for r in guide_rows if r.get("status") == "COMPLETED" and r["configuration"] == {"lookback": 20, "atr_multiple": 1.5, "nominal_r": 2.}]
    report = {"protocol": p["protocol"], "freeze_sha256": freeze, "policy_sha256": digest(ROOT / "policy.json"),
              "trial_count": len(entries), "variance_daily_sharpe_all_trials": variance, "raw_count_not_effective_independent_count": True,
              "variance_fixed138_diagnostic": legacy_var, "variance_daily57_diagnostic": daily_var,
              "numerical_gate_counts_by_development_scope": scope_counts,
              "guide_profitable_trials": sum(r.get("return", 0) > 0 for r in guide_rows if r["status"] == "COMPLETED"),
              "guide_baseline": baselines,
              "adaptive_development_passes": sum(r["PASS_development_only"] for r in adaptive),
              "already_seen_development": True, "holdout_opened": False, "real_money_enabled": False, "api_calls": 0,
              "office_agents_daily_budget_usd": 10., "walkforward": adaptive}
    write_json(out / "fixed-trials.json", fixed)
    write_json(out / "trial-registry.json", entries)
    write_json(out / "walkforward-folds.json", folds)
    write_json(out / "report.json", report)
    columns = [(lambda r: r["symbol"], "Ativo"), (lambda r: r["family"], "Família"),
               (lambda r: f'{r["return"] * 100:.2f}%', "Retorno OOS"), (lambda r: f'{r["sharpe"]:.4f}', "Sharpe"),
               (lambda r: f'{r["max_drawdown"] * 100:.2f}%', "Max DD"),
               (lambda r: f'{r["hold_return"] * 100:.2f}%', "Hold retorno"),
               (lambda r: f'{r["hold_sharpe"]:.4f}', "Hold Sharpe"),
               (lambda r: f'{r["hold_max_drawdown"] * 100:.2f}%', "Hold DD"),
               (lambda r: f'{r["DSR_primary"]:.6g}', "DSR principal"),
               (lambda r: "PASS dev" if r["PASS_development_only"] else "REJECT", "Resultado")]
    text = "# Desenvolvimento corrigido — revisão 2\n\nResultado exploratório sobre dados já vistos. Holdout lacrado; dinheiro real desabilitado; zero chamadas de IA.\n\n"
    text += table(adaptive, columns)
    text += "\n## Guia horário — configuração original 20 / 1,5 ATR / 2R nominal\n\n"
    text += table(baselines, [(lambda r: r["symbol"], "Ativo"), (lambda r: r["trades"], "Trades"),
                             (lambda r: f'{r["final_equity"]:.2f}', "Saldo USDT"),
                             (lambda r: f'{r["return"] * 100:.2f}%', "Retorno"),
                             (lambda r: f'{r["hold_return"] * 100:.2f}%', "Hold retorno")])
    text += f"\nGuia: {report['guide_profitable_trials']}/81 configurações lucrativas. Gates numéricos por escopo no desenvolvimento: `{scope_counts}`. Configurações fixas usam amostra já vista e não constituem testes OOS adicionais.\n"
    text += f"\nRegistro: {len(entries)} ensaios elegíveis; variância diária principal {variance:.12g}; limiar DSR 0,95. Contagem bruta conservadora, não independência certificada.\n"
    text += "\nAs leituras de variância diária restrita e N=138 são apenas diagnósticas e não promovem candidatas. A grade foi preservada, mas o modelo de risco/custos e a avaliação foram corrigidos; os resultados antigos não foram reescritos. O hold é integral e a estratégia usa dimensionamento por risco, diferença de exposição declarada. Stops e alvos intrabar têm timestamp de fim da barra como limite, não horário de tick conhecido.\n"
    (out / "RESULTADO-v2.md").write_text(text, encoding="utf-8")
    print(f"Development complete: {len(entries)} registered trials; {report['adaptive_development_passes']} adaptive PASS; holdout remains sealed.")

if __name__ == "__main__":
    main()
