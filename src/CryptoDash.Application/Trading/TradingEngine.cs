using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Runtime.CompilerServices;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

/// <summary>Pure deterministic replay engine. No network, AI, clock or exchange credentials.</summary>
public static partial class TradingEngine
{
    public const long Hour = 3_600_000;
    public static decimal Money(decimal value) => decimal.Round(value, 12, MidpointRounding.ToEven);
    private sealed record ParameterSnapshot(string Json, TradingParameters Value);
    private static readonly ConditionalWeakTable<TradingWallet, ParameterSnapshot> ParameterCache = new();
    public static TradingParameters Parameters(TradingWallet w)
    {
        var json = w.ParametersJson;
        var cached = ParameterCache.GetValue(w, _ => new(json, JsonSerializer.Deserialize<TradingParameters>(json)!));
        if (cached.Json == json) return cached.Value;
        ParameterCache.Remove(w);
        return ParameterCache.GetValue(w, _ => new(json, JsonSerializer.Deserialize<TradingParameters>(json)!)).Value;
    }

    public static void Validate(TradingParameters p)
    {
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(p, new ValidationContext(p), errors, true))
            throw new TradingValidationException(string.Join("; ", errors.Select(x => x.ErrorMessage)));
        if (p.FastPeriod >= p.SlowPeriod) throw new TradingValidationException("A média rápida deve ser menor que a lenta.");
        if (typeof(TradingParameters).GetProperties().Where(x => x.PropertyType == typeof(decimal))
            .Select(x => (decimal)x.GetValue(p)!).Any(x => Money(x) != x))
            throw new TradingValidationException("Parâmetros decimais devem ter no máximo 12 casas, compatíveis com a persistência.");
    }

    public static void ValidateCandles(IReadOnlyList<Candle> candles)
    {
        if (candles.Count is < 2 or > 2000) throw new TradingValidationException("O incremento suporta de 2 a 2000 candles por snapshot.");
        long? previous = null;
        foreach (var c in candles)
        {
            ValidateCandle(c);
            if (previous >= c.OpenTime) throw new TradingValidationException("Candle fora de ordem ou repetido.");
            previous = c.OpenTime;
        }
    }

    public static void ValidateCandle(Candle c)
    {
            if (c.OpenTime < 0 || c.OpenTime % Hour != 0 || c.CloseTime != c.OpenTime + Hour - 1 ||
                c.Open <= 0 || c.Close <= 0 || c.Low <= 0 || c.Volume < 0 ||
                c.High < Math.Max(c.Open, c.Close) || c.Low > Math.Min(c.Open, c.Close) || c.Low > c.High)
                throw new TradingValidationException("Candle inválido.");
    }

    public static bool Reconciles(TradingWallet w)
    {
        var orders = w.Decisions.SelectMany(x => x.Orders).ToList();
        var fills = orders.SelectMany(x => x.Fills).ToList();
        decimal basis = w.InitialAssetCost, held = w.InitialQuantity, realized = 0;
        var p = Parameters(w);
        foreach (var pair in orders.SelectMany(o => o.Fills.Select(f => (order: o, fill: f))).OrderBy(x => x.fill.Time))
        {
            var (order, fill) = pair;
            var gross = Money(fill.Price * fill.Quantity);
            if (fill.Quantity <= 0 || fill.Price <= 0 || fill.CommissionAsset != w.QuoteAsset ||
                fill.Commission != Money(gross * p.FeeRate) || fill.Quantity != order.Quantity) return false;
            if (order.Side == "BUY")
            {
                if (fill.AssetDelta != fill.Quantity || fill.CashDelta != -Money(gross + fill.Commission) || fill.RealizedPnl != 0) return false;
                basis = Money(basis - fill.CashDelta); held += fill.Quantity;
            }
            else
            {
                if (held < fill.Quantity || fill.AssetDelta != -fill.Quantity || fill.CashDelta != Money(gross - fill.Commission)) return false;
                var released = Money(basis * fill.Quantity / held);
                var pnl = Money(fill.CashDelta - released);
                if (fill.RealizedPnl != pnl) return false;
                basis = Money(basis - released); held -= fill.Quantity; realized = Money(realized + pnl);
            }
        }
        return Money(w.Cash + w.LockedCash) == Money(w.InitialCash - w.InitialAssetCost + fills.Sum(x => x.CashDelta)) &&
               Money(w.Quantity + w.LockedQuantity) == Money(w.InitialQuantity + fills.Sum(x => x.AssetDelta)) &&
               w.Fees == Money(fills.Sum(x => x.Commission)) &&
               w.RealizedPnl == Money(fills.Sum(x => x.RealizedPnl)) &&
               w.CostBasis == basis && w.RealizedPnl == realized &&
               w.LockedCash == Money(orders.Where(x => x.Side == "BUY" && x.Status == "Pending").Sum(x => x.ReservedCash)) &&
               w.LockedQuantity == Money(orders.Where(x => x.Side == "SELL" && x.Status == "Pending").Sum(x => x.Quantity)) &&
               w.Cash >= 0 && w.LockedCash >= 0 && w.Quantity >= 0 && w.LockedQuantity >= 0 &&
               orders.All(x => x.Fills.Count <= 1 && (x.Status == "Filled") == (x.Fills.Count == 1));
    }

    public static decimal Equity(TradingWallet w, decimal price) => Money(w.Cash + w.LockedCash + (w.Quantity + w.LockedQuantity) * price);

    public static void CancelEntries(TradingWallet w, string reason)
    {
        foreach (var o in w.Decisions.SelectMany(x => x.Orders).Where(x => x.Side == "BUY" && x.Status == "Pending"))
            Reject(w, o, reason, "Cancelled");
    }

    public static bool Process(TradingAccount account, TradingWallet w, IReadOnlyList<Candle> history, int index)
        => ProcessCore(account, w, history, index, account.Wallets.All(Reconciles));

    // Research keeps a bounded working graph and reconciles against its complete ledger.
    // Execution, decision and risk are exactly the same code path as the replay.
    public static bool ProcessResearch(TradingAccount account, TradingWallet w, IReadOnlyList<Candle> history, int index, WalletLedgerTotals totals)
        => ProcessCore(account, w, history, index, Reconciles(w, totals));

    private static bool ProcessCore(TradingAccount account, TradingWallet w, IReadOnlyList<Candle> history, int index, bool reconciled)
    {
        var c = history[index];
        if (w.LastOpenTime >= c.OpenTime) return false;
        var p = Parameters(w);
        var contiguous = w.LastOpenTime is null || w.LastOpenTime + Hour == c.OpenTime;
        if (!contiguous)
        {
            w.FeedState = "Gap";
            w.FeedReason = "Lacuna detectada. Reimporte e recomponha o histórico antes de novas entradas.";
        }
        // Fill only at the NEXT opening. A price gap never receives the old signal price.
        foreach (var o in w.Decisions.SelectMany(d => d.Orders).Where(o => o.Status == "Pending").ToList())
        {
            if (o.EligibleOpenTime > c.OpenTime) continue;
            if (o.Side == "BUY" && (account.Paused || w.FeedState != "Replay" || !contiguous || !reconciled))
            { Reject(w, o, "Entrada cancelada: pausa, feed ou conciliação pendente."); continue; }
            var price = Price(c.Open, o.Side, p);
            var notional = Money(o.Quantity * price);
            var cost = Money(notional + Money(notional * p.FeeRate));
            if (o.Side == "BUY" && (cost > o.ReservedCash ||
                o.Quantity * price * (p.StopFraction + 2 * (p.FeeRate + p.SlippageRate)) > w.InitialCash * p.MaxTradeLossFraction))
            { Reject(w, o, "Gap de abertura excede a reserva ou o risco autorizado."); continue; }
            Fill(w, o, price, c.OpenTime, p);
        }

        // Simulated protection. Stop wins if both levels are touched; gaps lose more than 1R.
        var entry = w.Decisions.SelectMany(d => d.Orders).LastOrDefault(o => o.Side == "BUY" && o.Status == "Filled");
        var pendingExit = w.Decisions.SelectMany(d => d.Orders).Any(o => o.Side == "SELL" && o.Status == "Pending");
        TradingOrder? protection = null;
        if (entry is not null && w.Quantity > 0 && !pendingExit && (c.Low <= entry.StopPrice || c.High >= entry.TargetPrice))
        {
            var stop = c.Low <= entry.StopPrice;
            protection = new TradingOrder { Side = "SELL", Kind = stop ? "Stop" : "Target", Quantity = w.Quantity,
                EligibleOpenTime = c.OpenTime, Reason = stop ? "Stop simulado; gap aplicado se houver." : "Alvo simulado.",
                StopPrice = entry.StopPrice, TargetPrice = entry.TargetPrice };
            w.LockedQuantity = w.Quantity; w.Quantity = 0;
            Fill(w, protection, Price(stop ? Math.Min(c.Open, entry.StopPrice) : entry.TargetPrice, "SELL", p), c.CloseTime, p);
        }

        return RecordClosed(account, w, history, index, reconciled, protection);
    }

    // Shared signal/risk code for replay and paper; execution belongs to their event models.
    public static bool RecordClosed(TradingAccount account, TradingWallet w, IReadOnlyList<Candle> history, int index,
        bool reconciled, TradingOrder? protection = null, bool allowOrders = true, string? observationId = null)
    {
        var c = history[index];
        if (w.LastOpenTime >= c.OpenTime) return false;
        var p = Parameters(w);
        var d = new TradingDecision { WalletId = w.Id, OpenTime = c.OpenTime, CloseTime = c.CloseTime, ObservationId = observationId };
        if (protection is not null) { protection.DecisionId = d.Id; d.Orders.Add(protection); }
        // Warmup restarts after every gap; only the prefix available at this close is inspected.
        var start = index;
        while (start > 0 && index - start + 1 < p.SlowPeriod && history[start - 1].OpenTime + Hour == history[start].OpenTime) start--;
        var enough = index - start + 1 >= p.SlowPeriod;
        if (enough)
        {
            d.Fast = history.Skip(index + 1 - p.FastPeriod).Take(p.FastPeriod).Average(x => x.Close);
            d.Slow = history.Skip(index + 1 - p.SlowPeriod).Take(p.SlowPeriod).Average(x => x.Close);
            var holding = w.Quantity + w.LockedQuantity > 0;
            var buy = w.StrategyVersion == "trend-sma-v1" ? d.Fast > d.Slow : c.Close < d.Slow * (1 - p.MeanReversionBand);
            var sell = w.StrategyVersion == "trend-sma-v1" ? d.Fast < d.Slow : c.Close >= d.Slow;
            d.Signal = !holding && buy ? "COMPRAR" : holding && sell ? "VENDER" : "AGUARDAR";
            d.Reason = w.StrategyVersion == "trend-sma-v1"
                ? $"SMA({p.FastPeriod})={d.Fast:G29}; SMA({p.SlowPeriod})={d.Slow:G29}. Entrada rápida > lenta; saída rápida < lenta."
                : $"Fechamento={c.Close:G29}; SMA({p.SlowPeriod})={d.Slow:G29}; banda={p.MeanReversionBand:G29}.";
        }
        else d.Reason = $"Aquecimento: {index - start + 1}/{p.SlowPeriod} candles consecutivos.";

        d.Equity = Equity(w, c.Close);
        w.HighWater = Math.Max(w.HighWater, d.Equity);
        d.DrawdownPct = Money((w.HighWater - d.Equity) / w.HighWater * 100);
        // Benchmark has the same first eligible opening, commission and adverse slippage.
        if (account.Environment == "Paper") d.Benchmark = Money(w.BenchmarkCash + w.BenchmarkQuantity * c.Close);
        else if (index >= p.SlowPeriod && history.Count > p.SlowPeriod)
        {
            var benchmarkQty = Floor(w.InitialCash / (Price(history[p.SlowPeriod].Open, "BUY", p) * (1 + p.FeeRate)), p.QuantityStep);
            var invested = Money(benchmarkQty * Price(history[p.SlowPeriod].Open, "BUY", p));
            d.Benchmark = Money(w.InitialCash - invested - Money(invested * p.FeeRate) + benchmarkQty * c.Close);
        }
        else d.Benchmark = w.InitialCash;
        d.Cash = w.Cash + w.LockedCash; d.Quantity = w.Quantity + w.LockedQuantity;
        if (!allowOrders) d.RiskReason = "Candle recomposto: cálculo histórico sem criar ou executar ordens antigas.";
        else if (d.Signal == "AGUARDAR") d.RiskReason = "Sem intenção de ordem.";
        else if (w.Decisions.SelectMany(x => x.Orders).Any(x => x.Status == "Pending"))
            d.RiskReason = "Já existe ordem pendente nesta carteira.";
        else if (d.Signal == "VENDER")
        {
            d.RiskAllowed = w.Quantity > 0;
            d.RiskReason = d.RiskAllowed ? "Saída Spot limitada ao ativo livre." : "Ativo livre insuficiente.";
            if (d.RiskAllowed)
            {
                d.Orders.Add(new TradingOrder { DecisionId = d.Id, Side = "SELL", Quantity = w.Quantity, EligibleOpenTime = c.OpenTime + Hour });
                w.LockedQuantity += w.Quantity; w.Quantity = 0;
            }
        }
        else AuthorizeEntry(account, w, d, c, p, reconciled);
        w.Decisions.Add(d); w.LastOpenTime = c.OpenTime;
        return true;
    }

    private static void AuthorizeEntry(TradingAccount account, TradingWallet w, TradingDecision d, Candle c, TradingParameters p, bool reconciled)
    {
        var equity = d.Equity;
        var lossPerUnit = c.Close * (p.StopFraction + 2 * (p.FeeRate + p.SlippageRate));
        var totalCapital = account.Wallets.Sum(x => x.InitialCash);
        var totalExposure = account.Wallets.Sum(x => (x.Quantity + x.LockedQuantity) * c.Close + x.LockedCash);
        var exposureLimit = account.Wallets.Min(x => Parameters(x).MaxExposureFraction);
        var remainingAccountExposure = Math.Max(0, totalCapital * exposureLimit - totalExposure);
        var budget = Math.Min(Math.Min(w.InitialCash, equity) * p.MaxExposureFraction, remainingAccountExposure);
        if (AiPaperPolicy.Is(w)) budget = Math.Min(budget, w.InitialCash * .10m);
        budget = Math.Min(budget, w.InitialCash * p.MaxTradeLossFraction / lossPerUnit * c.Close);
        var reserveUnit = c.Close * (1 + p.SlippageRate) * (1 + p.FeeRate) * 1.01m;
        var qty = Floor(Math.Min(budget / reserveUnit, w.Cash / reserveUnit), p.QuantityStep);
        d.PlannedLoss = Money(qty * lossPerUnit);
        var dayStart = c.OpenTime / 86_400_000 * 86_400_000;
        var dayOrders = account.Environment == "Paper"
            ? account.Wallets.SelectMany(x => x.Decisions).SelectMany(x => x.Orders).Where(o => o.EligibleOpenTime >= dayStart && o.EligibleOpenTime < dayStart + 86_400_000).ToList()
            : account.Wallets.SelectMany(x => x.Decisions).Where(x => x.OpenTime >= dayStart).SelectMany(x => x.Orders).ToList();
        var dayLoss = account.Wallets.Sum(x => x.Decisions.SelectMany(y => y.Orders).SelectMany(y => y.Fills)
            .Where(f => f.Time >= dayStart && f.RealizedPnl < 0).Sum(f => -f.RealizedPnl));
        var reservedRisk = account.Wallets.Sum(x => (x.Quantity + x.LockedQuantity) * c.Close * Parameters(x).StopFraction +
            x.Decisions.SelectMany(y => y.Orders).Where(o => o.Status == "Pending" && o.Side == "BUY").Sum(o => o.ReservedCash * Parameters(x).StopFraction));
        var dailyLimit = account.Wallets.Min(x => Parameters(x).MaxDailyLossFraction);
        var maxOrders = account.Wallets.Min(x => Parameters(x).MaxOrdersPerDay);
        var reason = account.Paused ? "Conta pausada pelo operador." :
            w.FeedState is not ("Replay" or "Ready") ? w.FeedReason : !reconciled ? "Divergência material no razão da conta." :
            d.DrawdownPct >= p.MaxDrawdownFraction * 100 ? "Limite de drawdown atingido." :
            dayOrders.Count >= maxOrders ? "Limite diário de ordens da conta atingido." :
            dayLoss + reservedRisk + d.PlannedLoss > totalCapital * dailyLimit ? "Limite diário de perda e risco reservado atingido." :
            totalExposure + qty * c.Close > totalCapital * exposureLimit ? "Limite total de exposição da conta atingido." :
            qty <= 0 || qty * c.Close < p.MinNotional ? "Saldo ou valor mínimo insuficiente." : "";
        d.RiskAllowed = reason.Length == 0;
        d.RiskReason = d.RiskAllowed ? "Limites de perda, exposição, drawdown, ordens, saldo e integridade conferidos." : reason;
        if (!d.RiskAllowed) return;
        var reservation = Money(qty * reserveUnit);
        w.Cash = Money(w.Cash - reservation); w.LockedCash = Money(w.LockedCash + reservation);
        d.Orders.Add(new TradingOrder { DecisionId = d.Id, Quantity = qty, ReservedCash = reservation,
            EligibleOpenTime = c.OpenTime + Hour, StopPrice = Floor(c.Close * (1 - p.StopFraction), p.PriceTick),
            TargetPrice = Floor(c.Close * (1 + p.TargetFraction), p.PriceTick) });
    }

    private static decimal Floor(decimal value, decimal step) => decimal.Floor(value / step) * step;
    private static decimal Price(decimal price, string side, TradingParameters p)
        => side == "BUY" ? decimal.Ceiling(price * (1 + p.SlippageRate) / p.PriceTick) * p.PriceTick : Floor(price * (1 - p.SlippageRate), p.PriceTick);

    private static void Reject(TradingWallet w, TradingOrder o, string reason, string status = "Rejected")
    {
        if (o.Side == "BUY") { w.Cash = Money(w.Cash + o.ReservedCash); w.LockedCash = Money(w.LockedCash - o.ReservedCash); }
        else { w.Quantity += o.Quantity; w.LockedQuantity -= o.Quantity; }
        o.Status = status; o.Reason = reason;
    }

    private static void Fill(TradingWallet w, TradingOrder o, decimal price, long time, TradingParameters p)
    {
        var notional = Money(o.Quantity * price);
        var fee = Money(notional * p.FeeRate);
        var f = new TradingFill { OrderId = o.Id, Time = time, Price = price, Quantity = o.Quantity, Commission = fee, CommissionAsset = w.QuoteAsset };
        if (o.Side == "BUY")
        {
            f.CashDelta = -Money(notional + fee); f.AssetDelta = o.Quantity;
            w.LockedCash = Money(w.LockedCash - o.ReservedCash);
            w.Cash = Money(w.Cash + o.ReservedCash + f.CashDelta);
            w.Quantity += o.Quantity; w.CostBasis = Money(w.CostBasis + notional + fee);
            o.StopPrice = Floor(price * (1 - p.StopFraction), p.PriceTick);
            o.TargetPrice = Floor(price * (1 + p.TargetFraction), p.PriceTick);
            w.PositionDecisionId = o.DecisionId; w.PositionStop = o.StopPrice; w.PositionTarget = o.TargetPrice;
        }
        else
        {
            f.CashDelta = Money(notional - fee); f.AssetDelta = -o.Quantity;
            var basis = Money(w.CostBasis * o.Quantity / (w.Quantity + w.LockedQuantity));
            f.RealizedPnl = Money(f.CashDelta - basis);
            w.CostBasis = Money(w.CostBasis - basis); w.LockedQuantity -= o.Quantity;
            w.Cash = Money(w.Cash + f.CashDelta); w.RealizedPnl = Money(w.RealizedPnl + f.RealizedPnl);
            if (w.Quantity + w.LockedQuantity == 0) { w.PositionDecisionId = null; w.PositionStop = 0; w.PositionTarget = 0; }
        }
        o.Fills.Add(f); o.Status = "Filled"; w.Fees = Money(w.Fees + fee);
    }
}
