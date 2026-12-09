namespace CryptoDash.Application.Trading;

public record ResearchDatasetInfo(string Id, string Sha256, int Count, long From, long Through, string Source, string License);
public record ResearchMetrics(decimal InitialCash, decimal FinalCash, decimal ReturnPct, decimal MaxDrawdownPct, decimal Fees, int ClosedTrades);
public record ResearchPoint(long Time, decimal Equity, decimal DrawdownPct);
public record ResearchTrade(int Sequence, long EntryTime, long ExitTime, decimal EntryPrice, decimal ExitPrice, decimal Quantity,
    decimal EntryCapital, decimal NetPnl, decimal Fees, decimal ReturnFraction, string ExitKind);
public record ResearchCandidate(int Index, TradingParameters Parameters, ResearchMetrics Training, decimal Score, bool Eligible);
public record ResearchFold(long TrainFrom, long TrainThrough, long TestFrom, long TestThrough, bool Holdout,
    bool TrainingSampleSufficient, TradingParameters SelectedParameters, IReadOnlyList<ResearchCandidate> Candidates, ResearchMetrics Test);
public record ResearchSensitivity(decimal FactorA, decimal FactorB, string Label, ResearchMetrics Metrics);
public record ResearchHistogram(decimal From, decimal Through, int Count);
public record ResearchBootstrap(int BlockSize, int Paths, uint Seed, int Observations, string State,
    decimal? ReturnP5, decimal? ReturnP50, decimal? ReturnP95, decimal? DrawdownP95, decimal? LossFrequencyPct,
    IReadOnlyList<ResearchHistogram> DrawdownHistogram);
public record ResearchCheck(string Id, string State, string Reason);
public record ResearchStrategy(string StrategyVersion, string Verdict, IReadOnlyList<ResearchCheck> Checks,
    ResearchMetrics Development, ResearchMetrics Holdout, ResearchMetrics Complete, ResearchMetrics AdverseCosts, ResearchMetrics Unoptimized,
    ResearchMetrics Benchmark, IReadOnlyList<ResearchFold> Folds, IReadOnlyList<ResearchSensitivity> Sensitivity,
    IReadOnlyList<ResearchBootstrap> Bootstrap, decimal? ConservativeDrawdownPct, decimal? IndicativeExposureFactor,
    IReadOnlyList<ResearchPoint> Curve, IReadOnlyList<ResearchPoint> BenchmarkCurve, IReadOnlyList<ResearchPoint> AdverseCurve,
    IReadOnlyList<ResearchTrade> Trades);
public record ResearchReport(string ProtocolVersion, string ProtocolSha256, DateTimeOffset GeneratedAt, ResearchDatasetInfo Dataset,
    uint Seed, bool RealMoneyEnabled, string License, IReadOnlyList<ResearchStrategy> Strategies);
public interface IResearchStudy
{
    ResearchReport Report { get; }
    string ReportSha256 { get; }
}
