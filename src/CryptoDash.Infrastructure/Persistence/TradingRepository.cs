using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

public sealed class TradingRepository(AppDbContext db, TimeProvider? clock = null) : ITradingRepository
{
    private IQueryable<TradingAccount> Accounts => db.Set<TradingAccount>()
        .Include(x => x.Paper).Include(x => x.Wallets).ThenInclude(x => x.Decisions).ThenInclude(x => x.Orders).ThenInclude(x => x.Fills)
        .AsSplitQuery();
    public async Task<IReadOnlyList<TradingAccount>> ListAsync(int userId, CancellationToken ct)
        => await db.Set<TradingAccount>().AsNoTracking().Include(x => x.Paper).Include(x => x.Wallets)
            // Only one decision per wallet, so a single bounded query avoids reading
            // balances and their latest decision on opposite sides of a worker commit.
            .ThenInclude(w => w.Decisions.OrderByDescending(d => d.OpenTime).Take(1)).AsSingleQuery()
            .Where(x => x.UserId == userId).OrderBy(x => x.Id).Take(20).ToListAsync(ct);
    public async Task<TradingAccount?> GetAsync(int userId, Guid accountId, CancellationToken ct)
    {
        if (await db.Set<TradingAccount>().AnyAsync(x => x.UserId == userId && x.Id == accountId && x.Environment == "Paper", ct))
            return await new PaperRepository(db, clock ?? TimeProvider.System).LoadAsync(accountId, ct);
        return await Accounts.SingleOrDefaultAsync(x => x.UserId == userId && x.Id == accountId, ct);
    }
    public async Task<TradingAccount?> FindWalletAsync(int userId, Guid walletId, CancellationToken ct)
    {
        var id = await db.Set<TradingAccount>().Where(x => x.UserId == userId && x.Wallets.Any(w => w.Id == walletId)).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        return id is { } accountId ? await GetAsync(userId, accountId, ct) : null;
    }
    public Task<TradingDataset?> DatasetAsync(string id, CancellationToken ct)
        => db.Set<TradingDataset>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
    public async Task AddDatasetAsync(TradingDataset dataset, CancellationToken ct)
    {
        db.Add(dataset);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            db.Entry(dataset).State = EntityState.Detached;
            if (!await db.Set<TradingDataset>().AnyAsync(x => x.Id == dataset.Id, ct)) throw;
        }
    }
    public async Task AddAccountAsync(TradingAccount account, CancellationToken ct)
    { db.Add(account); await db.SaveChangesAsync(ct); }
    public async Task SaveAsync(TradingAccount account, CancellationToken ct)
    {
        account.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            throw new TradingConflictException("A conta mudou durante a operação. Recarregue antes de repetir.");
        }
        // One SaveChanges is one database transaction: intent, reservation, fills,
        // ledger deltas, decision, cursor and account pause share the same commit.
    }
}
