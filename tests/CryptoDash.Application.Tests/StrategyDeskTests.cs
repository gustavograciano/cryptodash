using CryptoDash.Application.Trading;
using Xunit;
namespace CryptoDash.Application.Tests;

public class StrategyDeskTests
{
    private const long Day = DeskMarket.Day;
    private static readonly long T0 = DateTimeOffset.Parse("2024-01-01T00:00:00Z").ToUnixTimeMilliseconds();
    private static Candle[] Series(Func<int, double> close, int n = 400) => Enumerable.Range(0, n).Select(i => {
        var c = (decimal)close(i); var o = (decimal)close(Math.Max(0, i - 1));
        return new Candle(T0 + i * Day, T0 + (i + 1) * Day - 1, o, Math.Max(o, c) * 1.01m, Math.Min(o, c) * 0.99m, c, 10);
    }).ToArray();
    private static DeskMarket Market(Candle[] btc, IReadOnlyList<FundingPoint>? funding = null) =>
        new(new Dictionary<string, IReadOnlyList<Candle>> { ["BTCUSDT"] = btc }, funding ?? []);

    [Fact] public void Ten_distinct_agents_each_with_one_rule() {
        Assert.Equal(10, StrategyDesk.Agents.Count);
        Assert.Equal(10, StrategyDesk.Agents.Select(a => a.Id).Distinct().Count());
        Assert.Equal(10, StrategyDesk.Agents.Select(a => a.Agent).Distinct().Count());
        Assert.Equal(0.003, StrategyDesk.CostPerSide * 2, 6);
    }

    [Fact] public void Decisions_never_use_future_bars() {
        var bars = Series(i => 100 + 20 * Math.Sin(i / 9.0) + i * 0.1);
        var full = Market(bars); var cut = Market(bars[..300]);
        foreach (var s in StrategyDesk.Agents) {
            var a = StrategyDesk.Simulate(s, full, 210, 299, 1000); var b = StrategyDesk.Simulate(s, cut, 210, 299, 1000);
            Assert.Equal(b.Metrics, a.Metrics); Assert.Equal(b.Next, a.Next);
        }
    }

    [Fact] public void Round_trip_on_flat_price_costs_point_three_percent() {
        var bars = Series(i => i < 250 ? 100 + i : 349); // sobe e depois fica parado
        var run = StrategyDesk.Simulate(new TsMomentum60(), Market(bars), 100, 200, 1000);
        Assert.Equal(1000, run.Curve[0].Equity); // começa em caixa
        Assert.Equal(1000 * (1 - 0.0015) * (200.0 / 199.0), run.Curve[1].Equity, 1); // compra no fechamento anterior pagando 0,15%
        var trend = StrategyDesk.Simulate(new GoldenCross(), Market(Series(_ => 100)), 250, 300, 1000);
        Assert.Equal(1000, trend.Metrics.FinalEquity); Assert.Equal(0, trend.Metrics.Trades); // médias iguais: sem cruz, sem custo
    }

    [Fact] public void Golden_cross_follows_the_50_200_averages() {
        var up = Market(Series(i => 100 + i)); var down = Market(Series(i => 1000 - i));
        Assert.Equal("BTCUSDT", new GoldenCross().Decide(up, 300, new(null, 0, 0)).Asset);
        Assert.Null(new GoldenCross().Decide(down, 300, new(null, 0, 0)).Asset);
        Assert.Null(new GoldenCross().Decide(up, 150, new(null, 0, 0)).Asset); // sem 200 dias
    }

    [Fact] public void Candle_patterns_are_recognised() {
        Assert.True(CandlePatterns.Hammer(100, 101, 90, 100.8));
        Assert.False(CandlePatterns.Hammer(100, 110, 90, 108));
        Assert.True(CandlePatterns.ShootingStar(100, 110, 99.5, 99.2));
        Assert.True(CandlePatterns.BullishEngulfing(105, 100, 99, 106));
        Assert.False(CandlePatterns.BullishEngulfing(100, 105, 99, 106));
        Assert.True(CandlePatterns.BearishEngulfing(100, 105, 106, 99));
    }

    [Fact] public void Carry_needs_funding_and_earns_half_of_it_on_capital() {
        var bars = Series(_ => 100, 60);
        Assert.Null(new FundingCarry().Decide(Market(bars), 30, new(null, 0, 0)).Asset);
        var funding = Enumerable.Range(0, 60 * 3).Select(k => new FundingPoint(T0 + k * 8 * 3600000L, 0.0002m)).ToArray();
        var run = StrategyDesk.Simulate(new FundingCarry(), Market(bars, funding), 10, 39, 1000);
        // entra no fechamento de 9 (custo 0,15%), ganha 0,5 × 0,06% por dia por 30 dias
        Assert.Equal(1000 * (1 - 0.0015) * Math.Pow(1.0003, 30), run.Metrics.FinalEquity, 1);
    }

    [Fact] public void Report_uses_only_closed_bars_and_waits_for_paper_start() {
        var bars = Series(i => 100 + i, 30);
        var data = new DeskMarketData(new Dictionary<string, IReadOnlyList<Candle>> { ["BTCUSDT"] = bars }, [], 0, "fixture");
        var options = new StrategyDeskOptions { PaperStart = "2024-01-20" };
        var before = StrategyDeskService.Build(data, options, bars[18].CloseTime); // dia 19 ainda aberto
        Assert.Equal("WaitingStart", before.State); Assert.Equal("2024-01-18", before.Agents[0].SignalDate); Assert.False(before.RealMoneyEnabled);
        var after = StrategyDeskService.Build(data, options, bars[24].CloseTime + 1);
        Assert.Equal("Running", after.State); Assert.Equal(6, after.PaperDays);
        Assert.All(after.Agents, a => Assert.Equal(1000, a.PaperCurve[0].Equity));
        Assert.Equal(10, after.Agents.Count); Assert.Equal("buy-and-hold", after.Benchmark!.Id);
    }

    [Fact] public void Cut_rule_only_applies_after_ninety_days() {
        DeskMetrics M(int days, double ret, double? sharpe) => new("a", "b", days, 1000, 1000, 0, ret, null, 0, sharpe, 0, null, 0, 0);
        Assert.Equal("EmObservacao", StrategyDesk.CutStatus(M(89, -30, -2)));
        Assert.Equal("Cortar", StrategyDesk.CutStatus(M(90, -1, -0.1)));
        Assert.Equal("Manter", StrategyDesk.CutStatus(M(90, -1, 0.2)));
    }

    [Fact] public void Desk_api_is_read_only() {
        var methods = typeof(CryptoDash.Api.Controllers.StrategyDeskController).GetMethods()
            .SelectMany(m => m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute), true).Cast<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>())
            .SelectMany(a => a.HttpMethods).Distinct().ToArray();
        Assert.Equal(["GET"], methods);
    }
}
