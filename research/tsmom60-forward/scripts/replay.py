"""Independent audit of the BTCUSDT prospective paper ledger. No network or order client."""
import argparse
from datetime import UTC, date, datetime, time, timedelta
from decimal import Decimal, localcontext
import hashlib
import json
import math
from pathlib import Path
from statistics import NormalDist, fmean, stdev
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from rule import target

D = Decimal
FEE = D("0.0015")
INITIAL = D("250")
DAY = timedelta(days=1)
LAST_OFFSET = 1095
TOL = D("1e-9")
# 158 frozen daily Sharpes (SHA 1d1aeea2...) plus the strategy.daily_sharpe
# from official report SHA 5534d7e1..., as specified before any forward returns.
TRIALS = 159
PREVIOUS_DAILY_SHARPE = 0.00691284030571358
TRIAL_VARIANCE = 0.008394078963682999


def iso_day(value):
    return value if type(value) is date else date.fromisoformat(value)


def utc(value):
    if isinstance(value, str):
        value = datetime.fromisoformat(value.replace("Z", "+00:00"))
    if value.tzinfo is None:
        raise ValueError("Timezone required")
    return value.astimezone(UTC)


def midnight(day):
    return datetime.combine(day, time.min, UTC)


def number(value):
    n = D(str(value))
    if not n.is_finite():
        raise ValueError("Non-finite ledger amount")
    return n


def positive(value):
    n = number(value)
    if n <= 0:
        raise ValueError("Non-positive reference price")
    return n


def near(actual, expected):
    a = number(actual)
    if expected == 0:
        return abs(a) <= D("1e-23")
    return abs(a - expected) <= abs(expected) * TOL


class Account:
    """Reconstruct the two asset balances without using worker fills or positions."""
    def __init__(self):
        self.cash, self.btc = INITIAL, D(0)
        self.fees, self.previous_mark = D(0), INITIAL
        self.marks, self.returns = [], []
        self.buys, self.sells = 0, 0

    def rebalance(self, long, price):
        cash_before = self.cash
        if long and not self.btc:
            notional = self.cash / (1 + FEE)
            self.btc, self.cash = notional / price, D(0)
            cost = cash_before - notional
            self.buys += 1
            side = "BUY"
        elif not long and self.btc:
            proceeds = self.btc * price
            cost = proceeds * FEE
            self.cash += proceeds - cost
            self.btc = D(0)
            self.sells += 1
            side = "SELL"
        else:
            side, cost = "NONE", D(0)
        self.fees += cost
        return side, cost

    def equity(self, price):
        return self.cash + self.btc * price

    def mark(self, price, liquidate):
        if liquidate:
            self.rebalance(False, price)
        equity = self.equity(price)
        daily = equity / self.previous_mark - 1
        self.marks.append(float(equity))
        self.returns.append(float(daily))
        self.previous_mark = equity
        return daily

    def summary(self):
        peak = float(INITIAL)
        drawdown = 0.0
        for end in self.marks:
            peak = max(peak, end)
            drawdown = min(drawdown, end / peak - 1)
        r = self.returns
        sigma = stdev(r) if len(r) >= 2 else 0
        sr = fmean(r) / sigma if sigma else None
        return {"valued_days":len(r), "equity":float(self.previous_mark),
                "net_return":float(self.previous_mark / INITIAL - 1),
                "daily_sharpe":sr, "annual_sharpe":None if sr is None else sr*math.sqrt(365),
                "max_drawdown":drawdown, "cumulative_cost":float(self.fees),
                "buys":self.buys, "sells":self.sells}


def psr(returns, reference):
    """Same adjusted skewness and Pearson kurtosis as pandas skew(), kurt()+3."""
    n = len(returns)
    if n < 4 or reference is None:
        return None
    mean = fmean(returns)
    centered = [x - mean for x in returns]
    m2 = fmean(x*x for x in centered)
    if m2 <= 0:
        return None
    sr = mean / math.sqrt(m2*n/(n-1))
    skew = math.sqrt(n*(n-1))/(n-2) * fmean(x**3 for x in centered)/m2**1.5
    excess = fmean(x**4 for x in centered)/m2**2 - 3
    kurt = 3 + (n-1)/((n-2)*(n-3))*((n+1)*excess + 6)
    variance = 1 - skew*sr + (kurt-1)*sr**2/4
    if variance <= 0 or not math.isfinite(variance):
        return None
    return .5 * math.erfc(-(sr-reference)*math.sqrt((n-1)/variance/2))


def statistical_verdict(strategy, hold):
    if len(strategy.returns) != LAST_OFFSET+1 or len(hold.returns) != LAST_OFFSET+1:
        raise ValueError("Final statistics require 1096 paired returns")
    a, b = strategy.summary(), hold.summary()
    p = psr(strategy.returns, b["daily_sharpe"])
    gamma = 0.5772156649015329
    normal = NormalDist()
    threshold = math.sqrt(TRIAL_VARIANCE)*(
        (1-gamma)*normal.inv_cdf(1-1/TRIALS)
        + gamma*normal.inv_cdf(1-1/(TRIALS*math.e)))
    dsr = psr(strategy.returns, threshold)
    gates = {"C1":a["net_return"] > 0,
             "C2":a["annual_sharpe"] is not None and b["annual_sharpe"] is not None
                  and a["annual_sharpe"] >= b["annual_sharpe"],
             "C3":abs(a["max_drawdown"]) < abs(b["max_drawdown"]),
             "C4":p is not None and p >= .95}
    return {"gates":gates, "psr_vs_fixed_hold":p, "diagnostic_dsr":dsr,
            "trial_count":TRIALS, "trial_variance_ddof0":TRIAL_VARIANCE,
            "status":"APROVADO" if all(gates.values()) else "REPROVADO"}


def candle_record(event):
    p = event["payload"]
    core = {k:p[k] for k in ("day","o","h","l","c","v","close_time_ms")}
    encoded = json.dumps(core, ensure_ascii=False, sort_keys=True, separators=(",",":"))
    if hashlib.sha256(encoded.encode()).hexdigest() != p["sha256"] or core["day"] != event["day"]:
        raise ValueError("Candle hash or date mismatch")
    next_day = iso_day(event["day"]) + DAY
    if (p["close_time_ms"] != int(midnight(next_day).timestamp()*1000)-1
            or utc(p["collected_at"]) < midnight(next_day)):
        raise ValueError("Candle UTC close or collection time mismatch")
    return p


def signal_from_candles(day, event, by_key):
    history = []
    for lag in range(61,0,-1):
        prior = by_key.get((day - DAY*lag, "candle"))
        if prior is None or prior["seq"] >= event["seq"]:
            raise ValueError("Signal lacks prior committed 61-candle input")
        history.append(candle_record(prior))
    if [p["sha256"] for p in history] != event["payload"]["input_sha256"]:
        raise ValueError("Signal inputs differ from UTC candle history")
    last = history[-1]
    try:
        closes = [positive(p["c"]) for p in history]
        o, high, low, close, volume = (number(last[k]) for k in ("o","h","l","c","v"))
        valid = (volume > 0 and min(o,high,low,close)>0 and
                 low <= min(o,close) <= max(o,close) <= high)
    except (ValueError, ArithmeticError):
        closes, valid = [], False
    return (target(closes, valid=valid) if valid else 0), valid


def endpoint_balance(account, payload, price):
    return all(near(payload[k], v) for k, v in
               (("cash",account.cash),("quantity",account.btc),("fees",account.fees),
                ("equity",account.equity(price))))


def spans(days):
    longest = run = 0
    previous = None
    for current in sorted(days):
        run = run + 1 if previous is not None and previous + DAY == current else 1
        longest, previous = max(longest,run), current
    return len(days), longest

def effective_signal(day, decision, by_key, has_incident):
    p = decision["payload"]
    start, deadline = midnight(day), midnight(day) + timedelta(minutes=1)
    signal = by_key.get((day, "signal"))
    receipt = by_key.get((day, "decision_receipt"))
    accepted = False
    if receipt:
        if signal is None or not signal["seq"] < receipt["seq"] < decision["seq"]:
            raise ValueError("Receipt must follow committed signal and precede effective decision")
        evidence = receipt["payload"]
        lower, upper = utc(evidence["lower_utc"]), utc(evidence["upper_utc"])
        sample = evidence["clock_evidence"]
        if (lower > upper or sample["source"] != "https://data-api.binance.vision/api/v3/time"
                or not 0 <= number(sample["round_trip_seconds"]) <= 5
                or abs((lower - utc(sample["server_utc"])).total_seconds()) > 91):
            raise ValueError("Invalid or expired server clock evidence")
        accepted = evidence["accepted"] is True
        if accepted and not (start <= lower <= upper < deadline):
            raise ValueError("Accepted receipt outside frozen UTC window")
    if not accepted:
        if p["status"] != "missing" or not has_incident or utc(p["decided_at"]) < deadline:
            raise ValueError("Missing timely receipt without documented fallback")
        return 0, True

    desired, valid = signal_from_candles(day, signal, by_key)
    status = "on_time" if valid else "invalid"
    s = signal["payload"]
    if (s["status"] != status or int(s["target"]) != desired or
            p["status"] != status or p["input_sha256"] != s["input_sha256"] or
            utc(p["decided_at"]) != upper):
        raise ValueError("Decision or committed signal differs from independent candle replay")
    if not valid and not has_incident:
        raise ValueError("Invalid signal requires an incident")
    return desired, not valid


def audit(events, d0, *, as_of=None, through=None):
    """Audit using a UTC as-of clock and an optional inclusive interval end date.

    For retrospective checkpoint reporting, supply the whole verified journal and
    through=anniversary-1 day. The following open can price the last interval.
    """
    start = iso_day(d0)
    now = utc(as_of) if as_of is not None else datetime.now(UTC)
    terminal = start + LAST_OFFSET*DAY
    end = min(now.date(), terminal, iso_day(through) if through is not None else terminal)
    active_kinds = {"candle","signal","decision_receipt","decision","opening","book","portfolio","mark","incident"}
    by_key, reasons, holes, pending = {}, [], set(), set()
    o1 = o2 = o3 = True
    stopped = None
    for event in events:
        day = iso_day(event["day"])
        kind = event["kind"]
        if (kind in {"stop","invalidated","stopped"} and day <= now.date()
                and (through is None or day <= iso_day(through))):
            status = event["payload"].get("status", "INVALIDADO" if kind == "invalidated" else "ENCERRADO SEM VEREDITO")
            if status not in {"ENCERRADO SEM VEREDITO","INVALIDADO"}:
                raise ValueError("Invalid terminal status")
            stopped = status
            end = min(day,end)
            break
        if kind not in active_kinds:
            continue
        if (day,kind) in by_key:
            if day <= end:
                reasons.append(f"{day} duplicate {kind}")
                o3 = False
            continue
        by_key[day,kind] = event

    strategy, hold = Account(), Account()
    max_lag = None
    quote_bps = []
    quote_spreads = []
    days_with_decision = days_with_portfolio = timely = 0
    contiguous = True
    with localcontext() as ctx:
        ctx.prec = 50
        for index in range((end-start).days+1):
            day = start + DAY*index
            decision = by_key.get((day,"decision"))
            opening = by_key.get((day,"opening"))
            portfolio = by_key.get((day,"portfolio"))
            mark = by_key.get((day,"mark"))
            incident = (day,"incident") in by_key
            due = now >= midnight(day) + timedelta(minutes=1)
            interval_ended = now >= midnight(day + DAY)
            if incident:
                holes.add(day)
            if not decision:
                if due:
                    holes.add(day)
                    pending.add(day)
                if opening or portfolio or mark:
                    reasons.append(f"{day} valuation without decision")
                    o3 = False
                contiguous = False
                continue
            days_with_decision += 1
            try:
                desired, miss = effective_signal(day,decision,by_key,incident)
                if miss:
                    holes.add(day)
                else:
                    timely += 1
                    lag = (utc(decision["payload"]["decided_at"]) - midnight(day)).total_seconds()
                    max_lag = lag if max_lag is None else max(max_lag,lag)
                if opening and opening["seq"] <= decision["seq"]:
                    raise ValueError("Opening available prior to effective decision")
            except (ValueError,TypeError,KeyError,ArithmeticError) as error:
                reasons.append(f"{day} O3 {error}")
                o3, contiguous = False, False
                continue
            if desired != decision["payload"]["target"]:
                reasons.append(f"{day} O1 effective target")
                o1 = False
            if not opening or not portfolio:
                if interval_ended and not opening:
                    holes.add(day)
                pending.add(day)
                contiguous = False
                continue
            if not contiguous:
                pending.add(day)
                continue
            try:
                if portfolio["seq"] <= opening["seq"]:
                    raise ValueError("Portfolio recorded before opening")
                price = positive(opening["payload"]["price"])
                if utc(opening["payload"]["collected_at"]) < midnight(day):
                    raise ValueError("Premature execution price observation")
                candle = by_key.get((day,"candle"))
                if candle and positive(candle_record(candle)["o"]) != price:
                    raise ValueError("Opening differs from eventual closed candle")
                side, cost = strategy.rebalance(desired, price)
                hold.rebalance(1, price)
                snapshot = portfolio["payload"]
                days_with_portfolio += 1
                if ((number(snapshot["quantity"]) > 0) != bool(desired)
                        or snapshot["side"] != side):
                    o1 = False
                    reasons.append(f"{day} O1 position or transition")
                if (not endpoint_balance(strategy,snapshot,price)
                        or not near(snapshot["cost"],cost) or number(snapshot["price"]) != price):
                    o2 = False
                    reasons.append(f"{day} O2 opening balances or cost")
                book = by_key.get((day,"book"))
                if book:
                    # Market telemetry is descriptive, cannot invalidate the strategy.
                    try:
                        quote = book["payload"]
                        bid, ask = positive(quote["bid"]), positive(quote["ask"])
                        if bid <= ask:
                            quote_spreads.append(float((ask-bid)/((ask+bid)/2)*10000))
                            if side == "BUY":
                                quote_bps.append(float((ask/price-1)*10000))
                            elif side == "SELL":
                                quote_bps.append(float((1-bid/price)*10000))
                    except (KeyError,ArithmeticError,ValueError):
                        pass
                if not mark:
                    if interval_ended:
                        pending.add(day)
                    contiguous = False
                    continue
                if not interval_ended:
                    raise ValueError("Mark present before interval ended")
                final = day == terminal
                evidence = candle if final else by_key.get((day+DAY,"opening"))
                if evidence is None or evidence["seq"] >= mark["seq"] or portfolio["seq"] >= mark["seq"]:
                    raise ValueError("Mark lacks prior committed price evidence or portfolio")
                end_price = positive(candle_record(evidence)["c"] if final else evidence["payload"]["price"])
                pre_mark_fees = strategy.fees
                daily = strategy.mark(end_price,final)
                hold.mark(end_price,final)
                observed = mark["payload"]
                exit_cost = strategy.fees - pre_mark_fees
                if (observed["final"] is not final or number(observed["price"]) != end_price
                        or not near(observed["cost"],exit_cost) or
                        not endpoint_balance(strategy,observed,end_price) or
                        abs(number(observed["return"]) - daily) > TOL):
                    o2 = False
                    reasons.append(f"{day} O2 interval balances or return")
            except (ValueError,KeyError,ArithmeticError,TypeError) as error:
                o2, contiguous = False, False
                reasons.append(f"{day} O2 {error}")

    misses, longest = spans(holes)
    if longest >= 6 or misses >= 15:
        reasons.append("Incident budget exhausted")
        o3 = False
    if pending and now >= midnight(terminal + DAY*6) and end == terminal:
        reasons.append("Unresolved terminal data after five full days")
        o3 = False
    result = {
        "d0":start.isoformat(), "through":end.isoformat(), "as_of_utc":now.isoformat(),
        "operational":{"O1":o1, "O2":o2, "O3":o3, "days_with_decision":days_with_decision,
                       "timely_valid_decisions":timely, "days_with_portfolio":days_with_portfolio,
                       "missing_or_fault_days":misses, "max_consecutive_fault_days":longest,
                       "max_signal_receipt_delay_seconds":max_lag, "pending_days":len(pending),
                       "issues":reasons},
        "strategy":strategy.summary(), "hold":hold.summary(),
        "quotes":{"book_samples":len(quote_spreads),
                  "mean_spread_bps":fmean(quote_spreads) if quote_spreads else None,
                  "transition_quotes":len(quote_bps),
                  "mean_quote_deviation_from_simulated_open_bps":fmean(quote_bps) if quote_bps else None},
        "final_statistics":None}
    if stopped:
        status = stopped
    elif reasons:
        status = "INVALIDADO"
    elif now < midnight(start):
        status = "AGUARDANDO_D0"
    elif end == terminal and now >= midnight(terminal+DAY) and len(strategy.returns) == LAST_OFFSET+1 and not pending:
        result["final_statistics"] = statistical_verdict(strategy,hold)
        status = result["final_statistics"]["status"]
    elif pending:
        status = "PENDENTE"
    else:
        status = "EM_ANDAMENTO"
    result["status"] = status
    return result


def main():
    from journal import Journal
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--journal", type=Path, required=True)
    parser.add_argument("--d0", required=True)
    parser.add_argument("--through")
    args = parser.parse_args()
    report = audit(Journal(args.journal).events(), args.d0, through=args.through)
    print(json.dumps(report, indent=2, ensure_ascii=False, allow_nan=False))


if __name__ == "__main__":
    main()
