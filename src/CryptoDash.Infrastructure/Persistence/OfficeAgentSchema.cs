using CryptoDash.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace CryptoDash.Infrastructure.Persistence;

public static class OfficeAgentSchema
{
    // Existing engineering demos use EnsureCreated, not Npgsql's migration history.
    // Apply only this additive migration through SQLite's own SQL generator.
    public static async Task UpgradeExistingSqliteAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (!db.Database.IsSqlite()) return;
        await db.Database.OpenConnectionAsync(ct);
        try {
            await using var check = db.Database.GetDbConnection().CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('office_agent_runs','office_agent_calls','office_agent_budgets')";
            var count = Convert.ToInt32(await check.ExecuteScalarAsync(ct));
            if (count != 0 && count != 3) throw new InvalidOperationException("Esquema parcial de agentes; restaure o backup e revise a atualização.");
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            async Task Apply(Migration migration) {
                migration.ActiveProvider = db.Database.ProviderName!;
                var commands = db.GetService<IMigrationsSqlGenerator>().Generate(migration.UpOperations, db.Model);
                foreach (var command in commands) await db.Database.ExecuteSqlRawAsync(command.CommandText, ct);
            }
            if (count == 0) await Apply(new AddOfficeAgents());
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='office_news_feeds'";
            check.Transaction = transaction.GetDbTransaction();
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0) await Apply(new AddOfficeKnowledge());
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='office_learning_notes'";
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0) await Apply(new AddOfficeLearning());
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='ai_paper_scenarios'";
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0) await Apply(new AddAiPaper());
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='ai_paper_extensions'";
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0) await Apply(new AddFrozenPaperExtension());
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='parallel_paper_experiments'";
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0) await Apply(new AddParallelPaper());
            await transaction.CommitAsync(ct);
        } finally { await db.Database.CloseConnectionAsync(); }
    }
}
