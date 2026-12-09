using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using Xunit;

namespace CryptoDash.Application.Tests;

public class TradingOfficeTests
{
    private static TradingOfficeService Service(TestDb db)
    {
        var clock = new PaperTestClock(DateTimeOffset.Parse("2026-01-01T00:00:00Z")); var ctx = db.NewContext();
        var trading = new TradingService(new TradingRepository(ctx, clock), new BinanceDatasetSource(), new PaperRepository(ctx, clock), clock);
        var spot = new SpotTestnetService(new SpotTestnetRepository(ctx), new BinanceSpotTestnetClient(new HttpClient(), new()), new());
        return new(trading, spot, new PublishedResearchStudy());
    }
    [Fact] public async Task Empty_office_has_sixteen_honest_floors_no_invented_wallets_and_real_money_locked()
    {
        using var db = new TestDb();
        var office = await Service(db).GetAsync(1, null, default);
        Assert.Equal(16, office.Floors.Count); Assert.Equal(Enumerable.Range(1, 16).Reverse(), office.Floors.Select(f => f.Number));
        Assert.Empty(office.Wallets); Assert.Empty(office.Trail); Assert.Null(office.CorrelationId);
        Assert.False(office.RealMoneyEnabled); Assert.Equal(0, office.GenerativeAiCalls);
        Assert.Equal("Disabled", office.Floors.Single(f => f.Number == 14).State);
        Assert.Equal("Deterministic", office.Floors.Single(f => f.Number == 4).State);
        Assert.Equal("Rejected", office.Floors.Single(f => f.Number == 3).State);
    }
    [Fact] public async Task Office_trail_comes_from_the_owned_wallet_and_other_users_cannot_select_it()
    {
        using var db = new TestDb(); db.Db.Users.Add(new User { Id = 1, Email = "office@quant.local", PasswordHash = "test-only" }); db.Db.SaveChanges();
        var trading = new TradingService(new TradingRepository(db.NewContext()), new BinanceDatasetSource());
        var created = await trading.CreateAsync(1, new(), default);
        await trading.ReplayAsync(1, created.Summary.WalletId, 60, default);
        var office = await Service(db).GetAsync(1, created.Summary.WalletId, default);
        Assert.Equal(created.Summary.WalletId, office.SelectedWalletId); Assert.NotEmpty(office.Trail); Assert.NotNull(office.CorrelationId);
        Assert.Contains(office.Trail, t => t.Stage == "Gestão de risco"); Assert.Contains(office.Trail, t => t.Stage == "Auditoria");
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service(db).GetAsync(2, created.Summary.WalletId, default));
        var other = await Service(db).GetAsync(2, null, default); Assert.Empty(other.Wallets); Assert.Empty(other.Trail);
        Assert.Equal("Unavailable", other.Floors.Single(f => f.Number == 14).State);
    }
    [Fact] public void Published_study_is_integrity_checked_and_does_not_approve_failed_rules()
    {
        var study = new PublishedResearchStudy(); var report = study.Report;
        Assert.Equal(64, study.ReportSha256.Length); Assert.False(report.RealMoneyEnabled);
        Assert.Equal(ResearchSnapshot.Checksum, report.Dataset.Sha256);
        Assert.All(report.Strategies, strategy => {
            Assert.Equal("Rejected", strategy.Verdict); Assert.Contains(strategy.Checks, c => c.State == "Failed");
            Assert.Equal(12, strategy.Folds.Count); Assert.All(strategy.Bootstrap, b => { Assert.Equal(5000, b.Paths); Assert.Equal(report.Seed, b.Seed); });
        });
    }
}
