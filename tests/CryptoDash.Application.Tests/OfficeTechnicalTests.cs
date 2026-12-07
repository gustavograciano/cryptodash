using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Anthropic;
using CryptoDash.Infrastructure.Persistence;
using Xunit;

namespace CryptoDash.Application.Tests;

public sealed class OfficeTechnicalTests
{
    const long Now = 1796680800000;
    static TradingParameters Parameters => new() { FastPeriod = 2, SlowPeriod = 3, MeanReversionBand = .1m };
    static DatasetDto Data(params decimal[] prices) => new(AiPaperPolicy.DatasetId, "Binance Spot", "BTCBRL", "1h", "BTC", "BRL", "BTC", "public fixture", "fixture", prices.Length,
        prices.Select((price, i) => new Candle(Now - (prices.Length - i) * OfficeTechnicals.Hour, Now - (prices.Length - i - 1) * OfficeTechnicals.Hour - 1,
            price, price, price, price, 1)).ToArray());
    static OfficeTechnicalSnapshot Compute(DatasetDto? data = null, long now = Now) => OfficeTechnicals.Compute(data ?? Data(10, 10, 10, 16), Parameters, "pinned-parameters", now);
    static string Context(OfficeTechnicalSnapshot technical) => JsonSerializer.Serialize(new {
        technicalProtocol = OfficeTechnicals.Version, technical, teamProtocol = OfficeSpecialists.Version, analysisProtocol = OfficeLearningPolicy.Version,
        paperMandate = new { policy = AiPaperPolicy.Version, paperOnly = true }, memory = Array.Empty<OfficeMemory>(),
        knowledge = new OfficeKnowledgeSnapshot(true, Now, 120, 600, [], []), research = Array.Empty<object>() });
    static OfficeAnalysis Analysis(string[] ids) => new("Hipótese condicional baseada no fechamento observado.", "Dados horários não comprovam a direção do próximo preço.", "Conferir a hipótese com observações futuras completas.", "Uncertain", [], [], ids);

    [Fact] public void Closed_bar_arithmetic_previous_window_cross_and_percent_envelope_are_exact() {
        var snapshot = Compute(); Assert.Equal("Ready", snapshot.State); Assert.Equal(4, snapshot.CandleCount); Assert.Equal(Now - 1, snapshot.LastCloseTime);
        Assert.Equal(13, snapshot.Sma!.Fast); Assert.Equal(12, snapshot.Sma.Slow); Assert.Equal(10, snapshot.Sma.PreviousFast); Assert.Equal(10, snapshot.Sma.PreviousSlow);
        Assert.Equal("Above", snapshot.Sma.Relation); Assert.Equal("CrossedAbove", snapshot.Sma.Cross);
        Assert.Equal(10.8m, snapshot.Bands!.Lower); Assert.Equal(13.2m, snapshot.Bands.Upper); Assert.Equal("AboveUpper", snapshot.Bands.Position);
        Assert.Equal(100m / 3, snapshot.Bands.DistanceFromMeanPct, 24);
        var down = Compute(Data(10, 10, 10, 4)); Assert.Equal("CrossedBelow", down.Sma!.Cross); Assert.Equal("BelowLower", down.Bands!.Position);
        Assert.Equal("None", Compute(Data(1, 2, 3, 4)).Sma!.Cross); Assert.Equal("Equal", Compute(Data(10, 10, 10, 10)).Sma!.Relation);
    }
    [Fact] public void Open_future_bars_and_refetch_time_cannot_change_values_or_snapshot_identity() {
        var dataset = Data(10, 10, 10, 16); var expected = Compute(dataset);
        var future = new Candle(Now, Now + OfficeTechnicals.Hour - 1, 1, 9999999, 1, 9999999, 1);
        var actual = Compute(dataset with { Candles = dataset.Candles.Append(future).ToArray() });
        Assert.Equal(expected, actual);
        Assert.Equal(expected.Id, Compute(dataset, Now + 300000).Id);
        Assert.NotEqual(expected.Id, OfficeTechnicals.Compute(dataset, Parameters with { MeanReversionBand = .05m }, "different", Now).Id);
    }
    [Fact] public void Gaps_duplicates_invalid_ohlc_stale_data_warmup_and_wrong_market_produce_no_technical_evidence() {
        var data = Data(10, 10, 10, 16);
        var gap = Compute(data with { Candles = data.Candles.Where((_, i) => i != 1).ToArray() });
        var duplicate = Compute(data with { Candles = data.Candles.Append(data.Candles[^1]).ToArray() });
        var bad = Compute(data with { Candles = data.Candles.Select((c, i) => i == 3 ? c with { High = 1 } : c).ToArray() });
        Assert.Equal("Invalid", gap.State); Assert.Equal("Invalid", duplicate.State); Assert.Equal("Invalid", bad.State);
        var stale = Compute(data, Now + OfficeTechnicals.Hour + 60001); Assert.Equal("Stale", stale.State);
        var warm = Compute(Data(10, 10, 10)); Assert.Equal("WarmingUp", warm.State);
        var wrong = Compute(data with { Symbol = "BTCUSDT", QuoteAsset = "USDT" }); Assert.Equal("Unavailable", wrong.State);
        foreach (var snapshot in new[] { gap, duplicate, bad, stale, warm, wrong }) { Assert.Null(snapshot.Sma); Assert.Null(snapshot.Bands); Assert.Empty(OfficeTechnicals.EvidenceIds(snapshot)); }
    }
    [Fact] public void Role_scoping_requires_each_specialists_own_indicator_and_preserves_legacy_contexts() {
        var technical = Compute(); var context = Context(technical);
        var nova = OfficeSpecialists.ForCall(context, "nova", false, Now); var lyra = OfficeSpecialists.ForCall(context, "lyra", false, Now);
        Assert.Null(OfficeTechnicals.Read(nova)!.Bands); Assert.Null(OfficeTechnicals.Read(lyra)!.Sma);
        Assert.True(OfficeLearningPolicy.Valid(Analysis([technical.Sma!.Id]), nova)); Assert.False(OfficeLearningPolicy.Valid(Analysis([]), nova));
        Assert.False(OfficeLearningPolicy.Valid(Analysis([technical.Bands!.Id]), nova)); Assert.True(OfficeLearningPolicy.Valid(Analysis([technical.Bands.Id]), lyra));
        Assert.Null(OfficeTechnicals.Read(OfficeSpecialists.ForCall(context, "macro", false, Now)));
        Assert.False(OfficeLearningPolicy.Valid(Analysis(["invented-id"]), context));
        var old = JsonNode.Parse(context)!; old.AsObject().Remove("technicalProtocol"); old.AsObject().Remove("technical");
        Assert.Null(OfficeTechnicals.Read(old.ToJsonString())); Assert.True(OfficeLearningPolicy.Valid(Analysis([]), old.ToJsonString()));
        Assert.Contains("não há indicadores", OfficeSpecialists.Profile("nova", true).Boundary);
    }
    [Fact] public void Explanations_show_snapshot_and_actual_technical_citations_without_retrofitting_old_meetings() {
        var technical = Compute(); var context = Context(technical);
        var turns = new[] { new OfficeAgentTurn(0, "nova", "orion", "Anthropic", "Recorded", OfficeSpecialists.Recommendations["ObserveStrategy"], "Wait", Now,
            ReasonCode: "IndependentStrategies", Analysis: Analysis([technical.Sma!.Id])) };
        var run = new OfficeAgentRun { State = "Completed", CreatedAt = Now, ContextJson = context, TurnsJson = JsonSerializer.Serialize(turns) };
        var explanation = AiPaperExplanation.From(run); Assert.Equal(technical, explanation.Technical); Assert.Equal("SMA", Assert.Single(explanation.TechnicalCited!).Kind);
        var old = JsonNode.Parse(context)!; old.AsObject().Remove("technicalProtocol"); run.ContextJson = old.ToJsonString();
        Assert.Null(AiPaperExplanation.From(run).Technical); Assert.Empty(AiPaperExplanation.From(run).TechnicalCited!);
    }
    sealed class Capture : HttpMessageHandler {
        public string Body = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) {
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"id\":\"fixture\",\"usage\":{\"input_tokens\":10,\"output_tokens\":5},\"stop_reason\":\"end_turn\",\"content\":[]}") };
        }
    }
    [Fact] public async Task Model_receives_calculated_values_and_only_scoped_citation_ids_with_no_live_api() {
        var technical = Compute(); var context = OfficeSpecialists.ForCall(Context(technical), "nova", false, Now);
        var capture = new Capture(); var model = new OfficeAgentModel(new HttpClient(capture), new() { ApiKey = "isolated-fixture" });
        await model.CompleteAsync("nova", "Tendência", "orion", context, [], default);
        using var json = JsonDocument.Parse(capture.Body); Assert.Equal(1024, json.RootElement.GetProperty("max_tokens").GetInt32()); Assert.Equal(405120, OfficeAgentPolicy.MaxCallMicros); var schema = json.RootElement.GetProperty("tools")[0].GetProperty("input_schema").GetProperty("properties").GetProperty("analysis").GetProperty("properties").GetProperty("technical_ids");
        Assert.Equal(1, schema.GetProperty("minItems").GetInt32()); Assert.Equal(technical.Sma!.Id, Assert.Single(schema.GetProperty("items").GetProperty("enum").EnumerateArray()).GetString());
        using var sent = JsonDocument.Parse(json.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!);
        Assert.Equal(13, sent.RootElement.GetProperty("snapshot").GetProperty("technical").GetProperty("Sma").GetProperty("Fast").GetDecimal());
        Assert.DoesNotContain("não são calculados nesta política", json.RootElement.GetProperty("system").GetString());
    }
    [Fact] public async Task Raising_daily_cap_preserves_spending_and_reservations_and_enforces_ten_dollars() {
        using var fixture = new TestDb(); var db = fixture.Db; var store = new OfficeAgentStore(db);
        var run = new OfficeAgentRun { UserId = 1, State = "Running", CreatedAt = Now, ContextJson = "{}", TurnsJson = "[]", Fingerprint = "cap-increase-fixture" };
        db.Add(run); db.Add(new OfficeAgentBudget { DayUtc = OfficeAgentPolicy.Day(Now), SpentMicros = 9100000, ReservedMicros = 400000 }); await db.SaveChangesAsync();
        var limit = OfficeAgentPolicy.Limit(new() { DailyBudgetUsd = 10 }); var call = await store.ReserveAsync(run, 0, "orion", Now, limit, default); Assert.NotNull(call);
        var budget = await new OfficeAgentStore(fixture.NewContext()).BudgetAsync(OfficeAgentPolicy.Day(Now), default);
        Assert.Equal(9100000, budget.SpentMicros); Assert.Equal(400000 + OfficeAgentPolicy.MaxCallMicros, budget.ReservedMicros);
        Assert.Null(await new OfficeAgentStore(fixture.NewContext()).ReserveAsync(run, 1, "nova", Now, limit, default));
    }
}
