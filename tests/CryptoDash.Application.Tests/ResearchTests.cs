using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using Xunit;

namespace CryptoDash.Application.Tests;

public class ResearchTests
{
    private static List<Candle> Bars(int count = 300) => Enumerable.Range(0, count).Select(i =>
    {
        var price = 100m + i * .03m + (i % 24 < 12 ? i % 12 : 12 - i % 12) * .15m;
        return new Candle(i * TradingEngine.Hour, (i + 1) * TradingEngine.Hour - 1, price, price + .1m, price - .1m, price + .03m, 100m);
    }).ToList();
    private static TradingParameters P => new() { FastPeriod = 3, SlowPeriod = 8, StopFraction = .02m, TargetFraction = .04m };

    [Fact] public void Research_execution_matches_the_full_replay_ledger_including_final_liquidation()
    {
        var bars = Bars(); var p = P;
        var a = new TradingAccount(); var w = new TradingWallet { AccountId = a.Id, InitialCash = p.InitialCash, Cash = p.InitialCash,
            HighWater = p.InitialCash, ParametersJson = JsonSerializer.Serialize(p) }; a.Wallets.Add(w);
        for (var i = 0; i < bars.Count; i++) TradingEngine.Process(a, w, bars, i);
        TradingEngine.CloseResearchWindow(w, bars[^1]); Assert.True(TradingEngine.Reconciles(w));
        var run = ResearchReplay.Run(bars, 0, bars.Count - 1, "trend-sma-v1", p);
        Assert.Equal(w.Cash, run.Metrics.FinalCash); Assert.Equal(w.Fees, run.Metrics.Fees);
        Assert.Equal(w.Decisions.SelectMany(d => d.Orders).Count(o => o.Side == "SELL" && o.Status == "Filled"), run.Trades.Count);
        Assert.Equal(w.Cash - p.InitialCash, run.Trades.Sum(t => t.NetPnl));
        Assert.All(run.Trades, t => Assert.True(t.EntryTime <= t.ExitTime));
    }
    [Fact] public void Future_suffix_cannot_change_training_selection_or_a_prefix_result()
    {
        var bars = Bars(360); var changed = bars.Select((c, i) => i > 239 ? c with { Open = 999, High = 1001, Low = 998, Close = 1000 } : c).ToList();
        var first = ResearchExperiment.Select(bars, 0, 239, "trend-sma-v1");
        var second = ResearchExperiment.Select(changed, 0, 239, "trend-sma-v1");
        Assert.Equal(first.Parameters, second.Parameters);
        Assert.Equal(JsonSerializer.Serialize(first.Candidates), JsonSerializer.Serialize(second.Candidates));
        Assert.Equal(JsonSerializer.Serialize(ResearchReplay.Run(bars, 0, 239, "trend-sma-v1", P)),
            JsonSerializer.Serialize(ResearchReplay.Run(changed, 0, 239, "trend-sma-v1", P)));
    }
    [Fact] public void Walk_forward_has_ordered_disjoint_tests_and_a_final_holdout_after_all_training()
    {
        var schedule = ResearchExperiment.Schedule(); Assert.Equal(12, schedule.Count); Assert.Single(schedule, f => f.Holdout);
        Assert.Equal(new DateTimeOffset(2025, 10, 1, 0, 0, 0, TimeSpan.Zero), schedule[^1].TestFrom);
        for (var i = 0; i < schedule.Count; i++)
        {
            Assert.Equal(schedule[i].TrainFrom.AddMonths(12), schedule[i].TestFrom);
            Assert.Equal(schedule[i].TestFrom.AddMonths(3), schedule[i].TestUntil);
            if (i > 0) Assert.Equal(schedule[i - 1].TestUntil, schedule[i].TestFrom);
        }
    }
    [Fact] public void Missing_training_sample_falls_back_without_selecting_on_future_returns()
    {
        var bars = Enumerable.Range(0, 200).Select(i => new Candle(i * TradingEngine.Hour, (i + 1) * TradingEngine.Hour - 1, 100, 100, 100, 100, 0)).ToList();
        var selected = ResearchExperiment.Select(bars, 0, 199, "mean-reversion-v1");
        Assert.False(selected.Sufficient); Assert.Equal(new TradingParameters(), selected.Parameters);
        Assert.Equal(9, selected.Candidates.Count); Assert.All(selected.Candidates, c => Assert.False(c.Eligible));
    }
    [Fact] public void Carrying_high_water_does_not_reset_the_risk_stop_at_a_new_window()
    {
        var bars = Bars(); var run = ResearchReplay.Run(bars, 100, 299, "trend-sma-v1", P, 8000, 10000);
        Assert.Empty(run.Trades); Assert.Equal(8000m, run.Metrics.FinalCash); Assert.True(run.Metrics.MaxDrawdownPct >= 20);
    }
    [Fact] public void Research_replay_handles_a_gap_without_synthesizing_a_candle_or_trading_during_it()
    {
        var bars = Bars(220); var missing = bars[100].OpenTime; bars.RemoveAt(100);
        var run = ResearchReplay.Run(bars, 0, bars.Count - 1, "trend-sma-v1", P);
        Assert.DoesNotContain(run.Curve, p => p.Time == missing + TradingEngine.Hour - 1);
        Assert.DoesNotContain(run.Trades, t => t.EntryTime == missing);
        Assert.DoesNotContain(run.Trades, t => t.EntryTime > missing && t.EntryTime < missing + (P.SlowPeriod + 1) * TradingEngine.Hour);
    }
    [Theory] [InlineData("trend-sma-v1")] [InlineData("mean-reversion-v1")]
    public void Sensitivity_center_preserves_parameters_and_all_neighbors_stay_valid(string strategy)
    {
        foreach (var p in ResearchExperiment.Grid(strategy))
        {
            Assert.Equal(p, ResearchExperiment.Perturb(strategy, p, 1, 1));
            foreach (var a in new[] { .8m, 1m, 1.2m }) foreach (var b in new[] { .8m, 1m, 1.2m })
                TradingEngine.Validate(ResearchExperiment.Perturb(strategy, p, a, b));
        }
    }
    [Fact] public void Bootstrap_is_reproducible_uses_all_paths_and_reports_known_constant_paths()
    {
        var returns = Enumerable.Repeat(.001m, 100).ToList();
        var first = ResearchBootstrapEngine.Run(returns, 5); var second = ResearchBootstrapEngine.Run(returns, 5);
        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(second));
        Assert.Equal(5000, first.Paths); Assert.Equal(5000, first.DrawdownHistogram.Sum(b => b.Count));
        Assert.Equal(0m, first.DrawdownP95); Assert.Equal(0m, first.LossFrequencyPct); Assert.True(first.ReturnP5 > 0);
    }
    [Fact] public void Bootstrap_keeps_losses_and_returns_no_false_approval_with_small_samples()
    {
        var losses = ResearchBootstrapEngine.Run(Enumerable.Repeat(-.001m, 100).ToList(), 10);
        Assert.Equal(100m, losses.LossFrequencyPct); Assert.True(losses.ReturnP95 < 0); Assert.True(losses.DrawdownP95 > 0);
        var small = ResearchBootstrapEngine.Run(Enumerable.Repeat(.01m, 99).ToList(), 3);
        Assert.Equal("Inconclusive", small.State); Assert.Null(small.DrawdownP95);
        Assert.Throws<TradingValidationException>(() => ResearchBootstrapEngine.Run(new[] { -1m }, 3));
    }
    [Fact] public void Percentile_uses_nearest_rank_and_parameter_cache_invalidates_on_json_change()
    {
        Assert.Equal(95m, ResearchBootstrapEngine.Percentile(Enumerable.Range(1, 100).Select(i => (decimal)i).ToList(), .95m));
        var wallet = new TradingWallet { ParametersJson = JsonSerializer.Serialize(P) };
        Assert.Equal(8, TradingEngine.Parameters(wallet).SlowPeriod);
        wallet.ParametersJson = JsonSerializer.Serialize(P with { SlowPeriod = 20 }); Assert.Equal(20, TradingEngine.Parameters(wallet).SlowPeriod);
    }
    [Fact] public void Official_snapshot_preserves_the_missing_interval_and_source_provenance()
    {
        var snapshot = ResearchSnapshot.Load(); Assert.Equal(35063, snapshot.Candles.Count); Assert.Equal(ResearchSnapshot.Checksum, snapshot.Dataset.Sha256);
        Assert.DoesNotContain(snapshot.Candles, c => c.OpenTime == 1679662800000);
        Assert.All(snapshot.Candles, TradingEngine.ValidateCandle);
    }
}
