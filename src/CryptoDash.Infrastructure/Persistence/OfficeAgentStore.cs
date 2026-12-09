using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

public sealed class OfficeAgentStore(AppDbContext db, ISharedOfficeBudget? shared = null) : IOfficeAgentStore
{
    public async Task<OfficeAgentBudget> BudgetAsync(string day, CancellationToken ct)
        => shared is not null ? await shared.BudgetAsync(day, ct) : await db.Set<OfficeAgentBudget>().AsNoTracking().SingleOrDefaultAsync(x => x.DayUtc == day, ct) ?? new() { DayUtc = day };
    public async Task<IReadOnlyList<OfficeAgentCall>> CallsAsync(int userId, string day, CancellationToken ct)
        => await db.Set<OfficeAgentCall>().AsNoTracking().Where(x => x.UserId == userId && x.DayUtc == day).OrderBy(x => x.CreatedAt).Take(500).ToListAsync(ct);
    public async Task<IReadOnlyList<OfficeAgentRun>> RunsAsync(int userId, Guid? walletId, CancellationToken ct)
        => await db.Set<OfficeAgentRun>().AsNoTracking().Where(x => x.UserId == userId && (walletId == null || x.WalletId == walletId))
            .OrderByDescending(x => x.CreatedAt).Take(6).ToListAsync(ct);
    public async Task<OfficeAgentRun> GetOrCreateAsync(OfficeAgentRun run, CancellationToken ct)
    {
        var found = await db.Set<OfficeAgentRun>().AsNoTracking().SingleOrDefaultAsync(x => x.UserId == run.UserId && x.Fingerprint == run.Fingerprint, ct);
        if (found is not null) return found;
        var start = DateTimeOffset.FromUnixTimeMilliseconds(run.CreatedAt).UtcDateTime.Date;
        var day = new DateTimeOffset(start, TimeSpan.Zero).ToUnixTimeMilliseconds();
        if (await db.Set<OfficeAgentRun>().CountAsync(x => x.UserId == run.UserId && x.CreatedAt >= day, ct) >= 48)
            throw new TradingValidationException("Limite de 48 reuniões por dia UTC alcançado.");
        db.Add(run);
        try { await db.SaveChangesAsync(ct); return run; }
        catch (DbUpdateException) {
            db.Entry(run).State = EntityState.Detached;
            var concurrent = await db.Set<OfficeAgentRun>().AsNoTracking().SingleOrDefaultAsync(x => x.UserId == run.UserId && x.Fingerprint == run.Fingerprint, ct);
            if (concurrent is not null) return concurrent;
            throw;
        }
    }
    public async Task<OfficeAgentRun?> ClaimAsync(int ownerUserId, long now, CancellationToken ct)
    {
        // A dead worker's possible in-flight calls keep their reservations forever.
        // Expired meetings are interrupted, never retried or regenerated after restart.
        var expiredVersion = Guid.NewGuid();
        await db.Set<OfficeAgentRun>().Where(x => x.State == "Running" && x.LeaseUntil < now)
            .ExecuteUpdateAsync(x => x.SetProperty(r => r.State, "Interrupted").SetProperty(r => r.ActiveAgentId, (string?)null)
                .SetProperty(r => r.CompletedAt, now).SetProperty(r => r.ExecutionGate, "Interrupted").SetProperty(r => r.Version, expiredVersion), ct);
        var interrupted = db.Set<OfficeAgentRun>().Where(x => x.State == "Interrupted").Select(x => x.Id);
        await db.Set<OfficeAgentCall>().Where(x => interrupted.Contains(x.RunId) && (x.State == "Sent" || x.State == "Reserved"))
            .ExecuteUpdateAsync(x => x.SetProperty(c => c.State, "Unknown"), ct);
        var queued = await db.Set<OfficeAgentRun>().AsNoTracking().Where(x => x.UserId == ownerUserId && x.State == "Queued").OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (queued is null) return null;
        var claimed = await db.Set<OfficeAgentRun>().Where(x => x.Id == queued.Id && x.State == "Queued")
            .ExecuteUpdateAsync(x => x.SetProperty(r => r.State, "Running").SetProperty(r => r.LeaseUntil, now + 120000), ct);
        if (claimed == 0) return null;
        foreach (var entry in db.ChangeTracker.Entries<OfficeAgentRun>().Where(x => x.Entity.Id == queued.Id).ToList()) entry.State = EntityState.Detached;
        return await db.Set<OfficeAgentRun>().SingleAsync(x => x.Id == queued.Id, ct);
    }
    public async Task SaveAsync(OfficeAgentRun run, CancellationToken ct)
    {
        if (db.Entry(run).State == EntityState.Detached) db.Update(run);
        run.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
    }
    public async Task<OfficeAgentCall?> ReserveAsync(OfficeAgentRun run, int sequence, string agentId, long now, long limit, CancellationToken ct)
    {
        var day = OfficeAgentPolicy.Day(now);
        // Avoid starting a billable request across the UTC daily boundary.
        if (DateTimeOffset.FromUnixTimeMilliseconds(now).TimeOfDay > TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1)) return null;
        if (shared is not null) {
            var reservation = new OfficeAgentCall { RunId = run.Id, UserId = run.UserId, Sequence = sequence, AgentId = agentId, DayUtc = day,
                CreatedAt = now, ReservedMicros = OfficeAgentPolicy.MaxCallMicros };
            if (!await shared.ReserveAsync(reservation, run.WalletId, limit, ct)) return null;
            db.Add(reservation);
            try { await db.SaveChangesAsync(ct); return reservation; }
            catch { db.Entry(reservation).State = EntityState.Detached; await shared.UnknownAsync(reservation.Id, CancellationToken.None); throw; }
        }
        if (!await db.Set<OfficeAgentBudget>().AnyAsync(x => x.DayUtc == day, ct)) {
            var budget = new OfficeAgentBudget { DayUtc = day }; db.Add(budget);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { db.Entry(budget).State = EntityState.Detached; if (!await db.Set<OfficeAgentBudget>().AnyAsync(x => x.DayUtc == day, ct)) throw; }
            db.Entry(budget).State = EntityState.Detached;
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var amount = OfficeAgentPolicy.MaxCallMicros;
        var changed = await db.Set<OfficeAgentBudget>().Where(x => x.DayUtc == day && !x.Halted && x.SpentMicros + x.ReservedMicros + amount <= limit)
            .ExecuteUpdateAsync(x => x.SetProperty(b => b.ReservedMicros, b => b.ReservedMicros + amount), ct);
        if (changed == 0) return null;
        var call = new OfficeAgentCall { RunId = run.Id, UserId = run.UserId, Sequence = sequence, AgentId = agentId, DayUtc = day, CreatedAt = now, ReservedMicros = amount };
        db.Add(call);
        try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return call; }
        catch { db.Entry(call).State = EntityState.Detached; throw; }
    }
    public async Task SentAsync(OfficeAgentCall call, CancellationToken ct) { if (shared is not null) await shared.SentAsync(call.Id, ct); call.State = "Sent"; await db.SaveChangesAsync(ct); }
    public async Task SettleAsync(OfficeAgentCall call, OfficeAgentCompletion result, CancellationToken ct)
    {
        if (result.InputTokens < 0 || result.OutputTokens < 0) throw new TradingValidationException("Uso negativo de tokens recusado.");
        var cost = OfficeAgentPolicy.Cost(result.InputTokens, result.OutputTokens);
        var violation = result.InputTokens > OfficeAgentPolicy.MaxInputTokens || result.OutputTokens > OfficeAgentPolicy.MaxOutputTokens || cost > call.ReservedMicros;
        if (shared is not null) await shared.SettleAsync(call, cost, violation ? "BudgetReview" : result.Valid ? "Succeeded" : "Rejected", violation, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Only a currently Sent call can settle once; no double release on replay.
        var settled = await db.Set<OfficeAgentCall>().Where(x => x.Id == call.Id && x.State == "Sent")
            .ExecuteUpdateAsync(x => x.SetProperty(c => c.State, violation ? "BudgetReview" : result.Valid ? "Succeeded" : "Rejected")
                .SetProperty(c => c.ActualMicros, cost).SetProperty(c => c.InputTokens, result.InputTokens).SetProperty(c => c.OutputTokens, result.OutputTokens)
                .SetProperty(c => c.ProviderRequestId, result.RequestId), ct);
        if (settled == 1 && shared is null) await db.Set<OfficeAgentBudget>().Where(x => x.DayUtc == call.DayUtc)
            .ExecuteUpdateAsync(x => x.SetProperty(b => b.ReservedMicros, b => b.ReservedMicros - call.ReservedMicros)
                .SetProperty(b => b.SpentMicros, b => b.SpentMicros + cost).SetProperty(b => b.Halted, b => b.Halted || violation), ct);
        await transaction.CommitAsync(ct); db.Entry(call).State = EntityState.Detached;
        if (violation) throw new TradingValidationException("Uso da API excedeu o envelope de preço/contexto; orçamento bloqueado para revisão.");
    }
    public async Task UnknownAsync(OfficeAgentCall call, CancellationToken ct)
    {
        if (shared is not null) await shared.UnknownAsync(call.Id, ct);
        await db.Set<OfficeAgentCall>().Where(x => x.Id == call.Id && (x.State == "Sent" || x.State == "Reserved"))
            .ExecuteUpdateAsync(x => x.SetProperty(c => c.State, "Unknown"), ct);
        db.Entry(call).State = EntityState.Detached;
    }
}
