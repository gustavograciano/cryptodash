using System.Net;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Anthropic;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CryptoDash.Application.Tests;

public class OfficeAgentTests
{
    private static readonly long Now = DateTimeOffset.Parse("2026-12-07T12:00:00Z").ToUnixTimeMilliseconds();
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Now); }
    private sealed class Model(bool fail = false, bool rejectFirst = false) : IOfficeAgentModel
    {
        public int Calls; public List<int> ConversationSizes = new();
        public Task<OfficeAgentCompletion> CompleteAsync(string agentId, string role, string recipient, string context, IReadOnlyList<OfficeAgentTurn> conversation, CancellationToken ct)
        {
            Calls++; ConversationSizes.Add(conversation.Count);
            if (fail) throw new HttpRequestException("lost response fixture");
            if (rejectFirst && Calls == 1) return Task.FromResult(new OfficeAgentCompletion(false, "Paper suspenso por risco.", recipient, "Blocked", 1000, 100, "fixture-rejected", "ResearchRejected"));
            return Task.FromResult(new OfficeAgentCompletion(true, OfficeSpecialists.Recommendations["ReviewResearch"], recipient, "Blocked", 1000, 100, "fixture-request", "ResearchRejected"));
        }
    }
    private static async Task<(TradingService Trading, Guid Wallet)> Wallet(TestDb db)
    {
        db.Db.Users.Add(new User { Id = 1, Email = "agent@quant.local", PasswordHash = "test-only" }); await db.Db.SaveChangesAsync();
        var trading = new TradingService(new TradingRepository(db.NewContext()), new BinanceDatasetSource());
        var detail = await trading.CreateAsync(1, new(), default); await trading.ReplayAsync(1, detail.Summary.WalletId, 60, default); return (trading, detail.Summary.WalletId);
    }
    private static OfficeAgentService Service(TestDb db, TradingService trading, Model model, decimal budget = 5, bool enabled = true)
        => new(new OfficeAgentStore(db.NewContext()), model, new() { Enabled = enabled, ApiKey = "fixture-not-a-key", DailyBudgetUsd = budget }, trading, new PublishedResearchStudy(), new(new Clock()));
    [Fact] public async Task Real_database_reservation_is_atomic_bounded_and_settlement_cannot_release_twice()
    {
        using var db = new TestDb(); var store = new OfficeAgentStore(db.NewContext());
        var run = await store.GetOrCreateAsync(new() { UserId = 1, WalletId = Guid.NewGuid(), Fingerprint = "budget", CreatedAt = Now }, default);
        var first = await store.ReserveAsync(run, 0, "orion", Now, OfficeAgentPolicy.MaxCallMicros, default); Assert.NotNull(first);
        Assert.Null(await new OfficeAgentStore(db.NewContext()).ReserveAsync(run, 1, "nova", Now, OfficeAgentPolicy.MaxCallMicros, default));
        await store.SentAsync(first!, default);
        var result = new OfficeAgentCompletion(true, "Wait", "nova", "Wait", 1000, 100, "fixture");
        await store.SettleAsync(first!, result, default); await store.SettleAsync(first!, result, default);
        var budget = await store.BudgetAsync(OfficeAgentPolicy.Day(Now), default);
        Assert.Equal(1500, budget.SpentMicros); Assert.Equal(0, budget.ReservedMicros);
    }
    [Fact] public async Task Whole_context_reservation_and_unknown_calls_survive_new_contexts_without_retry()
    {
        using var db = new TestDb(); var store = new OfficeAgentStore(db.NewContext());
        var run = await store.GetOrCreateAsync(new() { UserId = 1, WalletId = Guid.NewGuid(), Fingerprint = "unknown", CreatedAt = Now }, default);
        var call = await store.ReserveAsync(run, 0, "orion", Now, OfficeAgentPolicy.MaxCallMicros, default); await store.SentAsync(call!, default); await store.UnknownAsync(call!, default);
        var restarted = new OfficeAgentStore(db.NewContext());
        Assert.Null(await restarted.ReserveAsync(run, 1, "nova", Now, OfficeAgentPolicy.MaxCallMicros, default));
        Assert.Equal(OfficeAgentPolicy.MaxCallMicros, (await restarted.BudgetAsync(OfficeAgentPolicy.Day(Now), default)).ReservedMicros);
        Assert.Equal("Unknown", Assert.Single(await restarted.CallsAsync(1, OfficeAgentPolicy.Day(Now), default)).State);
    }
    [Fact] public async Task Parallel_instances_cannot_reserve_more_than_the_global_daily_limit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"office-agent-budget-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={path};Pooling=False;Default Timeout=15").Options;
        try {
            var run = new OfficeAgentRun { UserId = 1, Fingerprint = "parallel", CreatedAt = Now };
            await using (var setup = new AppDbContext(options)) {
                await setup.Database.EnsureCreatedAsync(); setup.Add(run); setup.Add(new OfficeAgentBudget { DayUtc = OfficeAgentPolicy.Day(Now) }); await setup.SaveChangesAsync();
            }
            var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Task.Run(async () => {
                await using var context = new AppDbContext(options); return await new OfficeAgentStore(context).ReserveAsync(run, i, "orion", Now, OfficeAgentPolicy.MaxCallMicros * 3, default);
            })));
            Assert.Equal(3, results.Count(r => r is not null));
            await using var check = new AppDbContext(options);
            var budget = await new OfficeAgentStore(check).BudgetAsync(OfficeAgentPolicy.Day(Now), default);
            Assert.Equal(OfficeAgentPolicy.MaxCallMicros * 3, budget.ReservedMicros); Assert.Equal(0, budget.SpentMicros);
        } finally { if (File.Exists(path)) File.Delete(path); }
    }
    [Fact] public async Task Expired_lease_interrupts_meeting_and_preserves_possible_billed_call()
    {
        using var db = new TestDb(); var store = new OfficeAgentStore(db.NewContext());
        var run = await store.GetOrCreateAsync(new() { UserId = 1, Fingerprint = "lease", CreatedAt = Now }, default);
        var claimed = await store.ClaimAsync(1, Now, default); Assert.NotNull(claimed);
        var call = await store.ReserveAsync(claimed!, 0, "orion", Now, 5000000, default); await store.SentAsync(call!, default);
        var restarted = new OfficeAgentStore(db.NewContext()); Assert.Null(await restarted.ClaimAsync(1, Now + 120001, default));
        var persisted = Assert.Single(await restarted.RunsAsync(1, null, default)); Assert.Equal("Interrupted", persisted.State);
        Assert.Equal("Unknown", Assert.Single(await restarted.CallsAsync(1, OfficeAgentPolicy.Day(Now), default)).State);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => store.SaveAsync(claimed!, default));
    }
    [Fact] public async Task Nine_specialist_model_turns_share_prior_answers_are_idempotent_and_never_create_orders()
    {
        using var db = new TestDb(); var (trading, wallet) = await Wallet(db); var model = new Model(); var service = Service(db, trading, model);
        var before = await trading.GetAsync(1, wallet, default); var run = await service.RequestAsync(1, wallet, default);
        Assert.Equal(run.Id, (await service.RequestAsync(1, wallet, default)).Id);
        Assert.True(await service.ProcessNextAsync(default)); Assert.False(await service.ProcessNextAsync(default));
        Assert.Equal(9, model.Calls); Assert.Equal(Enumerable.Range(2, 9), model.ConversationSizes);
        var snapshot = await service.GetAsync(1, wallet, default); var result = Assert.Single(snapshot.Runs);
        Assert.Equal("Completed", result.State); Assert.Equal(9, result.Turns.Count(t => t.Source == "Anthropic")); Assert.Equal("ResearchRejected", result.ExecutionGate);
        Assert.Equal(.0135m, snapshot.SpentUsd); Assert.Equal(0m, snapshot.ReservedUsd); Assert.Equal(19, snapshot.Robots.Count);
        var after = await trading.GetAsync(1, wallet, default);
        Assert.Equal(before.Summary, after.Summary); Assert.Equal(JsonSerializer.Serialize(before.Decisions), JsonSerializer.Serialize(after.Decisions));
        Assert.Equal(run.Id, (await Service(db, trading, new Model()).RequestAsync(1, wallet, default)).Id);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetAsync(2, wallet, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.RequestAsync(2, wallet, default));
    }
    [Fact] public async Task Lost_model_response_does_not_invent_a_conversation_or_repeat_a_post_after_restart()
    {
        using var db = new TestDb(); var (trading, wallet) = await Wallet(db); var model = new Model(true); var service = Service(db, trading, model);
        await service.RequestAsync(1, wallet, default); Assert.True(await service.ProcessNextAsync(default)); Assert.Equal(1, model.Calls);
        var snapshot = await service.GetAsync(1, wallet, default); Assert.DoesNotContain(snapshot.Runs.Single().Turns, t => t.Source == "Anthropic");
        Assert.Equal("Failed", snapshot.Runs.Single().State); Assert.Equal(OfficeAgentPolicy.MaxCallMicros / 1000000m, snapshot.ReservedUsd);
        var restarted = new Model(); Assert.False(await Service(db, trading, restarted).ProcessNextAsync(default)); Assert.Equal(0, restarted.Calls);
    }
    [Fact] public async Task Rejected_opinion_is_auditable_and_never_retried_or_forwarded_to_the_provider()
    {
        using var db = new TestDb(); var (trading, wallet) = await Wallet(db); var model = new Model(rejectFirst: true); var service = Service(db, trading, model);
        await service.RequestAsync(1, wallet, default); await service.ProcessNextAsync(default);
        var snapshot = await service.GetAsync(1, wallet, default); var run = Assert.Single(snapshot.Runs);
        Assert.Equal("NeedsReview", run.State); Assert.Equal(9, model.Calls);
        Assert.Equal("Paper suspenso por risco.", Assert.Single(run.Turns, t => t.Source == "AnthropicRejected").Text);
        Assert.Equal(8, run.Turns.Count(t => t.Source == "Anthropic")); Assert.Equal(.0135m, snapshot.SpentUsd); Assert.Equal(0m, snapshot.ReservedUsd);
        var handler = new Handler { Response = """{"id":"fixture","stop_reason":"max_tokens","usage":{"input_tokens":10,"output_tokens":10},"content":[]}""" };
        await new OfficeAgentModel(new HttpClient(handler), new() { ApiKey = "fixture-only" }).CompleteAsync("nova", "Tendência", "orion",
            """{"research":[{"Verdict":"Rejected"}]}""", run.Turns, default);
        Assert.DoesNotContain("Paper suspenso", handler.Body); Assert.Contains("register_message", handler.Body);
    }
    [Fact] public async Task Disabled_or_insufficient_budget_never_calls_model_and_daily_scope_is_utc()
    {
        using var db = new TestDb(); var (trading, wallet) = await Wallet(db); var model = new Model();
        await Assert.ThrowsAsync<TradingValidationException>(() => Service(db, trading, model, .01m).RequestAsync(1, wallet, default));
        await Assert.ThrowsAsync<TradingValidationException>(() => Service(db, trading, model, 5, false).RequestAsync(1, wallet, default));
        Assert.Equal(0, model.Calls); Assert.Equal("2026-12-07", OfficeAgentPolicy.Day(Now));
        new OfficeAgentOptions { DailyBudgetUsd = 10m }.Validate();
        Assert.Equal(10000000, OfficeAgentPolicy.Limit(new() { DailyBudgetUsd = 10m }));
        Assert.Throws<InvalidOperationException>(() => new OfficeAgentOptions { DailyBudgetUsd = 10.01m }.Validate());
        Assert.Throws<InvalidOperationException>(() => new OfficeAgentOptions { Model = "unpriced-model" }.Validate());
    }
    private sealed class Handler : HttpMessageHandler
    {
        public int Requests; public string Body = ""; public string Response = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++; Body = await request.Content!.ReadAsStringAsync(ct);
            Assert.Equal("api.anthropic.com", request.RequestUri!.Host);
            return new(HttpStatusCode.OK) { Content = new StringContent(Response, Encoding.UTF8, "application/json") };
        }
    }
    [Fact] public async Task Additive_sqlite_upgrade_preserves_existing_wallets_and_is_repeatable()
    {
        using var db = new TestDb(); var (_, wallet) = await Wallet(db);
        await db.Db.Database.ExecuteSqlRawAsync("DROP TABLE office_learning_notes; DROP TABLE office_agent_calls; DROP TABLE office_agent_runs; DROP TABLE office_agent_budgets; DROP TABLE office_news_feeds;");
        await OfficeAgentSchema.UpgradeExistingSqliteAsync(db.Db); await OfficeAgentSchema.UpgradeExistingSqliteAsync(db.Db);
        Assert.True(await db.Db.Set<TradingWallet>().AnyAsync(w => w.Id == wallet));
        db.Db.Add(new OfficeNewsFeed { Id = "fed", CheckedAt = Now }); await db.Db.SaveChangesAsync();
        await OfficeAgentSchema.UpgradeExistingSqliteAsync(db.Db);
        Assert.Single(await db.Db.Set<OfficeNewsFeed>().ToListAsync());
        var store = new OfficeAgentStore(db.NewContext());
        var run = await store.GetOrCreateAsync(new() { UserId = 1, WalletId = wallet, Fingerprint = "upgrade", CreatedAt = Now }, default);
        Assert.NotNull(await store.ReserveAsync(run, 0, "orion", Now, 5000000, default));
    }
    [Fact] public async Task Provider_uses_only_consultive_tool_validates_output_and_accounts_truncated_generation()
    {
        var handler = new Handler { Response = """{"id":"fixture","stop_reason":"tool_use","usage":{"input_tokens":1200,"output_tokens":80},"content":[{"type":"tool_use","name":"register_message","input":{"utterance":"Sugiro aguardar nova validação da pesquisa.","recipient":"orion","stance":"Blocked","reason_code":"ResearchRejected"}}]}""" };
        var client = new OfficeAgentModel(new HttpClient(handler), new() { ApiKey = "fixture-only" });
        const string context = """{"research":[{"Verdict":"Rejected"}]}""";
        var result = await client.CompleteAsync("nova", "Tendência", "orion", context, Array.Empty<OfficeAgentTurn>(), default);
        Assert.True(result.Valid); Assert.Equal(1280, result.InputTokens + result.OutputTokens); Assert.Equal(1, handler.Requests);
        Assert.Contains("register_message", handler.Body); Assert.DoesNotContain("web_search", handler.Body); Assert.DoesNotContain("cache_control", handler.Body);
        using (var payload = JsonDocument.Parse(handler.Body)) Assert.Equal(new[] { "Wait", "Blocked" }, payload.RootElement.GetProperty("tools")[0].GetProperty("input_schema").GetProperty("properties").GetProperty("stance").GetProperty("enum").EnumerateArray().Select(x => x.GetString()));
        handler.Response = handler.Response.Replace("tool_use\",\"usage", "max_tokens\",\"usage");
        Assert.False((await client.CompleteAsync("nova", "Tendência", "orion", context, Array.Empty<OfficeAgentTurn>(), default)).Valid);
    }
    [Theory]
    [InlineData("Sugiro esperar: SMA 47048 > 47137.")]
    [InlineData("Recomendo aguardar. Paper suspenso por risco.")]
    [InlineData("Considero que o bloqueio foi acionado.")]
    [InlineData("Sugiro **aguardar** nova validação.")]
    [InlineData("Recomendo um consenso obrigatório entre as estratégias.")]
    public void Model_cannot_restate_numbers_or_claim_actions_and_unverified_facts(string text)
        => Assert.False(OfficeAgentTextPolicy.Valid(text, "ResearchRejected", """{"research":[{"Verdict":"Rejected"}]}""", "Blocked"));
    [Fact] public void Reason_codes_are_bound_to_snapshot_and_old_unguarded_messages_require_review()
    {
        const string context = """{"research":[{"Verdict":"Rejected"}]}""";
        Assert.False(OfficeAgentTextPolicy.Valid("Sugiro revisar a fonte.", "DataUnavailable", context));
        Assert.False(OfficeAgentTextPolicy.Valid("Sugiro analisar a estratégia.", "ResearchRejected", context, "ReviewPaper"));
        var old = new OfficeAgentRun { ContextJson = context, State = "Completed", TurnsJson = JsonSerializer.Serialize(new[] { new OfficeAgentTurn(0, "orion", "equipe", "Anthropic", "Recorded", "Paper suspenso; SMA 47048 > 47137.", "Blocked", Now) }) };
        Assert.Equal("NeedsReview", OfficeAgentService.Dto(old).State); Assert.Equal("Completed", old.State);
        old.State = "Running"; Assert.Equal("Running", OfficeAgentService.Dto(old).State);
    }
}
