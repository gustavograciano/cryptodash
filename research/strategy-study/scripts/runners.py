"""Dev-only experiment registry. All searched outcomes, not only winners, enter DSR."""
import argparse
import gzip
import json
import platform
import sys
import numpy as np
import pandas as pd
from common import ROOT, Journal, boundary, check_freeze, digest, output_dir, read_policy, verify_legacy, write_json
from data import CUTOFF, DataStore
from engine import Result

def setup():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", default=None)
    args = parser.parse_args()
    boundary()
    policy = read_policy()
    if policy["real_money_enabled"] or policy["holdout_allowed"] or policy["office_agents_daily_budget_usd"] != 10 or policy["research_api_calls"] != 0:
        raise ValueError("Research must remain offline, dev-only, real-money disabled and budget unchanged")
    freeze = check_freeze()
    verify_legacy()
    store = DataStore()
    store.validate_all()
    return policy, freeze, store, output_dir(args.output)

def paired(row, hold):
    h = hold.summary()
    return {**row, "hold_return": h["return"], "hold_sharpe": h["sharpe"], "hold_max_drawdown": h["max_drawdown"], "hold_days": h["days"]}

def registry(result, trial_id, symbol, kind, config, interval, data_sha):
    return {"trial_id": trial_id, "symbol": symbol, "kind": kind, "configuration": config, "interval": interval,
            "first_open": str(result.equity.index[0]), "last_open": str(result.equity.index[-1]),
            "metrics": result.summary(), "dataset_sha256": data_sha}

def save_result(journal, returns_journal, result, trial_id):
    for fill in result.fills:
        journal.append(fill)
    returns_journal.append({"trial_id": trial_id, "dates": [str(t) for t in result.returns.index], "returns": result.returns.tolist()})

def read_returns(path):
    data = {}
    with gzip.open(path, "rt", encoding="utf-8") as source:
        for line in source:
            row = json.loads(line)
            if row["trial_id"] in data:
                raise ValueError("Duplicate trial returns")
            data[row["trial_id"]] = pd.Series(row["returns"], index=pd.to_datetime(row["dates"], utc=True))
    return data

def environment():
    return {"python": platform.python_version(), "numpy": np.__version__, "pandas": pd.__version__}

def table(rows, columns):
    header = "| " + " | ".join(label for _, label in columns) + " |\n"
    header += "|" + "|".join("---" for _ in columns) + "|\n"
    return header + "".join("| " + " | ".join(str(fn(row)) for fn, _ in columns) + " |\n" for row in rows)
