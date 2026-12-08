"""Independent Decimal marks/cash from fills, plus complete numerical replay comparison."""
import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import argparse
import gzip
import json
from decimal import Decimal
import numpy as np
import pandas as pd
from experiment import EXP_ROOT, policy, boundary, validate_lock, bootstrap, requirements_gates, verdict
from common import read_policy
from data import CUTOFF, DataStore
from metrics import stats, dsr
from runners import read_returns
from run_experiment import history, fold_metrics
from verify import compare


def curves(path):
    result = {}
    with gzip.open(path, "rt", encoding="utf-8") as stream:
        for line in stream:
            row = json.loads(line)
            if row["trial_id"] in result:
                raise ValueError("Duplicate equity curve")
            result[row["trial_id"]] = pd.Series(row["equity"], index=pd.to_datetime(row["dates"], utc=True))
    return result


def verify(folder):
    freeze = validate_lock()
    p, inherited = policy(), read_policy()
    source = DataStore().load("BTCUSDT", "1d")
    old_entries, old_returns = history()
    report = json.loads((folder / "report.json").read_text(encoding="utf-8"))
    registry = json.loads((folder / "registry.json").read_text(encoding="utf-8"))
    if report["freeze_sha256"] != freeze or report["holdout_opened"] or report["real_money_enabled"] or report["testnet_enabled"] or report["api_calls"] != 0 or report["office_agents_daily_budget_usd"] != 10:
        raise ValueError("Protocol/operational boundaries changed")
    if registry["historical_records_unchanged"] != old_entries or registry["cumulative_trial_count"] != 158 or report["total_trials"] != 158:
        raise ValueError("Historical search omitted or rewritten")
    rows = {r["trial_id"]: r for r in report["cases"]}
    cases = {c["trial_id"]: c for c in p["cases"]}
    if set(rows) != set(cases) or report["candidate"]["trial_id"] != p["candidate"]:
        raise ValueError("Candidate or auxiliary cases changed")
    compare(report["candidate"], rows[p["candidate"]], "candidate")
    returns = read_returns(folder / "returns.jsonl.gz")
    equity = curves(folder / "equity.jsonl.gz")
    ids = set(cases) | {"control:hold:cost1", "control:hold:cost2"}
    if set(returns) != ids or set(equity) != ids:
        raise ValueError("Missing return/equity series")
    expected_dates = pd.date_range(p["evaluation_start"], pd.Timestamp(p["evaluation_end_exclusive"]) - pd.Timedelta(days=1), freq="D")
    combined = {**old_returns, **{key: returns[key] for key in cases}}
    if len(combined) != 158:
        raise ValueError("Search budget reset")
    variance = float(np.var([stats(r)["daily_sharpe"] for r in combined.values()], ddof=0))
    compare(variance, report["variance_daily_sharpe_all_158"], "DSR variance")
    compare(variance, registry["variance_daily_sharpe_all_158"], "registry DSR variance")
    compare({key: dsr(r, 158, variance) for key, r in combined.items()}, registry["cumulative_DSR"], "all 158 DSRs")
    D = lambda v: Decimal(str(v))
    initial = D(inherited["initial_cash"])
    books = {key: {"cash": initial, "qty": D(0), "entry": D(0), "pnl": D(0), "fees": D(0), "slip": D(0), "marks": {}, "time": None, "stop": None} for key in ids}
    fills = 0
    with gzip.open(folder / "ledger.jsonl.gz", "rt", encoding="utf-8") as stream:
        for line in stream:
            f = json.loads(line)
            key = f["trial_id"]
            if key not in ids:
                raise ValueError("Unregistered ledger")
            book = books[key]
            multiplier = cases[key]["cost_multiplier"] if key in cases else int(key[-1])
            fee, slip = D(inherited["fee_rate"]) * multiplier, D(inherited["slippage_rate"]) * multiplier
            at = pd.Timestamp(f["time"])
            if at >= CUTOFF or at < expected_dates[0] or book["time"] is not None and at < book["time"]:
                raise ValueError("Noncausal ledger event")
            book["time"] = at
            bar = source.loc[at.normalize()]
            q, reference = D(f["quantity"]), D(f["reference_price"])
            if q <= 0:
                raise ValueError("Nonpositive fill quantity")
            if f["reason"] in ("SignalEntry", "SignalExit", "BenchmarkEntry", "GapStop"):
                if at != at.normalize() or abs(reference - D(bar.o)) > D("0.000001"):
                    raise ValueError("Open fill not backed by the observed candle")
            if f["reason"] in ("SignalEntry", "SignalExit"):
                if key in cases and cases[key]["calendar"] == "weekly" and at.weekday() != 0:
                    raise ValueError("Weekly signal executed outside Monday UTC")
                if pd.Timestamp(f["decision_time"]) >= at:
                    raise ValueError("Signal was not available before execution")
                previous = source.index.get_loc(at.normalize()) - 1
                positive = source.c.iloc[previous] / source.c.iloc[previous - cases[key]["lookback_days"]] > 1
                if positive != (f["reason"] == "SignalEntry") or source.v.iloc[previous] <= 0:
                    raise ValueError("Momentum or closed-candle universe contradicts the fill")
            if f["reason"] == "Stop":
                if book["stop"] is None or abs(reference - book["stop"]) > D("0.000001") or D(bar.l) > reference or at != at.normalize() + pd.Timedelta(days=1) - pd.Timedelta(milliseconds=1):
                    raise ValueError("Stop not backed by the held protection and candle low")
            if f["reason"] == "GapStop" and (book["stop"] is None or reference > book["stop"]):
                raise ValueError("Gap stop did not cross the held protection")
            if f["reason"] == "TerminalLiquidation":
                if at != CUTOFF - pd.Timedelta(milliseconds=1) or abs(reference - D(bar.c)) > D("0.000001"):
                    raise ValueError("Terminal price/time differs from the development close")
            expected_fill = reference * (1 + slip if f["side"] == "BUY" else 1 - slip)
            charge = q * expected_fill * fee
            if abs(expected_fill - D(f["fill_price"])) > D("0.000001") or abs(charge - D(f["fee_quote"])) > D("0.000001"):
                raise ValueError("Fee or adverse slippage mismatch")
            if f["side"] == "BUY":
                if book["qty"] != 0:
                    raise ValueError("Concurrent position")
                delta = -q * expected_fill - charge
                if key in cases:
                    budget = min(book["cash"] * D(inherited["risk_per_trade"]), D(f["day_start_equity"]) * D(inherited["daily_realized_loss_limit"]) + D(f["day_realized_pnl_before"]))
                    risk = -delta - q * D(f["stop"]) * (1 - slip) * (1 - fee)
                    if risk <= 0 or risk - budget > D("0.000001") or abs(risk - D(f["planned_entry_risk"])) > D("0.000001"):
                        raise ValueError("Risk budget/cost reconciliation failed")
                book["entry"], book["qty"] = -delta, q
                book["stop"] = D(f["stop"]) if key in cases else None
            elif f["side"] == "SELL":
                if abs(book["qty"] - q) > D("0.00000001"):
                    raise ValueError("Selling quantity not held")
                delta = q * expected_fill - charge
                pnl = delta - book["entry"]
                if abs(pnl - D(f["net_pnl"])) > D("0.000001"):
                    raise ValueError("Net PnL mismatch")
                book["pnl"] += pnl
                book["qty"] = D(0)
            else:
                raise ValueError("Unknown fill side")
            book["cash"] += delta
            book["fees"] += charge
            book["slip"] += q * abs(expected_fill - reference)
            book["marks"][at.normalize()] = (book["cash"], book["qty"])
            if abs(book["cash"] - D(f["cash_after"])) > D("0.00001") or book["cash"] < D("-0.000001"):
                raise ValueError("Cash/solvency mismatch")
            fills += 1
    marks = 0
    for key, book in books.items():
        e, r = equity[key], returns[key]
        if not e.index.equals(expected_dates) or not r.index.equals(expected_dates):
            raise ValueError("Changed evaluation dates")
        cash, qty = initial, D(0)
        for at in e.index:
            cash, qty = book["marks"].get(at, (cash, qty))
            mark = cash + qty * D(source.loc[at, "c"])
            if abs(mark - D(e.loc[at])) > D("0.00001"):
                raise ValueError("A daily mark is not backed by the actual fill ledger")
            marks += 1
        expected_r = e.pct_change()
        expected_r.iloc[0] = e.iloc[0] / float(initial) - 1
        compare(expected_r.tolist(), r.tolist(), key + "/returns")
        if book["qty"] != 0 or abs(book["cash"] - initial - book["pnl"]) > D("0.00001"):
            raise ValueError("Final book not liquidated/reconciled")
        if key in cases:
            row = rows[key]
            for field, value in stats(r).items():
                compare(value, row[field], key + "/" + field)
            compare(float(book["fees"]), row["fees"], key + "/fees")
            compare(float(book["slip"]), row["slippage"], key + "/slippage")
            compare(float(book["cash"]), row["final_equity"], key + "/equity")
            score = dsr(r, 158, variance)
            compare(score, row["DSR_primary"], key + "/DSR")
            hold_metrics = stats(returns[f'control:hold:cost{cases[key]["cost_multiplier"]}'])
            for field, value in hold_metrics.items():
                compare(value, row["hold"][field], key + "/hold/" + field)
            gates = requirements_gates(row, hold_metrics, score, p["dsr_threshold"])
            compare(gates, row["gates"], key + "/gates")
            if row["all_primary_gates_pass"] != all(gates.values()) or row["eligible_for_real_money"]:
                raise ValueError("A case changed the decision boundary")
    candidate, h = returns[p["candidate"]], returns["control:hold:cost1"]
    compare(bootstrap(candidate, h, p["bootstrap"]), json.loads((folder / "bootstrap.json").read_text(encoding="utf-8")), "paired block bootstrap")
    compare(fold_metrics(candidate, h, expected_dates[0], CUTOFF, p["reporting_fold_days"]), json.loads((folder / "folds.json").read_text(encoding="utf-8")), "continuous folds")
    compare(verdict(rows[p["candidate"]]["gates"], [r["return"] for r in rows.values() if r["role"] == "diagnostic_only"]), report["decision"], "candidate decision")
    return {"new_trials": 5, "cumulative_trials": 158, "books_reconciled": len(books), "fills_reconciled_decimal": fills,
            "daily_marks_reconciled_decimal": marks, "original_153_preserved": True,
            "holdout_opened": False, "real_money_enabled": False, "research_ai_calls": 0, "daily_budget_usd": 10}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--results", default="results/dev")
    parser.add_argument("--compare-to")
    args = parser.parse_args()
    boundary()
    folder = (EXP_ROOT / args.results).resolve()
    if not folder.is_relative_to(EXP_ROOT.resolve()) or "holdout" in str(folder).casefold():
        raise ValueError("Verification is restricted to this development experiment")
    result = verify(folder)
    if args.compare_to:
        expected = (EXP_ROOT / args.compare_to).resolve()
        if not expected.is_relative_to(EXP_ROOT.resolve()) or "holdout" in str(expected).casefold():
            raise ValueError("Invalid replay reference")
        for name in ("report.json", "registry.json", "bootstrap.json", "folds.json", "years.json", "data-validation.json"):
            compare(json.loads((folder / name).read_text(encoding="utf-8")), json.loads((expected / name).read_text(encoding="utf-8")), name)
        a, b = read_returns(folder / "returns.jsonl.gz"), read_returns(expected / "returns.jsonl.gz")
        if set(a) != set(b):
            raise ValueError("Changed replay cases")
        for key in a:
            if not a[key].index.equals(b[key].index):
                raise ValueError("Changed replay dates")
            compare(a[key].tolist(), b[key].tolist(), key + "/daily returns")
        result["replay_matches_committed_results"] = True
    print(json.dumps(result, sort_keys=True))
