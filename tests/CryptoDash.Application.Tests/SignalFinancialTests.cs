using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Anthropic;
using Xunit;
using static CryptoDash.Application.Tests.OfficeTradingCriteriaTests;

namespace CryptoDash.Application.Tests;

public class SignalFinancialTests
{
    static string V2(string agent, string cross = "CrossedAbove", decimal close = 8, bool memories = true, bool risk = true) {
        var root = JsonNode.Parse(Context(Technical(cross, close), memories: memories))!;
        root["decisionProtocol"] = SignalFinancialProtocol.Version; root["strategyAgent"] = agent == "orion" ? "lyra" : agent;
        return Scope(root.ToJsonString(), agent, agent == "orion" ? risk ? [Peer(0,"lyra","BUY","CriteriaMet"),Risk(1)] : [Peer(0,"lyra","BUY","CriteriaMet")] : []);
    }
    static JsonObject Input(string agent, string news = "Neutral", string memory = "Considered") => new() {
        ["news_effect"] = news, ["memory_effect"] = memory,
        ["analysis"] = new JsonObject {
            ["hypothesis"] = "O sinal fechado é elegível, e a notícia de Bitcoin é neutra neste intervalo.",
            ["uncertainty"] = "O caso Pending não comprova acerto; a próxima barra pode invalidar a hipótese.",
            ["next_lesson"] = "Comparar o fechamento futuro com esta hipótese sem presumir causalidade.",
            ["evidence"] = new JsonArray(new JsonObject { ["evidence_id"] = News.Id, ["quote"] = News.Title }),
            ["memory_ids"] = memory == "Unavailable" ? new JsonArray() : new JsonArray(Case(agent).ToString()),
            ["technical_ids"] = new JsonArray(agent == "lyra" ? "fixture/bands" : "fixture/sma")
        }
    };
    static (OfficeAnalysis Analysis, AiPaperProposal? Proposal)? Interpret(JsonObject input, string context, string agent) {
        using var doc = JsonDocument.Parse(input.ToJsonString());
        return SignalFinancialProtocol.Interpret(doc.RootElement, context, agent, agent == "orion" ? "bolt" : "orion");
    }

    [Theory]
    [InlineData("nova","CrossedAbove",8,"BUY")]
    [InlineData("nova","CrossedBelow",8,"SELL")]
    [InlineData("lyra","None",8,"BUY")]
    [InlineData("lyra","None",12,"SELL")]
    [InlineData("orion","None",8,"BUY")]
    public void Backend_derives_one_action_from_valid_neutral_news_pending_memory_and_technical_signal(string agent,string cross,decimal close,string action) {
        var context=V2(agent,cross,close);var result=Interpret(Input(agent),context,agent);
        Assert.NotNull(result);Assert.Equal(action,result.Value.Analysis.Assessment!.Action);
        Assert.Equal("CriteriaMet",result.Value.Analysis.Assessment.ReasonCode);
        Assert.Equal(action=="BUY"?"Up":"Down",result.Value.Analysis.Direction);
        if(agent=="orion") {Assert.Equal(action,result.Value.Proposal!.Action);Assert.Equal([News.Id],result.Value.Proposal.EvidenceIds);}
    }
    [Theory] [InlineData("action")] [InlineData("reason_code")] [InlineData("paper_proposal")] [InlineData("direction")] [InlineData("assessment")]
    public void Legacy_fields_are_rejected_rather_than_repaired_into_a_trade(string field) {
        var input=Input("orion"); input[field]="HOLD";
        Assert.Null(Interpret(input,V2("orion"),"orion"));
        input=Input("lyra");input["analysis"]![field]="CriteriaMet";
        Assert.Null(Interpret(input,V2("lyra"),"lyra"));
    }
    [Theory] [InlineData("Conflicts","NewsConflict")] [InlineData("Neutral","CriteriaMet")]
    public void News_conflict_remains_an_evidence_based_veto(string effect,string reason) {
        var result=Interpret(Input("lyra",effect),V2("lyra"),"lyra");Assert.NotNull(result);
        Assert.Equal(reason,result.Value.Analysis.Assessment!.ReasonCode);
        Assert.Equal(effect=="Conflicts"?"HOLD":"BUY",result.Value.Analysis.Assessment.Action);
    }
    [Fact] public void Missing_memory_and_missing_Aegis_continue_to_block() {
        var result=Interpret(Input("lyra",memory:"Unavailable"),V2("lyra",memories:false),"lyra");
        Assert.Equal("MemoryUnavailable",result!.Value.Analysis.Assessment!.ReasonCode);Assert.Equal("HOLD",result.Value.Analysis.Assessment.Action);
        var coordinator=Interpret(Input("orion"),V2("orion",risk:false),"orion");
        Assert.Equal("RiskVeto",coordinator!.Value.Analysis.Assessment!.ReasonCode);Assert.Equal("HOLD",coordinator.Value.Proposal!.Action);
    }
    [Fact] public void Forged_references_wrong_ID_types_foreign_memories_and_unsupported_effects_fail_closed() {
        var context=V2("orion");var input=Input("orion"); input["analysis"]!["evidence"]![0]!["evidence_id"]="fixture/bands";Assert.Null(Interpret(input,context,"orion"));
        input=Input("orion");input["analysis"]!["memory_ids"]=new JsonArray(Case("lyra").ToString());Assert.Null(Interpret(input,context,"orion"));
        input=Input("orion");input["memory_effect"]="AdverseReviewed";Assert.Null(Interpret(input,context,"orion"));
        input=Input("orion");input["news_effect"]="FinancialVeto";Assert.Null(Interpret(input,context,"orion"));
        Assert.Null(Interpret(Input("lyra"),Scope(Context(Technical(close:8)),"lyra"),"lyra"));
    }
    sealed class Provider : HttpMessageHandler {
        public string Body=""; public object Input=new {}; public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) {
            Calls++;Body=await request.Content!.ReadAsStringAsync(ct);
            return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new {id="fixture",usage=new {input_tokens=10,output_tokens=10},stop_reason="tool_use",
                content=new[]{new {type="tool_use",name="register_message",id="fixture",input=Input}}}))};
        }
    }
    [Theory] [InlineData(false)] [InlineData(true)] public async Task Actual_provider_parser_uses_v2_schema_and_rejects_injected_actions_without_retry(bool inject) {
        var decision=Input("orion");if(inject)decision["paper_proposal"]=new JsonObject{["action"]="HOLD"};
        var handler=new Provider{Input=new {recipient="bolt",recommendation_code="ObserveStrategy",stance="Wait",evidence_ids=new[]{News.Id},decision}};
        var model=new OfficeAgentModel(new HttpClient(handler),new(){ApiKey="fixture"});
        var result=await model.CompleteAsync("orion","Analista","bolt",V2("orion"),[],default);
        Assert.Equal(!inject,result.Valid);Assert.Equal(1,handler.Calls);
        if(!inject){Assert.Equal("BUY",result.PaperProposal!.Action);Assert.Equal("BUY",result.Analysis!.Assessment!.Action);}
        using var body=JsonDocument.Parse(handler.Body);var schema=body.RootElement.GetProperty("tools")[0].GetProperty("input_schema").GetProperty("properties").GetProperty("decision");
        Assert.False(schema.GetProperty("properties").TryGetProperty("paper_proposal",out _));
        Assert.False(schema.GetProperty("properties").GetProperty("analysis").GetProperty("properties").TryGetProperty("direction",out _));
    }

    static (TradingAccount Account,TradingWallet Wallet) WalletFixture() {
        var account=new TradingAccount{Environment="Paper",Paper=new(){State="Ready"}};
        var p=new TradingParameters{InitialCash=750,MaxExposureFraction=.5m,MaxDailyLossFraction=.03m,MaxDrawdownFraction=.10m,MaxOrdersPerDay=6,MinNotional=10,PriceTick=1};
        var w=new TradingWallet{AccountId=account.Id,InitialCash=750,InitialAssetCost=250,InitialQuantity=.001m,Cash=500,Quantity=.001m,CostBasis=250,HighWater=750,
            QuoteAsset="BRL",StrategyVersion=AiPaperPolicy.Version,ParametersJson=JsonSerializer.Serialize(p),FeedState="Ready"};
        account.Wallets.Add(w);return(account,w);
    }
    [Theory] [InlineData("BUY",false)] [InlineData("SELL",false)] [InlineData("BUY",true)]
    public void Preview_is_pure_and_matches_actual_authorization(string action,bool exposureFull) {
        var(a,w)=WalletFixture();var price=250000m;
        if(exposureFull){price=266560;w.Quantity=.0013871939m;w.Cash=372.85553255m;}
        var before=JsonSerializer.Serialize(a);
        var gate=TradingEngine.PreviewAiPaper(a,w,action,price,Now,true);
        Assert.Equal(before,JsonSerializer.Serialize(a));Assert.Empty(w.Decisions);
        var actual=TradingEngine.RecordAiPaper(a,w,Guid.NewGuid(),action,price,Now,true,"fixture");
        Assert.Equal(gate.Allowed,actual.RiskAllowed);Assert.Equal(gate.PlannedLoss,actual.PlannedLoss);
        Assert.Equal(gate.Allowed,actual.Orders.Count==1);
        if(gate.Allowed)Assert.Equal(gate.Quantity,actual.Orders.Single().Quantity);
        else {Assert.Equal("ExposureBelowMinimum",gate.Code);Assert.Equal(372.85553255m,w.Cash);Assert.Equal(5.229594016m,gate.ExposureRoom);Assert.Equal(0,w.LockedCash);}
    }
    [Theory] [InlineData("cash","CashBelowMinimum")] [InlineData("rounding","QuantityBelowMinimum")]
    [InlineData("paused","Paused")] [InlineData("ledger","LedgerMismatch")] [InlineData("feed","FeedNotReady")]
    [InlineData("sell","AssetBelowMinimum")] [InlineData("drawdown","DrawdownLimit")]
    public void Distinct_financial_reasons_do_not_relabel_a_technical_signal(string mode,string code) {
        var(a,w)=WalletFixture();var action="BUY";
        if(mode=="cash"){w.Cash=1;w.HighWater=251;}
        if(mode=="rounding")w.ParametersJson=JsonSerializer.Serialize(TradingEngine.Parameters(w) with {QuantityStep=1});
        if(mode=="paused")a.Paused=true;
        if(mode=="feed")w.FeedState="Recovering";
        if(mode=="sell"){action="SELL";w.Quantity=.00001m;}
        if(mode=="drawdown")w.HighWater=1000;
        var gate=TradingEngine.PreviewAiPaper(a,w,action,250000,Now,mode!="ledger");
        Assert.False(gate.Allowed);Assert.Equal(code,gate.Code);Assert.Equal(action,gate.Action);Assert.Empty(w.Decisions);
    }
}
