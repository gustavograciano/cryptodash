using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.Persistence;
using CryptoDash.Infrastructure.External.Binance;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Xunit;

namespace CryptoDash.Application.Tests;

public class ParallelPaperTests
{
    const long Now = 1796740000000;
    sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Now); }
    sealed class Quote : IAiPaperQuoteFeed { public int Calls; public Task<AiPaperQuote> QuoteAsync(CancellationToken ct) { Calls++;return Task.FromResult(new AiPaperQuote(249999,250001,.00001m,1,10,Now,"fixture")); } }
    sealed class Parent : IParallelPaperParent { public int Calls; public Task<ParallelPaperAnchor> AnchorAsync(int userId, Guid id, CancellationToken ct) { Calls++;return Task.FromResult(new ParallelPaperAnchor(id,Now+7L*86400000,"original-frozen")); } }
    sealed class NoModel : IOfficeAgentModel { public Task<OfficeAgentCompletion> CompleteAsync(string a,string b,string c,string d,IReadOnlyList<OfficeAgentTurn> e,CancellationToken ct) => throw new InvalidOperationException("Read-only report must not call a model"); }
    sealed class Research : IResearchStudy { public string ReportSha256 => "fixture"; public ResearchReport Report => new("fixture","fixture",DateTimeOffset.UnixEpoch,new("fixture","fixture",0,0,0,"fixture","fixture"),1,false,"fixture",[]); }
    static ParallelPaperService Service(AppDbContext db, Quote quote, Parent parent, string protocol = ParallelPaperPolicy.Version) {
        var clock=new Clock();var trading=new TradingRepository(db,clock);var paper=new PaperRepository(db,clock);
        var view=new TradingService(trading,new BinanceDatasetSource(),paper,clock,new(){Enabled=true});var repository=new AiPaperRepository(db);
        var profile=new AiPaperFrozenProfile("fixed-fixture");var budget=new OfficeAgentStore(db);var config=new OfficeAgentOptions{OwnerUserId=1,DailyBudgetUsd=10};
        var agents=new OfficeAgentService(budget,new NoModel(),config,view,new Research(),new(clock),mandates:repository,frozenGate:new AiPaperFreezeGate(repository,profile));
        return new(new ParallelPaperRepository(db),parent,trading,quote,new(repository,trading,view,quote,new(){Enabled=true},config,clock,profile),agents,profile,
            new(){Enabled=true,Protocol=protocol,ParentWalletId=Guid.Parse("00000000-0000-0000-0000-000000000001")},config,budget,clock);
    }
    static async Task Seed(TestDb db) {db.Db.Users.Add(new User{Id=1,Email="parallel@fixture",PasswordHash="fixture"});await db.Db.SaveChangesAsync();}
    [Theory] [InlineData(ParallelPaperPolicy.Version)] [InlineData(SignalFinancialProtocol.Experiment)] public async Task Atomic_split_is_750_each_with_same_quote_no_fills_and_idempotent_after_restart(string protocol) {
        using var db=new TestDb();await Seed(db);var quote=new Quote();var parent=new Parent();
        var r=await Service(db.Db,quote,parent,protocol).StartAsync(1,default);Assert.Equal(protocol,r.Experiment.Protocol);Assert.Equal(1500,r.Total.InitialBrl);Assert.Equal(1500,r.Total.EquityBrl);Assert.Equal(0,r.Total.NetBrl);
        Assert.Equal(2,r.Sleeves.Count);Assert.NotEqual(r.Experiment.NovaWalletId,r.Experiment.LyraWalletId);Assert.Equal(1,quote.Calls);
        foreach(var s in r.Sleeves) {
            Assert.Equal(750,s.Report.Wallet.Summary.InitialCash);Assert.Equal(500,s.Report.Wallet.FreeCash);Assert.Equal(.001m,s.Report.Wallet.FreeQuantity);
            Assert.Equal(0,s.Report.Attribution!.RealizedBrl);Assert.Equal("Frozen",s.Report.Freeze!.State);Assert.True(s.Report.Wallet.Reconciled);
            Assert.Empty(s.Report.Wallet.Decisions.SelectMany(d=>d.Orders));
        }
        Assert.NotEqual(r.Sleeves[0].Report.Freeze!.Record.RulesHash,r.Sleeves[1].Report.Freeze!.Record.RulesHash);
        var again=await Service(db.NewContext(),quote,parent,protocol).StartAsync(1,default);
        Assert.Equal(r.Experiment.Id,again.Experiment.Id);Assert.Equal(r.Experiment.EndsAt,again.Experiment.EndsAt);Assert.Equal(1,quote.Calls);Assert.Equal(1,parent.Calls);
        Assert.Equal(2,await db.NewContext().Set<AiPaperScenario>().CountAsync());
        await Assert.ThrowsAsync<KeyNotFoundException>(()=>Service(db.NewContext(),quote,parent).CurrentAsync(2,default));
        await Assert.ThrowsAsync<KeyNotFoundException>(()=>Service(db.NewContext(),quote,parent).StartAsync(2,default));
    }
    [Fact] public async Task One_sleeves_valuation_and_AI_cost_do_not_change_the_other_sleeve() {
        using var db=new TestDb();await Seed(db);var quote=new Quote();var parent=new Parent();var service=Service(db.Db,quote,parent);var r=await service.StartAsync(1,default);
        var nova=await db.Db.Set<AiPaperScenario>().SingleAsync(s=>s.WalletId==r.Experiment.NovaWalletId);nova.LastPriceBrl=255000;nova.LastEquityBrl=755;
        var run=new OfficeAgentRun{UserId=1,WalletId=nova.WalletId,Fingerprint="nova-cost",CreatedAt=Now};db.Db.Add(run);
        db.Db.Add(new OfficeAgentCall{RunId=run.Id,UserId=1,CreatedAt=Now,ActualMicros=1000000,State="Rejected"});await db.Db.SaveChangesAsync();
        var result=(await Service(db.NewContext(),quote,parent).CurrentAsync(1,default))!;
        var n=result.Sleeves.Single(s=>s.AgentId=="nova").Report.Attribution!;var l=result.Sleeves.Single(s=>s.AgentId=="lyra").Report.Attribution!;
        Assert.Equal(5,n.TradingResultBrl);Assert.Equal(0,n.RealizedBrl);Assert.Equal(5,n.UnrealizedBrl);Assert.Equal(AiPaperAccounting.UsdBrlRate,n.AiCostBrl);
        Assert.Equal(0,l.TradingResultBrl);Assert.Equal(0,l.AiCostBrl);Assert.Equal(1505,result.Total.EquityBrl);Assert.Equal(5-AiPaperAccounting.UsdBrlRate,result.Total.NetBrl);
    }
    [Fact] public async Task Trading_Nova_reserves_only_her_money_with_75_max_and_keeps_Lyra_unchanged() {
        using var db=new TestDb();await Seed(db);var r=await Service(db.Db,new Quote(),new Parent()).StartAsync(1,default);
        var repo=new TradingRepository(db.NewContext(),new Clock());var a=(await repo.FindWalletAsync(1,r.Experiment.NovaWalletId,default))!;var w=a.Wallets.Single();w.FeedState="Ready";a.Paper!.State="Ready";
        var decision=TradingEngine.RecordAiPaper(a,w,Guid.NewGuid(),"BUY",250000,Now+1000,true,"fixture");Assert.Single(decision.Orders);Assert.InRange(w.LockedCash,.01m,75m);
        await repo.SaveAsync(a,default);
        var lyra=(await new TradingRepository(db.NewContext(),new Clock()).FindWalletAsync(1,r.Experiment.LyraWalletId,default))!.Wallets.Single();
        Assert.Equal(500,lyra.Cash);Assert.Equal(0,lyra.LockedCash);Assert.Equal(.001m,lyra.Quantity);Assert.True(TradingEngine.Reconciles(w));
    }
    [Fact] public async Task Combined_six_slot_limit_blocks_a_seventh_intent_without_committing_its_reservation() {
        using var db=new TestDb();await Seed(db);var r=await Service(db.Db,new Quote(),new Parent()).StartAsync(1,default);
        for(var i=0;i<6;i++) {
            var run=new OfficeAgentRun{UserId=1,WalletId=r.Experiment.LyraWalletId,Fingerprint="slot-"+i,CreatedAt=Now};db.Db.Add(run);
            db.Db.Add(new AiPaperIntent{Id=run.Id,UserId=1,WalletId=r.Experiment.LyraWalletId,CreatedAt=Now});
            db.Db.Add(new ParallelPaperOrderSlot{UserId=1,DayUtc=OfficeAgentPolicy.Day(Now),Slot=i,IntentId=run.Id});
        }
        var seventh=new OfficeAgentRun{UserId=1,WalletId=r.Experiment.NovaWalletId,Fingerprint="seventh",CreatedAt=Now};db.Db.Add(seventh);await db.Db.SaveChangesAsync();
        var context=db.NewContext();var a=(await new TradingRepository(context,new Clock()).FindWalletAsync(1,r.Experiment.NovaWalletId,default))!;var w=a.Wallets.Single();w.FeedState="Ready";
        var d=TradingEngine.RecordAiPaper(a,w,seventh.Id,"BUY",250000,Now+1000,true,"fixture");Assert.Single(d.Orders);
        await Assert.ThrowsAsync<TradingConflictException>(()=>new AiPaperRepository(context).CommitAsync(new(){Id=seventh.Id,UserId=1,WalletId=w.Id,CreatedAt=Now+1000,DecisionId=d.Id},a,default));
        var stored=(await new TradingRepository(db.NewContext(),new Clock()).FindWalletAsync(1,w.Id,default))!.Wallets.Single();
        Assert.Equal(500,stored.Cash);Assert.Equal(0,stored.LockedCash);Assert.Empty(stored.Decisions.SelectMany(x=>x.Orders));Assert.Equal(6,await new ParallelPaperRepository(db.NewContext()).OrderSlotsAsync(1,OfficeAgentPolicy.Day(Now),default));
    }
}
