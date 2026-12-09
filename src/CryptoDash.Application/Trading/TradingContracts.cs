using System.ComponentModel.DataAnnotations;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public record Candle(long OpenTime, long CloseTime, decimal Open, decimal High, decimal Low, decimal Close, decimal Volume);

// These defaults are engineering hypotheses, not approved trading parameters.
public record TradingParameters
{
    [Range(1, 1000000)] public decimal InitialCash { get; init; } = 10000m;
    [Range(2, 100)] public int FastPeriod { get; init; } = 5;
    [Range(3, 200)] public int SlowPeriod { get; init; } = 20;
    [Range(0, 0.01)] public decimal FeeRate { get; init; } = .001m;
    [Range(0, 0.01)] public decimal SlippageRate { get; init; } = .0005m;
    [Range(.001, .2)] public decimal StopFraction { get; init; } = .02m;
    [Range(.001, .5)] public decimal TargetFraction { get; init; } = .04m;
    [Range(.001, .1)] public decimal MaxTradeLossFraction { get; init; } = .01m;
    [Range(.001, .2)] public decimal MaxDailyLossFraction { get; init; } = .05m;
    [Range(.001, .5)] public decimal MaxDrawdownFraction { get; init; } = .15m;
    [Range(.01, 1)] public decimal MaxExposureFraction { get; init; } = .25m;
    [Range(1, 100)] public int MaxOrdersPerDay { get; init; } = 10;
    // Replay filters are a pinned hypothesis; never presented as current exchange metadata.
    [Range(.00000001, 1)] public decimal QuantityStep { get; init; } = .00001m;
    [Range(.00000001, 100)] public decimal PriceTick { get; init; } = .01m;
    [Range(.01, 10000)] public decimal MinNotional { get; init; } = 5m;
    [Range(.0001, .1)] public decimal MeanReversionBand { get; init; } = .01m;
}

public record CreateTradingWalletRequest
{
    public Guid? AccountId { get; init; }
    [Required, RegularExpression("^(trend-sma-v1|mean-reversion-v1)$")]
    public string StrategyVersion { get; init; } = "trend-sma-v1";
    public TradingParameters Parameters { get; init; } = new();
}
public record ReplayRequest([Range(1, 2000)] int Events = 744);
public record PauseRequest(bool Paused);
public record FeedTestRequest(bool Disconnected);
public record TradingSummaryDto(Guid AccountId, Guid WalletId, string Environment, string StrategyVersion,
    string Symbol, string Interval, decimal InitialCash, decimal Equity, decimal RealizedPnl, decimal Fees,
    bool Paused, string FeedState, long? LastOpenTime, DateTimeOffset UpdatedAt);
public record DatasetDto(string Id, string Exchange, string Symbol, string Interval, string BaseAsset,
    string QuoteAsset, string VolumeUnit, string Source, string SourceChecksum, int Count, IReadOnlyList<Candle> Candles);
public record FillDto(Guid Id, long Time, decimal Price, decimal Quantity, decimal Commission, string CommissionAsset,
    decimal CashDelta, decimal AssetDelta, decimal RealizedPnl, string? ObservationId = null, decimal? ReferencePrice = null);
public record OrderDto(Guid Id, string Side, string Kind, string Status, string Reason, decimal Quantity,
    decimal ReservedCash, decimal StopPrice, decimal TargetPrice, long EligibleOpenTime, IReadOnlyList<FillDto> Fills);
public record DecisionDto(Guid CorrelationId, long OpenTime, long CloseTime, string Signal, string Reason,
    decimal? Fast, decimal? Slow, bool RiskAllowed, string RiskReason, decimal PlannedLoss, decimal Equity,
    decimal Benchmark, decimal DrawdownPct, decimal Cash, decimal Quantity, IReadOnlyList<OrderDto> Orders, string? ObservationId = null);
public record TradingDetailDto(TradingSummaryDto Summary, string FeedReason, TradingParameters Parameters,
    string ParameterVersion, decimal FreeCash, decimal LockedCash, decimal FreeQuantity, decimal LockedQuantity,
    decimal UnrealizedPnl, decimal RemainingExposure, bool Reconciled, string ReconciliationReason,
    string ProtectionState, decimal AiCost, DatasetDto Dataset, IReadOnlyList<DecisionDto> Decisions, PaperStatusDto? Paper = null);

public interface ITradingRepository
{
    Task<IReadOnlyList<TradingAccount>> ListAsync(int userId, CancellationToken ct);
    Task<TradingAccount?> GetAsync(int userId, Guid accountId, CancellationToken ct);
    Task<TradingAccount?> FindWalletAsync(int userId, Guid walletId, CancellationToken ct);
    Task<TradingDataset?> DatasetAsync(string id, CancellationToken ct);
    Task AddDatasetAsync(TradingDataset dataset, CancellationToken ct);
    Task AddAccountAsync(TradingAccount account, CancellationToken ct);
    Task SaveAsync(TradingAccount account, CancellationToken ct);
}
public interface ITradingDatasetSource
{
    Task<TradingDataset> DemoAsync(CancellationToken ct);
}
public sealed class TradingConflictException(string message) : Exception(message);
public sealed class TradingValidationException(string message) : Exception(message);
