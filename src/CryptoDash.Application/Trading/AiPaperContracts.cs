using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public static class AiPaperPolicy
{
    public const string Version = "news-memory-paper-v1";
    public const string DatasetId = "BINANCE-SPOT-BTCBRL-1h-PUBLIC-v1";
    public const string Symbol = "BTCBRL";
    public const decimal InitialBtcBrl = 500m;
    public const decimal InitialCashBrl = 1000m;
    public static bool Is(TradingWallet wallet) => wallet.StrategyVersion == Version && wallet.QuoteAsset == "BRL";
    public static TradingDataset Dataset(DateTimeOffset now) => new() { Id = DatasetId, Symbol = Symbol, QuoteAsset = "BRL", ImportedAt = now,
        Source = "https://data-api.binance.vision/api/v3/klines?symbol=BTCBRL + wss://data-stream.binance.vision/ws/btcbrl@kline_1h",
        SourceChecksum = "Append-only; dados públicos BTCBRL separados de BTCUSDT." };
}
public sealed class AiPaperOptions {
    public bool Enabled { get; set; }
    public bool IntradayEnabled { get; set; }
    public int TriggerCooldownSeconds { get; set; } = 120;
    public int MeetingIntervalSeconds { get; set; } = 3600;
    public void Validate() {
        if (MeetingIntervalSeconds is < 900 or > 21600 || TriggerCooldownSeconds is < 60 or > 900)
            throw new InvalidOperationException("Intervalo legado deve ficar entre quinze minutos e seis horas; cooldown por gatilho entre um e quinze minutos.");
    }
}
// A separate signal series; it never replaces the wallet's execution/ledger dataset.
public interface IOfficeIntradayFeed { Task<DatasetDto> GetAsync(CancellationToken ct); }
public record AiPaperQuote(decimal Bid, decimal Ask, decimal QuantityStep, decimal PriceTick, decimal MinNotional, long ObservedAt, string Source);
public interface IAiPaperQuoteFeed { Task<AiPaperQuote> QuoteAsync(CancellationToken ct); }
public record AiPaperProposal(string Action, string[] EvidenceIds, string[] MemoryIds, string RiskStance = "Veto");
public record AiPaperDecisionTrace(string Protocol, string TechnicalSignal, string StrategyAction, string ApplicationAction,
    string ApplicationReason, AiPaperFinancialGate FinancialGate, bool OrderCreated);
public record CreateAiPaperRequest(string Name = "Teste R$ 1.500", string IdempotencyKey = "brl-1500-v1");
public interface IAiPaperRepository
{
    Task<AiPaperScenario?> FindAsync(int userId, Guid? walletId, string? key, CancellationToken ct);
    Task CreateAsync(AiPaperScenario scenario, TradingAccount account, TradingObservation observation, CancellationToken ct);
    Task<IReadOnlyList<AiPaperIntent>> IntentsAsync(int userId, Guid walletId, CancellationToken ct);
    Task<AiPaperIntent?> IntentAsync(Guid runId, CancellationToken ct);
    Task<IReadOnlyList<OfficeAgentRun>> PendingRunsAsync(int userId, CancellationToken ct);
    Task CommitAsync(AiPaperIntent intent, TradingAccount account, CancellationToken ct);
    Task<AiPaperExtension?> ExtensionAsync(int userId, Guid walletId, CancellationToken ct);
    Task ExtendAsync(AiPaperExtension extension, TradingAccount account, CancellationToken ct);
    Task<AiPaperAiCosts> CostsAsync(int userId, Guid walletId, long from, long until, CancellationToken ct);
    Task<OfficeAgentRun?> RunAsync(int userId, Guid walletId, Guid runId, CancellationToken ct);
}
public interface IAiPaperMandateReader { Task<AiPaperScenario?> FindAsync(int userId, Guid walletId, CancellationToken ct); }
public interface IAiPaperApplier { Task ApplyPendingAsync(CancellationToken ct); }
public record AiPaperReport(AiPaperScenario Scenario, TradingDetailDto Wallet, decimal ResultBrl, decimal HoldBenchmarkBrl,
    decimal DifferenceFromHoldBrl, bool Ended, string MarkState, IReadOnlyList<AiPaperIntent> Decisions, bool RealMoneyEnabled = false, decimal DailyBudgetUsd = 0, AiPaperAttribution? Attribution = null, AiPaperFreezeReport? Freeze = null);
