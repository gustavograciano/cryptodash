"""One cash/asset ledger for guide, daily families, train windows and paired hold."""
from __future__ import annotations
from dataclasses import dataclass
import math
import numpy as np
import pandas as pd
from metrics import stats
from data import CUTOFF, PERIODS

@dataclass
class Result:
    returns: pd.Series
    equity: pd.Series
    fills: list
    rejects: dict
    initial_cash: float
    final_cash: float
    final_quantity: float
    fees: float
    slippage: float

    def summary(self):
        s = stats(self.returns)
        sells = [f for f in self.fills if f["side"] == "SELL"]
        return {**s, "final_equity": float(self.equity.iloc[-1]), "trades": len(sells), "wins": sum(f["net_pnl"] > 0 for f in sells),
                "fees": self.fees, "slippage": self.slippage, "final_quantity": self.final_quantity, "rejects": self.rejects}

def simulate(df, plan, policy, start=None, end=None, *, trial_id="fixture", symbol="BTCUSDT", benchmark=False, interval="1d"):
    """Each plan row was decided strictly BEFORE its execution bar's open."""
    bars = df[(df.index >= start) if start is not None else np.ones(len(df), dtype=bool)]
    if end is not None:
        bars = bars[bars.index < end]
    if bars.empty:
        raise ValueError("Empty execution window")
    if interval not in PERIODS or bars.index[-1] + PERIODS[interval] > CUTOFF:
        raise ValueError("Execution window reaches outside development")
    if not bars.index.isin(plan.index).all():
        raise ValueError("Missing execution decisions")
    plan = plan.reindex(bars.index)
    if len(plan) != len(bars):
        raise ValueError("Incomplete execution plan")
    initial = float(policy["initial_cash"])
    fee, slip = policy["fee_rate"], policy["slippage_rate"]
    cash, qty = initial, 0.
    entry_unit = 0.
    stop = target = math.nan
    nominal_r = planned_r = None
    entry_risk = 0.
    position_id = ""
    entry_variant = ""
    fills, rejects = [], {}
    day = None
    day_equity, day_realized = initial, 0.
    locked = False
    fees, slippage = 0., 0.
    marks = np.empty(len(bars))
    o, h, l, c, v = (bars[k].to_numpy(dtype=float) for k in ("o", "h", "l", "c", "v"))
    entry = plan.enter.fillna(False).to_numpy(dtype=bool)
    exits = plan.exit.fillna(False).to_numpy(dtype=bool)
    usable = plan.universe.fillna(False).to_numpy(dtype=bool)
    consecutive = plan.consecutive.fillna(False).to_numpy(dtype=bool)
    stops, targets = plan.stop.to_numpy(dtype=float), plan.target.to_numpy(dtype=float)
    decisions, variants = plan.decision_at.tolist(), plan.variant.fillna("").tolist()
    times = bars.index.as_unit("ns").asi8
    dates = times // pd.Timedelta(days=1).value
    span = pd.Timedelta(hours=1) if interval == "1h" else pd.Timedelta(days=1)
    nominal_values = plan.nominal_r.to_numpy(dtype=float) if "nominal_r" in plan else np.full(len(plan), np.nan)

    def reject(reason):
        rejects[reason] = rejects.get(reason, 0) + 1

    def sell(ref, at, why, decision, variant):
        nonlocal cash, qty, day_realized, locked, fees, slippage
        if qty <= 0:
            return
        fill = ref * (1 - slip)
        charge = qty * fill * fee
        proceeds = qty * fill - charge
        net = proceeds - qty * entry_unit
        cash += proceeds
        day_realized += net
        fees += charge
        slippage += qty * (ref - fill)
        locked = locked or day_realized <= -policy["daily_realized_loss_limit"] * day_equity + 1e-10
        fills.append({"trial_id": trial_id, "position_id": position_id, "fill_id": f"{trial_id}:{len(fills)}", "symbol": symbol,
                      "time": str(at), "time_precision": "bar-close-bound" if why in ("Stop", "Target") else "candle-open-or-terminal-close",
                      "decision_time": str(decision), "variant": variant, "entry_variant": entry_variant,
                      "side": "SELL", "quantity": qty, "reference_price": ref, "fill_price": fill, "fee_quote": charge,
                      "slippage_quote": qty * (ref - fill), "cash_delta": proceeds, "asset_delta": -qty, "cash_after": cash,
                      "quantity_after": 0., "net_pnl": net, "planned_entry_risk": entry_risk,
                      "realized_net_r": net / entry_risk if entry_risk > 0 else None, "nominal_signal_r": nominal_r,
                      "planned_net_r_at_entry": planned_r, "reason": why, "day_realized_pnl": day_realized,
                      "day_start_equity": day_equity, "daily_entry_lock": locked})
        qty = 0.

    for i, now in enumerate(bars.index):
        if not np.isfinite([o[i], h[i], l[i], c[i], v[i]]).all() or min(o[i], c[i], l[i]) <= 0 or h[i] < max(o[i], c[i], l[i]) or l[i] > min(o[i], c[i], h[i]) or v[i] < 0:
            raise ValueError("Invalid execution candle")
        if dates[i] != day:
            day, day_equity, day_realized, locked = dates[i], cash + qty * o[i], 0., False
        decision = decisions[i]
        if not benchmark and (entry[i] or exits[i]) and (pd.isna(decision) or decision >= now):
            raise ValueError("A signal was not known before the execution open")
        if v[i] > 0:
            # Existing protections remain authoritative across gaps and model changes.
            if qty > 0 and not benchmark:
                if o[i] <= stop:
                    sell(o[i], now, "GapStop", decision, variants[i])
                elif math.isfinite(target) and o[i] >= target:
                    sell(o[i], now, "GapTarget", decision, variants[i])
                elif exits[i]:
                    sell(o[i], now, "SignalExit", decision, variants[i])
            # Never enter and exit again at the same open after an existing exit.
            exited_here = bool(fills and fills[-1]["side"] == "SELL" and fills[-1]["time"] == str(now))
            wants_entry = (benchmark and i == 0) or (not benchmark and entry[i])
            if qty == 0 and wants_entry and not exited_here:
                if not benchmark and (not usable[i] or not consecutive[i]):
                    reject("UniverseOrMissingBar")
                elif not benchmark and locked:
                    reject("DailyLossLimit")
                else:
                    candidate_stop, candidate_target = stops[i], targets[i]
                    valid = benchmark or (math.isfinite(candidate_stop) and 0 < candidate_stop < o[i] and (not math.isfinite(candidate_target) or candidate_target > o[i]))
                    if not valid:
                        reject("InvalidEntryPlan")
                    else:
                        fill = o[i] * (1 + slip)
                        unit = fill * (1 + fee)
                        unit_risk = 0. if benchmark else unit - candidate_stop * (1 - slip) * (1 - fee)
                        equity = cash
                        remaining = max(0., day_equity * policy["daily_realized_loss_limit"] + day_realized)
                        budget = equity if benchmark else min(equity * policy["risk_per_trade"], remaining)
                        amount = cash / unit if benchmark else min(cash / unit, budget / unit_risk)
                        if amount <= 1e-15 or (not benchmark and budget <= 1e-10):
                            reject("RiskOrCashExhausted")
                        else:
                            qty = amount
                            charge = qty * fill * fee
                            paid = qty * fill + charge
                            cash -= paid
                            if abs(cash) < 1e-10:
                                cash = 0.
                            entry_unit, stop, target = unit, candidate_stop, candidate_target
                            entry_risk = qty * unit_risk
                            entry_variant = variants[i]
                            position_id = f"{trial_id}:position:{len(fills)}"
                            nominal_r = float(nominal_values[i]) if math.isfinite(nominal_values[i]) else None
                            planned_r = ((target * (1 - slip) * (1 - fee) - unit) / unit_risk) if math.isfinite(target) and unit_risk > 0 else None
                            fees += charge
                            slippage += qty * (fill - o[i])
                            fills.append({"trial_id": trial_id, "position_id": position_id, "fill_id": f"{trial_id}:{len(fills)}", "symbol": symbol,
                                          "time": str(now), "decision_time": str(decision), "variant": variants[i], "side": "BUY",
                                          "quantity": qty, "reference_price": o[i], "fill_price": fill, "fee_quote": charge,
                                          "slippage_quote": qty * (fill - o[i]), "cash_delta": -paid, "asset_delta": qty,
                                          "cash_after": cash, "quantity_after": qty, "net_pnl": 0., "planned_entry_risk": entry_risk,
                                          "risk_budget": budget, "stop": None if benchmark else stop,
                                          "target": target if math.isfinite(target) else None, "nominal_signal_r": nominal_r,
                                          "planned_net_r_at_entry": planned_r, "reason": "BenchmarkEntry" if benchmark else "SignalEntry"})
                            fills[-1].update(day_start_equity=day_equity, day_realized_pnl_before=day_realized)
            # OHLC path ambiguity is resolved adversely, after the open event.
            if qty > 0 and not benchmark:
                if l[i] <= stop:
                    sell(stop, now + span - pd.Timedelta(milliseconds=1), "Stop", decision, variants[i])
                elif math.isfinite(target) and h[i] >= target:
                    sell(target, now + span - pd.Timedelta(milliseconds=1), "Target", decision, variants[i])
        elif entry[i]:
            reject("NoExecutionVolume")
        if i == len(bars) - 1 and qty > 0:
            if v[i] <= 0:
                raise ValueError("No observable terminal execution price")
            sell(c[i], now + span - pd.Timedelta(milliseconds=1), "TerminalLiquidation", decision, variants[i])
        marks[i] = cash + qty * c[i]
        if cash < -1e-8 or qty < 0 or marks[i] <= 0 or not math.isfinite(marks[i]):
            raise ValueError("Ledger insolvency/leverage invariant")

    equity = pd.Series(marks, index=bars.index)
    daily = equity.resample("1D").last().dropna()
    returns = daily.pct_change()
    returns.iloc[0] = daily.iloc[0] / initial - 1
    result = Result(returns, equity, fills, rejects, initial, cash, qty, fees, slippage)
    reconcile(result)
    return result

def reconcile(result):
    cash = result.initial_cash + sum(f["cash_delta"] for f in result.fills)
    quantity = sum(f["asset_delta"] for f in result.fills)
    pnl = sum(f["net_pnl"] for f in result.fills if f["side"] == "SELL")
    tolerance = 1e-7 * max(1., result.initial_cash, abs(cash))
    if abs(cash - result.final_cash) > tolerance or abs(quantity - result.final_quantity) > 1e-10 or abs(cash - result.initial_cash - pnl) > tolerance or result.final_quantity != 0:
        raise ValueError("Cash, quantity and net PnL do not reconcile")
