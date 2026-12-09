using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CryptoDash.Application.Tests;

public class SharedOfficeBudgetTests
{
    const long Now=1796740000000;
    sealed class Source : IDisposable {
        public string Path {get;}=System.IO.Path.Combine(System.IO.Path.GetTempPath(),$"parallel-budget-{Guid.NewGuid():N}.db");
        public string Connection => $"Data Source={Path};Pooling=False;Default Timeout=15";
        public AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(Connection).Options);
        public async Task Seed(long spent=0) {await using var db=Db();await db.Database.EnsureCreatedAsync();db.Add(new OfficeAgentBudget{DayUtc=OfficeAgentPolicy.Day(Now),SpentMicros=spent});await db.SaveChangesAsync();}
        public void Dispose(){if(File.Exists(Path))File.Delete(Path);}
    }
    static OfficeAgentCall Call(Guid? id=null) => new(){Id=id??Guid.NewGuid(),UserId=1,RunId=Guid.NewGuid(),DayUtc=OfficeAgentPolicy.Day(Now),CreatedAt=Now,ReservedMicros=OfficeAgentPolicy.MaxCallMicros};
    [Fact] public async Task Daily_digest_has_one_separate_envelope_per_day_across_instances() {
        using var source=new Source();await source.Seed(9990000);var first=new SharedOfficeBudget(source.Connection);var second=new SharedOfficeBudget(source.Connection);
        OfficeAgentCall Digest()=>new(){UserId=1,AgentId="daily-digest",DayUtc=OfficeAgentPolicy.Day(Now),CreatedAt=Now,ReservedMicros=10000};
        var call=Digest();Assert.True(await first.ReserveAsync(call,DailyDigestPolicy.ExperimentId,10000000,default));
        Assert.False(await second.ReserveAsync(Digest(),DailyDigestPolicy.ExperimentId,10000000,default));
        Assert.False(await second.ReserveAsync(Call(),Guid.NewGuid(),10000000,default));
        await first.SentAsync(call.Id,default);await first.SettleAsync(call,1000,"Succeeded",false,default);
        Assert.False(await second.ReserveAsync(Digest(),DailyDigestPolicy.ExperimentId,10000000,default));
        var budget=await second.BudgetAsync(call.DayUtc,default);Assert.Equal(9991000,budget.SpentMicros);Assert.Equal(0,budget.ReservedMicros);
    }
    [Fact] public async Task Frozen_and_two_distinct_sidecar_instances_contend_for_the_same_ten_dollar_cap() {
        using var source=new Source();await source.Seed(8000000);var oldRun=new OfficeAgentRun{UserId=1,Fingerprint="frozen-run",CreatedAt=Now};
        await using(var db=source.Db()){db.Add(oldRun);await db.SaveChangesAsync();}
        var broker=new SharedOfficeBudget(source.Connection);await broker.BudgetAsync(OfficeAgentPolicy.Day(Now),default);
        var secondBroker=new SharedOfficeBudget(source.Connection);await secondBroker.BudgetAsync(OfficeAgentPolicy.Day(Now),default);
        var results=await Task.WhenAll(Enumerable.Range(0,18).Select(i=>Task.Run(async()=>{
            if(i%3==0){await using var db=source.Db();return await new OfficeAgentStore(db).ReserveAsync(oldRun,i,"orion",Now,10000000,default) is not null;}
            return await (i%3==1 ? broker : secondBroker).ReserveAsync(Call(),Guid.NewGuid(),10000000,default);
        })));
        Assert.Equal(4,results.Count(x=>x));var budget=await broker.BudgetAsync(OfficeAgentPolicy.Day(Now),default);
        Assert.Equal(8000000,budget.SpentMicros);Assert.Equal(4*OfficeAgentPolicy.MaxCallMicros,budget.ReservedMicros);Assert.True(budget.SpentMicros+budget.ReservedMicros<=10000000);
        await using var check=source.Db();Assert.Equal(budget.ReservedMicros,(await new OfficeAgentStore(check).BudgetAsync(budget.DayUtc,default)).ReservedMicros);
    }
    [Fact] public async Task Rejected_response_is_paid_unknown_is_retained_and_settlement_is_idempotent() {
        using var source=new Source();await source.Seed();var broker=new SharedOfficeBudget(source.Connection);var wallet=Guid.NewGuid();var c=Call();
        Assert.True(await broker.ReserveAsync(c,wallet,10000000,default));Assert.False(await broker.ReserveAsync(c,wallet,10000000,default));
        await broker.SentAsync(c.Id,default);await broker.SettleAsync(c,10000,"Rejected",false,default);await broker.SettleAsync(c,10000,"Rejected",false,default);
        var unknown=Call();Assert.True(await broker.ReserveAsync(unknown,wallet,10000000,default));await broker.UnknownAsync(unknown.Id,default);
        var restarted=new SharedOfficeBudget(source.Connection);var budget=await restarted.BudgetAsync(c.DayUtc,default);Assert.Equal(10000,budget.SpentMicros);Assert.Equal(OfficeAgentPolicy.MaxCallMicros,budget.ReservedMicros);
        var costs=await restarted.CostsAsync(1,wallet,Now,Now,default);Assert.Equal(.01m,costs.ActualUsd);Assert.Equal(OfficeAgentPolicy.MaxCallMicros/1000000m,costs.UncertainUsd);Assert.Equal(1,costs.UnsettledCalls);
        Assert.Equal(0,(await restarted.CostsAsync(2,wallet,Now,Now,default)).ActualUsd);Assert.Equal(0,(await restarted.CostsAsync(1,Guid.NewGuid(),Now,Now,default)).ActualUsd);
        Assert.Equal(0,(await restarted.BudgetAsync("2026-12-09",default)).SpentMicros);
    }
    [Fact] public async Task Envelope_violation_halts_the_shared_budget_and_old_instance_cannot_reserve() {
        using var source=new Source();await source.Seed();var broker=new SharedOfficeBudget(source.Connection);var c=Call();Assert.True(await broker.ReserveAsync(c,Guid.NewGuid(),10000000,default));
        await broker.SentAsync(c.Id,default);await broker.SettleAsync(c,OfficeAgentPolicy.MaxCallMicros+1,"BudgetReview",true,default);
        Assert.True((await broker.BudgetAsync(c.DayUtc,default)).Halted);Assert.False(await broker.ReserveAsync(Call(),Guid.NewGuid(),10000000,default));
        await using var db=source.Db();var run=new OfficeAgentRun{UserId=1,Fingerprint="halted",CreatedAt=Now};db.Add(run);await db.SaveChangesAsync();
        Assert.Null(await new OfficeAgentStore(db).ReserveAsync(run,0,"orion",Now,10000000,default));
    }
    [Fact] public async Task Missing_original_budget_fails_closed_instead_of_creating_an_independent_cap() {
        using var source=new Source();await using(var c=new SqliteConnection(source.Connection)){await c.OpenAsync();}
        await Assert.ThrowsAsync<InvalidOperationException>(()=>new SharedOfficeBudget(source.Connection).BudgetAsync(OfficeAgentPolicy.Day(Now),default));
        var c1=Call();await Assert.ThrowsAsync<TradingValidationException>(()=>new SharedOfficeBudget(source.Connection).ReserveAsync(c1,Guid.NewGuid(),10000001,default));
    }
    [Fact] public async Task Sidecar_store_keeps_its_queue_private_and_retains_budget_if_local_call_insert_fails() {
        using var source=new Source();await source.Seed();using var own=new TestDb();var broker=new SharedOfficeBudget(source.Connection);
        var run=new OfficeAgentRun{UserId=1,WalletId=Guid.NewGuid(),Fingerprint="private-sidecar",CreatedAt=Now};own.Db.Add(run);await own.Db.SaveChangesAsync();
        var store=new OfficeAgentStore(own.Db,broker);var call=await store.ReserveAsync(run,0,"nova",Now,10000000,default);Assert.NotNull(call);
        await store.SentAsync(call!,default);var rejected=new OfficeAgentCompletion(false,"fixture","orion","Wait",1000,100,"fixture");
        await store.SettleAsync(call!,rejected,default);await store.SettleAsync(call!,rejected,default);
        Assert.Equal(.0015m,(await new AiPaperRepository(own.NewContext(),broker).CostsAsync(1,run.WalletId,Now,Now,default)).ActualUsd);
        await using(var original=source.Db()) {
            Assert.Empty(await original.Set<OfficeAgentRun>().ToListAsync());Assert.Empty(await original.Set<OfficeAgentCall>().ToListAsync());
            Assert.Equal(1500,(await new OfficeAgentStore(original).BudgetAsync(OfficeAgentPolicy.Day(Now),default)).SpentMicros);
        }
        // A duplicate local sequence fails AFTER the central reservation: never refund a possible paid attempt.
        await Assert.ThrowsAsync<DbUpdateException>(()=>store.ReserveAsync(run,0,"nova",Now,10000000,default));
        var budget=await broker.BudgetAsync(OfficeAgentPolicy.Day(Now),default);Assert.Equal(1500,budget.SpentMicros);Assert.Equal(OfficeAgentPolicy.MaxCallMicros,budget.ReservedMicros);
        var costs=await broker.CostsAsync(1,run.WalletId,Now,Now,default);Assert.Equal(1,costs.UnsettledCalls);Assert.Equal(.0015m,costs.ActualUsd);
        Assert.Empty(await own.NewContext().Set<OfficeAgentBudget>().ToListAsync());
    }

}
