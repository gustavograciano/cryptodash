using System.Text.RegularExpressions;
using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

internal static class OfficeAgentMapping
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<OfficeAgentRun>(e => {
            e.ToTable("office_agent_runs"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.Fingerprint }).IsUnique();
            e.HasIndex(x => new { x.State, x.CreatedAt }); e.Property(x => x.Version).IsConcurrencyToken();
            e.Property(x => x.Fingerprint).HasMaxLength(64); e.Property(x => x.State).HasMaxLength(32);
        });
        b.Entity<OfficeAgentCall>(e => {
            e.ToTable("office_agent_calls"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.RunId, x.Sequence }).IsUnique(); e.HasIndex(x => new { x.DayUtc, x.UserId });
            e.HasOne<OfficeAgentRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<OfficeAgentBudget>(e => { e.ToTable("office_agent_budgets"); e.HasKey(x => x.DayUtc); });
        // Identical new names on Npgsql and SQLite, including additive demo upgrades.
        foreach (var entity in b.Model.GetEntityTypes().Where(x => x.ClrType == typeof(OfficeAgentRun) || x.ClrType == typeof(OfficeAgentCall) || x.ClrType == typeof(OfficeAgentBudget)))
            foreach (var property in entity.GetProperties()) property.SetColumnName(Regex.Replace(property.Name, "(?<!^)([A-Z])", "_$1").ToLowerInvariant());
    }
}
