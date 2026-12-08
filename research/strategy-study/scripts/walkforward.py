"""Fit on closed training bars; trade the entire OOS using one continuous account."""
from __future__ import annotations
import numpy as np
import pandas as pd
from engine import simulate

def benchmark(df, policy, start, end, trial_id, symbol, interval="1d"):
    plan = pd.DataFrame({"enter": False, "exit": False, "universe": False, "consecutive": False,
                         "stop": np.nan, "target": np.nan, "decision_at": pd.NaT, "variant": "buy-and-hold"}, index=df.index)
    return simulate(df, plan, policy, start, end, trial_id=trial_id, symbol=symbol, benchmark=True, interval=interval)

def choose(df, plans, policy, train_start, test_start, symbol):
    """A training simulation cannot read the first test bar, even to mark its return."""
    history = df[df.index < test_start]
    scores = {}
    for key, plan in plans.items():
        r = simulate(history, plan.loc[history.index], policy, train_start, test_start, symbol=symbol)
        scores[key] = r.summary()["sharpe"]
    selected = max(scores, key=scores.get)  # deterministic insertion-order tiebreak
    return selected, scores

def schedule(df, plans, policy, symbol):
    start = df.index[0] + pd.Timedelta(days=policy["warmup_days"])
    t0 = start
    parts, folds = [], []
    while True:
        test_start = t0 + pd.Timedelta(days=policy["train_days"])
        if test_start >= df.index[-1]:
            break
        test_end = test_start + pd.Timedelta(days=policy["test_days"])
        selected, scores = choose(df, plans, policy, t0, test_start, symbol)
        part = plans[selected][(df.index >= test_start) & (df.index < test_end)].copy()
        part["variant"] = selected
        parts.append(part)
        last_training = df.index[df.index < test_start][-1] + pd.Timedelta(days=1) - pd.Timedelta(milliseconds=1)
        if last_training >= test_start:
            raise ValueError("Training endpoint reaches OOS")
        folds.append({"train_start": str(t0), "training_last_close": str(last_training), "test_start": str(test_start),
                      "test_end_exclusive": str(min(test_end, df.index[-1] + pd.Timedelta(days=1))), "selected": selected,
                      "training_scores": scores})
        t0 += pd.Timedelta(days=policy["test_days"])
    if not parts:
        raise ValueError("No complete training window")
    result = pd.concat(parts)
    if result.index.has_duplicates:
        raise ValueError("Overlapping OOS")
    return result, folds

def walkforward(df, plans, policy, symbol, trial_id):
    plan, folds = schedule(df, plans, policy, symbol)
    start, end = plan.index[0], plan.index[-1] + pd.Timedelta(days=1)
    # A single call carries cash, quantity and protective levels across every fold.
    result = simulate(df, plan, policy, start, end, trial_id=trial_id, symbol=symbol)
    hold = benchmark(df, policy, start, end, trial_id + ":hold", symbol)
    return result, hold, folds
