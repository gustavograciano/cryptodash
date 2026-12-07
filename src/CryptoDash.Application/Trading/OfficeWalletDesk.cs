namespace CryptoDash.Application.Trading;

public record OfficeWalletDesk(Guid WalletId, Guid AccountId, string Environment, string StrategyVersion,
    string Symbol, string Interval, string ParameterVersion, TradingParameters Parameters,
    decimal InitialCash, decimal Equity, decimal TotalPnl, decimal RealizedPnl, decimal UnrealizedPnl, decimal Fees,
    decimal FreeCash, decimal LockedCash, decimal FreeQuantity, decimal LockedQuantity, decimal RemainingExposure,
    decimal AccountExposureLimit, decimal AccountExposure, decimal AccountDailyLossLimit, int AccountMaxOrdersPerDay,
    bool AccountPaused, string FeedState, string EngineState, string Signal, string DecisionReason, string RiskReason,
    long? LastDecisionTime, DateTimeOffset UpdatedAt);
