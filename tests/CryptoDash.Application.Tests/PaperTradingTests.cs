using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CryptoDash.Application.Tests;

public sealed class PaperTestClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
    public override long GetTimestamp() => Now.UtcTicks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
}

public class PaperTradingTests
{
    private sealed class Fixture : IDisposable
    {
        public TestDb Database { get; } = new();
        public PaperTestClock Clock { get; } = new(DateTimeOffset.Parse("2026-01-01T12:30:00Z"));
        public PaperOptions Options { get; } = new();
        public Guid AccountId { get; private set; }
        public long Hour => PaperData.HourFloor(Clock.Now);
        public PaperService Paper() { var db = Database.NewContext(); return new(new TradingRepository(db, Clock), new PaperRepository(db, Clock), Clock, Options); }
        public TradingService Trading() { var db = Database.NewContext(); return new(new TradingRepository(db, Clock), new BinanceDatasetSource(), new PaperRepository(db, Clock), Clock, Options); }
        public async Task<TradingAccount> Load() => (await new PaperRepository(Database.NewContext(), Clock).LoadAsync(AccountId, default))!;
        public async Task Initialize(bool rising = true)
        {
            Database.Db.Users.Add(new User { Id = 1, Email = "paper@quant.local", PasswordHash = "test-only" }); await Database.Db.SaveChangesAsync();
            var a = await Paper().CreateAsync(1, new() { Parameters = new() { FastPeriod = 2, SlowPeriod = 3 } }, default); AccountId = a.Id;
            var candles = Enumerable.Range(0, 5).Select(i => Bar(Hour - (5 - i) * TradingEngine.Hour, rising ? 95 + i : 105 - i)).ToList();
            await Store(candles); Assert.True(await Paper().RecoverAsync(AccountId, default));
            await Send(Event(Hour, rising ? 100m : 100m, false, Clock.Now));
        }
        public async Task Store(IReadOnlyList<Candle> c) => await new PaperRepository(Database.NewContext(), Clock).StoreCandlesAsync(PaperData.DatasetId, c, "test REST fixture", Clock.Now, default);
        public async Task<bool> Send(PaperMarketEvent e) { Clock.Now = e.ReceivedAt; return await Paper().AcceptAsync(AccountId, e, default); }
        public async Task Signal(bool rising = true)
        {
            var hour = Hour; var time = DateTimeOffset.FromUnixTimeMilliseconds(hour + TradingEngine.Hour + 1);
            await Send(Event(hour, rising ? 106m : 95m, true, time));
        }
        public void Dispose() => Database.Dispose();
    }
    internal static Candle Bar(long time, decimal close) => new(time, time + TradingEngine.Hour - 1, close, close + 1, close - 1, close, 100m);
    internal static PaperMarketEvent Event(long open, decimal close, bool closed, DateTimeOffset received, long? eventTime = null, decimal? opening = null, decimal? low = null)
    {
        var o = opening ?? close;
        var k = new Dictionary<string, object> { ["t"] = open, ["T"] = open + TradingEngine.Hour - 1, ["s"] = "BTCUSDT", ["i"] = "1h", ["x"] = closed,
            ["o"] = o.ToString(System.Globalization.CultureInfo.InvariantCulture), ["h"] = (Math.Max(o, close) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["l"] = (low ?? Math.Min(o, close) - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), ["c"] = close.ToString(System.Globalization.CultureInfo.InvariantCulture), ["v"] = "100" };
        var json = JsonSerializer.Serialize(new { e = "kline", E = eventTime ?? received.ToUnixTimeMilliseconds(), s = "BTCUSDT", k });
        return BinancePublicFeed.Parse(json, received);
    }
    private static List<TradingFill> Fills(TradingAccount a) => a.Wallets.SelectMany(w => w.Decisions).SelectMany(d => d.Orders).SelectMany(o => o.Fills).ToList();

    [Fact]
    public async Task Two_strategies_start_together_and_fill_only_at_a_later_observed_price()
    {
        using var f = new Fixture(); await f.Initialize(); await f.Signal();
        var signal = await f.Load();
        Assert.Equal("Paper", signal.Environment); Assert.Equal(2, signal.Wallets.Count);
        Assert.Empty(Fills(signal));
        var trend = signal.Wallets.Single(w => w.StrategyVersion == "trend-sma-v1");
        Assert.True(trend.LockedCash > 0);
        var tick = Event(f.Hour, 106.2m, false, f.Clock.Now.AddSeconds(2), opening: 150m, low: 80m);
        await f.Send(tick);
        var after = await f.Load(); var fill = Assert.Single(Fills(after));
        Assert.Equal(106.2m, fill.ReferencePrice); Assert.Equal(tick.EventTime, fill.Time); Assert.Equal(tick.Key, fill.ObservationId);
        Assert.InRange(fill.Price, 106.2m, 107m); // Neither opening 150 nor earlier low 80.
        Assert.True(after.Wallets.Single(w => w.StrategyVersion == "trend-sma-v1").Quantity > 0);
        var mean = after.Wallets.Single(w => w.StrategyVersion == "mean-reversion-v1");
        Assert.Equal(mean.InitialCash, mean.Cash); Assert.Equal(0, mean.Quantity);
        Assert.Equal(0, fill.RealizedPnl);
        var evidence = await new PaperRepository(f.Database.NewContext(), f.Clock).ObservationAsync(tick.Key, default);
        Assert.Equal(tick.RawPayload, evidence!.RawPayload);
    }

    [Fact]
    public async Task Mean_reversion_can_execute_in_its_own_wallet()
    {
        using var f = new Fixture(); await f.Initialize(false); await f.Signal(false);
        await f.Send(Event(f.Hour, 95m, false, f.Clock.Now.AddSeconds(2)));
        var a = await f.Load();
        Assert.True(a.Wallets.Single(w => w.StrategyVersion == "mean-reversion-v1").Quantity > 0);
        Assert.Equal(0, a.Wallets.Single(w => w.StrategyVersion == "trend-sma-v1").Quantity);
        Assert.Single(Fills(a));
    }

    [Fact]
    public async Task Duplicate_event_and_new_process_context_keep_one_economic_fill()
    {
        using var f = new Fixture(); await f.Initialize(); await f.Signal();
        var tick = Event(f.Hour, 106m, false, f.Clock.Now.AddSeconds(2));
        await f.Send(tick); var a = await f.Load(); var cash = a.Wallets.Sum(w => w.Cash + w.LockedCash);
        await f.Send(tick); // Each Send/Load uses a new DbContext and a new service instance.
        var repeated = await f.Load();
        Assert.Single(Fills(repeated)); Assert.Equal(cash, repeated.Wallets.Sum(w => w.Cash + w.LockedCash));
        Assert.Equal(1, repeated.Paper!.DuplicateEvents);
        var wallet = repeated.Wallets[0]; var d = await f.Trading().GetAsync(1, wallet.Id, default);
        Assert.True(d.Reconciled);
    }

    [Fact]
    public async Task Disconnect_cancels_pending_buys_and_recovery_does_not_recreate_old_orders()
    {
        using var f = new Fixture(); await f.Initialize(); await f.Signal();
        await f.Paper().MarkUnavailableAsync(f.AccountId, "Disconnected", "fixture disconnect", default);
        var disconnected = await f.Load();
        Assert.All(disconnected.Wallets, w => { Assert.Equal(0, w.LockedCash); Assert.Equal(w.InitialCash, w.Cash); });
        Assert.Contains(disconnected.Wallets.SelectMany(w => w.Decisions).SelectMany(d => d.Orders), o => o.Status == "Cancelled");
        var start = f.Hour;
        await f.Store(new[] { Bar(start, 120), Bar(start + TradingEngine.Hour, 130) });
        f.Clock.Now = f.Clock.Now.AddHours(2);
        Assert.True(await f.Paper().RecoverAsync(f.AccountId, default));
        await f.Send(Event(f.Hour, 130, false, f.Clock.Now.AddSeconds(1)));
        var final = await f.Load(); Assert.Empty(Fills(final));
        Assert.All(final.Wallets.SelectMany(w => w.Decisions).Where(d => d.OpenTime >= start), d => Assert.False(d.RiskAllowed));
    }

    [Fact]
    public async Task Open_position_survives_outage_and_stop_uses_first_fresh_price_after_recovery()
    {
        using var f = new Fixture(); await f.Initialize(); await f.Signal();
        await f.Send(Event(f.Hour, 106m, false, f.Clock.Now.AddSeconds(2)));
        var bought = await f.Load(); var cost = bought.Wallets.Single(w => w.Quantity > 0).CostBasis;
        await f.Paper().MarkUnavailableAsync(f.AccountId, "Disconnected", "fixture network loss", default);
        var missingFrom = f.Hour;
        await f.Store(new[] { Bar(missingFrom, 130), Bar(missingFrom + TradingEngine.Hour, 80) });
        f.Clock.Now = f.Clock.Now.AddHours(2);
        await f.Paper().RecoverAsync(f.AccountId, default);
        Assert.Single(Fills(await f.Load())); // No retroactive stop at a missing candle's opening.
        await f.Send(Event(f.Hour, 80m, false, f.Clock.Now.AddSeconds(1)));
        var after = await f.Load(); var fills = Fills(after).OrderBy(x => x.Time).ToList();
        Assert.Equal(2, fills.Count); Assert.Equal(80m, fills[^1].ReferencePrice); Assert.True(-fills[^1].RealizedPnl > cost * .02m);
        Assert.All(after.Wallets, w => Assert.Equal(0, w.Quantity + w.LockedQuantity));
        Assert.True((await f.Trading().GetAsync(1, after.Wallets[0].Id, default)).Reconciled);
    }

    [Fact]
    public async Task Stale_and_future_events_block_entries_without_advancing_the_source_cursor()
    {
        using var f = new Fixture(); await f.Initialize(); await f.Signal();
        var last = (await f.Load()).Paper!.LastEventTime;
        await f.Send(Event(f.Hour, 106m, false, f.Clock.Now.AddMinutes(1), eventTime: f.Clock.Now.ToUnixTimeMilliseconds() + 1));
        var stale = await f.Load(); Assert.Equal("Stale", stale.Paper!.State); Assert.Equal(last, stale.Paper.LastEventTime); Assert.Empty(Fills(stale));
        await f.Send(Event(f.Hour, 106m, false, f.Clock.Now, eventTime: f.Clock.Now.AddMinutes(1).ToUnixTimeMilliseconds()));
        Assert.Equal(2, (await f.Load()).Paper!.RejectedEvents);
    }

    [Fact]
    public async Task Missing_candle_blocks_until_the_gap_is_repaired_and_conflicting_data_is_not_overwritten()
    {
        using var f = new Fixture(); await f.Initialize();
        var db = f.Database.NewContext();
        var row = await db.Set<TradingCandle>().SingleAsync(c => c.OpenTime == f.Hour - 2 * TradingEngine.Hour);
        var original = new Candle(row.OpenTime, row.CloseTime, row.Open, row.High, row.Low, row.Close, row.Volume);
        db.Remove(row); await db.SaveChangesAsync();
        await f.Paper().MarkUnavailableAsync(f.AccountId, "Disconnected", "fixture gap", default);
        Assert.False(await f.Paper().RecoverAsync(f.AccountId, default)); Assert.Equal("Gap", (await f.Load()).Paper!.State);
        await f.Store(new[] { original }); Assert.True(await f.Paper().RecoverAsync(f.AccountId, default));
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Store(new[] { original with { Volume = original.Volume + 1 } }));
        var stored = await f.Database.NewContext().Set<TradingCandle>().SingleAsync(c => c.OpenTime == original.OpenTime);
        Assert.Equal(original.Volume, stored.Volume);
    }

    [Fact]
    public async Task Pause_wins_against_a_stale_worker_and_survives_reconnection()
    {
        using var f = new Fixture(); await f.Initialize(); await f.Signal();
        var db = f.Database.NewContext(); var repo = new TradingRepository(db, f.Clock); var paper = new PaperRepository(db, f.Clock);
        var stale = (await paper.LoadAsync(f.AccountId, default))!;
        await f.Trading().PauseAsync(1, stale.Wallets[0].Id, true, default);
        var tick = Event(f.Hour, 106m, false, f.Clock.Now.AddSeconds(2));
        foreach (var w in stale.Wallets) TradingEngine.ObservePaper(stale, w, tick, true);
        await paper.StageObservationAsync(tick, default);
        await Assert.ThrowsAsync<TradingConflictException>(() => repo.SaveAsync(stale, default));
        Assert.Empty(Fills(await f.Load()));
        Assert.Null(await new PaperRepository(f.Database.NewContext(), f.Clock).ObservationAsync(tick.Key, default));
        await f.Paper().MarkUnavailableAsync(f.AccountId, "Disconnected", "fixture restart", default);
        await f.Paper().RecoverAsync(f.AccountId, default);
        Assert.True((await f.Load()).Paused);
    }

    [Fact]
    public async Task Paper_rejects_replay_controls_and_other_users_and_shows_stale_worker_health()
    {
        using var f = new Fixture(); await f.Initialize(); var wallet = (await f.Load()).Wallets[0].Id;
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Trading().ReplayAsync(1, wallet, 1, default));
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Trading().RepeatAsync(1, wallet, default));
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Trading().FeedTestAsync(1, wallet, false, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => f.Trading().GetAsync(2, wallet, default));
        f.Clock.Now = f.Clock.Now.AddMinutes(1);
        Assert.Equal("Stale", (await f.Trading().GetAsync(1, wallet, default)).Paper!.State);
        await f.Trading().PauseAsync(1, wallet, true, default);
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Trading().PauseAsync(1, wallet, false, default));
        f.Options.Enabled = false;
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Paper().CreateAsync(1, new(), default));
    }

    [Fact]
    public async Task Continuous_history_exceeds_2000_candles_while_indicator_queries_are_bounded()
    {
        using var f = new Fixture(); await f.Initialize();
        var rows = Enumerable.Range(0, 3000).Select(i => Bar(f.Hour - (3010 - i) * TradingEngine.Hour, 100)).ToList();
        foreach (var chunk in rows.Chunk(1000)) await f.Store(chunk);
        var repo = new PaperRepository(f.Database.NewContext(), f.Clock);
        Assert.Equal(300, (await repo.WindowAsync(PaperData.DatasetId, f.Hour, 300, default)).Count);
        Assert.Equal(256, (await repo.RangeAsync(PaperData.DatasetId, rows[0].OpenTime, f.Hour, default)).Count);
        Assert.True(await f.Database.NewContext().Set<TradingCandle>().CountAsync() > 2000);
    }
}
