from __future__ import annotations
import math
from statistics import NormalDist
import numpy as np
import pandas as pd

def stats(returns):
    r = pd.Series(returns, dtype=float).dropna()
    if not np.isfinite(r).all() or (r <= -1).any():
        raise ValueError("Invalid portfolio return")
    wealth = np.r_[1., np.cumprod(1. + r.to_numpy())]
    dd = float((wealth / np.maximum.accumulate(wealth) - 1).min())
    sd = float(r.std(ddof=1)) if len(r) > 1 else 0.
    sr = float(r.mean() / sd) if len(r) >= 30 and sd > 1e-15 else 0.
    return {"return": float(wealth[-1] - 1), "sharpe": sr * math.sqrt(365), "daily_sharpe": sr, "max_drawdown": dd, "days": len(r)}

def dsr(returns, trials, variance):
    if trials < 1 or not math.isfinite(variance) or variance < 0:
        raise ValueError("Invalid DSR search model")
    r = pd.Series(returns, dtype=float).dropna()
    sd = float(r.std(ddof=1)) if len(r) > 1 else 0.
    if len(r) < 30 or sd <= 1e-15:
        return 0.
    sr = float(r.mean() / sd)
    gamma = .5772156649015329
    normal = NormalDist()
    sr0 = 0. if trials == 1 else math.sqrt(variance) * ((1 - gamma) * normal.inv_cdf(1 - 1 / trials) + gamma * normal.inv_cdf(1 - 1 / (trials * math.e)))
    skew, kurt = float(r.skew()), float(r.kurt() + 3)
    v = 1 - skew * sr + (kurt - 1) * sr * sr / 4
    if not math.isfinite(v) or v <= 0:
        return 0.
    z = (sr - sr0) * math.sqrt(len(r) - 1) / math.sqrt(v)
    return .5 * math.erfc(-z / math.sqrt(2))

def approved(s, hold, score, threshold=.95):
    return bool(s["return"] > 0 and s["sharpe"] > hold["sharpe"] and score >= threshold and s["max_drawdown"] > hold["max_drawdown"])
