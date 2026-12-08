using System.Text.Json;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public sealed class ParallelPaperOptions
{
    public bool Enabled { get; set; }
    public string SharedBudgetConnectionString { get; set; } = "";
    public Guid ParentWalletId { get; set; }
    public string Protocol { get; set; } = ParallelPaperPolicy.Version;
}
public record ParallelPaperAnchor(Guid WalletId, long EndsAt, string RulesHash);
public interface IParallelPaperParent { Task<ParallelPaperAnchor> AnchorAsync(int userId, Guid walletId, CancellationToken ct); }
public interface ISharedOfficeBudget
{
    Task<OfficeAgentBudget> BudgetAsync(string day, CancellationToken ct);
    Task<bool> ReserveAsync(OfficeAgentCall call, Guid walletId, long limit, CancellationToken ct);
    Task SentAsync(Guid callId, CancellationToken ct);
    Task SettleAsync(OfficeAgentCall call, long cost, string state, bool violation, CancellationToken ct);
    Task UnknownAsync(Guid callId, CancellationToken ct);
    Task<AiPaperAiCosts> CostsAsync(int userId, Guid walletId, long fromTime, long until, CancellationToken ct);
}
public interface IParallelPaperRepository
{
    Task<ParallelPaperExperiment?> FindAsync(int userId, CancellationToken ct);
    Task CreateAsync(ParallelPaperExperiment experiment, IReadOnlyList<TradingAccount> accounts, IReadOnlyList<TradingObservation> observations,
        IReadOnlyList<AiPaperExtension> freezes, CancellationToken ct);
    Task<int> OrderSlotsAsync(int userId, string day, CancellationToken ct);
}
public static class ParallelPaperPolicy
{
    public const string Version = "nova-lyra-split-v1";
    public const int MaxIntentsPerDay = 6;
    public static string? AgentFor(AiPaperScenario? scenario) => scenario?.IdempotencyKey switch {
        "nova-lyra-split-v1:nova" or "nova-lyra-split-v2:nova" => "nova", "nova-lyra-split-v1:lyra" or "nova-lyra-split-v2:lyra" => "lyra", _ => null };
    public static string? AgentIn(string context) {
        using var doc = JsonDocument.Parse(context);
        return doc.RootElement.TryGetProperty("strategyAgent", out var p) && p.ValueKind == JsonValueKind.String && p.GetString() is "nova" or "lyra" ? p.GetString() : null;
    }
    public static bool AllowsConsultation(string context, string target) => AgentIn(context) is not { } agent || target is not ("nova" or "lyra") || agent == target;
}
public record ParallelPaperSleeve(string AgentId, string Name, string Strategy, AiPaperReport Report, OfficeAutoEvaluation? Evaluation,
    IReadOnlyList<AiPaperFinancialGate>? FinancialPreviews = null);
public record ParallelPaperTotals(decimal InitialBrl, decimal EquityBrl, decimal TradingResultBrl, decimal RealizedBrl, decimal UnrealizedBrl,
    decimal AiCostBrl, decimal UncertainAiCostBrl, decimal NetBrl, decimal HoldBenchmarkBrl, decimal DifferenceFromHoldBrl, int Fills);
public record ParallelPaperReport(ParallelPaperExperiment Experiment, IReadOnlyList<ParallelPaperSleeve> Sleeves, ParallelPaperTotals Total,
    decimal DailyBudgetUsd, decimal SpentUsd, decimal ReservedUsd, bool RealMoneyEnabled = false);

public sealed class DisabledParallelPaperParent : IParallelPaperParent
{
    public Task<ParallelPaperAnchor> AnchorAsync(int userId, Guid walletId, CancellationToken ct) => throw new TradingValidationException("Experimento paralelo desabilitado.");
}
