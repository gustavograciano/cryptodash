using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using System.Text.Json;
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
            // The current ORM needs the NEW columns. Seed the previous schema directly,
            // using a real engine-produced replay ledger rather than querying it with
            // today's model before its migrations have run.
            var dataset = await new BinanceDatasetSource().DemoAsync(default);
            var account = new TradingAccount { UserId = 1 };
            var seed = new TradingWallet { AccountId = account.Id, DatasetId = dataset.Id, StrategyVersion = "trend-sma-v1",
                ParametersJson = JsonSerializer.Serialize(new TradingParameters()), InitialCash = 10000, Cash = 10000, HighWater = 10000 };
            account.Wallets.Add(seed); var candles = TradingService.Candles(dataset);
            for (var i = 0; i < 60; i++) TradingEngine.Process(account, seed, candles, i);
            await InsertLegacy(db, dataset); await InsertLegacy(db, account);
            await InsertLegacy(db, seed, "InitialAssetCost", "InitialQuantity", "QuoteAsset");
            foreach (var decision in seed.Decisions) {
                await InsertLegacy(db, decision);
                foreach (var order in decision.Orders) { await InsertLegacy(db, order, "NotBeforeEventTime"); foreach (var fill in order.Fills) await InsertLegacy(db, fill); }
            }
            var wallet = seed.Id;
            var before = (seed.Id, seed.Decisions.Last().Equity, seed.RealizedPnl, seed.Fees, account.Paused, seed.LastOpenTime);
            await db.Database.MigrateAsync();
            var trading = new TradingService(new TradingRepository(db), new BinanceDatasetSource());
            db.Add(new OfficeNewsFeed { Id = "fed", CheckedAt = 1 }); await db.SaveChangesAsync();
            Assert.Single(await db.Set<OfficeNewsFeed>().AsNoTracking().ToListAsync());
            var after = await trading.GetAsync(1, wallet, default);
            Assert.Equal(before,
                (after.Summary.WalletId, after.Summary.Equity, after.Summary.RealizedPnl, after.Summary.Fees, after.Summary.Paused, after.Summary.LastOpenTime));
            Assert.Equal(seed.Decisions.Count, after.Decisions.Count);
            var preserved = await db.Set<TradingWallet>().AsNoTracking().SingleAsync(w => w.Id == wallet);
            Assert.Equal("USDT", preserved.QuoteAsset); Assert.Equal(0, preserved.InitialAssetCost); Assert.Equal(0, preserved.InitialQuantity);
            Assert.True(after.Reconciled);
            var paperView = new TradingService(new TradingRepository(db), new BinanceDatasetSource(), new PaperRepository(db, TimeProvider.System), TimeProvider.System, new() { Enabled = true });
            var scenarioService = new AiPaperService(new AiPaperRepository(db), new TradingRepository(db), paperView, new QuoteFixture(), new() { Enabled = true }, new() { OwnerUserId = 1 }, TimeProvider.System);
            var scenario = await scenarioService.StartAsync(1, new(), default);
            Assert.True(scenario.Wallet.Reconciled); Assert.Equal(1000, scenario.Wallet.FreeCash); Assert.Equal(.002m, scenario.Wallet.FreeQuantity);
            Assert.Equal(scenario.Scenario.WalletId, (await scenarioService.StartAsync(1, new(), default)).Scenario.WalletId);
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
    private sealed class QuoteFixture : IAiPaperQuoteFeed {
        public Task<AiPaperQuote> QuoteAsync(CancellationToken ct) => Task.FromResult(new AiPaperQuote(249999,250001,.00001m,1,10,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),"isolated PostgreSQL fixture"));
    }
    private static async Task InsertLegacy<T>(AppDbContext db, T entity, params string[] excluded) where T : class {
        var type = db.Model.FindEntityType(typeof(T))!;
        var properties = type.GetProperties().Where(p => !excluded.Contains(p.Name)).ToArray();
        var table = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(type.GetTableName()!, type.GetSchema());
        var columns = string.Join(",", properties.Select(p => '"' + p.GetColumnName(table)! + '"'));
        var parameters = string.Join(",", properties.Select((_, i) => "@v" + i));
        await using var command = new NpgsqlCommand($"INSERT INTO \"{type.GetTableName()}\" ({columns}) VALUES ({parameters})", (NpgsqlConnection)db.Database.GetDbConnection());
        if (command.Connection!.State != System.Data.ConnectionState.Open) await command.Connection.OpenAsync();
        for (var i = 0; i < properties.Length; i++) {
            var clr = Nullable.GetUnderlyingType(properties[i].ClrType) ?? properties[i].ClrType;
            var kind = clr == typeof(Guid) ? NpgsqlTypes.NpgsqlDbType.Uuid : clr == typeof(long) ? NpgsqlTypes.NpgsqlDbType.Bigint :
                clr == typeof(decimal) ? NpgsqlTypes.NpgsqlDbType.Numeric : clr == typeof(DateTimeOffset) ? NpgsqlTypes.NpgsqlDbType.TimestampTz :
                clr == typeof(bool) ? NpgsqlTypes.NpgsqlDbType.Boolean : clr == typeof(int) ? NpgsqlTypes.NpgsqlDbType.Integer : NpgsqlTypes.NpgsqlDbType.Text;
            command.Parameters.AddWithValue("v" + i, kind, properties[i].PropertyInfo!.GetValue(entity) ?? DBNull.Value);
        }
        await command.ExecuteNonQueryAsync();
    }
}
