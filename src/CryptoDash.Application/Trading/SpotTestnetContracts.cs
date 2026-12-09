using System.ComponentModel.DataAnnotations;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public sealed class SpotTestnetOptions
{
    public bool Enabled { get; set; }
    public bool LiveEnabled { get; set; } // Any true value is rejected at startup.
    public int OwnerUserId { get; set; } = 1;
    public string ApiKey { get; set; } = "";
    public string ApiSecret { get; set; } = "";
    public decimal MaxOrderQuote { get; set; } = 100m;
    public decimal MaxExposureQuote { get; set; } = 250m;
    public decimal MaxDailyBuyQuote { get; set; } = 500m;
    public int MaxDailyOrders { get; set; } = 20;
    public int PollSeconds { get; set; } = 15;
    public bool CredentialsPresent => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiSecret);
}
public record SpotOrderRequest
{
    [Required, RegularExpression("^[a-zA-Z0-9_-]{8,64}$")] public string IdempotencyKey { get; init; } = "";
    [Required, RegularExpression("^(BUY|SELL)$")] public string Side { get; init; } = "BUY";
    [Required, RegularExpression("^(LIMIT|MARKET|STOP_LOSS|TAKE_PROFIT)$")] public string Type { get; init; } = "LIMIT";
    [Range(.00000001, 100)] public decimal Quantity { get; init; }
    public decimal Price { get; init; }
    public decimal StopPrice { get; init; }
}
public record SpotBalance(string Asset, decimal Free, decimal Locked);
public record SpotAccount(bool CanTrade, IReadOnlyList<SpotBalance> Balances);
public record SpotRemoteOrder(string ClientOrderId, long OrderId, string Side, string Type, string Status,
    decimal Quantity, decimal ExecutedQuantity, long Time);
public record SpotRemoteTrade(long Id, long OrderId, decimal Price, decimal Quantity, decimal QuoteQuantity,
    decimal Commission, string CommissionAsset, long Time, bool IsBuyer);
public record SpotMarket(decimal Price, long ServerTime, DateTimeOffset ReceivedAt);
public record SpotRules(string Symbol, string Status, string BaseAsset, string QuoteAsset, IReadOnlyList<string> OrderTypes,
    decimal MinPrice, decimal MaxPrice, decimal TickSize, decimal MinQuantity, decimal MaxQuantity, decimal StepSize,
    decimal MarketMinQuantity, decimal MarketMaxQuantity, decimal MarketStepSize, decimal MinNotional, decimal MaxNotional,
    DateTimeOffset ReceivedAt, string RawJson);
public record SpotTestnetStatus(bool Enabled, bool CredentialsPresent, bool RealMoneyEnabled, string Environment,
    string State, string Reason, bool Paused, DateTimeOffset? ReconciledAt, decimal ManagedBtc,
    IReadOnlyList<SpotBalance> Balances, IReadOnlyList<SpotOrderDto> Orders, string ProtectionState);
public record SpotOrderDto(Guid Id, string ClientOrderId, long? ExchangeOrderId, string Side, string Type, string Status,
    string Reason, decimal Quantity, decimal Price, decimal StopPrice, decimal ExecutedQuantity, bool CancelRequested,
    DateTimeOffset CreatedAt, IReadOnlyList<SpotTradeDto> Trades, string RiskSnapshotJson);
public record SpotTradeDto(long ExchangeTradeId, long Time, decimal Price, decimal Quantity, decimal QuoteQuantity,
    decimal Commission, string CommissionAsset, string Source);

public interface ISpotTestnetClient
{
    Task<SpotRules> RulesAsync(CancellationToken ct);
    Task<SpotMarket> MarketAsync(CancellationToken ct);
    Task<SpotAccount> AccountAsync(CancellationToken ct);
    Task<IReadOnlyList<SpotRemoteOrder>> OpenOrdersAsync(CancellationToken ct);
    Task<SpotRemoteOrder?> FindOrderAsync(string clientOrderId, CancellationToken ct);
    Task<SpotRemoteOrder> PlaceAsync(SpotTestnetOrder order, CancellationToken ct);
    Task CancelAsync(string clientOrderId, CancellationToken ct);
    Task<IReadOnlyList<SpotRemoteTrade>> TradesAsync(long orderId, CancellationToken ct);
}
public interface ISpotTestnetRepository
{
    Task<SpotTestnetSession?> LoadAsync(int userId, CancellationToken ct);
    Task AddAsync(SpotTestnetSession session, CancellationToken ct);
    Task SaveAsync(SpotTestnetSession session, CancellationToken ct);
}
// A mutation transport failure is UNKNOWN, never permission to retry a POST.
public sealed class SpotExchangeException(int? code, bool uncertain, string safeReason) : Exception(safeReason)
{
    public int? Code { get; } = code;
    public bool Uncertain { get; } = uncertain;
}
