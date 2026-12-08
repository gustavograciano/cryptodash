using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.Persistence;

public sealed class OfficeLearningStore(AppDbContext db, OfficeAgentClock clock) : IOfficeLearning
{
    private const long Hour = 3600000;
    public Task<IReadOnlyList<OfficeMemory>> ReadAsync(int userId, string? agentId, CancellationToken ct) => ReadCoreAsync(userId, agentId, null, ct);
    public Task<IReadOnlyList<OfficeMemory>> ReadWalletAsync(int userId, Guid walletId, CancellationToken ct) => ReadCoreAsync(userId, null, walletId, ct);
    private async Task<IReadOnlyList<OfficeMemory>> ReadCoreAsync(int userId, string? agentId, Guid? walletId, CancellationToken ct)
    {
        var query = db.Set<OfficeLearningNote>().AsNoTracking().Where(x => x.UserId == userId);
        if (walletId is not null) query = query.Where(x => x.WalletId == walletId);
        if (agentId is not null) query = query.Where(x => x.AgentId == agentId);
        var rows = await query.OrderByDescending(x => x.CreatedAt).Take(agentId is null ? 128 : 32).ToListAsync(ct);
        var reviewed = await query.Where(x => x.State == "Reviewed" || x.State == "InsufficientData")
            .OrderByDescending(x => x.CreatedAt).Take(agentId is null ? 64 : 8).ToListAsync(ct);
        // Preserve a mix of recent and reviewed cases, never claim these correlated cases are independent.
        return reviewed.Concat(rows).DistinctBy(x => x.Id).GroupBy(x => x.AgentId)
            .SelectMany(g => g.Where(x => x.State == "Reviewed" || x.State == "InsufficientData").Take(2)
                .Concat(g.OrderByDescending(x => x.CreatedAt).Take(2)).DistinctBy(x => x.Id).Take(3))
            .Select(x => new OfficeMemory(x.Id, x.WalletId, x.AgentId, x.CreatedAt, x.Environment, x.Symbol, x.StrategyVersion,
                JsonSerializer.Deserialize<OfficeAnalysis>(x.AnalysisJson)!, x.State, x.MarketReturnPct, x.DirectionMatched,
                x.AnchorCloseTime, x.ReviewedAt, x.ReviewNote)).ToList();
    }
    public async Task SyncAsync(int userId, CancellationToken ct)
    {
        // Crash recovery: completed transcripts are the source journal. Atomic insert, unique per run/agent.
        var cutoff = clock.Now - 90L * 24 * Hour;
        var candidates = db.Set<OfficeAgentRun>().AsNoTracking().Where(x => x.UserId == userId && (x.State == "Completed" || x.State == "NeedsReview") && x.CreatedAt >= cutoff &&
            x.ContextJson.Contains("\"analysisProtocol\":\"analysis-v1\"")).OrderByDescending(x => x.CreatedAt).Take(128);
        var runs = await candidates.Where(x => !db.Set<OfficeLearningNote>().Any(n => n.RunId == x.Id)).Take(8).ToListAsync(ct);
        foreach (var run in runs) {
            using var context = JsonDocument.Parse(run.ContextJson); var root = context.RootElement;
            var dataset = root.GetProperty("learningDataset");
            foreach (var group in OfficeAgentService.Turns(run).Where(t => t.Source == "Anthropic" && t.Analysis is not null).GroupBy(t => t.AgentId)) {
                var turn = group.Last(); var env = root.GetProperty("environment").GetString()!;
                var ownContext = OfficeAgentService.CallContext(run.ContextJson, turn.AgentId, turn.RecipientId, false, turn.CreatedAt,
                    OfficeAgentService.Turns(run).Where(t => t.Sequence < turn.Sequence).ToArray());
                if (!OfficeLearningPolicy.Valid(turn.Analysis, ownContext)) continue;
                var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{run.Id:N}/{turn.AgentId}")).AsSpan(0, 16));
                db.Add(new OfficeLearningNote { Id = id, RunId = run.Id, UserId = userId, WalletId = run.WalletId, AgentId = turn.AgentId,
                    CreatedAt = turn.CreatedAt, Environment = env, DatasetId = dataset.GetProperty("Id").GetString()!,
                    Symbol = dataset.GetProperty("Symbol").GetString()!, StrategyVersion = root.GetProperty("wallet").GetProperty("StrategyVersion").GetString()!,
                    AnalysisJson = JsonSerializer.Serialize(turn.Analysis), State = env == "Paper" ? "Pending" : "ReplayNotScored",
                    ReviewNote = env == "Paper" ? "Aguardando o primeiro fechamento futuro e mais vinte e quatro candles horários completos." :
                        "Replay com notícias atuais não é avaliação prospectiva; este caso não recebe pontuação." });
            }
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) {
                foreach (var entry in db.ChangeTracker.Entries<OfficeLearningNote>().Where(e => e.State == EntityState.Added).ToList()) entry.State = EntityState.Detached;
                if (!await db.Set<OfficeLearningNote>().AnyAsync(x => x.RunId == run.Id, ct)) throw;
            }
        }
        var pending = await db.Set<OfficeLearningNote>().Where(x => x.UserId == userId && x.State == "Pending")
            .OrderBy(x => x.CreatedAt).Take(128).ToListAsync(ct);
        foreach (var note in pending) {
            var candles = await db.Set<TradingCandle>().AsNoTracking().Where(c => c.DatasetId == note.DatasetId &&
                c.OpenTime >= note.CreatedAt - Hour &&
                c.CloseTime > note.CreatedAt && c.CloseTime <= clock.Now && c.CloseTime <= note.CreatedAt + 26 * Hour)
                .OrderBy(c => c.OpenTime).Take(25).Select(c => new Candle(c.OpenTime, c.CloseTime, c.Open, c.High, c.Low, c.Close, c.Volume)).ToListAsync(ct);
            Review(note, candles, clock.Now);
            if (note.State == "Reviewed") {
                var firstClose = candles[0].CloseTime; var lastClose = candles[^1].CloseTime;
                var endpoints = await db.Set<TradingDecision>().AsNoTracking().Where(d => d.WalletId == note.WalletId &&
                    d.OpenTime >= note.CreatedAt - Hour && d.OpenTime <= note.CreatedAt + 26 * Hour &&
                    (d.CloseTime == firstClose || d.CloseTime == lastClose))
                    .OrderBy(d => d.CloseTime).Select(d => new { d.CloseTime, d.Equity }).ToListAsync(ct);
                if (endpoints.Count == 2 && endpoints[0].Equity > 0) {
                    var walletReturn = decimal.Round((endpoints[1].Equity / endpoints[0].Equity - 1) * 100, 6);
                    note.ReviewNote += $" Variação de equity da carteira virtual na mesma janela: {walletReturn.ToString("F4", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}%. Não é retorno atribuível ao agente.";
                }
            }
        }
        await db.SaveChangesAsync(ct);
        // Bounded working memory. Full source transcripts remain immutable in office_agent_runs.
        foreach (var agent in OfficeAgentService.Roster.Where(x => x.Ai)) {
            var wallets = await db.Set<OfficeLearningNote>().Where(x => x.UserId == userId && x.AgentId == agent.Id).Select(x => x.WalletId).Distinct().ToListAsync(ct);
            foreach (var wallet in wallets) {
                var obsolete = await db.Set<OfficeLearningNote>().Where(x => x.UserId == userId && x.AgentId == agent.Id && x.WalletId == wallet)
                    .OrderByDescending(x => x.CreatedAt).Skip(256).Select(x => x.Id).ToListAsync(ct);
                if (obsolete.Count > 0) await db.Set<OfficeLearningNote>().Where(x => obsolete.Contains(x.Id)).ExecuteDeleteAsync(ct);
            }
        }
    }
    public static void Review(OfficeLearningNote note, IReadOnlyList<Candle> candles, long now)
    {
        if (note.State != "Pending" || note.Environment != "Paper") return;
        var complete = candles.Count == 25 && candles[0].CloseTime > note.CreatedAt && candles[0].CloseTime - note.CreatedAt <= Hour &&
            candles[^1].CloseTime <= now && candles.All(c => c.Close > 0 && c.CloseTime - c.OpenTime == Hour - 1) &&
            candles.Zip(candles.Skip(1)).All(pair => pair.Second.OpenTime - pair.First.OpenTime == Hour);
        if (!complete) {
            if (now - note.CreatedAt > 72 * Hour) { note.State = "InsufficientData"; note.ReviewedAt = now; note.ReviewNote = "Janela futura incompleta; nenhuma conclusão ou acerto atribuído."; }
            return;
        }
        var analysis = JsonSerializer.Deserialize<OfficeAnalysis>(note.AnalysisJson)!;
        note.AnchorCloseTime = candles[0].CloseTime; note.ReviewedAt = now;
        note.MarketReturnPct = decimal.Round((candles[^1].Close / candles[0].Close - 1) * 100, 6);
        note.DirectionMatched = analysis.Direction == "Uncertain" || note.MarketReturnPct == 0 ? null :
            analysis.Direction == "Up" ? note.MarketReturnPct > 0 : note.MarketReturnPct < 0;
        note.State = "Reviewed";
        note.ReviewNote = note.DirectionMatched is null ? "Sem hipótese direcional avaliável. Movimento observado não prova causalidade da notícia ou lucro da IA." :
            note.DirectionMatched == true ? "Direção compatível com a hipótese. Caso isolado e correlacionado; não prova causalidade, competência ou lucro da IA." :
                "Direção incompatível com a hipótese. Rever a interpretação antes de reutilizar; não alterar automaticamente estratégia ou limites.";
    }
}
