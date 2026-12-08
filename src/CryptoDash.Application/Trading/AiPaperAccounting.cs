using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public record AiPaperAiCosts(decimal ActualUsd, decimal UncertainUsd, int UnsettledCalls);
public record AiPaperAttribution(decimal TradingResultBrl, decimal RealizedBrl, decimal UnrealizedBrl,
    decimal InitialBtcChangeBrl, decimal IncrementalTradingBrl, decimal FeesBrl, decimal AiCostUsd,
    decimal AiCostBrl, decimal UncertainAiCostUsd, decimal UncertainAiCostBrl, int UnsettledCalls,
    decimal NetBrl, decimal ConservativeNetBrl, decimal IncrementalNetBrl, decimal UsdBrlRate,
    string FxDate, string FxSource, long MarkAt);
public record AiPaperBaseline(long MarkAt, decimal EquityBrl, decimal PriceBrl, decimal Quantity, decimal RealizedBrl);
public record AiPaperProspective(long FrozenAt, long BaselineMarkAt, decimal TradingResultBrl, decimal RealizedBrl,
    decimal UnrealizedChangeBrl, decimal HoldChangeBrl, decimal IncrementalTradingBrl, decimal AiCostBrl,
    decimal UncertainAiCostBrl, decimal ConservativeNetBrl);
public record AiPaperFreezeReport(AiPaperExtension Record, string State, AiPaperProspective Prospective);

public static class AiPaperAccounting
{
    // Fixed accounting reference, not an exchange conversion or the user's credit-card rate.
    public const decimal UsdBrlRate = 5.6878m;
    public const string FxDate = "2026-12-07";
    public const string FxSource = "https://api.frankfurter.dev/v1/2026-12-07?base=USD&symbols=BRL";
    public static AiPaperAttribution Calculate(AiPaperScenario s, TradingDetailDto wallet, AiPaperAiCosts costs) {
        var fills = wallet.Decisions.SelectMany(d => d.Orders).SelectMany(o => o.Fills).Where(f => f.Time <= s.LastMarkAt).ToArray();
        var result = TradingEngine.Money(s.LastEquityBrl - s.InitialBtcBrl - s.InitialCashBrl);
        var realized = TradingEngine.Money(fills.Sum(f => f.RealizedPnl));
        var hold = TradingEngine.Money(s.SeedQuantity * s.LastPriceBrl - s.InitialBtcBrl);
        var ai = TradingEngine.Money(costs.ActualUsd * UsdBrlRate);
        var uncertain = TradingEngine.Money(costs.UncertainUsd * UsdBrlRate);
        return new(result, realized, TradingEngine.Money(result - realized), hold, TradingEngine.Money(result - hold),
            TradingEngine.Money(fills.Sum(f => f.Commission)), costs.ActualUsd, ai, costs.UncertainUsd, uncertain, costs.UnsettledCalls,
            TradingEngine.Money(result - ai), TradingEngine.Money(result - ai - uncertain), TradingEngine.Money(result - hold - ai - uncertain),
            UsdBrlRate, FxDate, FxSource, s.LastMarkAt);
    }
    public static AiPaperProspective Prospective(AiPaperExtension frozen, AiPaperScenario s, AiPaperAttribution total, AiPaperAiCosts costs) {
        var b = JsonSerializer.Deserialize<AiPaperBaseline>(frozen.BaselineJson)!;
        var trading = TradingEngine.Money(s.LastEquityBrl - b.EquityBrl);
        var realized = TradingEngine.Money(total.RealizedBrl - b.RealizedBrl);
        var hold = TradingEngine.Money(b.Quantity * (s.LastPriceBrl - b.PriceBrl));
        var ai = TradingEngine.Money(costs.ActualUsd * UsdBrlRate); var unknown = TradingEngine.Money(costs.UncertainUsd * UsdBrlRate);
        return new(frozen.FrozenAt, b.MarkAt, trading, realized, TradingEngine.Money(trading - realized), hold,
            TradingEngine.Money(trading - hold), ai, unknown, TradingEngine.Money(trading - ai - unknown));
    }
}

// No secrets enter this immutable profile. Binary hashes cover prompts, policies, feed processing and execution code.
public sealed record AiPaperFrozenProfile(string Json)
{
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    public string Rules(string parameterVersion, string? strategyAgent = null) => JsonSerializer.Serialize(new { protocol = "paper-seven-day-freeze-v1", runtime = Json, parameterVersion, strategyAgent });
}
public interface IAiPaperFreezeGate { Task<string?> IssueAsync(int userId, Guid walletId, string parameterVersion, CancellationToken ct); }
public sealed class AiPaperFreezeGate(IAiPaperRepository repository, AiPaperFrozenProfile profile) : IAiPaperFreezeGate
{
    public async Task<string?> IssueAsync(int userId, Guid walletId, string parameterVersion, CancellationToken ct) {
        var f = await repository.ExtensionAsync(userId, walletId, ct);
        return f is not null && (f.RulesHash != AiPaperFrozenProfile.Hash(f.RulesJson) || f.RulesJson != profile.Rules(parameterVersion, ParallelPaperPolicy.AgentFor(await repository.FindAsync(userId, walletId, null, ct))))
            ? "Regras congeladas divergentes; novas reuniões e intenções bloqueadas. Proteções existentes preservadas." : null;
    }
}
