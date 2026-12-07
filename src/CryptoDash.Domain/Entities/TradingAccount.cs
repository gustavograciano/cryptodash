namespace CryptoDash.Domain.Entities;

// Kept separate from the personal portfolio. Every mutation also changes Version:
// the account is the concurrency boundary shared by pause and all its strategies.
public class TradingAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int UserId { get; set; }
    public string Environment { get; set; } = "Replay";
    public bool Paused { get; set; }
    public string PauseReason { get; set; } = "";
    public Guid Version { get; set; } = Guid.NewGuid();
    public List<TradingWallet> Wallets { get; set; } = new();
}

public class TradingDataset
{
    public string Id { get; set; } = "";
    public string Exchange { get; set; } = "Binance Spot";
    public string Symbol { get; set; } = "BTCUSDT";
    public string Interval { get; set; } = "1h";
    public string BaseAsset { get; set; } = "BTC";
    public string QuoteAsset { get; set; } = "USDT";
    public string VolumeUnit { get; set; } = "BTC";
    public string Source { get; set; } = "";
    public string SourceChecksum { get; set; } = "";
    public string CandlesJson { get; set; } = "[]";
    public DateTimeOffset ImportedAt { get; set; }
}

public class TradingWallet
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public string DatasetId { get; set; } = "";
    public string StrategyVersion { get; set; } = "trend-sma-v1";
    public string ParametersJson { get; set; } = "{}";
    public decimal InitialCash { get; set; }
    public decimal Cash { get; set; }
    public decimal LockedCash { get; set; }
    public decimal Quantity { get; set; }
    public decimal LockedQuantity { get; set; }
    public decimal CostBasis { get; set; }
    public decimal RealizedPnl { get; set; }
    public decimal Fees { get; set; }
    public decimal HighWater { get; set; }
    public long? LastOpenTime { get; set; }
    public string FeedState { get; set; } = "Replay";
    public string FeedReason { get; set; } = "Histórico fixo; sem conexão de mercado corrente.";
    public DateTimeOffset UpdatedAt { get; set; }
    public List<TradingDecision> Decisions { get; set; } = new();
}

public class TradingDecision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WalletId { get; set; }
    public long OpenTime { get; set; }
    public long CloseTime { get; set; }
    public string Signal { get; set; } = "AGUARDAR";
    public string Reason { get; set; } = "";
    public decimal? Fast { get; set; }
    public decimal? Slow { get; set; }
    public bool RiskAllowed { get; set; }
    public string RiskReason { get; set; } = "";
    public decimal PlannedLoss { get; set; }
    public decimal Equity { get; set; }
    public decimal Benchmark { get; set; }
    public decimal DrawdownPct { get; set; }
    public decimal Cash { get; set; }
    public decimal Quantity { get; set; }
    public List<TradingOrder> Orders { get; set; } = new();
}

public class TradingOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DecisionId { get; set; }
    public string Side { get; set; } = "BUY";
    public string Kind { get; set; } = "Market";
    public string Status { get; set; } = "Pending";
    public string Reason { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal ReservedCash { get; set; }
    public decimal StopPrice { get; set; }
    public decimal TargetPrice { get; set; }
    public long EligibleOpenTime { get; set; }
    public List<TradingFill> Fills { get; set; } = new();
}

public class TradingFill
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public long Time { get; set; }
    public decimal Price { get; set; }
    public decimal Quantity { get; set; }
    public decimal Commission { get; set; }
    public string CommissionAsset { get; set; } = "USDT";
    public decimal CashDelta { get; set; }
    public decimal AssetDelta { get; set; }
    public decimal RealizedPnl { get; set; }
}
