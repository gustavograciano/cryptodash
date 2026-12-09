using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using Xunit;

namespace CryptoDash.Application.Tests;

public class OfficeDeskTests
{
    private sealed class NoModel : IOfficeAgentModel
    {
        public Task<OfficeAgentCompletion> CompleteAsync(string agentId, string role, string recipient, string context, IReadOnlyList<OfficeAgentTurn> conversation, CancellationToken ct)
            => throw new InvalidOperationException("Reading a desk must not invoke a paid model.");
    }
    private static OfficeAgentService Crew(TestDb db) => new(new OfficeAgentStore(db.NewContext()), new NoModel(), new(),
        new TradingService(new TradingRepository(db.NewContext()), new BinanceDatasetSource()), new PublishedResearchStudy(), new(TimeProvider.System));

    [Fact] public async Task Each_wallet_gets_a_stable_robot_with_its_own_parameters_book_and_owner_after_restart()
    {
        using var db = new TestDb();
        db.Db.Users.AddRange(new User { Id = 1, Email = "desks@quant.local", PasswordHash = "fixture" }, new User { Id = 2, Email = "other@quant.local", PasswordHash = "fixture" });
        await db.Db.SaveChangesAsync();
        var trading = new TradingService(new TradingRepository(db.NewContext()), new BinanceDatasetSource());
        var first = await trading.CreateAsync(1, new() { Parameters = new() { InitialCash = 12000, FastPeriod = 2, SlowPeriod = 5, MaxExposureFraction = .12m } }, default);
        var second = await trading.CreateAsync(1, new() { Parameters = new() { InitialCash = 23000, FastPeriod = 4, SlowPeriod = 15, MaxExposureFraction = .2m, StopFraction = .03m } }, default);
        var foreign = await trading.CreateAsync(2, new(), default);
        await trading.ReplayAsync(1, first.Summary.WalletId, 320, default);
        var book = await trading.GetAsync(1, first.Summary.WalletId, default);
        var snapshot = await Crew(db).GetAsync(1, first.Summary.WalletId, default);
        var bots = snapshot.Robots.Where(r => r.Desk is not null).ToList(); Assert.Equal(2, bots.Count);
        var robot = Assert.Single(bots, r => r.WalletId == first.Summary.WalletId); var desk = robot.Desk!;
        Assert.Equal($"wallet-{first.Summary.WalletId:N}", robot.Id); Assert.Equal("Strategy", robot.Kind);
        Assert.Equal(book.Parameters, desk.Parameters); Assert.Equal(book.ParameterVersion, desk.ParameterVersion);
        Assert.Equal(book.Summary.Equity, desk.Equity); Assert.Equal(book.UnrealizedPnl, desk.UnrealizedPnl);
        Assert.Equal(book.Summary.Equity - book.Summary.InitialCash, desk.TotalPnl);
        Assert.Equal(book.RemainingExposure, desk.RemainingExposure); Assert.Equal(book.Summary.Fees, desk.Fees);
        Assert.Equal(23000m, bots.Single(r => r.WalletId == second.Summary.WalletId).Desk!.Equity);
        Assert.DoesNotContain(snapshot.Robots, r => r.WalletId == foreign.Summary.WalletId);
        Assert.Null(snapshot.Robots.Single(r => r.Id == "nova").WalletId);
        var restarted = await Crew(db).GetAsync(1, second.Summary.WalletId, default);
        Assert.Equal(JsonSerializer.Serialize(bots), JsonSerializer.Serialize(restarted.Robots.Where(r => r.Desk is not null)));
        Assert.Equal(JsonSerializer.Serialize(book), JsonSerializer.Serialize(await trading.GetAsync(1, first.Summary.WalletId, default)));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Crew(db).GetAsync(2, first.Summary.WalletId, default));
    }

    [Fact] public async Task Account_pause_and_strictest_account_limits_are_explicit_without_contaminating_another_account()
    {
        using var db = new TestDb(); db.Db.Users.Add(new User { Id = 1, Email = "limits@quant.local", PasswordHash = "fixture" }); await db.Db.SaveChangesAsync();
        var trading = new TradingService(new TradingRepository(db.NewContext()), new BinanceDatasetSource());
        var a = await trading.CreateAsync(1, new() { Parameters = new() { MaxExposureFraction = .1m, MaxDailyLossFraction = .02m, MaxOrdersPerDay = 2 } }, default);
        var b = await trading.CreateAsync(1, new() { AccountId = a.Summary.AccountId, StrategyVersion = "mean-reversion-v1", Parameters = new() { MaxExposureFraction = .3m, MaxDailyLossFraction = .08m, MaxOrdersPerDay = 9 } }, default);
        var c = await trading.CreateAsync(1, new(), default);
        await trading.PauseAsync(1, a.Summary.WalletId, true, default);
        var desks = await trading.OfficeDesksAsync(1, default);
        foreach (var d in desks.Where(d => d.AccountId == a.Summary.AccountId)) {
            Assert.True(d.AccountPaused); Assert.Equal("Paused", d.EngineState);
            Assert.Equal(2000m, d.AccountExposureLimit); Assert.Equal(400m, d.AccountDailyLossLimit); Assert.Equal(2, d.AccountMaxOrdersPerDay);
        }
        Assert.Equal(.3m, desks.Single(d => d.WalletId == b.Summary.WalletId).Parameters.MaxExposureFraction);
        Assert.False(desks.Single(d => d.WalletId == c.Summary.WalletId).AccountPaused);
        Assert.Empty(await trading.OfficeDesksAsync(99, default));
    }
    [Fact] public async Task Stale_paper_is_not_presented_as_a_running_wallet_while_replay_is_independent()
    {
        using var db = new TestDb(); db.Db.Users.Add(new User { Id = 1, Email = "freshness@quant.local", PasswordHash = "fixture" }); await db.Db.SaveChangesAsync();
        var repo = new TradingRepository(db.NewContext());
        var paper = await new PaperService(repo, new PaperRepository(db.NewContext(), TimeProvider.System), TimeProvider.System, new()).CreateAsync(1, new(), default);
        paper.Paper!.State = "Ready"; paper.Paper.LastEventTime = DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeMilliseconds();
        foreach (var w in paper.Wallets) w.FeedState = "Ready";
        await repo.SaveAsync(paper, default);
        var trading = new TradingService(new TradingRepository(db.NewContext()), new BinanceDatasetSource());
        var replay = await trading.CreateAsync(1, new(), default);
        var desks = await trading.OfficeDesksAsync(1, default);
        Assert.All(desks.Where(d => d.Environment == "Paper"), d => { Assert.Equal("Stale", d.FeedState); Assert.Equal("FeedBlocked", d.EngineState); });
        Assert.Equal("WaitingData", desks.Single(d => d.WalletId == replay.Summary.WalletId).EngineState);
    }
}
