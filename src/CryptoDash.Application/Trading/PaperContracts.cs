using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public record PaperMarketEvent(string Key, long EventTime, bool IsClosed, Candle Candle, string RawPayload, DateTimeOffset ReceivedAt, string Symbol = "BTCUSDT", PaperOrderBook? Book = null);
public record CreatePaperRequest { public TradingParameters Parameters { get; init; } = new(); }
public record PaperStatusDto(string State, string Reason, DateTimeOffset ActivatedAt, DateTimeOffset? LastReceivedAt,
    long? LastEventTime, DateTimeOffset? LastRecoveryAt, decimal LastPrice, double? EventAgeSeconds,
    int Reconnections, long DuplicateEvents, long RejectedEvents, bool WorkerEnabled,
    double? ClockOffsetMilliseconds = null, bool ClockSynchronized = true);
public record WalletLedgerTotals(Guid WalletId, decimal CashDelta, decimal AssetDelta, decimal Fees, decimal RealizedPnl);

public sealed class PaperOptions
{
    public bool Enabled { get; set; } = true;
    public int MaxEventAgeSeconds { get; set; } = 15;
    public int ReceiveTimeoutSeconds { get; set; } = 20;
    public int IdlePollSeconds { get; set; } = 5;
    public int ConnectionLifetimeSeconds { get; set; } = 23 * 3600;
    public int RetryMaxSeconds { get; set; } = 60;
    // Overrides are permitted only for loopback fixtures in the Testing environment.
    public string RestBaseUrl { get; set; } = "https://data-api.binance.vision";
    public string StreamUrl { get; set; } = "wss://data-stream.binance.vision/ws/btcusdt@kline_1h";
}

public interface IPublicBinanceFeed
{
    Task<PaperOrderBook?> BookAsync(CancellationToken ct) => Task.FromResult<PaperOrderBook?>(null);
    Task SynchronizeClockAsync(CancellationToken ct) => Task.CompletedTask;
    IAsyncEnumerable<IReadOnlyList<Candle>> BackfillAsync(long fromOpenTime, long untilOpenTime, CancellationToken ct);
    IAsyncEnumerable<PaperMarketEvent> StreamAsync(CancellationToken ct);
}

public interface IPaperClockCalibration
{
    bool IsSynchronized { get; }
    double OffsetMilliseconds { get; }
    DateTimeOffset HostUtcNow { get; }
    void Synchronize(long serverTime, DateTimeOffset sentHostUtc, DateTimeOffset receivedHostUtc, TimeSpan roundTrip);
}

public interface IPaperRepository
{
    Task<IReadOnlyList<Guid>> AccountIdsAsync(CancellationToken ct);
    Task<IReadOnlyList<Guid>> AccountIdsForDatasetAsync(string datasetId, CancellationToken ct)
        => datasetId == PaperData.DatasetId ? AccountIdsAsync(ct) : Task.FromResult<IReadOnlyList<Guid>>([]);
    Task<TradingAccount?> LoadAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Candle>> WindowAsync(string datasetId, long untilOpenTime, int take, CancellationToken ct);
    Task<IReadOnlyList<Candle>> RangeAsync(string datasetId, long fromOpenTime, long untilOpenTime, CancellationToken ct);
    Task StoreCandlesAsync(string datasetId, IReadOnlyList<Candle> candles, string source, DateTimeOffset now, CancellationToken ct);
    Task StageObservationAsync(PaperMarketEvent e, CancellationToken ct);
    Task<TradingObservation?> ObservationAsync(string id, CancellationToken ct);
    Task<IReadOnlyList<WalletLedgerTotals>> LedgerAsync(Guid accountId, CancellationToken ct);
}

public static class PaperData
{
    public const string DatasetId = "BINANCE-SPOT-BTCUSDT-1h-PUBLIC-v1";
    public static TradingDataset Dataset(DateTimeOffset now) => new() { Id = DatasetId,
        Source = "https://data-api.binance.vision/api/v3/klines + wss://data-stream.binance.vision/ws/btcusdt@kline_1h",
        SourceChecksum = "Append-only; cada candle e observação tem identidade persistida.", ImportedAt = now };
    public static long HourFloor(DateTimeOffset now) => now.ToUnixTimeMilliseconds() / TradingEngine.Hour * TradingEngine.Hour;
}
