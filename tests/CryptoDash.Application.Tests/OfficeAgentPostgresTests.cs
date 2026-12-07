using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace CryptoDash.Application.Tests;

public sealed class OfficeAgentPostgresFactAttribute : FactAttribute
{
    public OfficeAgentPostgresFactAttribute() { if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OFFICE_AGENT_POSTGRES_TEST"))) Skip = "Requires an isolated loopback PostgreSQL test service (provided by CI)."; }
}
public class OfficeAgentPostgresTests
{
    [OfficeAgentPostgresFact]
    public async Task Migration_preserves_replay_and_parallel_instances_respect_one_durable_budget()
    {
        var source = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("OFFICE_AGENT_POSTGRES_TEST") ?? throw new InvalidOperationException("Isolated PostgreSQL service required."));
        Assert.Contains(source.Host, new[] { "127.0.0.1", "localhost" });
        var name = "office_agents_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(source.ConnectionString); await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin)) await create.ExecuteNonQueryAsync();
        var testConnection = new NpgsqlConnectionStringBuilder(source.ConnectionString) { Database = name, Pooling = false }.ConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(testConnection).UseSnakeCaseNamingConvention().Options;
        try {
            await using var db = new AppDbContext(options);
            await db.GetService<IMigrator>().MigrateAsync("20261207131044_AddTestnetRiskEvidence");
            db.Users.Add(new User { Id = 1, Email = "migration@quant.local", PasswordHash = "fixture-only" }); await db.SaveChangesAsync();
            var trading = new TradingService(new TradingRepository(db), new BinanceDatasetSource());
            var created = await trading.CreateAsync(1, new(), default); var wallet = created.Summary.WalletId;
            var before = await trading.ReplayAsync(1, wallet, 60, default);
            await db.Database.MigrateAsync();
            db.Add(new OfficeNewsFeed { Id = "fed", CheckedAt = 1 }); await db.SaveChangesAsync();
            Assert.Single(await db.Set<OfficeNewsFeed>().AsNoTracking().ToListAsync());
            var after = await trading.GetAsync(1, wallet, default);
            Assert.Equal((before.Summary.WalletId, before.Summary.Equity, before.Summary.RealizedPnl, before.Summary.Fees, before.Summary.Paused, before.Summary.LastOpenTime),
                (after.Summary.WalletId, after.Summary.Equity, after.Summary.RealizedPnl, after.Summary.Fees, after.Summary.Paused, after.Summary.LastOpenTime));
            Assert.Equal(before.Decisions.Count, after.Decisions.Count);
            var now = DateTimeOffset.Parse("2026-12-07T12:00:00Z").ToUnixTimeMilliseconds();
            var store = new OfficeAgentStore(db);
            var run = await store.GetOrCreateAsync(new() { UserId = 1, WalletId = wallet, Fingerprint = "postgres-parallel", CreatedAt = now }, default);
            db.Add(new OfficeAgentBudget { DayUtc = OfficeAgentPolicy.Day(now) }); await db.SaveChangesAsync();
            var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(async sequence => {
                await using var context = new AppDbContext(options);
                return await new OfficeAgentStore(context).ReserveAsync(run, sequence, "orion", now, 3 * OfficeAgentPolicy.MaxCallMicros, default);
            }));
            Assert.Equal(3, results.Count(r => r is not null));
            var ledger = await new OfficeAgentStore(db).BudgetAsync(OfficeAgentPolicy.Day(now), default);
            Assert.Equal(3 * OfficeAgentPolicy.MaxCallMicros, ledger.ReservedMicros); Assert.Equal(0, ledger.SpentMicros);
        } finally {
            Assert.Matches("^office_agents_[a-f0-9]{32}$", name);
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)", admin); await drop.ExecuteNonQueryAsync();
        }
    }
}
