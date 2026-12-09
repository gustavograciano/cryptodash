from __future__ import annotations
from collections import OrderedDict
import numpy as np
import pandas as pd

def atr(df, n=14):
    pc = df.c.shift(1)
    tr = pd.concat([df.h - df.l, (df.h - pc).abs(), (df.l - pc).abs()], axis=1).max(axis=1)
    return tr.ewm(alpha=1 / n, adjust=False, min_periods=n).mean()

def guide_signal(df, lookback, multiple, reward, sma_period=50, atr_period=14):
    sma = df.c.rolling(sma_period).mean()
    distance = atr(df, atr_period) * multiple
    entry = (df.c > df.h.rolling(lookback).max().shift(1)) & (sma > sma.shift(1)) & (np.arange(len(df)) >= max(lookback, sma_period) + 1)
    return pd.DataFrame({"enter": entry & distance.notna(), "exit": False, "stop": df.c - distance, "target": df.c + reward * distance, "nominal_r": reward}, index=df.index)

def rsi(close, n=2):
    delta = close.diff()
    up = delta.clip(lower=0).ewm(alpha=1 / n, adjust=False).mean()
    down = (-delta.clip(upper=0)).ewm(alpha=1 / n, adjust=False).mean()
    return 100 - 100 / (1 + up / down)

def state_machine(enter, exit_):
    state = False
    values = []
    for a, b in zip(enter.fillna(False), exit_.fillna(False)):
        if not state and a:
            state = True
        elif state and b:
            state = False
        values.append(float(state))
    return pd.Series(values, index=enter.index)

def breadth(store):
    cols = {}
    for sym in store.policy["all_symbols"]:
        d = store.load(sym, "1d")
        mean = d.c.rolling(200).mean()
        cols[sym] = (d.c > mean).where(mean.notna())
    return pd.DataFrame(cols).mean(axis=1, skipna=True)

def variants(df, market_breadth, policy):
    c, grid = df.c, policy["daily_grid"]
    result = OrderedDict()
    for n in grid["sma"]:
        result[("trend_sma", f"SMA{n}")] = (c > c.rolling(n).mean()).astype(float)
    for fast, slow in grid["sma_cross"]:
        result[("trend_sma", f"X{fast}/{slow}")] = (c.rolling(fast).mean() > c.rolling(slow).mean()).astype(float)
    for n in grid["tsmom"]:
        result[("tsmom", f"L{n}")] = (c / c.shift(n) > 1).astype(float)
    for n, m in grid["donchian"]:
        result[("donchian", f"{n}/{m}")] = state_machine(c > df.h.rolling(n).max().shift(1), c < df.l.rolling(m).min().shift(1))
    r2, slow, fast = rsi(c), c.rolling(200).mean(), c.rolling(5).mean()
    for n in grid["rsi2"]:
        result[("meanrev", f"RSI2<{n}")] = state_machine((r2 < n) & (c > slow), c > fast)
    b = market_breadth.reindex(df.index)
    for n in grid["breadth"]:
        result[("regime", f"SMA200&breadth>{n}")] = ((c > slow) & (b > n)).astype(float)
    return result

def family_signal(df, desired, policy):
    distance = atr(df, policy["atr_period"]) * policy["family_atr_multiple"]
    return pd.DataFrame({"enter": (desired > 0) & distance.notna(), "exit": desired == 0, "stop": df.c - distance, "target": np.nan, "nominal_r": np.nan}, index=df.index)

def execution_plan(df, signal, interval, label):
    span = pd.Timedelta(hours=1) if interval == "1h" else pd.Timedelta(days=1)
    plan = signal.shift(1).copy()
    plan["enter"] = plan.enter.fillna(False).astype(bool)
    plan["exit"] = plan.exit.fillna(False).astype(bool)
    plan["universe"] = (df.v.shift(1) > 0).fillna(False)
    plan["decision_at"] = pd.Series(df.index + span - pd.Timedelta(milliseconds=1), index=df.index).shift(1)
    plan["consecutive"] = df.index.to_series().diff() == span
    plan["variant"] = label
    return plan
