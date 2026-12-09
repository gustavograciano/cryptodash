using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public static partial class TradingEngine
{
    public static void CloseResearchWindow(TradingWallet w, Candle last)
    {
        foreach (var o in w.Decisions.SelectMany(d => d.Orders).Where(o => o.Status == "Pending").ToList())
            Reject(w, o, "Fim de janela pré-definido; intenção cancelada.", "Cancelled");
        if (w.Quantity <= 0) return;
        var d = w.Decisions[^1];
        var exit = new TradingOrder { DecisionId = d.Id, Side = "SELL", Kind = "ResearchBoundary", Quantity = w.Quantity,
            EligibleOpenTime = last.CloseTime, Reason = "Liquidação ao fim da janela, com custos adversos; sem usar o candle seguinte." };
        w.LockedQuantity = w.Quantity; w.Quantity = 0;
        Fill(w, exit, Price(last.Close, "SELL", Parameters(w)), last.CloseTime, Parameters(w));
        d.Orders.Add(exit);
    }
}
