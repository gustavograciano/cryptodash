using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.Persistence;
using System.Text.Json;
using Xunit;

namespace CryptoDash.Application.Tests;

public class ParallelStrategyRoutingTests
{
    const long At=1796739300000;
    static OfficeTechnicalSnapshot Technical(string cross="None") => new(OfficeTechnicals.Version,"fixture","Ready","fixture",At,
        OfficeTechnicals.IntradayDatasetId,"BTCBRL","15m","params",5,20,At-21*900000,At-1,21,8,
        new("sma",11,10,9,10,"Above",cross),new("bands",10,9,11,.1m,"BelowLower",-20));
    [Fact] public void A_trigger_in_Lyra_does_not_spend_AI_for_Nova() {
        Assert.Equal("NoTrigger",OfficeMeetingSchedule.Assess(Technical(),[],At,120,"Ready",true,false,"nova").State);
        Assert.Equal("Eligible",OfficeMeetingSchedule.Assess(Technical(),[],At,120,"Ready",true,false,"lyra").State);
        Assert.Equal("Eligible",OfficeMeetingSchedule.Assess(Technical("CrossedAbove"),[],At,120,"Ready",true,false,"nova").State);
    }
    static string Context(string selected) => JsonSerializer.Serialize(new {
        strategyAgent=selected,criteriaProtocol=OfficeTradingCriteria.Version,technical=Technical("CrossedAbove"),
        paperMandate=new{policy=AiPaperPolicy.Version,paperOnly=true},observedAt=At,
        wallet=new{walletId=Guid.Empty,Paused=false},audit=new{Reconciled=true},feed=new{State="Ready"},memory=Array.Empty<object>(),
        knowledge=new OfficeKnowledgeSnapshot(true,At,120,600,[],[])
    });
    static OfficeAgentTurn Peer(string agent,string action) => new(1,agent,"orion","Anthropic","Recorded","fixture","Wait",At,
        Analysis:new("fixture","fixture","fixture",action=="BUY"?"Up":"Down",[],[],Assessment:new(action,"Neutral","Considered","CriteriaMet")));
    [Theory][InlineData("nova","lyra")][InlineData("lyra","nova")]
    public void Other_strategys_advice_cannot_authorize_the_sleeve_and_is_not_a_consultation_target(string owner,string other) {
        var raw=Context(owner);var wrong=OfficeTradingCriteria.Read(OfficeTradingCriteria.Context(raw,"orion","bolt",[Peer(other,"BUY")],At))!;
        Assert.Equal("HOLD",wrong.CandidateAction);Assert.Equal("NoEligibleSetup",wrong.BaseReason);Assert.Equal(owner,Assert.Single(wrong.Setups).AgentId);
        var own=OfficeTradingCriteria.Read(OfficeTradingCriteria.Context(raw,"orion","bolt",[Peer(owner,"BUY"),Peer(other,"SELL")],At))!;
        Assert.Equal("BUY",own.CandidateAction);Assert.NotEqual("ConflictingSetups",own.BaseReason);
        Assert.False(ParallelPaperPolicy.AllowsConsultation(raw,other));Assert.True(ParallelPaperPolicy.AllowsConsultation(raw,"macro"));
        using var scoped=JsonDocument.Parse(OfficeSpecialists.ForCall(raw,"orion",true,At));
        Assert.DoesNotContain(other,scoped.RootElement.GetProperty("consultationTargets").EnumerateArray().Select(x=>x.GetString()));
    }
    [Fact] public async Task Working_memory_is_selected_by_wallet_before_global_recent_limits() {
        using var db=new TestDb();var nova=Guid.NewGuid();var lyra=Guid.NewGuid();
        var analysis=JsonSerializer.Serialize(new OfficeAnalysis("fixture","fixture","fixture","Uncertain",[],[]));
        for(var i=0;i<150;i++) {
            var run=new OfficeAgentRun{UserId=1,WalletId=i==0?nova:lyra,Fingerprint="memory-"+i,CreatedAt=At+i};db.Db.Add(run);
            db.Db.Add(new OfficeLearningNote{RunId=run.Id,UserId=1,WalletId=run.WalletId,AgentId="orion",CreatedAt=At+i,Environment="Paper",Symbol="BTCBRL",StrategyVersion=AiPaperPolicy.Version,AnalysisJson=analysis,State="Pending"});
        }
        await db.Db.SaveChangesAsync();var rows=await new OfficeLearningStore(db.NewContext(),new(TimeProvider.System)).ReadWalletAsync(1,nova,default);
        Assert.Equal(nova,Assert.Single(rows).WalletId);Assert.Empty(await new OfficeLearningStore(db.NewContext(),new(TimeProvider.System)).ReadWalletAsync(2,nova,default));
    }
}
