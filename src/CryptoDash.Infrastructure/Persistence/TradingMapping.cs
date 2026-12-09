using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

public static class TradingMapping
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<TradingAccount>(e => {
            e.ToTable("trading_accounts"); e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Version).IsConcurrencyToken(); e.HasIndex(x => x.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Wallets).WithOne().HasForeignKey(x => x.AccountId);
            e.HasOne(x => x.AiScenario).WithOne().HasForeignKey<AiPaperScenario>(x => x.AccountId);
            e.HasOne(x => x.Paper).WithOne().HasForeignKey<TradingPaperSession>(x => x.AccountId);
        });
        b.Entity<TradingDataset>(e => {
            e.ToTable("trading_datasets"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.CandlesJson).IsRequired();
        });
        b.Entity<TradingWallet>(e => {
            e.Property(x => x.QuoteAsset).HasColumnName("quote_asset").HasDefaultValue("USDT");
            e.Property(x => x.InitialQuantity).HasColumnName("initial_quantity").HasDefaultValue(0m); e.Property(x => x.InitialAssetCost).HasColumnName("initial_asset_cost").HasDefaultValue(0m);
            e.ToTable("trading_wallets"); e.Property(x => x.Id).ValueGeneratedNever();
            e.HasOne<TradingDataset>().WithMany().HasForeignKey(x => x.DatasetId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Decisions).WithOne().HasForeignKey(x => x.WalletId);
        });
        b.Entity<TradingDecision>(e => {
            e.ToTable("trading_decisions"); e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.WalletId, x.OpenTime }).IsUnique();
            e.HasMany(x => x.Orders).WithOne().HasForeignKey(x => x.DecisionId);
        });
        b.Entity<TradingOrder>(e => {
            e.Property(x => x.NotBeforeEventTime).HasColumnName("not_before_event_time");
            e.ToTable("trading_orders"); e.Property(x => x.Id).ValueGeneratedNever();
            e.HasMany(x => x.Fills).WithOne().HasForeignKey(x => x.OrderId);
        });
        b.Entity<TradingFill>(e => {
            e.ToTable("trading_fills"); e.Property(x => x.Id).ValueGeneratedNever();
            // This first simulator only permits one full fill per order. Partial external
            // fills require a separate exchange-trade key before a broker can be enabled.
            e.HasIndex(x => x.OrderId).IsUnique();
            e.HasOne<TradingObservation>().WithMany().HasForeignKey(x => x.ObservationId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<TradingDecision>().HasOne<TradingObservation>().WithMany().HasForeignKey(x => x.ObservationId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<TradingPaperSession>(e => { e.ToTable("trading_paper_sessions"); e.HasKey(x => x.AccountId); });
        b.Entity<TradingCandle>(e => {
            e.ToTable("trading_candles"); e.HasKey(x => new { x.DatasetId, x.OpenTime });
            e.HasOne<TradingDataset>().WithMany().HasForeignKey(x => x.DatasetId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<TradingObservation>(e => { e.ToTable("trading_observations"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasMaxLength(64); });
        b.Entity<AiPaperScenario>(e => { e.ToTable("ai_paper_scenarios"); e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.UserId, x.IdempotencyKey }).IsUnique(); e.HasIndex(x => x.WalletId).IsUnique();
            e.HasOne<TradingWallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ParallelPaperExperiment>(e => { e.ToTable("parallel_paper_experiments"); e.HasKey(x => x.Id); e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne<TradingWallet>().WithMany().HasForeignKey(x => x.NovaWalletId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<TradingWallet>().WithMany().HasForeignKey(x => x.LyraWalletId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ParallelPaperOrderSlot>(e => { e.ToTable("parallel_paper_order_slots"); e.HasKey(x => new { x.UserId, x.DayUtc, x.Slot });
            e.HasIndex(x => x.IntentId).IsUnique(); e.ToTable(t => t.HasCheckConstraint("ck_parallel_slot", "slot >= 0 AND slot < 6"));
            e.HasOne<AiPaperIntent>().WithOne().HasForeignKey<ParallelPaperOrderSlot>(x => x.IntentId).OnDelete(DeleteBehavior.Restrict);
        });
        foreach (var entity in b.Model.GetEntityTypes().Where(x => x.ClrType.Name.StartsWith("ParallelPaper")))
        foreach (var property in entity.GetProperties()) property.SetColumnName(System.Text.RegularExpressions.Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        b.Entity<AiPaperExtension>(e => { e.ToTable("ai_paper_extensions"); e.HasKey(x => x.WalletId); e.Property(x => x.WalletId).ValueGeneratedNever();
            e.HasOne<TradingWallet>().WithOne().HasForeignKey<AiPaperExtension>(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<AiPaperIntent>(e => { e.ToTable("ai_paper_intents"); e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.UserId, x.WalletId, x.CreatedAt });
            e.HasOne<OfficeAgentRun>().WithMany().HasForeignKey(x => x.Id).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<TradingWallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        });
        foreach (var entity in b.Model.GetEntityTypes().Where(x => x.ClrType.Name.StartsWith("AiPaper")))
        foreach (var property in entity.GetProperties()) property.SetColumnName(System.Text.RegularExpressions.Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        foreach (var entity in b.Model.GetEntityTypes().Where(x => x.ClrType.Name.StartsWith("Trading") || x.ClrType.Name.StartsWith("AiPaper")))
        foreach (var property in entity.GetProperties().Where(x => x.ClrType == typeof(decimal) || x.ClrType == typeof(decimal?)))
        { property.SetPrecision(28); property.SetScale(12); }
    }
}
