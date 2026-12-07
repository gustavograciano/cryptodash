using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public static partial class TradingEngine
{
    public static void CancelAiPaperIntents(TradingWallet wallet) {
        foreach (var order in wallet.Decisions.SelectMany(d => d.Orders).Where(o => o.Status == "Pending" && o.Kind == "AiMarket").ToList())
            Reject(wallet, order, "Período do experimento encerrado antes da execução virtual.");
    }
    // Policy version and monetary sizing belong to the backend, never to model text.
    public static TradingDecision RecordAiPaper(TradingAccount account, TradingWallet wallet, Guid runId, string action,
        decimal price, long now, bool reconciled, string evidenceReason)
    {
        if (account.Environment != "Paper" || !AiPaperPolicy.Is(wallet)) throw new TradingValidationException("Propostas IA somente na carteira paper experimental BTCBRL.");
        var existing = wallet.Decisions.SingleOrDefault(d => d.Id == runId); if (existing is not null) return existing;
        var p = Parameters(wallet); var equity = Equity(wallet, price);
        wallet.HighWater = Math.Max(wallet.HighWater, equity);
        var d = new TradingDecision { Id = runId, WalletId = wallet.Id, OpenTime = now, CloseTime = now, Equity = equity,
            Cash = wallet.Cash + wallet.LockedCash, Quantity = wallet.Quantity + wallet.LockedQuantity,
            Benchmark = Money(wallet.BenchmarkCash + wallet.BenchmarkQuantity * price),
            DrawdownPct = Money((wallet.HighWater - equity) / wallet.HighWater * 100),
            Signal = action == "BUY" ? "COMPRAR" : action == "SELL" ? "VENDER" : "AGUARDAR",
            Reason = $"{AiPaperPolicy.Version}: {evidenceReason}", RiskReason = "Sem intenção de ordem." };
        var hasPending = wallet.Decisions.SelectMany(x => x.Orders).Any(o => o.Status == "Pending");
        var recentTrade = wallet.Decisions.Where(x => x.Orders.Count > 0).Any(x => now - x.CloseTime < 300000);
        var dayStart = now / 86400000 * 86400000;
        var orderCount = wallet.Decisions.SelectMany(x => x.Orders).Count(x => x.EligibleOpenTime >= dayStart);
        var ready = !account.Paused && reconciled && wallet.FeedState == "Ready" && !hasPending && !recentTrade && orderCount < p.MaxOrdersPerDay;
        if (action != "HOLD" && !ready) d.RiskReason = "Pausa, conciliação, feed, ordem pendente, intervalo mínimo ou teto diário recusou a proposta.";
        else if (action == "BUY") {
            var candle = new Candle(PaperData.HourFloor(DateTimeOffset.FromUnixTimeMilliseconds(now)), 0, price, price, price, price, 0);
            AuthorizeEntry(account, wallet, d, candle, p, reconciled);
        } else if (action == "SELL") {
            var quantity = Floor(wallet.Quantity, p.QuantityStep);
            d.RiskAllowed = quantity > 0 && quantity * price >= p.MinNotional;
            d.RiskReason = d.RiskAllowed ? "Saída virtual limitada ao BTC livre e aos filtros fixados na ativação." : "BTC negociável insuficiente; possível saldo residual abaixo do lote mínimo.";
            if (d.RiskAllowed) {
                d.Orders.Add(new() { DecisionId = d.Id, Side = "SELL", Kind = "AiMarket", Quantity = quantity,
                    EligibleOpenTime = candleOpen(now), NotBeforeEventTime = now, Reason = d.Reason });
                wallet.Quantity -= quantity; wallet.LockedQuantity += quantity;
            }
        }
        foreach (var order in d.Orders) { order.Kind = "AiMarket"; order.NotBeforeEventTime = now; order.EligibleOpenTime = candleOpen(now); }
        wallet.Decisions.Add(d); wallet.UpdatedAt = DateTimeOffset.FromUnixTimeMilliseconds(now);
        return d;
        static long candleOpen(long time) => time / Hour * Hour;
    }
}
