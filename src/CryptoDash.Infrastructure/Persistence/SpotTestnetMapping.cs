using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

public static class SpotTestnetMapping
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<SpotTestnetSession>(e => {
            e.ToTable("spot_testnet_sessions"); e.Property(s => s.Id).ValueGeneratedNever(); e.Property(s => s.Version).IsConcurrencyToken();
            e.HasIndex(s => s.UserId).IsUnique(); e.HasIndex(s => s.KeyFingerprint).IsUnique(); e.Property(s => s.KeyFingerprint).HasMaxLength(64);
            e.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(s => s.Orders).WithOne().HasForeignKey(o => o.SessionId);
        });
        b.Entity<SpotTestnetOrder>(e => {
            e.ToTable("spot_testnet_orders"); e.Property(o => o.Id).ValueGeneratedNever();
            e.HasIndex(o => o.ClientOrderId).IsUnique(); e.Property(o => o.ClientOrderId).HasMaxLength(36);
            e.HasIndex(o => new { o.SessionId, o.IdempotencyKey }).IsUnique(); e.Property(o => o.IdempotencyKey).HasMaxLength(64);
            e.HasMany(o => o.Trades).WithOne().HasForeignKey(t => t.OrderId);
        });
        b.Entity<SpotTestnetTrade>(e => {
            e.ToTable("spot_testnet_trades"); e.Property(t => t.Id).ValueGeneratedNever();
            e.HasIndex(t => new { t.SessionId, t.ExchangeTradeId }).IsUnique();
        });
        foreach (var entity in b.Model.GetEntityTypes().Where(x => x.ClrType.Name.StartsWith("SpotTestnet")))
        foreach (var property in entity.GetProperties().Where(x => x.ClrType == typeof(decimal)))
        { property.SetPrecision(28); property.SetScale(12); }
    }
}
