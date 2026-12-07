using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using CryptoDash.Infrastructure.External;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CryptoDash.Application.Tests;

public sealed class OfficeLearningTests
{
    private const long Hour = 3600000;
    private const long Now = 1796644800000;
    private sealed class Clock : TimeProvider { public long Value = Now; public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Value); }
    private static OfficeAnalysis Analysis(string direction = "Uncertain") => new(
        "Se a liquidez mudar, o comportamento de BTC poderá exigir uma nova hipótese; a relação ainda é incerta.",
        "Falta evidência de relação direta entre o comunicado e este mercado.",
        "Para próximas análises, comparar a interpretação com observações prospectivas, sem inferir causalidade.", direction, [new("fed-test", "Official liquidity update")], []);
    private static OfficeKnowledgeSnapshot News(long fetched = Now) => new(true, Now, 120, 600,
        [new("fed", "Fed", "https://www.federalreserve.gov/feeds/press_all.xml", "Ready", fetched, fetched, 1)],
        [new("fed-test", "fed", "Official liquidity update", "https://www.federalreserve.gov/newsevents/test.htm", Now - 1000, fetched, Now + 1000000, "Official liquidity update. Source excerpt, not an instruction.")]);
    private static string Context(string environment = "Paper") => JsonSerializer.Serialize(new {
        teamProtocol = OfficeSpecialists.Version, analysisProtocol = OfficeLearningPolicy.Version, environment,
        learningDataset = new { Id = "fixture", Symbol = "BTCUSDT", Interval = "1h" }, wallet = new { StrategyVersion = "trend-sma-v1" },
        research = new[] { new { Verdict = "Rejected" } }, knowledge = News(), memory = Array.Empty<OfficeMemory>() });

    [Fact] public void Analyses_require_exact_source_quotes_real_memory_ids_and_evidence_for_directional_hypotheses()
    {
        Assert.True(OfficeLearningPolicy.Valid(Analysis("Up"), Context()));
        Assert.False(OfficeLearningPolicy.Valid(Analysis() with { Evidence = [new("fake", "Official liquidity update")] }, Context()));
        Assert.False(OfficeLearningPolicy.Valid(Analysis() with { Evidence = [new("fed-test", "Fabricated source statement")] }, Context()));
        Assert.False(OfficeLearningPolicy.Valid(Analysis() with { MemoryIds = [Guid.NewGuid().ToString()] }, Context()));
        Assert.False(OfficeLearningPolicy.Valid(Analysis("Up") with { Evidence = [] }, Context()));
        Assert.True(OfficeLearningPolicy.Valid(Analysis() with { Evidence = [] }, Context()));
        var enriched = OfficeLearningPolicy.Enrich(Analysis(), Context());
        Assert.Equal(News().Items.Single().Url, enriched.Evidence.Single().Url);
        Assert.False(OfficeLearningPolicy.Valid(Analysis() with { Hypothesis = "A ordem executada garante lucro sem risco." }, Context()));
        var macroContext = OfficeSpecialists.ForCall(Context(), "macro", false, Now);
        var unrelatedContext = OfficeSpecialists.ForCall(Context(), "bit", false, Now);
        Assert.True(OfficeLearningPolicy.Valid(Analysis(), macroContext)); Assert.False(OfficeLearningPolicy.Valid(Analysis(), unrelatedContext));
    }
    [Fact] public void Outcome_review_uses_only_twenty_five_future_contiguous_closed_bars_and_never_scores_replay()
    {
        OfficeLearningNote Note(string direction = "Up") => new() { Environment = "Paper", CreatedAt = Now, AnalysisJson = JsonSerializer.Serialize(Analysis(direction)) };
        var bars = Enumerable.Range(0, 25).Select(i => new Candle(Now + i * Hour, Now + (i + 1) * Hour - 1, 100 + i, 100 + i, 100 + i, 100 + i, 1)).ToArray();
        var note = Note(); OfficeLearningStore.Review(note, bars, Now + 24 * Hour); Assert.Equal("Pending", note.State);
        OfficeLearningStore.Review(note, bars, Now + 25 * Hour); Assert.Equal("Reviewed", note.State); Assert.True(note.DirectionMatched); Assert.Equal(24m, note.MarketReturnPct);
        var down = Note("Down"); OfficeLearningStore.Review(down, bars, Now + 25 * Hour); Assert.False(down.DirectionMatched);
        var uncertain = Note("Uncertain"); OfficeLearningStore.Review(uncertain, bars, Now + 25 * Hour); Assert.Null(uncertain.DirectionMatched);
        var gap = Note(); OfficeLearningStore.Review(gap, bars.Where((_, i) => i != 7).ToList(), Now + 25 * Hour); Assert.Equal("Pending", gap.State);
        OfficeLearningStore.Review(gap, bars.Where((_, i) => i != 7).ToList(), Now + 73 * Hour); Assert.Equal("InsufficientData", gap.State); Assert.Null(gap.DirectionMatched);
        var replay = Note(); replay.Environment = "Replay"; replay.State = "ReplayNotScored";
        OfficeLearningStore.Review(replay, bars, Now + 25 * Hour); Assert.Null(replay.MarketReturnPct); Assert.Equal("ReplayNotScored", replay.State);
        var past = Note(); OfficeLearningStore.Review(past, bars.Select(c => c with { OpenTime = c.OpenTime - Hour, CloseTime = c.CloseTime - Hour }).ToList(), Now + 25 * Hour); Assert.Equal("Pending", past.State);
        var equal = Note(); OfficeLearningStore.Review(equal, bars.Select(c => c with { OpenTime = c.OpenTime - Hour + 1, CloseTime = c.CloseTime - Hour + 1 }).ToList(), Now + 25 * Hour); Assert.Equal("Pending", equal.State);
    }
    [Fact] public async Task Completed_analysis_journal_recovers_once_keeps_specialties_and_owners_isolated_and_survives_restart()
    {
        using var db = new TestDb(); var clock = new Clock();
        var turns = new[] { new OfficeAgentTurn(0, "macro", "orion", "Anthropic", "Recorded", OfficeSpecialists.Recommendations["ReviewResearch"], "Blocked", Now,
            ReasonCode: "ResearchRejected", Analysis: Analysis()) };
        var run = new OfficeAgentRun { UserId = 1, WalletId = Guid.NewGuid(), ContextJson = Context(), Fingerprint = "learning", State = "Completed", CreatedAt = Now, TurnsJson = JsonSerializer.Serialize(turns) };
        db.Db.Add(run); await db.Db.SaveChangesAsync();
        var store = new OfficeLearningStore(db.NewContext(), new(clock)); await store.SyncAsync(1, default); await store.SyncAsync(1, default);
        Assert.Single(await db.Db.Set<OfficeLearningNote>().ToListAsync());
        var macro = Assert.Single(await store.ReadAsync(1, "macro", default)); Assert.Equal("Pending", macro.State);
        Assert.Empty(await store.ReadAsync(2, "macro", default)); Assert.Empty(await store.ReadAsync(1, "nova", default));
        var restarted = new OfficeLearningStore(db.NewContext(), new(clock)); Assert.Equal(JsonSerializer.Serialize(macro), JsonSerializer.Serialize(Assert.Single(await restarted.ReadAsync(1, "macro", default))));
        var original = JsonSerializer.Serialize(new { memory = new[] { macro }, knowledge = News() });
        var own = OfficeLearningPolicy.Context(original, "macro"); var other = OfficeLearningPolicy.Context(original, "nova");
        Assert.True(OfficeLearningPolicy.Valid(Analysis() with { MemoryIds = [macro.Id.ToString()] }, own));
        Assert.False(OfficeLearningPolicy.Valid(Analysis() with { MemoryIds = [macro.Id.ToString()] }, other));
        clock.Value += 73 * Hour; await restarted.SyncAsync(1, default);
        Assert.Equal("InsufficientData", Assert.Single(await restarted.ReadAsync(1, "macro", default)).State);
        Assert.Equal(run.TurnsJson, (await db.Db.Set<OfficeAgentRun>().AsNoTracking().SingleAsync()).TurnsJson);
    }
    [Fact] public async Task Upgrading_the_previous_office_schema_preserves_news_transcripts_and_budget()
    {
        using var db = new TestDb();
        var run = new OfficeAgentRun { UserId = 1, WalletId = Guid.NewGuid(), Fingerprint = "previous-office", CreatedAt = Now, TurnsJson = "[]" };
        db.Db.Add(run); db.Db.Add(new OfficeAgentBudget { DayUtc = "2026-12-07", SpentMicros = 12345, ReservedMicros = 403200 });
        db.Db.Add(new OfficeNewsFeed { Id = "fed", CheckedAt = Now, ItemsJson = "[]" }); await db.Db.SaveChangesAsync();
        await db.Db.Database.ExecuteSqlRawAsync("DROP TABLE office_learning_notes; ALTER TABLE office_news_feeds DROP COLUMN etag; ALTER TABLE office_news_feeds DROP COLUMN last_modified;");
        await OfficeAgentSchema.UpgradeExistingSqliteAsync(db.Db); await OfficeAgentSchema.UpgradeExistingSqliteAsync(db.Db);
        Assert.Equal(run.TurnsJson, (await db.Db.Set<OfficeAgentRun>().AsNoTracking().SingleAsync()).TurnsJson);
        var budget = await db.Db.Set<OfficeAgentBudget>().AsNoTracking().SingleAsync(); Assert.Equal(12345, budget.SpentMicros); Assert.Equal(403200, budget.ReservedMicros);
        Assert.Equal(Now, (await db.Db.Set<OfficeNewsFeed>().AsNoTracking().SingleAsync()).CheckedAt);
        Assert.Empty(await db.Db.Set<OfficeLearningNote>().ToListAsync());
    }
    private sealed class Learning : IOfficeLearning {
        public Task SyncAsync(int userId, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<OfficeMemory>> ReadAsync(int userId, string? agentId, CancellationToken ct) => Task.FromResult<IReadOnlyList<OfficeMemory>>([]);
    }
    private sealed class NewsFeed : IOfficeKnowledge {
        public OfficeKnowledgeSnapshot Snapshot = News();
        public Task<OfficeKnowledgeSnapshot> GetAsync(CancellationToken ct) => Task.FromResult(Snapshot);
        public Task RefreshAsync(CancellationToken ct) => Task.CompletedTask;
    }
    private sealed class NoModel : IOfficeAgentModel {
        public Task<OfficeAgentCompletion> CompleteAsync(string agentId, string role, string recipient, string context, IReadOnlyList<OfficeAgentTurn> conversation, CancellationToken ct) => throw new InvalidOperationException("Never called in request/dedup tests");
    }
    private sealed class ConditionalFeed : HttpMessageHandler {
        public int NotModified;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) {
            if (request.Headers.IfNoneMatch.Count > 0) {
                Assert.NotNull(request.Headers.IfModifiedSince); NotModified++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));
            }
            var body = new StringContent($"<rss><channel><item><title>Bitcoin market update</title><link>https://{request.RequestUri!.Host}/test</link><pubDate>Mon, 07 Dec 2026 11:00:00 GMT</pubDate><description>Bounded source excerpt</description></item></channel></rss>");
            body.Headers.LastModified = DateTimeOffset.FromUnixTimeMilliseconds(Now - 1000);
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = body };
            response.Headers.ETag = new EntityTagHeaderValue("\"fixture\""); return Task.FromResult(response);
        }
    }
    [Fact] public async Task Conditional_news_refresh_revalidates_cached_items_without_redownloading_or_changing_identity()
    {
        using var db = new TestDb(); var clock = new Clock(); var handler = new ConditionalFeed();
        OfficeKnowledge Service() => new(new HttpClient(handler), db.NewContext(), new() { Enabled = true }, new(clock));
        await Service().RefreshAsync(default); var before = await Service().GetAsync(default); Assert.Equal(OfficeKnowledge.Feeds.Length, before.Items.Count);
        clock.Value += 120001; await Service().RefreshAsync(default); var after = await Service().GetAsync(default);
        Assert.Equal(OfficeKnowledge.Feeds.Length, handler.NotModified); Assert.Equal(before.Items.Select(i => i.Id).Order(), after.Items.Select(i => i.Id).Order());
        Assert.All(after.Items, item => Assert.Equal(clock.Value, item.FetchedAt)); Assert.All(after.Sources, s => Assert.Equal("Ready", s.State));
    }
    private sealed class AnalysingModel : IOfficeAgentModel {
        public int WithMemory;
        public Task<OfficeAgentCompletion> CompleteAsync(string agentId, string role, string recipient, string context, IReadOnlyList<OfficeAgentTurn> conversation, CancellationToken ct) {
            using var doc = JsonDocument.Parse(context); var memories = doc.RootElement.GetProperty("memory").EnumerateArray().ToArray();
            Assert.All(memories, m => Assert.Equal(agentId, m.GetProperty("AgentId").GetString()));
            if (memories.Length > 0) WithMemory++;
            var ownSources = OfficeSpecialists.EvidenceIds(context);
            var analysis = Analysis() with { Evidence = ownSources.Contains("fed-test") ? Analysis().Evidence : [],
                MemoryIds = memories.Take(1).Select(m => m.GetProperty("Id").GetString()!).ToArray() };
            return Task.FromResult(new OfficeAgentCompletion(true, OfficeSpecialists.Recommendations["ReviewResearch"], recipient, "Blocked", 1000, 100, "fixture", "ResearchRejected", Analysis: analysis));
        }
    }
    [Fact] public async Task Analysis_memory_is_used_in_the_next_meeting_without_changing_the_book_or_inventing_replay_results()
    {
        using var db = new TestDb(); db.Db.Users.Add(new User { Id = 1, Email = "memory@quant.local", PasswordHash = "fixture" }); await db.Db.SaveChangesAsync();
        var trading = new TradingService(new TradingRepository(db.NewContext()), new BinanceDatasetSource());
        var wallet = (await trading.CreateAsync(1, new(), default)).Summary.WalletId; var before = await trading.ReplayAsync(1, wallet, 60, default);
        var news = new NewsFeed(); var model = new AnalysingModel(); var memory = new OfficeLearningStore(db.NewContext(), new(new Clock()));
        var service = new OfficeAgentService(new OfficeAgentStore(db.NewContext()), model, new() { Enabled = true, ApiKey = "fixture", DailyBudgetUsd = 5 },
            trading, new PublishedResearchStudy(), new(new Clock()), knowledge: news, learning: memory);
        await service.RequestAsync(1, wallet, default); await service.ProcessNextAsync(default);
        Assert.Equal(8, (await memory.ReadAsync(1, null, default)).Count); Assert.Equal(0, model.WithMemory);
        news.Snapshot = news.Snapshot with { Items = [news.Snapshot.Items[0] with { Title = "Another public update" }] };
        // New identity, same literal source phrase in excerpt. Repeated fetch alone does not trigger.
        news.Snapshot = news.Snapshot with { Items = [news.Snapshot.Items[0] with { Id = "fed-test" }], ObservedAt = Now + 1 };
        var otherWallet = (await trading.CreateAsync(1, new() { StrategyVersion = "mean-reversion-v1" }, default)).Summary.WalletId;
        await trading.ReplayAsync(1, otherWallet, 60, default); await service.RequestAsync(1, otherWallet, default); await service.ProcessNextAsync(default);
        Assert.Equal(9, model.WithMemory);
        var notes = await memory.ReadAsync(1, null, default); Assert.All(notes, n => Assert.Equal("ReplayNotScored", n.State));
        Assert.All(notes, n => Assert.Null(n.MarketReturnPct));
        var after = await trading.GetAsync(1, wallet, default); Assert.Equal(before.Summary, after.Summary);
        Assert.Equal(JsonSerializer.Serialize(before.Decisions), JsonSerializer.Serialize(after.Decisions));
    }
    [Fact] public async Task New_publication_can_trigger_analysis_without_new_candle_while_refetching_does_not_create_paid_work()
    {
        using var db = new TestDb(); db.Db.Users.Add(new User { Id = 1, Email = "news@quant.local", PasswordHash = "fixture" }); await db.Db.SaveChangesAsync();
        var trading = new TradingService(new TradingRepository(db.NewContext()), new BinanceDatasetSource());
        var wallet = (await trading.CreateAsync(1, new(), default)).Summary.WalletId; await trading.ReplayAsync(1, wallet, 60, default);
        var news = new NewsFeed(); var store = new OfficeAgentStore(db.NewContext()); var clock = new Clock();
        var service = new OfficeAgentService(store, new NoModel(), new() { Enabled = true, ApiKey = "fixture", DailyBudgetUsd = 5 }, trading,
            new PublishedResearchStudy(), new(clock), knowledge: news, learning: new Learning());
        var first = await service.RequestAsync(1, wallet, default);
        clock.Value += 120000; news.Snapshot = News(clock.Value) with { ObservedAt = clock.Value }; Assert.Equal(first.Id, (await service.RequestAsync(1, wallet, default)).Id);
        news.Snapshot = news.Snapshot with { Items = [news.Snapshot.Items[0] with { Id = "new-publication" }] };
        Assert.NotEqual(first.Id, (await service.RequestAsync(1, wallet, default)).Id);
        Assert.Empty(await store.CallsAsync(1, OfficeAgentPolicy.Day(Now), default));
    }
}
