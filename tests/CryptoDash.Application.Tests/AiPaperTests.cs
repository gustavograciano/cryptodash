using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.Persistence;
using CryptoDash.Infrastructure.External.Binance;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CryptoDash.Application.Tests;

public sealed class AiPaperTests
{
    const long Now = 1796670000000;
    sealed class Clock : TimeProvider { public long Value = Now; public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Value); }
    sealed class Quote : IAiPaperQuoteFeed { public int Calls; public Task<AiPaperQuote> QuoteAsync(CancellationToken ct) { Calls++; return Task.FromResult(new AiPaperQuote(249999,250001,.00001m,1,10,Now,"public-fixture")); } }
    static (TradingAccount A, TradingWallet W) Wallet() {
        var p = new TradingParameters { InitialCash = 1500, MaxExposureFraction = .5m, MaxDailyLossFraction = .03m, MaxOrdersPerDay = 6, PriceTick = 1, MinNotional = 10 };
        var a = new TradingAccount { UserId = 1, Environment = "Paper", Paper = new() { State = "Ready", ActivatedAt = DateTimeOffset.FromUnixTimeMilliseconds(Now - 1000) } };
        var w = new TradingWallet { AccountId = a.Id, DatasetId = AiPaperPolicy.DatasetId, QuoteAsset = "BRL", StrategyVersion = AiPaperPolicy.Version,
            ParametersJson = JsonSerializer.Serialize(p), InitialCash = 1500, InitialAssetCost = 500, InitialQuantity = .002m, Cash = 1000, Quantity = .002m,
            CostBasis = 500, HighWater = 1500, FeedState = "Ready", BenchmarkQuantity = .002m, BenchmarkCash = 1000, BenchmarkObservationId = "seed", PositionStop = 245000, PositionTarget = 260000 };
        var seed = new TradingDecision { WalletId = w.Id, OpenTime = Now - 1000, CloseTime = Now - 1000, Equity = 1500, Signal = "SALDO_INICIAL" };
        w.PositionDecisionId = seed.Id; w.Decisions.Add(seed); a.Wallets.Add(w); a.Paper.AccountId = a.Id; return (a,w);
    }
    static PaperMarketEvent Event(long at, decimal price = 250000) { var open = at / 3600000 * 3600000; return new("event-"+at,at,false,new(open,open+3599999,price,price,price,price,1),"{}",DateTimeOffset.FromUnixTimeMilliseconds(at),"BTCBRL"); }

    [Fact] public void Seeded_BTC_is_opening_balance_not_a_fill_and_buy_uses_strictly_later_price_with_BRL_fees() {
        var (a,w)=Wallet(); Assert.True(TradingEngine.Reconciles(w)); Assert.Equal(1500,TradingEngine.Equity(w,250000));
        var id=Guid.NewGuid(); var d=TradingEngine.RecordAiPaper(a,w,id,"BUY",250000,Now,true,"News and memory fixture");
        var order=Assert.Single(d.Orders); Assert.True(order.ReservedCash<=150); Assert.Empty(order.Fills);
        TradingEngine.ObservePaper(a,w,Event(Now),true); Assert.Empty(order.Fills);
        TradingEngine.ObservePaper(a,w,Event(Now+1000,250100),true); var fill=Assert.Single(order.Fills);
        Assert.True(fill.Price>250100); Assert.Equal("BRL",fill.CommissionAsset); Assert.True(TradingEngine.Reconciles(w));
        Assert.Same(d,TradingEngine.RecordAiPaper(a,w,id,"BUY",250000,Now,true,"duplicate")); Assert.Single(d.Orders);
        Assert.Equal(.002m,w.BenchmarkQuantity); Assert.Equal(1000,w.BenchmarkCash);
    }
    [Fact] public void Selling_initial_BTC_preserves_dust_cost_basis_and_reconciles_after_protection() {
        var (a,w)=Wallet(); w.InitialQuantity=w.Quantity=.002003m;
        var d=TradingEngine.RecordAiPaper(a,w,Guid.NewGuid(),"SELL",250000,Now,true,"direction down");
        TradingEngine.ObservePaper(a,w,Event(Now+1000),true);
        Assert.Equal(.000003m,w.Quantity); Assert.True(w.CostBasis>0); Assert.True(TradingEngine.Reconciles(w)); Assert.Single(d.Orders);
        TradingEngine.ObservePaper(a,w,Event(Now+2000,240000),true); Assert.Single(d.Orders); Assert.True(TradingEngine.Reconciles(w));
    }
    [Theory] [InlineData(true,"Ready",true)] [InlineData(false,"Stale",true)] [InlineData(false,"Ready",false)]
    public void Paused_stale_or_unreconciled_account_cannot_create_intent(bool paused,string feed,bool reconciled) {
        var (a,w)=Wallet(); a.Paused=paused; w.FeedState=feed;
        Assert.Empty(TradingEngine.RecordAiPaper(a,w,Guid.NewGuid(),"BUY",250000,Now,reconciled,"test").Orders);
    }
    [Fact] public async Task Activation_is_owner_scoped_idempotent_and_survives_new_context_without_extra_quote_or_fabricated_fills() {
        using var db=new TestDb(); db.Db.Users.Add(new User { Id=1,Email="paper@fixture",PasswordHash="fixture" }); await db.Db.SaveChangesAsync();
        var clock=new Clock();var quote=new Quote();
        AiPaperService Service(AppDbContext context) {
            var repo=new TradingRepository(context,clock); var paper=new PaperRepository(context,clock); var view=new TradingService(repo,new BinanceDatasetSource(),paper,clock,new(){Enabled=true});
            return new(new AiPaperRepository(context),repo,view,quote,new(){Enabled=true},new(){OwnerUserId=1},clock);
        }
        var report=await Service(db.Db).StartAsync(1,new(),default); Assert.Equal(1500,report.Scenario.LastEquityBrl); Assert.Equal(0,report.ResultBrl); Assert.True(report.Wallet.Reconciled);
        Assert.All(report.Wallet.Decisions,d=>Assert.Empty(d.Orders)); Assert.Equal(1000,report.Wallet.FreeCash); Assert.Equal(.002m,report.Wallet.FreeQuantity);
        var restored=await Service(db.NewContext()).StartAsync(1,new(),default); Assert.Equal(report.Scenario.WalletId,restored.Scenario.WalletId); Assert.Equal(1,quote.Calls);
        Assert.Null(await Service(db.NewContext()).CurrentAsync(2,default));
        await Assert.ThrowsAsync<KeyNotFoundException>(()=>Service(db.NewContext()).GetAsync(2,report.Scenario.WalletId,default));
        var paperRepo=new PaperRepository(db.NewContext(),clock);
        Assert.Empty(await paperRepo.AccountIdsAsync(default)); Assert.Single(await paperRepo.AccountIdsForDatasetAsync(AiPaperPolicy.DatasetId,default));
        var service=new PaperService(new TradingRepository(db.Db,clock),new PaperRepository(db.Db,clock),clock,new(){Enabled=true});
        Assert.False(await service.AcceptAsync(report.Wallet.Summary.AccountId,Event(Now+1) with { Symbol="BTCUSDT" },default));
    }
    static (OfficeAgentRun Run,OfficeKnowledgeSnapshot News) Run() {
        var memory=Guid.NewGuid(); var news=new OfficeKnowledgeSnapshot(true,Now,120,600,[],[new("n","fed","A relevant source excerpt","https://www.federalreserve.gov/",Now-1000,Now,Now+600000)]);
        var analysis=new OfficeAnalysis("Uma hipótese condicional para a trajetória de BTC.","A relação é incerta e faltam outras evidências.","Comparar com observações futuras sem presumir causa.","Up",[new("n","A relevant source excerpt")],[memory.ToString()]);
        var context=JsonSerializer.Serialize(new { paperMandate=new { policy=AiPaperPolicy.Version,paperOnly=true },teamProtocol=OfficeSpecialists.Version,
            knowledge=news,memory=new[]{new OfficeMemory(memory,Guid.NewGuid(),"orion",Now-10000,"Paper","BTCBRL",AiPaperPolicy.Version,analysis,"Pending",null,null,null,null,"")},research=Array.Empty<object>() });
        var turns=new[]{new OfficeAgentTurn(0,"aegis","orion","Anthropic","Recorded",OfficeSpecialists.Recommendations["ReviewLimits"],"Wait",Now,ReasonCode:"IndependentStrategies",PaperProposal:new("HOLD",[],[],"AllowPaperExperiment")),
            new OfficeAgentTurn(1,"orion","bolt","Anthropic","Recorded",OfficeSpecialists.Recommendations["ObserveStrategy"],"Wait",Now,ReasonCode:"IndependentStrategies",Analysis:analysis,PaperProposal:new("BUY",["n"],[memory.ToString()]))};
        return(new(){Id=Guid.NewGuid(),State="Completed",CreatedAt=Now-100,CompletedAt=Now,ContextJson=context,TurnsJson=JsonSerializer.Serialize(turns)},news);
    }
    [Fact] public void Paper_proposal_requires_news_memory_risk_review_and_unexpired_completed_meeting() {
        var (run,news)=Run(); Assert.Equal("BUY",AiPaperDecisionPolicy.Evaluate(run,Now+1000,news).Action);
        Assert.Equal("HOLD",AiPaperDecisionPolicy.Evaluate(run,Now+181000,news).Action);
        Assert.Equal("HOLD",AiPaperDecisionPolicy.Evaluate(run,Now+1000,news with{Items=[]}).Action);
        run.State="NeedsReview";Assert.Equal("HOLD",AiPaperDecisionPolicy.Evaluate(run,Now+1000,news).Action);
        run.State="Completed";var turns=OfficeAgentService.Turns(run).ToArray();turns[0]=turns[0] with{PaperProposal=new("HOLD",[],[],"Veto")};run.TurnsJson=JsonSerializer.Serialize(turns);
        Assert.Equal("HOLD",AiPaperDecisionPolicy.Evaluate(run,Now+1000,news).Action);
        Assert.False(AiPaperDecisionPolicy.Valid(new("BUY",["n"],[]),run.ContextJson,turns[1].Analysis,"orion","bolt"));
    }
    [Fact] public void Retrieved_cases_keep_their_identity_without_exposing_nested_unavailable_memory_citations() {
        var (run,_)=Run();var scoped=OfficeLearningPolicy.Context(run.ContextJson,"orion");
        using var original=JsonDocument.Parse(run.ContextJson);using var call=JsonDocument.Parse(scoped);
        var before=original.RootElement.GetProperty("memory")[0];var after=call.RootElement.GetProperty("memory")[0];
        Assert.Equal(before.GetProperty("Id").GetString(),after.GetProperty("Id").GetString());
        Assert.NotEmpty(before.GetProperty("Analysis").GetProperty("MemoryIds").EnumerateArray());
        Assert.Empty(after.GetProperty("Analysis").GetProperty("MemoryIds").EnumerateArray());
    }
    [Fact] public async Task Intent_and_reservation_commit_once_and_stale_account_cannot_overwrite_pause() {
        using var fixture=new TestDb(); var db=fixture.Db; var clock=new Clock();
        db.Users.Add(new User{Id=1,Email="atomic@fixture",PasswordHash="fixture"}); db.Add(AiPaperPolicy.Dataset(clock.GetUtcNow()));
        var (account,wallet)=Wallet(); db.Add(account); var (run,_)=Run();run.UserId=1;run.WalletId=wallet.Id;run.Fingerprint="fixture-run";db.Add(run);await db.SaveChangesAsync();
        var staleDb=fixture.NewContext();var staleRepo=new TradingRepository(staleDb,clock);var stale=await staleRepo.GetAsync(1,account.Id,default);
        var authoritative=fixture.NewContext();var currentRepo=new TradingRepository(authoritative,clock);var current=await currentRepo.GetAsync(1,account.Id,default);
        var w=current!.Wallets.Single(); TradingEngine.RecordAiPaper(current,w,run.Id,"BUY",250000,Now,true,"fixture");
        await new AiPaperRepository(authoritative).CommitAsync(new(){Id=run.Id,UserId=1,WalletId=w.Id,CreatedAt=Now},current,default);
        Assert.NotNull(await new AiPaperRepository(fixture.NewContext()).IntentAsync(run.Id,default));
        stale!.Paused=true;await Assert.ThrowsAsync<TradingConflictException>(()=>staleRepo.SaveAsync(stale,default));
        var restored=await new TradingRepository(fixture.NewContext(),clock).GetAsync(1,account.Id,default);
        Assert.Single(restored!.Wallets.Single().Decisions.SelectMany(d=>d.Orders)); Assert.True(TradingEngine.Reconciles(restored.Wallets.Single()));
        var repeat=fixture.NewContext();var repeatAccount=await new TradingRepository(repeat,clock).GetAsync(1,account.Id,default);
        await Assert.ThrowsAsync<TradingConflictException>(()=>new AiPaperRepository(repeat).CommitAsync(new(){Id=run.Id,UserId=1,WalletId=w.Id},repeatAccount!,default));
        Assert.Single(await fixture.NewContext().Set<AiPaperIntent>().ToListAsync());
    }
    [Fact] public async Task Day_end_cancels_discretionary_intents_and_freezes_mark_but_does_not_replay_missing_prices() {
        using var fixture=new TestDb();var db=fixture.Db;var clock=new Clock();db.Users.Add(new User{Id=1,Email="end@fixture",PasswordHash="fixture"});db.Add(AiPaperPolicy.Dataset(clock.GetUtcNow()));
        var (a,w)=Wallet();a.Paper!.LastClosedOpenTime=Now/3600000*3600000-3600000;
        a.AiScenario=new(){UserId=1,AccountId=a.Id,WalletId=w.Id,StartedAt=Now-1000,EndsAt=Now+5000,LastMarkAt=Now-1000,LastEquityBrl=1500,LastPriceBrl=250000};
        db.Add(a);await db.SaveChangesAsync();
        var service=new PaperService(new TradingRepository(db,clock),new PaperRepository(db,clock),clock,new(){Enabled=true});
        clock.Value=Now+1000;await service.AcceptAsync(a.Id,Event(clock.Value,251000),default); Assert.Equal(1502,a.AiScenario.LastEquityBrl);
        var d=TradingEngine.RecordAiPaper(a,w,Guid.NewGuid(),"SELL",251000,clock.Value,true,"fixture");await new TradingRepository(db,clock).SaveAsync(a,default);
        clock.Value=Now+6000;await service.AcceptAsync(a.Id,Event(clock.Value,252000),default);
        Assert.True(a.Paused); Assert.Equal(1502,a.AiScenario.LastEquityBrl);Assert.Equal(Now+1000,a.AiScenario.LastMarkAt); Assert.Empty(Assert.Single(d.Orders).Fills);
    }
}
