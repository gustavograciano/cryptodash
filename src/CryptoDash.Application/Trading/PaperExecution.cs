using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public static partial class TradingEngine
{
    public static bool Reconciles(TradingWallet w, WalletLedgerTotals totals)
    {
        var pending = w.Decisions.SelectMany(d => d.Orders).Where(o => o.Status == "Pending").ToList();
        return Money(w.Cash + w.LockedCash) == Money(w.InitialCash - w.InitialAssetCost + totals.CashDelta) &&
            Money(w.Quantity + w.LockedQuantity) == Money(w.InitialQuantity + totals.AssetDelta) && w.Fees == Money(totals.Fees) &&
            w.RealizedPnl == Money(totals.RealizedPnl) && w.CostBasis == Money(w.InitialAssetCost - totals.CashDelta + totals.RealizedPnl) &&
            w.LockedCash == Money(pending.Where(o => o.Side == "BUY").Sum(o => o.ReservedCash)) &&
            w.LockedQuantity == Money(pending.Where(o => o.Side == "SELL").Sum(o => o.Quantity)) &&
            w.Cash >= 0 && w.LockedCash >= 0 && w.Quantity >= 0 && w.LockedQuantity >= 0;
    }

    // Returns whether the observation must be retained as execution/benchmark evidence.
    // Prices are last prices seen AFTER the signal. Never use a past kline opening or extrema.
    public static bool ObservePaper(TradingAccount account, TradingWallet w, PaperMarketEvent e, bool reconciled)
    {
        var p = Parameters(w);
        var traced = false;
        foreach (var o in w.Decisions.SelectMany(d => d.Orders).Where(o => o.Status == "Pending").ToList())
        {
            if (o.NotBeforeEventTime is { } signalAt && e.EventTime <= signalAt) continue;
            if (e.Candle.OpenTime < o.EligibleOpenTime) continue;
            if (o.Side == "BUY" && (account.Paused || w.FeedState != "Ready" || !reconciled))
            { Reject(w, o, "Entrada cancelada: conta pausada, feed incompleto ou divergência."); continue; }
            var price = Price(e.Candle.Close, o.Side, p);
            var gross = Money(o.Quantity * price);
            if (o.Side == "BUY" && (Money(gross + Money(gross * p.FeeRate)) > o.ReservedCash ||
                o.Quantity * price * (p.StopFraction + 2 * (p.FeeRate + p.SlippageRate)) > w.InitialCash * p.MaxTradeLossFraction))
            { Reject(w, o, "Preço observado excede reserva ou perda planejada autorizada."); continue; }
            if (AiPaperPolicy.Is(w) && o.Side == "BUY" && ((w.Quantity + w.LockedQuantity + o.Quantity) * price > w.InitialCash * p.MaxExposureFraction ||
                gross + Money(gross * p.FeeRate) > w.InitialCash * .10m || gross < p.MinNotional))
            { Reject(w, o, "Preço posterior excede exposição, valor por entrada ou filtro mínimo."); continue; }
            FillObserved(w, o, e, p); traced = true;
        }
        if (w.Quantity > 0 && w.PositionDecisionId is { } parent &&
            (!AiPaperPolicy.Is(w) || Floor(w.Quantity, p.QuantityStep) > 0 && Floor(w.Quantity, p.QuantityStep) * e.Candle.Close >= p.MinNotional) &&
            (e.Candle.Close <= w.PositionStop || e.Candle.Close >= w.PositionTarget))
        {
            var quantity = AiPaperPolicy.Is(w) ? Floor(w.Quantity, p.QuantityStep) : w.Quantity;
            var decision = w.Decisions.Single(d => d.Id == parent);
            var stop = e.Candle.Close <= w.PositionStop;
            var order = new TradingOrder { DecisionId = decision.Id, Side = "SELL", Kind = stop ? "ObservedStop" : "ObservedTarget",
                Quantity = quantity, EligibleOpenTime = e.EventTime, StopPrice = w.PositionStop, TargetPrice = w.PositionTarget,
                Reason = "Proteção virtual no preço observado; sem execução durante a indisponibilidade do feed." };
            w.LockedQuantity += quantity; w.Quantity -= quantity;
            FillObserved(w, order, e, p); decision.Orders.Add(order); traced = true;
        }
        if (w.BenchmarkObservationId is null && w.FeedState == "Ready")
        {
            var price = Price(e.Candle.Close, "BUY", p);
            w.BenchmarkQuantity = Floor(w.InitialCash / (price * (1 + p.FeeRate)), p.QuantityStep);
            var gross = Money(w.BenchmarkQuantity * price);
            w.BenchmarkCash = Money(w.InitialCash - gross - Money(gross * p.FeeRate));
            w.BenchmarkObservationId = e.Key; traced = true;
        }
        w.HighWater = Math.Max(w.HighWater, Equity(w, e.Candle.Close));
        return traced;
    }

    private static void FillObserved(TradingWallet w, TradingOrder o, PaperMarketEvent e, TradingParameters p)
    {
        Fill(w, o, Price(e.Candle.Close, o.Side, p), e.EventTime, p);
        var fill = o.Fills[^1]; fill.ObservationId = e.Key; fill.ReferencePrice = e.Candle.Close;
    }
}
