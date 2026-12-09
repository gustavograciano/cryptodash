using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

public sealed class AiPaperRepository(AppDbContext db, ISharedOfficeBudget? shared = null) : IAiPaperRepository, IAiPaperMandateReader
{
    public Task<AiPaperExtension?> ExtensionAsync(int userId, Guid walletId, CancellationToken ct) => db.Set<AiPaperExtension>().AsNoTracking()
        .SingleOrDefaultAsync(x => x.UserId == userId && x.WalletId == walletId, ct);
    public async Task ExtendAsync(AiPaperExtension extension, TradingAccount account, CancellationToken ct) {
        db.Add(extension); await CommitAccountAsync(account, ct);
    }
    private async Task CommitAccountAsync(TradingAccount account, CancellationToken ct) {
        account.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); throw new TradingConflictException("Carteira ou extensão alterada; recarregue sem reiniciar saldos."); }
    }
    public async Task<AiPaperAiCosts> CostsAsync(int userId, Guid walletId, long fromTime, long until, CancellationToken ct) {
        if (shared is not null) return await shared.CostsAsync(userId, walletId, fromTime, until, ct);
        // All paid attempts count, including rejected answers and failures. No UI page limit.
        var rows = await (from call in db.Set<OfficeAgentCall>().AsNoTracking()
            join run in db.Set<OfficeAgentRun>().AsNoTracking() on call.RunId equals run.Id
            where call.UserId == userId && run.UserId == userId && run.WalletId == walletId && call.CreatedAt >= fromTime && call.CreatedAt <= until
            select new { call.ActualMicros, call.ReservedMicros, call.State }).ToListAsync(ct);
        var unresolved = rows.Where(x => x.State is "Reserved" or "Sent" or "Unknown").ToArray();
        return new(rows.Sum(x => (decimal)x.ActualMicros) / 1000000m,
            unresolved.Sum(x => (decimal)Math.Max(0, x.ReservedMicros - x.ActualMicros)) / 1000000m, unresolved.Length);
    }
    public Task<OfficeAgentRun?> RunAsync(int userId, Guid walletId, Guid runId, CancellationToken ct) => db.Set<OfficeAgentRun>().AsNoTracking()
        .SingleOrDefaultAsync(r => r.UserId == userId && r.WalletId == walletId && r.Id == runId, ct);
    public Task<AiPaperScenario?> FindAsync(int userId, Guid walletId, CancellationToken ct) => FindAsync(userId, walletId, null, ct);
    public Task<AiPaperScenario?> FindAsync(int userId, Guid? walletId, string? key, CancellationToken ct) => db.Set<AiPaperScenario>().AsNoTracking()
        .SingleOrDefaultAsync(s => s.UserId == userId && (walletId == null || s.WalletId == walletId) && (key == null || s.IdempotencyKey == key), ct);
    public async Task CreateAsync(AiPaperScenario scenario, TradingAccount account, TradingObservation observation, CancellationToken ct) {
        db.Add(account); db.Add(observation);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); throw new TradingConflictException("Cenário já criado ou conta alterada; recarregue a página."); }
    }
    public async Task<IReadOnlyList<AiPaperIntent>> IntentsAsync(int userId, Guid walletId, CancellationToken ct) => await db.Set<AiPaperIntent>().AsNoTracking()
        .Where(x => x.UserId == userId && x.WalletId == walletId).OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct);
    public Task<AiPaperIntent?> IntentAsync(Guid runId, CancellationToken ct) => db.Set<AiPaperIntent>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == runId, ct);
    public async Task<IReadOnlyList<OfficeAgentRun>> PendingRunsAsync(int userId, CancellationToken ct) => await db.Set<OfficeAgentRun>().AsNoTracking()
        .Where(r => r.UserId == userId && r.CompletedAt != null && db.Set<AiPaperScenario>().Any(s => s.UserId == userId && s.WalletId == r.WalletId)
            && !db.Set<AiPaperIntent>().Any(i => i.Id == r.Id)).OrderBy(r => r.CreatedAt).Take(16).ToListAsync(ct);
    public async Task CommitAsync(AiPaperIntent intent, TradingAccount account, CancellationToken ct) {
        if (ParallelPaperPolicy.AgentFor(account.AiScenario) is not null && account.Wallets.SelectMany(w => w.Decisions)
            .Where(d => d.Id == intent.DecisionId).SelectMany(d => d.Orders).Any(o => o.Kind == "AiMarket")) {
            var day = OfficeAgentPolicy.Day(intent.CreatedAt);
            var used = await db.Set<ParallelPaperOrderSlot>().Where(x => x.UserId == intent.UserId && x.DayUtc == day).Select(x => x.Slot).ToListAsync(ct);
            var slots = Enumerable.Range(0, ParallelPaperPolicy.MaxIntentsPerDay).Except(used).ToArray();
            if (slots.Length == 0) throw new TradingConflictException("Teto conjunto de intenções alcançado; releia para registrar espera.");
            db.Add(new ParallelPaperOrderSlot { UserId = intent.UserId, DayUtc = day, Slot = slots[0], IntentId = intent.Id });
        }
        db.Add(intent); account.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); throw new TradingConflictException("Proposta já aplicada ou conta alterada; nova leitura necessária."); }
    }
}
