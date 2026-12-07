using System.Text.Json;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public record ResearchSimulation(ResearchMetrics Metrics, decimal HighWater, IReadOnlyList<ResearchPoint> Curve, IReadOnlyList<ResearchTrade> Trades);

public static class ResearchReplay
{
    public static ResearchSimulation Run(IReadOnlyList<Candle> candles, int from, int through, string strategy, TradingParameters parameters,
        decimal? capital = null, decimal? previousHighWater = null, CancellationToken ct = default)
    {
        if (from < 0 || through < from || through >= candles.Count || strategy is not ("trend-sma-v1" or "mean-reversion-v1"))
            throw new TradingValidationException("Janela/regra de pesquisa inválida.");
        var initial = capital ?? parameters.InitialCash;
        var p = parameters with { InitialCash = initial }; TradingEngine.Validate(p);
        var a = new TradingAccount { Environment = "Research" };
        var w = new TradingWallet { AccountId = a.Id, StrategyVersion = strategy, Cash = initial, InitialCash = initial,
            HighWater = Math.Max(initial, previousHighWater ?? initial), ParametersJson = JsonSerializer.Serialize(p) };
        a.Wallets.Add(w);
        var totals = new WalletLedgerTotals(w.Id, 0, 0, 0, 0);
        var seen = new HashSet<Guid>(); var trades = new List<ResearchTrade>(); var points = new List<ResearchPoint>();
        var maxDd = 0m; decimal entryCapital = 0; TradingFill? entry = null;
        var start = Math.Max(0, from - p.SlowPeriod);
        void Capture()
        {
            foreach (var pair in w.Decisions.SelectMany(d => d.Orders).SelectMany(o => o.Fills.Select(f => (Order: o, Fill: f))).OrderBy(x => x.Fill.Time))
            {
                var f = pair.Fill;
                if (!seen.Add(f.Id)) continue;
                if (pair.Order.Side == "BUY") { entry = f; entryCapital = initial + totals.CashDelta; }
                else if (entry is not null)
                {
                    trades.Add(new(trades.Count + 1, entry.Time, f.Time, entry.Price, f.Price, f.Quantity, entryCapital,
                        f.RealizedPnl, entry.Commission + f.Commission, TradingEngine.Money(f.RealizedPnl / entryCapital), pair.Order.Kind));
                    entry = null;
                }
                totals = totals with { CashDelta = TradingEngine.Money(totals.CashDelta + f.CashDelta), AssetDelta = TradingEngine.Money(totals.AssetDelta + f.AssetDelta),
                    Fees = TradingEngine.Money(totals.Fees + f.Commission), RealizedPnl = TradingEngine.Money(totals.RealizedPnl + f.RealizedPnl) };
            }
        }
        for (var i = start; i <= through; i++)
        {
            if (i % 128 == 0) ct.ThrowIfCancellationRequested();
            var c = candles[i]; TradingEngine.ValidateCandle(c);
            if (i > start && candles[i - 1].OpenTime >= c.OpenTime)
                throw new TradingValidationException("Snapshot de pesquisa fora de ordem.");
            if (i >= p.SlowPeriod - 1 && c.OpenTime - candles[i - p.SlowPeriod + 1].OpenTime == (p.SlowPeriod - 1) * TradingEngine.Hour)
            { w.FeedState = "Replay"; w.FeedReason = "Janela consecutiva recomposta."; }
            if (i < from) TradingEngine.RecordClosed(a, w, candles, i, true, allowOrders: false);
            else TradingEngine.ProcessResearch(a, w, candles, i, totals);
            if (i == through) TradingEngine.CloseResearchWindow(w, c);
            Capture();
            if (!TradingEngine.Reconciles(w, totals)) throw new TradingValidationException("Razão da pesquisa divergiu.");
            if (i >= from)
            {
                var equity = TradingEngine.Equity(w, c.Close); w.HighWater = Math.Max(w.HighWater, equity);
                var dd = TradingEngine.Money(100 * (w.HighWater - equity) / w.HighWater);
                maxDd = Math.Max(maxDd, dd); points.Add(new(c.CloseTime, equity, dd));
            }
            // Preserve current-day risk, pending orders and the open position's parent;
            // complete ledger totals and round trips live outside this working graph.
            var cutoff = c.OpenTime - 48 * TradingEngine.Hour;
            w.Decisions.RemoveAll(d => d.OpenTime < cutoff && d.Id != w.PositionDecisionId && !d.Orders.Any(o => o.Status == "Pending"));
        }
        var result = new ResearchMetrics(initial, w.Cash, TradingEngine.Money((w.Cash / initial - 1) * 100), maxDd, w.Fees, trades.Count);
        return new(result, w.HighWater, points, trades);
    }
}
