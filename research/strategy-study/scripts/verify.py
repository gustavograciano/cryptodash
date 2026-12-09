"""Independent Decimal reconciliation of persisted fills and toleranced cross-platform replay."""
import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import argparse
from decimal import Decimal
import gzip
import json
import math
import numpy as np
import pandas as pd
from common import ROOT, boundary, check_freeze, read_policy, verify_legacy
from data import CUTOFF, DataStore
from metrics import approved, dsr, stats
from runners import read_returns

def compare(a, b, path="root"):
    if isinstance(a, bool) or isinstance(b, bool):
        if a is not b:
            raise ValueError(f"Changed decision at {path}")
    elif isinstance(a, (int, float)) and isinstance(b, (int, float)):
        if not math.isclose(a, b, rel_tol=1e-9, abs_tol=1e-9):
            raise ValueError(f"Replay differs at {path}: {a} != {b}")
    elif isinstance(a, dict) and isinstance(b, dict):
        if a.keys() != b.keys():
            raise ValueError(f"Changed fields at {path}")
        for key in a:
            compare(a[key], b[key], path + "/" + key)
    elif isinstance(a, list) and isinstance(b, list):
        if len(a) != len(b):
            raise ValueError(f"Changed row count at {path}")
        for i, (x, y) in enumerate(zip(a, b)):
            compare(x, y, f"{path}/{i}")
    elif a != b:
        raise ValueError(f"Replay differs at {path}")

def verify_results(folder):
    policy = read_policy()
    freeze = check_freeze()
    legacy_count = verify_legacy()
    store = DataStore()
    store.validate_all()
    report = json.loads((folder / "report.json").read_text(encoding="utf-8"))
    registry = json.loads((folder / "trial-registry.json").read_text(encoding="utf-8"))
    if report["freeze_sha256"] != freeze or report["holdout_opened"] or report["real_money_enabled"] or report["api_calls"] != 0 or report["office_agents_daily_budget_usd"] != 10:
        raise ValueError("Protocol or operational boundary changed")
    if len(registry) != 153 or len({r["trial_id"] for r in registry}) != 153:
        raise ValueError("Registry budget changed")
    returns = {**read_returns(folder / "guide-returns.jsonl.gz"), **read_returns(folder / "families-returns.jsonl.gz")}
    if set(returns) != {r["trial_id"] for r in registry}:
        raise ValueError("Registry and daily return series differ")
    metrics = {key: stats(r) for key, r in returns.items()}
    variance = float(np.var([m["daily_sharpe"] for m in metrics.values()], ddof=0))
    compare(variance, report["variance_daily_sharpe_all_trials"], "primary variance")
    for row in registry:
        for field, value in metrics[row["trial_id"]].items():
            compare(value, row["metrics"][field], row["trial_id"] + "/" + field)
        compare(dsr(returns[row["trial_id"]], len(registry), variance), row["DSR_primary"], row["trial_id"] + "/DSR")
        if row["eligible_for_real_money"]:
            raise ValueError("Research cannot promote real trading")
    for row in report["walkforward"]:
        hold = {"sharpe": row["hold_sharpe"], "max_drawdown": row["hold_max_drawdown"]}
        if row["PASS_development_only"] != approved(row, hold, row["DSR_primary"], .95) or row["eligible_for_real_money"]:
            raise ValueError("A diagnostic promoted a candidate or changed an approval gate")
    for run in json.loads((folder / "walkforward-folds.json").read_text(encoding="utf-8")):
        for fold in run["folds"]:
            if pd.Timestamp(fold["training_last_close"]) >= pd.Timestamp(fold["test_start"]):
                raise ValueError("Training crosses the temporal boundary")
    D = lambda v: Decimal(str(v))
    fee, slip, initial = D(policy["fee_rate"]), D(policy["slippage_rate"]), D(policy["initial_cash"])
    books, fills = {}, 0
    for name in ("guide-ledger.jsonl.gz", "families-ledger.jsonl.gz"):
        with gzip.open(folder / name, "rt", encoding="utf-8") as stream:
            for line in stream:
                f = json.loads(line)
                book = books.setdefault(f["trial_id"], {"cash": initial, "quantity": D(0), "entry": D(0), "pnl": D(0), "fees": D(0), "time": None})
                at = pd.Timestamp(f["time"])
                if at >= CUTOFF or book["time"] is not None and at < book["time"]:
                    raise ValueError("Noncausal or future ledger event")
                book["time"] = at
                q, reference = D(f["quantity"]), D(f["reference_price"])
                expected_price = reference * (1 + slip if f["side"] == "BUY" else 1 - slip)
                charge = q * expected_price * fee
                if abs(expected_price - D(f["fill_price"])) > D("0.000001") or abs(charge - D(f["fee_quote"])) > D("0.000001"):
                    raise ValueError("Fill costs differ from policy")
                if f["side"] == "BUY":
                    if book["quantity"] != 0 or pd.notna(pd.Timestamp(f["decision_time"])) and pd.Timestamp(f["decision_time"]) >= at:
                        raise ValueError("Concurrent position or future buy signal")
                    delta = -q * expected_price - charge
                    if not (f["trial_id"].startswith("control:") or f["trial_id"].endswith(":hold")):
                        budget = min(book["cash"] * D(policy["risk_per_trade"]), D(f["day_start_equity"]) * D(policy["daily_realized_loss_limit"]) + D(f["day_realized_pnl_before"]))
                        risk = D(f["planned_entry_risk"])
                        if risk - budget > D("0.000001") or risk <= 0:
                            raise ValueError("Entry exceeds per-trade or remaining daily planned risk")
                        stop_net = q * D(f["stop"]) * (1 - slip) * (1 - fee)
                        if abs(-delta - stop_net - risk) > D("0.000001"):
                            raise ValueError("Entry risk omits round-trip costs")
                    book["entry"], book["quantity"] = -delta, q
                else:
                    if abs(book["quantity"] - q) > D("0.00000001"):
                        raise ValueError("Selling a quantity not held")
                    delta = q * expected_price - charge
                    pnl = delta - book["entry"]
                    if abs(pnl - D(f["net_pnl"])) > D("0.000001"):
                        raise ValueError("Net PnL does not include actual entry costs")
                    book["pnl"] += pnl
                    book["quantity"] = D(0)
                book["cash"] += delta
                book["fees"] += charge
                if abs(delta - D(f["cash_delta"])) > D("0.000001") or abs(book["cash"] - D(f["cash_after"])) > D("0.0001") or book["cash"] < D("-0.000001"):
                    raise ValueError("Cash ledger failed independent reconciliation")
                fills += 1
    for trial_id, book in books.items():
        if book["quantity"] != 0 or abs(book["cash"] - initial - book["pnl"]) > D("0.0001"):
            raise ValueError("Unliquidated or unreconciled result")
    for row in registry:
        book = books.get(row["trial_id"])
        cash = initial if book is None else book["cash"]
        if abs(cash - D(row["metrics"]["final_equity"])) > D("0.0001"):
            raise ValueError("Registry equity is not backed by the fill ledger")
    return {"legacy_files_preserved": legacy_count, "registered_trials": len(registry), "fills_reconciled_decimal": fills,
            "books_reconciled": len(books), "holdout_reads": 0, "network_requests": 0, "real_money_enabled": False, "api_budget_usd": 10}

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--results", default="results/dev-v2")
    parser.add_argument("--compare-to")
    args = parser.parse_args()
    boundary()
    folder = (ROOT / args.results).resolve()
    if not folder.is_relative_to(ROOT.resolve()) or "holdout" in str(folder).casefold():
        raise ValueError("Verification is dev-only")
    result = verify_results(folder)
    if args.compare_to:
        expected = (ROOT / args.compare_to).resolve()
        if not expected.is_relative_to(ROOT.resolve()) or "holdout" in str(expected).casefold():
            raise ValueError("Replay reference is dev-only")
        for name in ("guide-trials.json", "guide-registry.json", "fixed-trials.json", "trial-registry.json", "walkforward-folds.json", "report.json"):
            compare(json.loads((folder / name).read_text(encoding="utf-8")), json.loads((expected / name).read_text(encoding="utf-8")), name)
        result["replay_matches_committed_results"] = True
    print(json.dumps(result, sort_keys=True))
