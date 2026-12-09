using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

public sealed class ParallelPaperRepository(AppDbContext db) : IParallelPaperRepository
{
    public Task<ParallelPaperExperiment?> FindAsync(int userId, CancellationToken ct) => db.Set<ParallelPaperExperiment>().AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, ct);
    public Task<int> OrderSlotsAsync(int userId, string day, CancellationToken ct) => db.Set<ParallelPaperOrderSlot>().CountAsync(x => x.UserId == userId && x.DayUtc == day, ct);
    public async Task CreateAsync(ParallelPaperExperiment experiment, IReadOnlyList<TradingAccount> accounts, IReadOnlyList<TradingObservation> observations, IReadOnlyList<AiPaperExtension> freezes, CancellationToken ct) {
        db.AddRange(accounts); db.AddRange(observations); db.AddRange(freezes); db.Add(experiment);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); throw new TradingConflictException("Experimento paralelo já criado ou conta alterada; recarregue sem duplicar o capital."); }
    }
}
