using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public record CandidateDecision(string Version, string Action, string Reason, decimal TargetExposure, long? DecisionCloseTime, long? ExecuteOpenTime);
public record DeterministicStatus(string Phase, string Candidate, bool PaperActivationAllowed, bool TestnetActivationAllowed,
    bool RealMoneyEnabled, string HoldoutCriterion, string HoldoutState, string[] RetiredStrategies, string AiRole);

public static class DeterministicGovernance
{
    public const string Candidate = "btc-tsmom60-daily-v1";
    public const long Day = 86400000;
    public static readonly string[] Retired = ["trend-sma-v1", "mean-reversion-v1", AiPaperPolicy.Version, "guide_breakout_1h", "meanrev", "regime"];
    // A configuration flag or LLM message cannot promote research to an executable release.
    public static DeterministicStatus Status => new("PreregisteredCandidate", Candidate, false, false, false,
        "B: C1–C4, PSR >= 0.95 versus fixed hold Sharpe; DSR N=158 diagnostic", "LockedAwaitingSeparateWrittenApproval", Retired,
        "Optional daily descriptive digest; no tools, signals, vetoes or order authority");
    public static CandidateDecision Evaluate(IReadOnlyList<Candle> history, long decisionCloseTime) {
        var bars = history.Where(c => c.CloseTime <= decisionCloseTime).OrderBy(c => c.OpenTime).TakeLast(61).ToArray();
        CandidateDecision Flat(string reason) => new(Candidate,"FLAT",reason,0,bars.LastOrDefault()?.CloseTime,bars.LastOrDefault()?.OpenTime+Day);
        if (bars.Length != 61 || bars[^1].CloseTime != decisionCloseTime) return Flat("InsufficientClosedHistory");
        if (bars.Any(c => c.OpenTime % Day != 0 || c.CloseTime != c.OpenTime+Day-1) ||
            bars.Zip(bars.Skip(1)).Any(p => p.Second.OpenTime-p.First.OpenTime != Day)) return Flat("NonContinuousDailyHistory");
        var last=bars[^1];
        if (last.Volume<=0 || last.Open<=0 || last.Close<=0 || last.Low<=0 || last.High<Math.Max(last.Open,last.Close) ||
            last.Low>Math.Min(last.Open,last.Close) || last.Low>last.High || bars[0].Close<=0) return Flat("UniverseRejected");
        var positive=last.Close/bars[0].Close>1;
        return new(Candidate,positive?"LONG":"FLAT",positive?"MomentumStrictlyPositive":"MomentumNonPositive",positive?1:0,last.CloseTime,last.OpenTime+Day);
    }
}

public sealed class RetiredOfficeAgentModel : IOfficeAgentModel
{
    public Task<OfficeAgentCompletion> CompleteAsync(string agentId,string role,string recipient,string context,IReadOnlyList<OfficeAgentTurn> conversation,CancellationToken ct)
        => throw new TradingValidationException("Reuniões pagas intradiárias encerradas neste produto. IA apenas no resumo diário descritivo.");
}
