using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

public sealed class SpotTestnetRepository(AppDbContext db) : ISpotTestnetRepository
{
    public Task<SpotTestnetSession?> LoadAsync(int userId, CancellationToken ct) => db.Set<SpotTestnetSession>()
        .Include(s => s.Orders).ThenInclude(o => o.Trades).AsSplitQuery().SingleOrDefaultAsync(s => s.UserId == userId, ct);
    public async Task AddAsync(SpotTestnetSession session, CancellationToken ct)
    {
        db.Add(session);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); throw new TradingConflictException("Sessão Testnet alterada simultaneamente; recarregue."); }
    }
    public async Task SaveAsync(SpotTestnetSession session, CancellationToken ct)
    {
        session.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); throw new TradingConflictException("Conflito Testnet: descarte a cópia antiga e consulte o estado persistido."); }
    }
}
