using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CryptoDash.Application.Tests;

public class TradingTests
{
    private static TradingService Service(AppDbContext db) => new(new TradingRepository(db), new BinanceDatasetSource());
    private static void User(TestDb db) { db.Db.Users.Add(new User { Id = 1, Email = "test@quant.local", PasswordHash = "not-a-login" }); db.Db.SaveChanges(); }
    private static TradingAccount Account(TradingParameters? p = null)
    {
        p ??= new TradingParameters { FastPeriod = 2, SlowPeriod = 3, StopFraction = .02m, TargetFraction = .2m };
        var a = new TradingAccount { UserId = 1 };
        a.Wallets.Add(new TradingWallet { AccountId = a.Id, Cash = p.InitialCash, InitialCash = p.InitialCash,
            HighWater = p.InitialCash, ParametersJson = JsonSerializer.Serialize(p) });
        return a;
    }
    private static List<Candle> Rising(int count = 8) => Enumerable.Range(0, count).Select(i =>
        new Candle(i * TradingEngine.Hour, (i + 1) * TradingEngine.Hour - 1, 100 + i, 101 + i, 99.9m + i, 100.5m + i, 100)).ToList();
    private static string Ledger(TradingDetailDto d) => JsonSerializer.Serialize(d.Decisions.SelectMany(x => x.Orders)
        .SelectMany(o => o.Fills.Select(f => new { o.Side, o.Kind, f.Time,
            Price = Canonical(f.Price), Quantity = Canonical(f.Quantity), Commission = Canonical(f.Commission),
            CashDelta = Canonical(f.CashDelta), AssetDelta = Canonical(f.AssetDelta), RealizedPnl = Canonical(f.RealizedPnl) })));
    private static string Canonical(decimal value) => value.ToString("G29", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Official_snapshot_restarts_repeats_and_matches_independent_cash_calculation()
    {
        using var db = new TestDb(); User(db);
        var created = await Service(db.Db).CreateAsync(1, new(), default);
        Assert.Equal(744, created.Dataset.Count);
        Assert.Equal(BinanceDatasetSource.DemoChecksum, created.Dataset.Id);
        await Service(db.Db).ReplayAsync(1, created.Summary.WalletId, 320, default);
        var restarted = Service(db.NewContext());
        var final = await restarted.ReplayAsync(1, created.Summary.WalletId, 744, default);
        var repeated = await Service(db.NewContext()).RepeatAsync(1, created.Summary.WalletId, default);
        Assert.Equal(744, repeated.Decisions.Count);
        Assert.Equal(Ledger(final), Ledger(repeated));
        Assert.Equal(final.Summary.Equity, repeated.Summary.Equity);
        Assert.True(repeated.Reconciled);
        var fills = repeated.Decisions.SelectMany(x => x.Orders).SelectMany(x => x.Fills).ToList();
        Assert.Contains(repeated.Decisions.SelectMany(x => x.Orders), x => x.Side == "BUY" && x.Status == "Filled");
        Assert.Contains(repeated.Decisions.SelectMany(x => x.Orders), x => x.Side == "SELL" && x.Status == "Filled");
        var cash = repeated.Parameters.InitialCash;
        decimal asset = 0, fees = 0;
        foreach (var f in fills)
        {
            var gross = decimal.Round(f.Price * f.Quantity, 12, MidpointRounding.ToEven);
            var fee = decimal.Round(gross * repeated.Parameters.FeeRate, 12, MidpointRounding.ToEven);
            fees += fee;
            cash += f.AssetDelta > 0 ? -gross - fee : gross - fee;
            asset += f.AssetDelta;
            Assert.Equal(fee, f.Commission);
        }
        Assert.Equal(fees, repeated.Summary.Fees);
        Assert.Equal(cash, repeated.FreeCash + repeated.LockedCash);
        Assert.Equal(asset, repeated.FreeQuantity + repeated.LockedQuantity);
        Assert.Equal(decimal.Round(cash + asset * repeated.Dataset.Candles[^1].Close, 12), repeated.Summary.Equity);
        var other = await Service(db.NewContext()).CreateAsync(1, new(), default);
        var rerun = await Service(db.NewContext()).ReplayAsync(1, other.Summary.WalletId, 744, default);
        Assert.Equal(Ledger(final), Ledger(rerun));
        Assert.Equal(final.Summary.Equity, rerun.Summary.Equity);
        Assert.Empty(db.Db.Transactions); Assert.Empty(db.Db.Holdings);
    }

    [Fact]
    public void Signal_cannot_fill_before_next_open_and_prefix_has_no_lookahead()
    {
        var a = Account(); var w = a.Wallets[0]; var candles = Rising();
        for (var i = 0; i < 3; i++) TradingEngine.Process(a, w, candles, i);
        var order = Assert.Single(w.Decisions[^1].Orders);
        Assert.Empty(order.Fills); Assert.True(w.LockedCash > 0);
        var prefix = Account();
        for (var i = 0; i < 3; i++) TradingEngine.Process(prefix, prefix.Wallets[0], candles.Take(3).ToList(), i);
        Assert.Equal(w.Decisions[^1].Fast, prefix.Wallets[0].Decisions[^1].Fast);
        Assert.Equal(w.Decisions[^1].Signal, prefix.Wallets[0].Decisions[^1].Signal);
        TradingEngine.Process(a, w, candles, 3);
        Assert.Equal(candles[3].OpenTime, Assert.Single(order.Fills).Time);
        Assert.True(TradingEngine.Reconciles(w));
        Assert.False(TradingEngine.Process(a, w, candles, 3)); Assert.Single(order.Fills);
    }

    [Fact]
    public void Gap_through_stop_can_lose_more_than_one_R_and_stop_precedes_target()
    {
        var a = Account(); var w = a.Wallets[0]; var candles = Rising();
        for (var i = 0; i < 4; i++) TradingEngine.Process(a, w, candles, i);
        var initial = w.CostBasis;
        candles[4] = new(candles[4].OpenTime, candles[4].CloseTime, 80, 140, 79, 90, 100);
        TradingEngine.Process(a, w, candles, 4);
        var exit = Assert.Single(w.Decisions[^1].Orders, x => x.Side == "SELL");
        Assert.Equal("Stop", exit.Kind);
        var fill = Assert.Single(exit.Fills);
        Assert.True(fill.Price < 80);
        Assert.True(-fill.RealizedPnl > initial * .02m);
        Assert.True(TradingEngine.Reconciles(w));
    }

    [Fact]
    public async Task Pause_and_disconnect_survive_context_restart_and_block_entries()
    {
        using var db = new TestDb(); User(db);
        var d = await Service(db.Db).CreateAsync(1, new(), default);
        await Service(db.Db).PauseAsync(1, d.Summary.WalletId, true, default);
        var s = Service(db.NewContext());
        var replay = await s.ReplayAsync(1, d.Summary.WalletId, 100, default);
        Assert.True(replay.Summary.Paused);
        Assert.Contains(replay.Decisions, x => x.Signal == "COMPRAR" && !x.RiskAllowed && x.RiskReason.Contains("pausada"));
        Assert.Empty(replay.Decisions.SelectMany(x => x.Orders));
        await s.FeedTestAsync(1, d.Summary.WalletId, true, default);
        await Assert.ThrowsAsync<TradingValidationException>(() => Service(db.NewContext()).PauseAsync(1, d.Summary.WalletId, false, default));
        var restored = await Service(db.NewContext()).FeedTestAsync(1, d.Summary.WalletId, false, default);
        Assert.Equal("Replay", restored.Summary.FeedState);
        Assert.True((await Service(db.NewContext()).PauseAsync(1, d.Summary.WalletId, false, default)).Reconciled);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service(db.NewContext()).GetAsync(2, d.Summary.WalletId, default));
    }

    [Fact]
    public void Pausing_cancels_entry_reservations_but_preserves_exit_and_protection()
    {
        var a = Account(); var w = a.Wallets[0]; var candles = Rising();
        for (var i = 0; i < 3; i++) TradingEngine.Process(a, w, candles, i);
        a.Paused = true; TradingEngine.CancelEntries(w, "pausa");
        Assert.Equal(w.InitialCash, w.Cash); Assert.Equal(0, w.LockedCash);
        Assert.Equal("Cancelled", w.Decisions[^1].Orders[0].Status);
        Assert.True(TradingEngine.Reconciles(w));
        a.Paused = false; TradingEngine.Process(a, w, candles, 3); TradingEngine.Process(a, w, candles, 4);
        a.Paused = true;
        candles[5] = new(candles[5].OpenTime, candles[5].CloseTime, 80, 90, 79, 85, 100);
        TradingEngine.Process(a, w, candles, 5);
        Assert.Contains(w.Decisions[^1].Orders, x => x.Kind == "Stop" && x.Status == "Filled");
        Assert.True(TradingEngine.Reconciles(w));
    }

    [Fact]
    public async Task Account_compare_and_swap_rolls_back_a_stale_sender_after_pause()
    {
        using var db = new TestDb(); User(db);
        var d = await Service(db.Db).CreateAsync(1, new(), default);
        using var first = db.NewContext(); using var second = db.NewContext();
        var r1 = new TradingRepository(first); var r2 = new TradingRepository(second);
        var a1 = (await r1.GetAsync(1, d.Summary.AccountId, default))!;
        var a2 = (await r2.GetAsync(1, d.Summary.AccountId, default))!;
        a1.Paused = true; await r1.SaveAsync(a1, default);
        TradingEngine.Process(a2, a2.Wallets[0], ServiceCandles(d), 0);
        await Assert.ThrowsAsync<TradingConflictException>(() => r2.SaveAsync(a2, default));
        var final = await Service(db.NewContext()).GetAsync(1, d.Summary.WalletId, default);
        Assert.True(final.Summary.Paused); Assert.Empty(final.Decisions);
    }
    private static IReadOnlyList<Candle> ServiceCandles(TradingDetailDto d) => d.Dataset.Candles;

    [Fact]
    public async Task Two_strategies_in_one_account_keep_BTC_and_cash_independent()
    {
        using var db = new TestDb(); User(db);
        var first = await Service(db.Db).CreateAsync(1, new(), default);
        var second = await Service(db.NewContext()).CreateAsync(1, new() { AccountId = first.Summary.AccountId, StrategyVersion = "mean-reversion-v1" }, default);
        await Service(db.NewContext()).ReplayAsync(1, first.Summary.WalletId, 100, default);
        var other = await Service(db.NewContext()).GetAsync(1, second.Summary.WalletId, default);
        Assert.Equal(100, other.Decisions.Count);
        Assert.True(other.Reconciled);
        Assert.Equal(other.FreeCash + other.LockedCash, 10000m + other.Decisions.SelectMany(x => x.Orders).SelectMany(x => x.Fills).Sum(x => x.CashDelta));
        var original = await Service(db.NewContext()).GetAsync(1, first.Summary.WalletId, default);
        Assert.True(original.Reconciled);
        Assert.Equal(original.FreeQuantity + original.LockedQuantity, original.Decisions.SelectMany(x => x.Orders).SelectMany(x => x.Fills).Sum(x => x.AssetDelta));
        await Service(db.NewContext()).PauseAsync(1, first.Summary.WalletId, true, default);
        Assert.True((await Service(db.NewContext()).GetAsync(1, second.Summary.WalletId, default)).Summary.Paused);
    }

    [Fact]
    public void Gaps_and_corrupted_cash_block_new_entries_and_invalid_limits_fail_closed()
    {
        var a = Account(); var w = a.Wallets[0]; var candles = Rising(); w.Cash -= 1;
        for (var i = 0; i < 3; i++) TradingEngine.Process(a, w, candles, i);
        Assert.False(w.Decisions[^1].RiskAllowed); Assert.Contains("Divergência", w.Decisions[^1].RiskReason);
        Assert.Throws<TradingValidationException>(() => TradingEngine.Validate(new() { MaxDailyLossFraction = 0 }));
        Assert.Throws<TradingValidationException>(() => TradingEngine.Validate(new() { QuantityStep = .0000100000000000001m }));
        Assert.Throws<TradingValidationException>(() => TradingEngine.ValidateCandles(new[] { candles[0], candles[0] }));
        var b = Account();
        TradingEngine.Process(b, b.Wallets[0], candles, 0); TradingEngine.Process(b, b.Wallets[0], candles, 2);
        Assert.Equal("Gap", b.Wallets[0].FeedState);
        Assert.Equal(1704067200000, BinanceDatasetSource.NormalizeTimestamp(1704067200000000));
    }
}
