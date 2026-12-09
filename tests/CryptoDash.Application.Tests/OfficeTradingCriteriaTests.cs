using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Anthropic;
using Xunit;

namespace CryptoDash.Application.Tests;

public sealed class OfficeTradingCriteriaTests
{
    internal const long Now = 1796688000000;
    internal static readonly Guid Wallet = Guid.Parse("00000000-0000-0000-0000-000000000001");
    internal static Guid Case(string agent) => Guid.Parse(agent switch { "nova" => "10000000-0000-0000-0000-000000000001", "lyra" => "20000000-0000-0000-0000-000000000001", "aegis" => "30000000-0000-0000-0000-000000000001", _ => "40000000-0000-0000-0000-000000000001" });
    internal static OfficeTechnicalSnapshot Technical(string cross = "CrossedAbove", decimal close = 10) => new(OfficeTechnicals.Version, "fixture", "Ready", "fixture", Now,
        AiPaperPolicy.DatasetId, "BTCBRL", "1h", "parameters", 5, 20, Now - 21 * 3600000, Now - 1, 21, close,
        new("fixture/sma", 11, 10, 9, 10, "Above", cross),
        new("fixture/bands", 10, 9, 11, .1m, close < 9 ? "BelowLower" : close == 9 ? "AtLower" : close > 11 ? "AboveUpper" : close == 11 ? "AtUpper" : "Inside", (close / 10 - 1) * 100));
    internal static OfficeNewsItem News => new("btc-news", "cointelegraph", "Bitcoin market context from the public feed", "https://cointelegraph.com/news/fixture", Now - 1000, Now, Now + 600000, "Bitcoin context with uncertainty.", "Editorial", ["Bitcoin"]);
    internal static string Context(OfficeTechnicalSnapshot? technical = null, bool news = true, bool memories = true) {
        var cases = memories ? new[] { "nova", "lyra", "aegis", "orion" }.Select(agent => new OfficeMemory(Case(agent), Wallet, agent, Now - 1000, "Paper", "BTCBRL", AiPaperPolicy.Version,
            new("Análise anterior com incerteza explicitamente registrada.", "O caso anterior ainda não tem resultado revisado.", "Evitar atribuir causalidade a uma notícia isolada.", "Uncertain", [], []), "Pending", null, null, null, null, "Pending")).ToArray() : [];
        return JsonSerializer.Serialize(new { criteriaProtocol = OfficeTradingCriteria.Version, technicalProtocol = OfficeTechnicals.Version, technical = technical ?? Technical(),
            paperMandate = new { policy = AiPaperPolicy.Version, paperOnly = true }, teamProtocol = OfficeSpecialists.Version, analysisProtocol = OfficeLearningPolicy.Version,
            newsProtocol = OfficeCryptoNews.Version, observedAt = Now, wallet = new { walletId = Wallet, StrategyVersion = AiPaperPolicy.Version, Paused = false },
            audit = new { Reconciled = true }, feed = new { State = "Ready" }, memory = cases,
            knowledge = new OfficeKnowledgeSnapshot(true, Now, 120, 600, [], news ? [News] : []), research = Array.Empty<object>() });
    }
    internal static string Scope(string context, string agent, IReadOnlyList<OfficeAgentTurn>? turns = null) => OfficeAgentService.CallContext(context, agent, agent == "orion" ? "bolt" : "orion", false, Now, turns ?? []);
    internal static OfficeAnalysis Analysis(string agent, string action, string reason, string news = "Neutral", string memory = "Considered") => new(
        "A hipótese segue o critério local e reconhece a incerteza.", "Um fechamento futuro ou notícia contrária pode invalidar a hipótese.", "Reavaliar o próximo fechamento sem presumir causalidade ou acerto.", action == "BUY" ? "Up" : action == "SELL" ? "Down" : "Uncertain",
        news == "Unavailable" ? [] : [new(News.Id, News.Title)], memory == "Unavailable" ? [] : [Case(agent).ToString()],
        [agent == "lyra" ? "fixture/bands" : "fixture/sma"], new(action, news, memory, reason));
    internal static OfficeAgentTurn Peer(int sequence, string agent, string action, string reason) => new(sequence, agent, "orion", "Anthropic", "Recorded", OfficeSpecialists.Recommendations["ObserveStrategy"], "Wait", Now,
        ReasonCode: reason, Analysis: Analysis(agent, action, reason));
    internal static OfficeAgentTurn Risk(int sequence, string reason = "RiskAllowed") => new(sequence, "aegis", "orion", "Anthropic", "Recorded", OfficeSpecialists.Recommendations["ReviewLimits"], "Wait", Now,
        ReasonCode: reason, Analysis: Analysis("aegis", "HOLD", reason), PaperProposal: new("HOLD", [], [], reason == "RiskAllowed" ? "AllowPaperExperiment" : "Veto"));

    [Theory] [InlineData("CrossedAbove", "BUY")] [InlineData("CrossedBelow", "SELL")] [InlineData("None", "HOLD")]
    public void Nova_requires_a_new_cross_instead_of_merely_being_above_or_below(string cross, string action) {
        var setup = OfficeTradingCriteria.Setups(Technical(cross)).Single(s => s.AgentId == "nova"); Assert.Equal(action, setup.CandidateAction);
        var context = Scope(Context(Technical(cross)), "nova"); Assert.True(OfficeLearningPolicy.Valid(Analysis("nova", action, action == "HOLD" ? "NoTechnicalTrigger" : "CriteriaMet"), context));
        if (action == "HOLD") Assert.False(OfficeLearningPolicy.Valid(Analysis("nova", "BUY", "CriteriaMet"), context));
    }
    [Theory] [InlineData(8, "BUY")] [InlineData(9, "BUY")] [InlineData(10, "HOLD")] [InlineData(11, "SELL")] [InlineData(12, "SELL")]
    public void Lyra_uses_closed_price_at_the_envelope_boundaries(decimal price, string action) {
        var setup = OfficeTradingCriteria.Setups(Technical(close: price)).Single(s => s.AgentId == "lyra"); Assert.Equal(action, setup.CandidateAction);
        Assert.True(OfficeLearningPolicy.Valid(Analysis("lyra", action, action == "HOLD" ? "NoTechnicalTrigger" : "CriteriaMet"), Scope(Context(Technical(close: price)), "lyra")));
    }
    [Fact] public void Neutral_bitcoin_news_and_pending_own_memory_allow_a_technical_candidate_without_any_fed_feed() {
        var context = Scope(Context(), "nova"); var review = OfficeTradingCriteria.Read(context)!;
        Assert.Equal("BUY", review.CandidateAction); Assert.Single(review.NewsIds); Assert.Single(review.MemoryIds); Assert.Empty(review.AdverseMemoryIds);
        Assert.True(OfficeLearningPolicy.Valid(Analysis("nova", "BUY", "CriteriaMet"), context));
        Assert.False(OfficeLearningPolicy.Valid(Analysis("nova", "HOLD", "AdverseReviewedMemory", memory: "AdverseReviewed"), context));
        Assert.False(OfficeLearningPolicy.Valid(Analysis("nova", "BUY", "CriteriaMet") with { MemoryIds = [] }, context));
    }
    [Fact] public void The_public_message_reason_accepts_the_same_typed_criterion_reason_as_the_review() {
        var context = Scope(Context(Technical("None")), "nova");
        Assert.True(OfficeAgentTextPolicy.Valid(OfficeSpecialists.Recommendations["ObserveStrategy"], "NoTechnicalTrigger", context, "Wait"));
        Assert.False(OfficeAgentTextPolicy.Valid(OfficeSpecialists.Recommendations["ObserveStrategy"], "CriteriaMet", context, "Wait"));
    }
    [Fact] public void Executable_reason_is_separate_from_a_biased_free_text_and_the_bias_remains_visible_in_audit() {
        var context = Context(Technical("None")); var analysis = Analysis("orion", "HOLD", "NoEligibleSetup") with { Hypothesis = "Enquanto o Fed não se pronunciar, a análise antiga sugere aguardar." };
        var final = new OfficeAgentTurn(0, "orion", "bolt", "Anthropic", "Recorded", OfficeSpecialists.Recommendations["ObserveStrategy"], "Wait", Now,
            ReasonCode: "NoEligibleSetup", Analysis: analysis, PaperProposal: new("HOLD", [], []));
        var run = new OfficeAgentRun { State = "Completed", CreatedAt = Now, CompletedAt = Now, ContextJson = context, TurnsJson = JsonSerializer.Serialize(new[] { final }) };
        var explanation = AiPaperExplanation.From(run); Assert.DoesNotContain("Fed", explanation.CriterionReason!); Assert.Contains(explanation.AuditWarnings, w => w.Contains("texto livre sugere espera pelo Fed"));
        Assert.Equal(analysis.Hypothesis, explanation.FinalAnalysis!.Hypothesis); Assert.DoesNotContain("Fed", AiPaperDecisionPolicy.Evaluate(run, Now + 1000, new(true, Now, 120, 600, [], [News])).Reason);
    }
    [Fact] public void Conflicting_news_can_veto_but_missing_a_fed_statement_cannot_be_used_as_conflict() {
        var context = Scope(Context(), "nova"); var analysis = Analysis("nova", "HOLD", "NewsConflict", news: "Conflicts");
        Assert.True(OfficeLearningPolicy.Valid(analysis, context));
        Assert.False(OfficeLearningPolicy.Valid(analysis with { Hypothesis = "Faltam comunicados do Fed para permitir uma decisão sobre Bitcoin." }, context));
        Assert.False(OfficeLearningPolicy.Valid(Analysis("nova", "HOLD", "NoTechnicalTrigger"), context));
    }
    [Fact] public void Missing_news_memory_or_invalid_technicals_have_explicit_hold_reasons_and_no_fabricated_citations() {
        Assert.True(OfficeLearningPolicy.Valid(Analysis("nova", "HOLD", "NoRelevantNews", news: "Unavailable"), Scope(Context(news: false), "nova")));
        Assert.True(OfficeLearningPolicy.Valid(Analysis("nova", "HOLD", "MemoryUnavailable", memory: "Unavailable"), Scope(Context(memories: false), "nova")));
        var invalid = Technical() with { State = "Stale", Sma = null, Bands = null };
        Assert.True(OfficeLearningPolicy.Valid(Analysis("nova", "HOLD", "TechnicalUnavailable") with { TechnicalIds = [] }, Scope(Context(invalid), "nova")));
    }
    [Theory] [InlineData("Reviewed", false, true)] [InlineData("Pending", false, false)] [InlineData("Reviewed", true, false)]
    public void Memory_caution_requires_an_actually_reviewed_incompatible_case(string state, bool matched, bool valid) {
        var root = JsonNode.Parse(Context())!; var row = root["memory"]!.AsArray().Single(m => m!["AgentId"]!.GetValue<string>() == "nova")!;
        row["State"] = state; row["DirectionMatched"] = matched;
        Assert.Equal(valid, OfficeLearningPolicy.Valid(Analysis("nova", "HOLD", "AdverseReviewedMemory", memory: "AdverseReviewed"), Scope(root.ToJsonString(), "nova")));
    }
    [Fact] public void Coordinator_can_follow_one_eligible_specialist_without_requiring_consensus_and_cannot_invent_the_opposite_trade() {
        var context = Context(); var peers = new[] { Peer(0, "nova", "BUY", "CriteriaMet"), Peer(1, "lyra", "HOLD", "NoTechnicalTrigger") };
        var riskContext = Scope(context, "aegis", peers); Assert.True(OfficeLearningPolicy.Valid(Risk(2).Analysis, riskContext));
        Assert.True(AiPaperDecisionPolicy.Valid(Risk(2).PaperProposal, riskContext, Risk(2).Analysis, "aegis", "orion"));
        var turns = peers.Append(Risk(2)).ToArray(); var finalContext = Scope(context, "orion", turns); var analysis = Analysis("orion", "BUY", "CriteriaMet");
        Assert.True(OfficeLearningPolicy.Valid(analysis, finalContext)); Assert.False(OfficeLearningPolicy.Valid(Analysis("orion", "SELL", "CriteriaMet"), finalContext));
        var proposal = new AiPaperProposal("BUY", [News.Id], [Case("orion").ToString()]); Assert.True(AiPaperDecisionPolicy.Valid(proposal, finalContext, analysis, "orion", "bolt"));
        var final = new OfficeAgentTurn(3, "orion", "bolt", "Anthropic", "Recorded", OfficeSpecialists.Recommendations["ObserveStrategy"], "Wait", Now, ReasonCode: "CriteriaMet", Analysis: analysis, PaperProposal: proposal);
        var run = new OfficeAgentRun { State = "Completed", CreatedAt = Now, CompletedAt = Now, ContextJson = context, TurnsJson = JsonSerializer.Serialize(turns.Append(final)) };
        Assert.Equal("BUY", AiPaperDecisionPolicy.Evaluate(run, Now + 1000, new(true, Now, 120, 600, [], [News])).Action);
        Assert.False(OfficeLearningPolicy.Valid(Analysis("orion", "HOLD", "NoEligibleSetup"), finalContext));
    }
    [Fact] public void Opposing_eligible_proposals_and_risk_veto_remain_holds_for_the_shared_wallet() {
        var conflict = new[] { Peer(0, "nova", "BUY", "CriteriaMet"), Peer(1, "lyra", "SELL", "CriteriaMet") };
        Assert.True(OfficeLearningPolicy.Valid(Analysis("orion", "HOLD", "ConflictingSetups"), Scope(Context(Technical(close: 12)), "orion", conflict)));
        var veto = new[] { Peer(0, "nova", "BUY", "CriteriaMet"), Risk(1, "OperationalRisk") };
        Assert.True(OfficeLearningPolicy.Valid(Analysis("orion", "HOLD", "RiskVeto"), Scope(Context(), "orion", veto)));
        Assert.False(AiPaperDecisionPolicy.Valid(new("HOLD", [], [], "Veto"), Scope(Context(), "aegis", [veto[0]]), Risk(1).Analysis, "aegis", "orion"));
    }
    [Theory] [InlineData("CrossedAbove", "BUY", false)] [InlineData("CrossedBelow", "SELL", false)]
    [InlineData("CrossedAbove", "BUY", true)] [InlineData("CrossedBelow", "SELL", true)]
    public void Fully_linked_buy_and_sell_survive_final_revalidation_and_explain_the_actual_criteria(string cross, string action, bool intraday) {
        var technical = Technical(cross);
        if (intraday) technical = technical with { DatasetId = OfficeTechnicals.IntradayDatasetId, Interval = "15m" };
        var node = JsonNode.Parse(Context(technical))!.AsObject();
        if (intraday) node["evaluationProfile"] = OfficeMeetingSchedule.IntradayProfile;
        var context = node.ToJsonString(); var turns = new[] { Peer(0, "nova", action, "CriteriaMet"), Peer(1, "lyra", "HOLD", "NoTechnicalTrigger"), Risk(2) };
        var analysis = Analysis("orion", action, "CriteriaMet");
        var final = new OfficeAgentTurn(3, "orion", "bolt", "Anthropic", "Recorded", OfficeSpecialists.Recommendations["ObserveStrategy"], "Wait", Now,
            ReasonCode: "CriteriaMet", Analysis: analysis, PaperProposal: new(action, [News.Id], [Case("orion").ToString()]));
        var run = new OfficeAgentRun { State = "Completed", CreatedAt = Now, CompletedAt = Now, ContextJson = context, TurnsJson = JsonSerializer.Serialize(turns.Append(final)) };
        var current = new OfficeKnowledgeSnapshot(true, Now, 120, 600, [], [News]);
        Assert.Equal(action, AiPaperDecisionPolicy.Evaluate(run, Now + 1000, current, technical).Action);
        if (intraday) {
            Assert.Equal("HOLD", AiPaperDecisionPolicy.Evaluate(run, Now + 1000, current).Action);
            Assert.Equal("HOLD", AiPaperDecisionPolicy.Evaluate(run, Now + 1000, current, technical with { Id = "changed" }).Action);
            Assert.Equal("HOLD", AiPaperDecisionPolicy.Evaluate(run, Now + 900000, current, technical).Action);
        }
        var explanation = AiPaperExplanation.From(run); Assert.Equal(2, explanation.TradeSetups!.Count); Assert.Equal(4, explanation.CriterionReviews!.Count);
        Assert.Equal(action, explanation.Action); Assert.Single(explanation.FinalMemoryIds);
        foreach (var turn in OfficeAgentService.Turns(run)) {
            var replay = OfficeAgentService.CallContext(context, turn.AgentId, turn.RecipientId, false, turn.CreatedAt, OfficeAgentService.Turns(run).Where(t => t.Sequence < turn.Sequence).ToArray());
            Assert.True(OfficeLearningPolicy.Valid(turn.Analysis, replay));
        }
        Assert.Equal("HOLD", AiPaperDecisionPolicy.Evaluate(run, Now + 181000, current).Action);
        Assert.Equal("HOLD", AiPaperDecisionPolicy.Evaluate(run, Now + 1000, current with { Items = [] }).Action);
    }
    [Fact] public void Foreign_wallet_future_and_other_agent_memories_are_not_allowed_and_old_contexts_are_unchanged() {
        var root = JsonNode.Parse(Context())!; root["memory"]!.AsArray().Single(m => m!["AgentId"]!.GetValue<string>() == "nova")!["WalletId"] = Guid.NewGuid().ToString();
        Assert.Empty(OfficeTradingCriteria.Read(Scope(root.ToJsonString(), "nova"))!.MemoryIds);
        root = JsonNode.Parse(Context())!; root["memory"]!.AsArray().Single(m => m!["AgentId"]!.GetValue<string>() == "nova")!["CreatedAt"] = Now;
        Assert.Empty(OfficeTradingCriteria.Read(Scope(root.ToJsonString(), "nova"))!.MemoryIds);
        var analysis = Analysis("nova", "BUY", "CriteriaMet") with { MemoryIds = [Case("lyra").ToString()] }; Assert.False(OfficeLearningPolicy.Valid(analysis, Scope(Context(), "nova")));
        root = JsonNode.Parse(Context())!; root.AsObject().Remove("criteriaProtocol"); Assert.Null(OfficeTradingCriteria.Read(Scope(root.ToJsonString(), "nova")));
        Assert.True(OfficeLearningPolicy.Valid(Analysis("nova", "HOLD", "NoTechnicalTrigger") with { Assessment = null, Direction = "Uncertain" }, Scope(root.ToJsonString(), "nova")));
    }
    sealed class Capture : HttpMessageHandler {
        public string Body = "";
        public string Response = "{\"id\":\"fixture\",\"usage\":{\"input_tokens\":10,\"output_tokens\":5},\"stop_reason\":\"end_turn\",\"content\":[]}";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) {
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new(HttpStatusCode.OK) { Content = new StringContent(Response) };
        }
    }
    [Theory] [InlineData(false)] [InlineData(true)] public async Task Typed_hold_reason_survives_the_actual_provider_response_parser_and_mismatched_reason_is_rejected(bool nested) {
        var context = Scope(Context(Technical("None")), "nova"); var analysis = Analysis("nova", "HOLD", "NoTechnicalTrigger");
        var input = new { recommendation_code = "ObserveStrategy", recipient = "orion", reason_code = "NoTechnicalTrigger", evidence_ids = new[] { News.Id }, stance = "Wait",
            analysis = new { hypothesis = analysis.Hypothesis, uncertainty = analysis.Uncertainty, next_lesson = analysis.NextLesson, direction = analysis.Direction,
                evidence = analysis.Evidence.Select(q => new { evidence_id = q.EvidenceId, quote = q.Quote }), memory_ids = analysis.MemoryIds, technical_ids = analysis.TechnicalIds,
                assessment = new { action = "HOLD", news_effect = "Neutral", memory_effect = "Considered", reason_code = "NoTechnicalTrigger" } } };
        var response = JsonSerializer.Serialize(new { id = "fixture", usage = new { input_tokens = 10, output_tokens = 10 }, stop_reason = "tool_use",
            content = new[] { new { type = "tool_use", name = "register_message", input } } });
        if (nested) {
            var wrapped=JsonNode.Parse(response)!; var message=wrapped["content"]![0]!["input"]!.AsObject(); var decision=new JsonObject();
            foreach(var field in new[]{"reason_code","analysis"}) { decision[field]=message[field]!.DeepClone(); message.Remove(field); }
            message["decision"]=decision; response=wrapped.ToJsonString();
        }
        var capture = new Capture { Response = response }; var model = new OfficeAgentModel(new(capture), new() { ApiKey = "isolated-fixture" });
        var completion = await model.CompleteAsync("nova", "Tendência", "orion", context, [], default);
        Assert.True(completion.Valid); Assert.Equal("NoTechnicalTrigger", completion.ReasonCode); Assert.Equal(completion.ReasonCode, completion.Analysis!.Assessment!.ReasonCode);
        if (nested) {
            var ambiguous=JsonNode.Parse(response)!; ambiguous["content"]![0]!["input"]!["reason_code"]="NoTechnicalTrigger"; capture.Response=ambiguous.ToJsonString();
            Assert.False((await model.CompleteAsync("nova","Tendência","orion",context,[],default)).Valid);
        }
        var wrong = JsonNode.Parse(response)!; (nested ? wrong["content"]![0]!["input"]!["decision"]! : wrong["content"]![0]!["input"]!)["reason_code"] = "IndependentStrategies"; capture.Response = wrong.ToJsonString();
        Assert.False((await model.CompleteAsync("nova", "Tendência", "orion", context, [], default)).Valid);
    }
    [Fact] public async Task Provider_schema_exposes_only_current_news_memory_actions_and_reason_codes() {
        var context = Scope(Context(), "nova"); var capture = new Capture(); await new OfficeAgentModel(new(capture), new() { ApiKey = "isolated-fixture" }).CompleteAsync("nova", "Tendência", "orion", context, [], default);
        using var json = JsonDocument.Parse(capture.Body); var properties = json.RootElement.GetProperty("tools")[0].GetProperty("input_schema").GetProperty("properties").GetProperty("decision").GetProperty("properties").GetProperty("analysis").GetProperty("properties");
        Assert.Equal(Case("nova").ToString(), Assert.Single(properties.GetProperty("memory_ids").GetProperty("items").GetProperty("enum").EnumerateArray()).GetString());
        Assert.Equal(1, properties.GetProperty("memory_ids").GetProperty("minItems").GetInt32()); Assert.Equal(1, properties.GetProperty("evidence").GetProperty("minItems").GetInt32());
        Assert.Contains("CriteriaMet", properties.GetProperty("assessment").GetProperty("properties").GetProperty("reason_code").GetProperty("enum").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(1024, json.RootElement.GetProperty("max_tokens").GetInt32());
    }
    [Theory] [InlineData("nova")] [InlineData("lyra")] [InlineData("aegis")] [InlineData("orion")]
    public async Task Provider_schema_couples_action_direction_effects_reason_and_proposal_without_converting_a_hold_into_a_trade(string agent) {
        var peers = new[] { Peer(0,"nova","BUY","CriteriaMet"), Peer(1,"lyra","BUY","CriteriaMet"), Risk(2) };
        var context = Scope(Context(Technical(close:9)),agent,peers); var capture=new Capture();
        await new OfficeAgentModel(new(capture),new(){ApiKey="isolated-fixture"}).CompleteAsync(agent,"fixture",agent=="orion"?"bolt":"orion",context,[],default);
        using var json=JsonDocument.Parse(capture.Body);
        var schema=json.RootElement.GetProperty("tools")[0].GetProperty("input_schema");
        Assert.False(schema.TryGetProperty("anyOf",out _)); Assert.False(schema.TryGetProperty("oneOf",out _)); Assert.False(schema.TryGetProperty("allOf",out _));
        var branches=schema.GetProperty("properties").GetProperty("decision").GetProperty("anyOf").EnumerateArray().ToArray();
        Assert.NotEmpty(branches);
        foreach(var branch in branches) {
            var properties=branch.GetProperty("properties");var analysis=properties.GetProperty("analysis").GetProperty("properties");
            var assessment=analysis.GetProperty("assessment").GetProperty("properties");
            var action=assessment.GetProperty("action").GetProperty("const").GetString();
            var reason=assessment.GetProperty("reason_code").GetProperty("const").GetString();
            Assert.Equal(reason,properties.GetProperty("reason_code").GetProperty("const").GetString());
            Assert.Equal(action=="BUY"?"Up":action=="SELL"?"Down":"Uncertain",analysis.GetProperty("direction").GetProperty("const").GetString());
            Assert.False(action=="HOLD" && reason=="CriteriaMet");
            if(agent is "aegis" or "orion") {
                var proposal=properties.GetProperty("paper_proposal").GetProperty("properties");
                Assert.Equal(action,proposal.GetProperty("action").GetProperty("const").GetString());
                Assert.Equal(agent=="aegis" && reason=="RiskAllowed"?"AllowPaperExperiment":"Veto",proposal.GetProperty("risk_stance").GetProperty("const").GetString());
            }
        }
        // Real observed failure: neutral news + considered memory + CriteriaMet cannot coexist with HOLD.
        var rejected=Analysis(agent,"HOLD","CriteriaMet");
        Assert.False(OfficeTradingCriteria.Valid(rejected,context));
    }
    [Theory] [InlineData("aegis")] [InlineData("orion")]
    public async Task Coupled_envelope_preserves_risk_permission_and_directional_proposal_through_provider_parser(string agent) {
        var peers=new[]{Peer(0,"nova","BUY","CriteriaMet"),Peer(1,"lyra","HOLD","NoTechnicalTrigger"),Risk(2)};
        var context=Scope(Context(),agent,peers);var recipient=agent=="orion"?"bolt":"orion";
        var action=agent=="aegis"?"HOLD":"BUY";var reason=agent=="aegis"?"RiskAllowed":"CriteriaMet";
        var analysis=Analysis(agent,action,reason);
        var input=new {recommendation_code=agent=="aegis"?"ReviewLimits":"ObserveStrategy",recipient,evidence_ids=new[]{News.Id},stance="Wait",
            decision=new {reason_code=reason,analysis=new {hypothesis=analysis.Hypothesis,uncertainty=analysis.Uncertainty,next_lesson=analysis.NextLesson,direction=analysis.Direction,
                evidence=analysis.Evidence.Select(q=>new{evidence_id=q.EvidenceId,quote=q.Quote}),memory_ids=analysis.MemoryIds,technical_ids=analysis.TechnicalIds,
                assessment=new{action,news_effect="Neutral",memory_effect="Considered",reason_code=reason}},
                paper_proposal=new{action,evidence_ids=agent=="aegis"?Array.Empty<string>():new[]{News.Id},memory_ids=agent=="aegis"?Array.Empty<string>():new[]{Case(agent).ToString()},risk_stance=agent=="aegis"?"AllowPaperExperiment":"Veto"}}};
        var capture=new Capture{Response=JsonSerializer.Serialize(new{id="fixture",usage=new{input_tokens=10,output_tokens=10},stop_reason="tool_use",content=new[]{new{type="tool_use",name="register_message",input}}})};
        var completion=await new OfficeAgentModel(new(capture),new(){ApiKey="isolated-fixture"}).CompleteAsync(agent,"fixture",recipient,context,[],default);
        Assert.True(completion.Valid);Assert.Equal(action,completion.PaperProposal!.Action);Assert.Equal(reason,completion.ReasonCode);
        Assert.Equal(agent=="aegis"?"AllowPaperExperiment":"Veto",completion.PaperProposal.RiskStance);
    }
}
