using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.Persistence;
using CryptoDash.Infrastructure.External.Binance;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Xunit;

namespace CryptoDash.Application.Tests;

public class AiPaperAccountingTests
{
    const long Now = 1796730000000;
    sealed class Clock : TimeProvider { public long Value = Now; public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Value); }
    sealed class Quote : IAiPaperQuoteFeed { public Task<AiPaperQuote> QuoteAsync(CancellationToken ct) => Task.FromResult(new AiPaperQuote(249999,250001,.00001m,1,10,Now,"fixture")); }
    static AiPaperService Service(AppDbContext db, Clock clock, string profile = "fixed-fixture") {
        var repo = new TradingRepository(db, clock);
        return new(new AiPaperRepository(db),repo,new TradingService(repo,new BinanceDatasetSource(),new PaperRepository(db,clock),clock,new(){Enabled=true}),
            new Quote(),new(){Enabled=true},new(){OwnerUserId=1,DailyBudgetUsd=10},clock,new(profile));
    }
    static async Task Seed(TestDb fixture) {
        fixture.Db.Users.Add(new User{Id=1,Email="accounting@fixture",PasswordHash="fixture"}); await fixture.Db.SaveChangesAsync();
    }
    [Fact] public async Task Cost_scope_counts_all_attempts_without_pagination_including_rejections_and_unknown_reservations() {
        using var f = new TestDb(); await Seed(f); var clock=new Clock();
        var report=await Service(f.Db,clock).StartAsync(1,new(),default); var w=report.Scenario.WalletId;
        var run=new OfficeAgentRun{WalletId=w,UserId=1,Fingerprint="costs",CreatedAt=Now};
        var other=new OfficeAgentRun{WalletId=Guid.NewGuid(),UserId=1,Fingerprint="other",CreatedAt=Now};
        f.Db.AddRange(run,other);
        for(var i=0;i<501;i++) f.Db.Add(new OfficeAgentCall{RunId=run.Id,UserId=1,Sequence=i,CreatedAt=Now+i,ActualMicros=1000,State="Rejected"});
        f.Db.Add(new OfficeAgentCall{RunId=run.Id,UserId=1,Sequence=501,CreatedAt=Now+501,ReservedMicros=400000,State="Unknown"});
        f.Db.Add(new OfficeAgentCall{RunId=run.Id,UserId=1,Sequence=502,CreatedAt=Now-1,ActualMicros=1000000,State="Succeeded"});
        f.Db.Add(new OfficeAgentCall{RunId=other.Id,UserId=1,Sequence=0,CreatedAt=Now,ActualMicros=1000000,State="Succeeded"});
        await f.Db.SaveChangesAsync(); var repository=new AiPaperRepository(f.NewContext());
        var cost=await repository.CostsAsync(1,w,Now,Now+1000,default);
        Assert.Equal(.501m,cost.ActualUsd);Assert.Equal(.4m,cost.UncertainUsd);Assert.Equal(1,cost.UnsettledCalls);
        Assert.Equal(0,(await repository.CostsAsync(2,w,Now,Now+1000,default)).ActualUsd);
        clock.Value=Now+1000;
        var result=await Service(f.NewContext(),clock).GetAsync(1,w,default);
        Assert.Equal(0,result.Attribution!.RealizedBrl);Assert.Equal(0,result.Attribution.TradingResultBrl);
        Assert.Equal(-.901m*AiPaperAccounting.UsdBrlRate,result.ResultBrl);
        Assert.Equal(1500,result.Scenario.LastEquityBrl); // IA is an expense, never a virtual deposit/withdrawal.
        await f.Db.Set<OfficeAgentCall>().Where(x=>x.RunId==run.Id && x.Sequence==501).ExecuteUpdateAsync(x=>x.SetProperty(c=>c.State,"Succeeded").SetProperty(c=>c.ActualMicros,100000));
        var settled=await repository.CostsAsync(1,w,Now,Now+1000,default);
        Assert.Equal(.601m,settled.ActualUsd);Assert.Equal(0,settled.UncertainUsd);Assert.Equal(0,settled.UnsettledCalls);
    }
    [Fact] public async Task Frozen_extension_survives_restart_preserves_finances_and_budget_and_blocks_profile_or_parameter_changes() {
        using var f=new TestDb();await Seed(f);var clock=new Clock();var service=Service(f.Db,clock);
        var start=await service.StartAsync(1,new(),default);var wallet=start.Scenario.WalletId;
        f.Db.Add(new OfficeAgentBudget{DayUtc="2026-12-08",SpentMicros=123,ReservedMicros=456});await f.Db.SaveChangesAsync();
        clock.Value=Now+1000;var extended=await service.ExtendFrozenAsync(1,wallet,default);
        Assert.Equal(start.Scenario.StartedAt+8L*86400000,extended.Scenario.EndsAt);Assert.Equal("Frozen",extended.Freeze!.State);
        Assert.Equal(0,extended.Freeze.Prospective.TradingResultBrl);Assert.Equal(1000,extended.Wallet.FreeCash);Assert.Equal(.002m,extended.Wallet.FreeQuantity);
        var restarted=await Service(f.NewContext(),clock).ExtendFrozenAsync(1,wallet,default);
        Assert.Equal(extended.Scenario.EndsAt,restarted.Scenario.EndsAt);Assert.Single(restarted.Wallet.Decisions,d=>d.Signal=="REGRAS_CONGELADAS_7D");
        Assert.Empty(restarted.Wallet.Decisions.SelectMany(d=>d.Orders));Assert.Equal(extended.Freeze.Record.RulesHash,restarted.Freeze!.Record.RulesHash);
        var budget=await f.NewContext().Set<OfficeAgentBudget>().SingleAsync();Assert.Equal(123,budget.SpentMicros);Assert.Equal(456,budget.ReservedMicros);
        await Assert.ThrowsAsync<KeyNotFoundException>(()=>Service(f.NewContext(),clock).ExtendFrozenAsync(2,wallet,default));
        var gate=new AiPaperFreezeGate(new AiPaperRepository(f.NewContext()),new("fixed-fixture"));
        Assert.Null(await gate.IssueAsync(1,wallet,restarted.Wallet.ParameterVersion,default));
        Assert.NotNull(await gate.IssueAsync(1,wallet,"changed-parameters",default));
        Assert.NotNull(await new AiPaperFreezeGate(new AiPaperRepository(f.NewContext()),new("changed-code")).IssueAsync(1,wallet,restarted.Wallet.ParameterVersion,default));
        Assert.Equal("RulesChanged",(await Service(f.NewContext(),clock,"changed-code").GetAsync(1,wallet,default)).Freeze!.State);
    }
    [Fact] public async Task Extension_refuses_expired_scenario_instead_of_inventing_a_continuous_test() {
        using var f=new TestDb();await Seed(f);var clock=new Clock();var report=await Service(f.Db,clock).StartAsync(1,new(),default);
        clock.Value=report.Scenario.EndsAt;
        await Assert.ThrowsAsync<TradingValidationException>(()=>Service(f.NewContext(),clock).ExtendFrozenAsync(1,report.Scenario.WalletId,default));
        Assert.Null(await new AiPaperRepository(f.NewContext()).ExtensionAsync(1,report.Scenario.WalletId,default));
    }
    [Fact] public async Task Price_gain_is_unrealized_and_separate_from_hold_even_if_no_bot_trade_occurs() {
        using var f=new TestDb();await Seed(f);var clock=new Clock();var start=await Service(f.Db,clock).StartAsync(1,new(),default);
        var scenario=await f.Db.Set<AiPaperScenario>().SingleAsync();scenario.LastPriceBrl=255000;scenario.LastEquityBrl=1510;await f.Db.SaveChangesAsync();
        var result=await Service(f.NewContext(),clock).GetAsync(1,start.Scenario.WalletId,default);var a=result.Attribution!;
        Assert.Equal(0,a.RealizedBrl);Assert.Equal(10,a.UnrealizedBrl);Assert.Equal(10,a.InitialBtcChangeBrl);Assert.Equal(0,a.IncrementalTradingBrl);
    }
    [Fact] public async Task Upgrade_is_additive_idempotent_and_preserves_old_scenario() {
        using var f=new TestDb();await Seed(f);var clock=new Clock();
        var report=await Service(f.Db,clock).StartAsync(1,new(),default);
        await f.Db.Database.ExecuteSqlRawAsync("DROP TABLE ai_paper_extensions");
        await OfficeAgentSchema.UpgradeExistingSqliteAsync(f.Db);await OfficeAgentSchema.UpgradeExistingSqliteAsync(f.Db);
        Assert.Equal(1000,(await Service(f.NewContext(),clock).GetAsync(1,report.Scenario.WalletId,default)).Wallet.FreeCash);
        clock.Value=Now+1000;var extended=await Service(f.NewContext(),clock).ExtendFrozenAsync(1,report.Scenario.WalletId,default);
        Assert.Equal("Frozen",extended.Freeze!.State);
    }
    [Fact] public async Task Realized_sales_include_fees_once_and_later_protection_is_excluded_from_period_mark() {
        using var f=new TestDb();await Seed(f);var clock=new Clock();var report=await Service(f.Db,clock).StartAsync(1,new(),default);
        var repo=new TradingRepository(f.Db,clock);var a=(await repo.FindWalletAsync(1,report.Scenario.WalletId,default))!;var w=a.Wallets.Single();
        a.Paper!.State="Ready";w.FeedState="Ready";
        TradingEngine.RecordAiPaper(a,w,Guid.NewGuid(),"SELL",250000,Now+1000,true,"fixture");
        var at=Now+2000;var open=at/TradingEngine.Hour*TradingEngine.Hour;
        var ev=new PaperMarketEvent("sale",at,false,new(open,open+TradingEngine.Hour-1,255000,255000,255000,255000,1),"{}",DateTimeOffset.FromUnixTimeMilliseconds(at),"BTCBRL",
            new("BTCBRL",at,1,[new(255000,1)],[new(255001,1)],"fixture public depth"));
        a.Paper!.State="Ready";w.FeedState="Ready";TradingEngine.ObservePaper(a,w,ev,true);
        var fill=Assert.Single(w.Decisions.SelectMany(d=>d.Orders).SelectMany(o=>o.Fills));
        f.Db.Add(new TradingObservation{Id=ev.Key,EventTime=at,OpenTime=open,ReceivedAt=ev.ReceivedAt,Price=255000,RawPayload="{}"});
        a.Paper.LastPrice=255000;a.AiScenario!.LastPriceBrl=255000;a.AiScenario.LastMarkAt=at;a.AiScenario.LastEquityBrl=TradingEngine.Equity(w,255000);
        await repo.SaveAsync(a,default);clock.Value=at;
        var result=(await Service(f.NewContext(),clock).GetAsync(1,w.Id,default)).Attribution!;
        Assert.Equal(fill.RealizedPnl,result.RealizedBrl);Assert.True(result.RealizedBrl>0);Assert.Equal(0,result.UnrealizedBrl);
        Assert.Equal(result.TradingResultBrl,result.RealizedBrl);Assert.Equal(fill.Commission,result.FeesBrl);
        // Freeze mark before the sale while wallet still holds today's post-sale state.
        a.AiScenario.LastMarkAt=Now;a.AiScenario.LastEquityBrl=1500;a.AiScenario.LastPriceBrl=250000;await repo.SaveAsync(a,default);
        var before=(await Service(f.NewContext(),clock).GetAsync(1,w.Id,default)).Attribution!;
        Assert.Equal(0,before.RealizedBrl);Assert.Equal(0,before.FeesBrl);Assert.Equal(0,before.TradingResultBrl);
    }

}
