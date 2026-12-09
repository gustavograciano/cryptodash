using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

public sealed class PaperRepository(AppDbContext db, TimeProvider clock) : IPaperRepository
{
    public Task<IReadOnlyList<Guid>> AccountIdsAsync(CancellationToken ct) => AccountIdsForDatasetAsync(PaperData.DatasetId, ct);
    public async Task<IReadOnlyList<Guid>> AccountIdsForDatasetAsync(string datasetId, CancellationToken ct) => await db.Set<TradingAccount>()
        .Where(a => a.Environment == "Paper" && a.Paper != null && a.Paper.Enabled && a.Wallets.All(w => w.DatasetId == datasetId))
        .OrderBy(a => a.Id).Select(a => a.Id).ToListAsync(ct);

    public async Task<TradingAccount?> LoadAsync(Guid id, CancellationToken ct)
    {
        var account = await db.Set<TradingAccount>().Include(a => a.Paper).Include(a => a.AiScenario).Include(a => a.Wallets)
            .SingleOrDefaultAsync(a => a.Id == id && a.Environment == "Paper", ct);
        if (account is null) return null;
        var wallets = account.Wallets.Select(w => w.Id).ToArray();
        var positions = account.Wallets.Where(w => w.PositionDecisionId != null).Select(w => w.PositionDecisionId!.Value).ToArray();
        var cutoff = clock.GetUtcNow().AddDays(-2).ToUnixTimeMilliseconds();
        // Bounded strategy/risk working set. Include old position/pending parents and any
        // old parent receiving a fill today. Entire historical decisions are not polled.
        await db.Set<TradingDecision>().Where(d => wallets.Contains(d.WalletId) &&
            (d.OpenTime >= cutoff || positions.Contains(d.Id) || d.Orders.Any(o => o.Status == "Pending" || o.Fills.Any(f => f.Time >= cutoff))))
            .Include(d => d.Orders).ThenInclude(o => o.Fills).AsSplitQuery().LoadAsync(ct);
        foreach (var w in account.Wallets)
        {
            w.Decisions = w.Decisions.OrderBy(d => d.OpenTime).ToList();
            foreach (var d in w.Decisions) d.Orders = d.Orders.OrderBy(o => o.EligibleOpenTime).ToList();
        }
        return account;
    }

    public async Task<IReadOnlyList<Candle>> WindowAsync(string datasetId, long untilOpenTime, int take, CancellationToken ct)
        => (await db.Set<TradingCandle>().AsNoTracking().Where(c => c.DatasetId == datasetId && c.OpenTime <= untilOpenTime)
            .OrderByDescending(c => c.OpenTime).Take(Math.Clamp(take, 1, 300)).Select(c => new Candle(c.OpenTime, c.CloseTime, c.Open, c.High, c.Low, c.Close, c.Volume))
            .ToListAsync(ct)).OrderBy(c => c.OpenTime).ToList();
    public async Task<IReadOnlyList<Candle>> RangeAsync(string datasetId, long fromOpenTime, long untilOpenTime, CancellationToken ct)
        => await db.Set<TradingCandle>().AsNoTracking().Where(c => c.DatasetId == datasetId && c.OpenTime >= fromOpenTime && c.OpenTime <= untilOpenTime)
            .OrderBy(c => c.OpenTime).Take(256).Select(c => new Candle(c.OpenTime, c.CloseTime, c.Open, c.High, c.Low, c.Close, c.Volume)).ToListAsync(ct);

    public async Task StoreCandlesAsync(string datasetId, IReadOnlyList<Candle> candles, string source, DateTimeOffset now, CancellationToken ct)
    {
        if (candles.Count == 0) return;
        var times = candles.Select(c => c.OpenTime).ToArray();
        var existing = await db.Set<TradingCandle>().Where(c => c.DatasetId == datasetId && times.Contains(c.OpenTime)).ToDictionaryAsync(c => c.OpenTime, ct);
        foreach (var c in candles)
        {
            TradingEngine.ValidateCandle(c);
            if (existing.TryGetValue(c.OpenTime, out var old))
            {
                if (new Candle(old.OpenTime, old.CloseTime, old.Open, old.High, old.Low, old.Close, old.Volume) != c)
                    throw new TradingValidationException($"Conflito entre fontes para o candle UTC {c.OpenTime}. Histórico não foi sobrescrito.");
                continue;
            }
            var row = new TradingCandle { DatasetId = datasetId, OpenTime = c.OpenTime, CloseTime = c.CloseTime,
                Open = c.Open, High = c.High, Low = c.Low, Close = c.Close, Volume = c.Volume, Source = source, RecordedAt = now };
            db.Add(row); existing.Add(c.OpenTime, row);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task StageObservationAsync(PaperMarketEvent e, CancellationToken ct)
    {
        if (db.Set<TradingObservation>().Local.Any(x => x.Id == e.Key) || await db.Set<TradingObservation>().AnyAsync(x => x.Id == e.Key, ct)) return;
        db.Add(new TradingObservation { Id = e.Key, EventTime = e.EventTime, OpenTime = e.Candle.OpenTime,
            ReceivedAt = e.ReceivedAt, Price = e.Candle.Close, RawPayload = e.RawPayload });
        // Deliberately no SaveChanges: evidence and its economic mutation commit with the
        // account compare-and-swap. Saving here would break pause/execution atomicity.
    }
    public Task<TradingObservation?> ObservationAsync(string id, CancellationToken ct)
        => db.Set<TradingObservation>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);

    public async Task<IReadOnlyList<WalletLedgerTotals>> LedgerAsync(Guid accountId, CancellationToken ct)
    {
        var wallets = await db.Set<TradingWallet>().Where(w => w.AccountId == accountId).Select(w => w.Id).ToArrayAsync(ct);
        var rows = await (from fill in db.Set<TradingFill>().AsNoTracking()
            join order in db.Set<TradingOrder>() on fill.OrderId equals order.Id
            join decision in db.Set<TradingDecision>() on order.DecisionId equals decision.Id
            where wallets.Contains(decision.WalletId)
            select new { decision.WalletId, fill.CashDelta, fill.AssetDelta, fill.Commission, fill.RealizedPnl }).ToListAsync(ct);
        // Only small ledger projections are materialized, preserving exact decimals on
        // SQLite; PostgreSQL and SQLite use the same reconciliation arithmetic.
        return wallets.Select(id => new WalletLedgerTotals(id, rows.Where(r => r.WalletId == id).Sum(r => r.CashDelta),
            rows.Where(r => r.WalletId == id).Sum(r => r.AssetDelta), rows.Where(r => r.WalletId == id).Sum(r => r.Commission),
            rows.Where(r => r.WalletId == id).Sum(r => r.RealizedPnl))).ToList();
    }
}
