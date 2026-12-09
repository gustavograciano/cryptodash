using System.Net;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CryptoDash.Application.Tests;

public sealed class IntradayTests
{
    const long Now = 1796680800000;
    const long Bar = 900000;
    static TradingParameters Parameters => new() { FastPeriod = 2, SlowPeriod = 3, MeanReversionBand = .01m };
    static DatasetDto Data(long now = Now, params decimal[] prices) {
        if (prices.Length == 0) prices = [10, 10, 10, 9];
        return new(OfficeTechnicals.IntradayDatasetId, "Binance Spot", "BTCBRL", "15m", "BTC", "BRL", "BTC", "fixture", "fixture", prices.Length,
            prices.Select((p, i) => new Candle(now - (prices.Length - i) * Bar, now - (prices.Length - i - 1) * Bar - 1, p, p, p, p, 1)).ToArray());
    }
    static OfficeTechnicalSnapshot Technical(long now = Now) => OfficeTechnicals.Compute(Data(now), Parameters, "p", now);
    static OfficeAgentRunDto Run(OfficeTechnicalSnapshot t, string state = "Completed", long created = Now - 600000) =>
        new(Guid.NewGuid(), Guid.NewGuid(), null, state, null, created, created + 1000, "ExperimentalPaperOnly", [], null, t);
    static OfficeAutoEvaluation Schedule(OfficeTechnicalSnapshot? t = null, OfficeAgentRunDto[]? runs = null, long now = Now,
        string state = "Ready", bool operational = true, bool ended = false) => OfficeMeetingSchedule.Assess(t ?? Technical(), runs ?? [], now, 120, state, operational, ended);

    [Fact] public void Fifteen_minute_series_is_distinct_and_open_candles_cannot_change_it() {
        var t = Technical(); Assert.Equal("Ready", t.State); Assert.Equal("15m", t.Interval); Assert.Equal(9, t.Close);
        var open = new Candle(Now, Now + Bar - 1, 9, 1000, 9, 1000, 1000);
        Assert.Equal(t, OfficeTechnicals.Compute(Data() with { Candles = Data().Candles.Append(open).ToArray() }, Parameters, "p", Now));
        Assert.Contains("15m", OfficeTradingCriteria.Setups(t)[1].BuyWhen);
        Assert.Equal("BUY", OfficeTradingCriteria.Setups(t)[1].CandidateAction);
        Assert.Equal("Unavailable", OfficeTechnicals.Compute(Data() with { Id = AiPaperPolicy.DatasetId }, Parameters, "p", Now).State);
        Assert.Equal("Stale", OfficeTechnicals.Compute(Data(), Parameters, "p", Now + Bar + 60001).State);
        Assert.Equal("Invalid", OfficeTechnicals.Compute(Data() with { Candles = Data().Candles.Where((_,i) => i != 1).ToArray() }, Parameters, "p", Now).State);
    }
    [Theory] [InlineData("Completed")] [InlineData("NeedsReview")] [InlineData("BudgetExhausted")] [InlineData("Interrupted")]
    public void Every_recorded_attempt_suppresses_same_bar_after_restart_even_if_news_or_values_change(string state) {
        var t = Technical(); var persisted = Run(t, state);
        Assert.Equal("AlreadyEvaluated", Schedule(t, [persisted]).State);
        Assert.Equal(state, Schedule(t, [persisted]).AttemptState); Assert.Equal(persisted.Id, Schedule(t, [persisted]).RunId);
        var revised = t with { Id = "revised-data-hash" };
        Assert.Equal(OfficeMeetingSchedule.BarKey(t), OfficeMeetingSchedule.BarKey(revised));
        Assert.Equal("AlreadyEvaluated", Schedule(revised, [persisted]).State);
        Assert.Equal("Eligible", Schedule(Technical(Now + Bar), [persisted], Now + Bar).State);
    }
    [Fact] public void New_trigger_does_not_wait_an_hour_and_hourly_attempt_does_not_consume_intraday_bar() {
        var hourly = Technical() with { DatasetId = AiPaperPolicy.DatasetId, Interval = "1h" };
        Assert.Equal("Eligible", Schedule(runs: [Run(hourly, created: Now - 180000)]).State);
        Assert.Equal("Cooldown", Schedule(runs: [Run(hourly, created: Now - 10000)]).State);
        Assert.Equal("InProgress", Schedule(runs: [Run(hourly, "Running")]).State);
        Assert.Equal("WaitingData", Schedule(now: Now + Bar).State);
    }
    [Fact] public void No_signal_does_not_consume_AI_and_operational_budget_or_window_gates_remain() {
        var neutral = OfficeTechnicals.Compute(Data(Now, 10, 10, 10, 10), Parameters, "p", Now);
        Assert.Equal("NoTrigger", Schedule(neutral).State);
        Assert.Equal("OperationalHold", Schedule(operational: false).State);
        Assert.Equal("BudgetExhausted", Schedule(state: "BudgetExhausted").State);
        Assert.Equal("Ended", Schedule(ended: true).State);
        Assert.Null(OfficeMeetingSchedule.CurrentIssue(Technical(), Technical(), Now));
        Assert.NotNull(OfficeMeetingSchedule.CurrentIssue(Technical(), Technical(), Now + Bar));
        Assert.NotNull(OfficeMeetingSchedule.CurrentIssue(Technical(), Technical() with { Id = "changed" }, Now));
        Assert.NotNull(OfficeMeetingSchedule.CurrentIssue(Technical(), null, Now));
    }
    sealed class Clock : TimeProvider {
        public long Value = Now;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Value);
    }
    sealed class Http : HttpMessageHandler, IHttpClientFactory {
        public int Calls; public string Body = "[]"; public HttpStatusCode Status = HttpStatusCode.OK;
        public HttpClient CreateClient(string name) => new(this, false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) {
            Calls++; Assert.Equal(HttpMethod.Get, request.Method); Assert.Equal("data-api.binance.vision", request.RequestUri!.Host);
            Assert.Equal("?symbol=BTCBRL&interval=15m&limit=22", request.RequestUri.Query); Assert.Null(request.Headers.Authorization);
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Body) });
        }
    }
    static string Payload(DatasetDto data) => JsonSerializer.Serialize(data.Candles.Select(c => new object[] {
        c.OpenTime, c.Open.ToString(System.Globalization.CultureInfo.InvariantCulture), c.High.ToString(System.Globalization.CultureInfo.InvariantCulture),
        c.Low.ToString(System.Globalization.CultureInfo.InvariantCulture), c.Close.ToString(System.Globalization.CultureInfo.InvariantCulture), "1", c.CloseTime }));
    [Fact] public async Task Public_feed_coalesces_reads_refreshes_at_new_close_and_discards_old_success_on_failure() {
        var clock = new Clock(); var http = new Http { Body = Payload(Data()) }; var feed = new OfficeIntradayFeed(http, clock);
        var first = await feed.GetAsync(default); Assert.Equal(4, first.Count);
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => feed.GetAsync(default)));
        Assert.Equal(1, http.Calls); Assert.All(concurrent, d => Assert.Same(first, d));
        clock.Value = Now + Bar; http.Status = HttpStatusCode.TooManyRequests;
        Assert.Empty((await feed.GetAsync(default)).Candles); Assert.Equal(2, http.Calls);
        Assert.Empty((await feed.GetAsync(default)).Candles); Assert.Equal(2, http.Calls);
        clock.Value += 30000; http.Status = HttpStatusCode.OK; http.Body = Payload(Data(Now + Bar));
        Assert.Equal(4, (await feed.GetAsync(default)).Count); Assert.Equal(3, http.Calls);
    }
    [Theory] [InlineData("not json")] [InlineData("{}")]
    [InlineData("[[1,\"10\",\"10\",\"10\",\"10\",\"1\"]]")]
    public async Task Malformed_public_responses_fail_closed_without_paid_calls(string body) {
        var feed = new OfficeIntradayFeed(new Http { Body = body }, new Clock());
        Assert.Empty((await feed.GetAsync(default)).Candles);
    }
    sealed class SignalFeed : IOfficeIntradayFeed {
        public Task<DatasetDto> GetAsync(CancellationToken ct) {
            // 21 closed bars, so the real default 5/20 parameters are ready.
            return Task.FromResult(Data(Now, Enumerable.Repeat(250000m, 20).Append(240000m).ToArray()));
        }
    }
    sealed class Model : IOfficeAgentModel {
        public Task<OfficeAgentCompletion> CompleteAsync(string agentId, string role, string recipient, string context, IReadOnlyList<OfficeAgentTurn> conversation, CancellationToken ct)
            => throw new InvalidOperationException("This admission test must not call a model.");
    }
    sealed class Quote : IAiPaperQuoteFeed {
        public Task<AiPaperQuote> QuoteAsync(CancellationToken ct) => Task.FromResult(new AiPaperQuote(250000,250000,.00001m,1,10,Now,"fixture"));
    }
    [Fact] public async Task Intraday_admission_is_idempotent_in_new_context_and_preserves_finances_window_and_budget() {
        using var fixture = new TestDb(); var clock = new Clock(); var db = fixture.Db;
        db.Users.Add(new User { Id = 1, Email = "intraday@fixture", PasswordHash = "fixture" }); await db.SaveChangesAsync();
        var options = new AiPaperOptions { Enabled = true, IntradayEnabled = true };
        var owner = new OfficeAgentOptions { Enabled = true, ApiKey = "fixture", DailyBudgetUsd = 10 };
        var repo = new TradingRepository(db, clock); var view = new TradingService(repo, new BinanceDatasetSource(), new PaperRepository(db,clock),clock,new(){Enabled=true});
        var report = await new AiPaperService(new AiPaperRepository(db),repo,view,new Quote(),options,owner,clock).StartAsync(1,new(),default);
        var account = await repo.GetAsync(1,report.Scenario.AccountId,default); var wallet = account!.Wallets.Single();
        wallet.FeedState = "Ready"; account.Paper!.State = "Ready"; account.Paper.LastEventTime = Now; account.Paper.LastReceivedAt = clock.GetUtcNow();
        db.Add(new OfficeAgentBudget { DayUtc = OfficeAgentPolicy.Day(Now), SpentMicros = 123456, ReservedMicros = 1000 }); await db.SaveChangesAsync();
        OfficeAgentService Service() {
            var context=fixture.NewContext(); var repository=new TradingRepository(context,clock);
            return new(new OfficeAgentStore(context),new Model(),owner,new TradingService(repository,new BinanceDatasetSource(),new PaperRepository(context,clock),clock,new(){Enabled=true}),
                new PublishedResearchStudy(),new(clock),mandates:new AiPaperRepository(context),paperOptions:options,intraday:new SignalFeed());
        }
        var first = await Service().RequestAsync(1,wallet.Id,default);
        Assert.Equal("Queued",first.State); Assert.Equal("15m",first.Technical!.Interval);
        var retry = await Service().RequestAsync(1,wallet.Id,default); Assert.Equal(first.Id,retry.Id);
        Assert.Single(await fixture.NewContext().Set<OfficeAgentRun>().ToListAsync());
        Assert.Equal(1000,wallet.Cash); Assert.Equal(.002m,wallet.Quantity); Assert.Equal(500,wallet.CostBasis);
        Assert.Equal(Now+86400000L,account.AiScenario!.EndsAt); Assert.All(wallet.Decisions,d=>Assert.Empty(d.Orders));
        var budget = await fixture.NewContext().Set<OfficeAgentBudget>().SingleAsync(); Assert.Equal(123456,budget.SpentMicros); Assert.Equal(1000,budget.ReservedMicros);
        var snapshot = await Service().GetAsync(1,wallet.Id,default); Assert.Equal("InProgress",snapshot.AutoEvaluation!.State); Assert.Equal("1h",snapshot.HourlyComparison!.Interval);
        await Assert.ThrowsAsync<KeyNotFoundException>(()=>Service().RequestAsync(2,wallet.Id,default));
    }
}
