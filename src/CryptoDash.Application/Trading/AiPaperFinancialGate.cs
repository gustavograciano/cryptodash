using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public record AiPaperFinancialGate(string Action, bool Allowed, string Code, string Reason, decimal Price, long ObservedAt,
    decimal Quantity, decimal PlannedLoss, decimal ReserveUnit, decimal FreeCash, decimal ExposureRoom, decimal MinimumNotional);

public static partial class TradingEngine
{
    // Pure preview. The same plan is consumed by authorization; never reserves funds or updates high-water.
    public static AiPaperFinancialGate PreviewAiPaper(TradingAccount account, TradingWallet wallet, string action, decimal price, long now, bool reconciled) {
        if (account.Environment != "Paper" || !AiPaperPolicy.Is(wallet)) throw new TradingValidationException("Prévia financeira exclusiva do paper IA.");
        var p = Parameters(wallet);
        var room = Math.Max(0, account.Wallets.Sum(w => w.InitialCash) * account.Wallets.Min(w => Parameters(w).MaxExposureFraction) -
            account.Wallets.Sum(w => (w.Quantity + w.LockedQuantity) * price + w.LockedCash));
        AiPaperFinancialGate Deny(string code, string reason) => new(action, false, code, reason, price, now, 0, 0, 0, wallet.Cash, room, p.MinNotional);
        if (price <= 0) return Deny("PriceUnavailable", "Preço indisponível para validar os filtros financeiros.");
        if (action == "HOLD") return Deny("NoStrategyIntent", "Sem intenção de ordem da estratégia; sinal técnico preservado separadamente.");
        if (action is not ("BUY" or "SELL")) return Deny("InvalidAction", "Ação desconhecida.");
        if (account.Paused) return Deny("Paused", "Conta pausada pelo operador.");
        if (!reconciled) return Deny("LedgerMismatch", "Divergência material no razão da conta.");
        if (wallet.FeedState != "Ready") return Deny("FeedNotReady", "Feed da carteira não está Ready.");
        if (wallet.Decisions.SelectMany(d => d.Orders).Any(o => o.Status == "Pending")) return Deny("PendingOrder", "Já existe ordem pendente nesta carteira.");
        if (wallet.Decisions.Where(d => d.Orders.Count > 0).Any(d => now - d.CloseTime < 300000)) return Deny("TradeCooldown", "Intervalo mínimo entre intenções ainda não terminou.");
        var day = now / 86400000 * 86400000;
        if (wallet.Decisions.SelectMany(d => d.Orders).Count(o => o.EligibleOpenTime >= day) >= p.MaxOrdersPerDay)
            return Deny("DailyOrderLimit", "Limite diário de ordens da conta atingido.");
        if (action == "SELL") {
            var qty = Floor(wallet.Quantity, p.QuantityStep);
            return qty <= 0 || qty * price < p.MinNotional ? Deny("AssetBelowMinimum", "BTC livre negociável abaixo do lote ou valor mínimo.") :
                new(action, true, "Allowed", "Saída virtual limitada ao BTC livre e aos filtros fixados na ativação.", price, now, qty, 0, 0, wallet.Cash, room, p.MinNotional);
        }
        var equity = Equity(wallet, price); var high = Math.Max(wallet.HighWater, equity);
        var dd = high > 0 ? Money((high - equity) / high * 100) : 100;
        return EntryGate(account, wallet, p, equity, dd, price, now, reconciled);
    }

    private static AiPaperFinancialGate EntryGate(TradingAccount account, TradingWallet w, TradingParameters p, decimal equity,
        decimal drawdown, decimal price, long now, bool reconciled) {
        var lossPerUnit = price * (p.StopFraction + 2 * (p.FeeRate + p.SlippageRate));
        var totalCapital = account.Wallets.Sum(x => x.InitialCash);
        var totalExposure = account.Wallets.Sum(x => (x.Quantity + x.LockedQuantity) * price + x.LockedCash);
        var exposureLimit = account.Wallets.Min(x => Parameters(x).MaxExposureFraction);
        var room = Math.Max(0, totalCapital * exposureLimit - totalExposure);
        var budget = Math.Min(Math.Min(w.InitialCash, equity) * p.MaxExposureFraction, room);
        if (AiPaperPolicy.Is(w)) budget = Math.Min(budget, w.InitialCash * .10m);
        budget = Math.Min(budget, w.InitialCash * p.MaxTradeLossFraction / lossPerUnit * price);
        var reserveUnit = price * (1 + p.SlippageRate) * (1 + p.FeeRate) * 1.01m;
        var qty = Floor(Math.Min(budget / reserveUnit, w.Cash / reserveUnit), p.QuantityStep);
        var plannedLoss = Money(qty * lossPerUnit);
        var dayStart = now / 86400000 * 86400000;
        var dayOrders = account.Environment == "Paper"
            ? account.Wallets.SelectMany(x => x.Decisions).SelectMany(x => x.Orders).Where(o => o.EligibleOpenTime >= dayStart && o.EligibleOpenTime < dayStart + 86400000).ToList()
            : account.Wallets.SelectMany(x => x.Decisions).Where(x => x.OpenTime >= dayStart).SelectMany(x => x.Orders).ToList();
        var dayLoss = account.Wallets.Sum(x => x.Decisions.SelectMany(y => y.Orders).SelectMany(y => y.Fills).Where(f => f.Time >= dayStart && f.RealizedPnl < 0).Sum(f => -f.RealizedPnl));
        var reservedRisk = account.Wallets.Sum(x => (x.Quantity + x.LockedQuantity) * price * Parameters(x).StopFraction +
            x.Decisions.SelectMany(y => y.Orders).Where(o => o.Status == "Pending" && o.Side == "BUY").Sum(o => o.ReservedCash * Parameters(x).StopFraction));
        var dailyLimit = account.Wallets.Min(x => Parameters(x).MaxDailyLossFraction);
        var maxOrders = account.Wallets.Min(x => Parameters(x).MaxOrdersPerDay);
        var (code, reason) = account.Paused ? ("Paused", "Conta pausada pelo operador.") :
            w.FeedState is not ("Replay" or "Ready") ? ("FeedNotReady", w.FeedReason) : !reconciled ? ("LedgerMismatch", "Divergência material no razão da conta.") :
            drawdown >= p.MaxDrawdownFraction * 100 ? ("DrawdownLimit", "Limite de drawdown atingido.") :
            dayOrders.Count >= maxOrders ? ("DailyOrderLimit", "Limite diário de ordens da conta atingido.") :
            dayLoss + reservedRisk + plannedLoss > totalCapital * dailyLimit ? ("DailyRiskLimit", "Limite diário de perda e risco reservado atingido.") :
            totalExposure + qty * price > totalCapital * exposureLimit ? ("ExposureLimit", "Limite total de exposição da conta atingido.") :
            qty <= 0 || qty * price < p.MinNotional ? room < p.MinNotional ? ("ExposureBelowMinimum", "Margem de exposição abaixo do valor mínimo da ordem; não é falta de caixa.") :
                w.Cash / reserveUnit * price < p.MinNotional ? ("CashBelowMinimum", "Caixa livre insuficiente para o valor mínimo e reservas de custo.") :
                ("QuantityBelowMinimum", "Quantidade após limites e arredondamento abaixo do valor mínimo.") :
            ("Allowed", "Limites de perda, exposição, drawdown, ordens, saldo e integridade conferidos.");
        return new("BUY", code == "Allowed", code, reason, price, now, qty, plannedLoss, reserveUnit, w.Cash, room, p.MinNotional);
    }
}
