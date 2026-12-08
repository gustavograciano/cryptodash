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
        var gate = PreviewAiPaper(account, wallet, action, price, now, reconciled);
        d.RiskAllowed = gate.Allowed; d.RiskReason = gate.Reason; d.PlannedLoss = gate.PlannedLoss;
        if (gate.Allowed && action == "BUY") {
            var reservation = Money(gate.Quantity * gate.ReserveUnit);
            wallet.Cash = Money(wallet.Cash - reservation); wallet.LockedCash = Money(wallet.LockedCash + reservation);
            d.Orders.Add(new TradingOrder { DecisionId = d.Id, Quantity = gate.Quantity, ReservedCash = reservation,
                StopPrice = Floor(price * (1 - p.StopFraction), p.PriceTick), TargetPrice = Floor(price * (1 + p.TargetFraction), p.PriceTick) });
        } else if (gate.Allowed && action == "SELL") {
            d.Orders.Add(new() { DecisionId = d.Id, Side = "SELL", Kind = "AiMarket", Quantity = gate.Quantity,
                EligibleOpenTime = candleOpen(now), NotBeforeEventTime = now, Reason = d.Reason });
            wallet.Quantity -= gate.Quantity; wallet.LockedQuantity += gate.Quantity;
        }
        foreach (var order in d.Orders) { order.Kind = "AiMarket"; order.NotBeforeEventTime = now; order.EligibleOpenTime = candleOpen(now); }
        wallet.Decisions.Add(d); wallet.UpdatedAt = DateTimeOffset.FromUnixTimeMilliseconds(now);
        return d;
        static long candleOpen(long time) => time / Hour * Hour;
    }
}
