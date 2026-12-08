using System.Text.Json;
using System.Text.Json.Nodes;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.Jobs;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static CryptoDash.Application.Tests.OfficeTradingCriteriaTests;

namespace CryptoDash.Application.Tests;

public class SignalFinancialApplicationTests
{
    sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow()=>DateTimeOffset.FromUnixTimeMilliseconds(Now+1000); }
    sealed class Knowledge(bool available) : IOfficeKnowledge {
        public Task<OfficeKnowledgeSnapshot> GetAsync(CancellationToken ct)=>Task.FromResult(new OfficeKnowledgeSnapshot(true,Now,120,600,[],available?[News]:[]));
        public Task RefreshAsync(CancellationToken ct)=>Task.CompletedTask;
    }
    [Theory] [InlineData("allowed")] [InlineData("exposure")] [InlineData("risk")] [InlineData("expired-news")] [InlineData("rules")]
    public async Task Real_applier_preserves_candidate_and_revalidates_finance_sources_risk_freeze_and_idempotency(string mode) {
        using var db=new TestDb();var clock=new Clock();db.Db.Users.Add(new(){Id=1,Email="v2@fixture",PasswordHash="fixture"});
        db.Db.Add(AiPaperPolicy.Dataset(clock.GetUtcNow()));
        var account=new TradingAccount{UserId=1,Environment="Paper"};account.Paper=new(){AccountId=account.Id,State="Ready",LastEventTime=Now,LastPrice=mode=="exposure"?266560:250000};
        var parameters=new TradingParameters{InitialCash=750,MaxExposureFraction=.5m,MaxDailyLossFraction=.03m,MaxDrawdownFraction=.10m,MaxOrdersPerDay=6,MinNotional=10,PriceTick=1};
        var wallet=new TradingWallet{Id=Wallet,AccountId=account.Id,DatasetId=AiPaperPolicy.DatasetId,QuoteAsset="BRL",StrategyVersion=AiPaperPolicy.Version,
            ParametersJson=JsonSerializer.Serialize(parameters),InitialCash=750,InitialAssetCost=250,InitialQuantity=mode=="exposure"?.0014m:.001m,
            Cash=500,CostBasis=250,Quantity=mode=="exposure"?.0014m:.001m,FeedState="Ready",HighWater=750};
        account.Wallets.Add(wallet);account.AiScenario=new(){UserId=1,AccountId=account.Id,WalletId=wallet.Id,IdempotencyKey=SignalFinancialProtocol.Experiment+":lyra",
            PolicyVersion=AiPaperPolicy.Version,StartedAt=Now-10000,EndsAt=Now+86400000,InitialBtcBrl=250,InitialCashBrl=500,SeedQuantity=wallet.Quantity,SeedPrice=250/wallet.Quantity};
        var profile=new AiPaperFrozenProfile("fixture-v2");var rules=profile.Rules(AiPaperFrozenProfile.Hash(wallet.ParametersJson),"lyra");
        db.Db.Add(account);db.Db.Add(new AiPaperExtension{UserId=1,WalletId=wallet.Id,FrozenAt=Now-10000,EndsAt=Now+86400000,RulesJson=rules,RulesHash=AiPaperFrozenProfile.Hash(rules)});
        var root=JsonNode.Parse(Context(Technical(close:8)))!;root["decisionProtocol"]=SignalFinancialProtocol.Version;root["strategyAgent"]="lyra";
        var peer=Peer(0,"lyra","BUY","CriteriaMet");var risk=Risk(1);
        var final=new OfficeAgentTurn(2,"orion","bolt","Anthropic","Recorded",OfficeSpecialists.Recommendations["ObserveStrategy"],"Wait",Now,ReasonCode:"CriteriaMet",
            Analysis:Analysis("orion","BUY","CriteriaMet"),PaperProposal:new("BUY",[News.Id],[Case("orion").ToString()]));
        var turns=mode=="risk"?new[]{peer,final}:new[]{peer,risk,final};
        var run=new OfficeAgentRun{UserId=1,WalletId=wallet.Id,State="Completed",CreatedAt=Now,CompletedAt=Now,Fingerprint="v2-apply",ContextJson=root.ToJsonString(),TurnsJson=JsonSerializer.Serialize(turns)};
        db.Db.Add(run);await db.Db.SaveChangesAsync();
        var services=new ServiceCollection();services.AddSingleton<TimeProvider>(clock);services.AddScoped(_=>db.NewContext());
        services.AddScoped<ITradingRepository,TradingRepository>();services.AddScoped<IPaperRepository,PaperRepository>();services.AddScoped<IAiPaperRepository,AiPaperRepository>();
        services.AddScoped<IParallelPaperRepository,ParallelPaperRepository>();services.AddSingleton<IOfficeKnowledge>(new Knowledge(mode!="expired-news"));
        services.AddSingleton(mode=="rules"?new AiPaperFrozenProfile("changed"):profile);services.AddScoped<IAiPaperFreezeGate,AiPaperFreezeGate>();
        using var provider=services.BuildServiceProvider();
        var applier=new AiPaperApplier(provider.GetRequiredService<IServiceScopeFactory>(),new(){Enabled=true},new(){OwnerUserId=1,DailyBudgetUsd=10},new(){Enabled=true},clock,NullLogger<AiPaperApplier>.Instance);
        await applier.ApplyPendingAsync(default);await applier.ApplyPendingAsync(default);
        var stored=await db.NewContext().Set<AiPaperIntent>().SingleAsync();
        using var evidence=JsonDocument.Parse(stored.EvidenceJson);var trace=evidence.RootElement.GetProperty("Trace");
        Assert.Equal("BUY",trace.GetProperty("TechnicalSignal").GetString());Assert.Equal("BUY",trace.GetProperty("StrategyAction").GetString());
        Assert.Equal(mode=="allowed",trace.GetProperty("OrderCreated").GetBoolean());
        Assert.Equal(mode=="allowed"?"BUY":"HOLD",trace.GetProperty("ApplicationAction").GetString());
        var storedAccount=(await new TradingRepository(db.NewContext(),clock).FindWalletAsync(1,wallet.Id,default))!;var w=storedAccount.Wallets.Single();
        Assert.Equal(mode=="allowed"?1:0,w.Decisions.SelectMany(d=>d.Orders).Count());Assert.True(TradingEngine.Reconciles(w));
        if(mode=="exposure"){Assert.Equal("ExposureBelowMinimum",trace.GetProperty("FinancialGate").GetProperty("Code").GetString());Assert.Equal(500,w.Cash);Assert.Equal(0,w.LockedCash);}
    }
}
