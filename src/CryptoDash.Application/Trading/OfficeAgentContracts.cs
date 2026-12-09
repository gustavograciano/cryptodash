using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public sealed class OfficeAgentOptions
{
    public bool Enabled { get; set; }
    public bool AutoMeetings { get; set; }
    public string ApiKey { get; set; } = "";
    public int OwnerUserId { get; set; } = 1;
    public decimal DailyBudgetUsd { get; set; }
    public string Model { get; set; } = OfficeAgentPolicy.Model;
    public bool CredentialsPresent => !string.IsNullOrWhiteSpace(ApiKey);
    public void Validate()
    {
        if (DailyBudgetUsd is < 0 or > 10 || OwnerUserId < 1 || Model != OfficeAgentPolicy.Model)
            throw new InvalidOperationException("OfficeAgents exige teto entre zero e US$ 10/dia, proprietário válido e o modelo com preço/contexto fixados.");
    }
}
public static class OfficeAgentPolicy
{
    // First-party Claude API standard rates, verified 2026-12-07: $1 input / $5 output per million.
    // Reserve the ENTIRE supported context, rather than estimating a short prompt's cost.
    public const string Model = "claude-haiku-4-5-20251001";
    public const int MaxInputTokens = 200000;
    public const int MaxOutputTokens = 1024;
    public const long MaxCallMicros = 2L * MaxInputTokens + 5 * MaxOutputTokens;
    public static long Cost(int input, int output) => checked((long)input + 5L * output);
    public static string Day(long time) => DateTimeOffset.FromUnixTimeMilliseconds(time).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public static long Limit(OfficeAgentOptions options) => (long)decimal.Floor(options.DailyBudgetUsd * 1000000);
}
public sealed class OfficeAgentClock(TimeProvider time)
{
    public long Now => time.GetUtcNow().ToUnixTimeMilliseconds();
}
public record OfficeRobot(string Id, string Name, string Role, int Floor, string Color, string Kind, string State,
    string Task, string MetricLabel, string MetricValue, string MetricSource, Guid? WalletId, int Calls, decimal CostUsd,
    OfficeWalletDesk? Desk = null, OfficeSpecialty? Specialty = null);
public record OfficeAgentTurn(int Sequence, string AgentId, string RecipientId, string Source, string State,
    string Text, string Stance, long CreatedAt, int InputTokens = 0, int OutputTokens = 0, decimal CostUsd = 0, string ReasonCode = "",
    string[]? EvidenceIds = null, string ConsultationId = "", OfficeAnalysis? Analysis = null, AiPaperProposal? PaperProposal = null);
public record OfficeAgentRunDto(Guid Id, Guid WalletId, Guid? CorrelationId, string State, string? ActiveAgentId,
    long CreatedAt, long? CompletedAt, string ExecutionGate, IReadOnlyList<OfficeAgentTurn> Turns, OfficeKnowledgeSnapshot? Knowledge = null, OfficeTechnicalSnapshot? Technical = null, IReadOnlyList<OfficeTradeSetup>? TradeSetups = null);
public record OfficeCrewSnapshot(string State, string Reason, bool Enabled, bool CredentialsPresent, string Model,
    decimal DailyBudgetUsd, decimal SpentUsd, decimal ReservedUsd, decimal RemainingUsd, int Calls, long ObservedAt,
    IReadOnlyList<OfficeRobot> Robots, IReadOnlyList<OfficeAgentRunDto> Runs, OfficeKnowledgeSnapshot? Knowledge = null, OfficeTechnicalSnapshot? Technical = null, IReadOnlyList<OfficeTradeSetup>? TradeSetups = null, OfficeTechnicalSnapshot? HourlyComparison = null, OfficeAutoEvaluation? AutoEvaluation = null);
public record OfficeAgentCompletion(bool Valid, string Text, string RecipientId, string Stance, int InputTokens, int OutputTokens, string RequestId, string ReasonCode = "",
    string ConsultationTarget = "", string[]? EvidenceIds = null, OfficeAnalysis? Analysis = null, AiPaperProposal? PaperProposal = null);
public interface IOfficeAgentModel
{
    Task<OfficeAgentCompletion> CompleteAsync(string agentId, string role, string recipient, string context,
        IReadOnlyList<OfficeAgentTurn> conversation, CancellationToken ct);
}
public interface IOfficeAgentStore
{
    Task<OfficeAgentBudget> BudgetAsync(string day, CancellationToken ct);
    Task<IReadOnlyList<OfficeAgentCall>> CallsAsync(int userId, string day, CancellationToken ct);
    Task<IReadOnlyList<OfficeAgentRun>> RunsAsync(int userId, Guid? walletId, CancellationToken ct);
    Task<OfficeAgentRun> GetOrCreateAsync(OfficeAgentRun run, CancellationToken ct);
    Task<OfficeAgentRun?> ClaimAsync(int ownerUserId, long now, CancellationToken ct);
    Task SaveAsync(OfficeAgentRun run, CancellationToken ct);
    Task<OfficeAgentCall?> ReserveAsync(OfficeAgentRun run, int sequence, string agentId, long now, long limit, CancellationToken ct);
    Task SentAsync(OfficeAgentCall call, CancellationToken ct);
    Task SettleAsync(OfficeAgentCall call, OfficeAgentCompletion result, CancellationToken ct);
    Task UnknownAsync(OfficeAgentCall call, CancellationToken ct);
}
