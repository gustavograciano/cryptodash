using CryptoDash.Application.Trading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using CryptoDash.Infrastructure;
using Xunit;
namespace CryptoDash.Application.Tests;
public class DeterministicGovernanceTests {
    private static Candle[] Bars()=>Enumerable.Range(0,61).Select(i=>new Candle(i*DeterministicGovernance.Day,(i+1)*DeterministicGovernance.Day-1,100+i,102+i,99+i,101+i,10)).ToArray();
    [Fact] public void Fixed_signal_ignores_future_and_requires_61_closed_daily_bars() {
        var b=Bars();var t=b[^1].CloseTime;var expected=DeterministicGovernance.Evaluate(b,t);
        Assert.Equal("LONG",expected.Action);Assert.Equal(1,expected.TargetExposure);Assert.Equal(t+1,expected.ExecuteOpenTime);
        Assert.Equal(expected,DeterministicGovernance.Evaluate(b.Append(new(t+1,t+DeterministicGovernance.Day,1,1,1,1,1)).ToArray(),t));
        Assert.Equal("FLAT",DeterministicGovernance.Evaluate(b.Skip(1).ToArray(),t).Action);
        b[^1]=b[^1] with {Close=b[0].Close,Low=1};Assert.Equal("FLAT",DeterministicGovernance.Evaluate(b,t).Action);
        b[^1]=b[^1] with {Close=200,High=201,Volume=0};Assert.Equal("UniverseRejected",DeterministicGovernance.Evaluate(b,t).Reason);
    }
    [Fact] public void Product_has_no_paid_agent_or_legacy_paper_worker_even_when_flags_are_set() {
        var cfg=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["ConnectionStrings:Default"]="Data Source=isolated-test.db",["Database:Provider"]="Sqlite",["Jobs:Enabled"]="false",
            ["OfficeAgents:Enabled"]="true",["OfficeAgents:AutoMeetings"]="true",["OfficeAgents:DailyBudgetUsd"]="10",["PaperTrading:Enabled"]="true"
        }).Build();
        var services=new ServiceCollection();services.AddLogging();services.AddInfrastructure(cfg);
        var names=services.Where(x=>x.ServiceType==typeof(IHostedService)).Select(x=>x.ImplementationType?.Name).ToArray();
        Assert.DoesNotContain("OfficeAgentWorker",names);Assert.DoesNotContain("AiPaperApplier",names);Assert.DoesNotContain("BinancePaperWorker",names);
        using var provider=services.BuildServiceProvider();Assert.IsType<RetiredOfficeAgentModel>(provider.GetRequiredService<IOfficeAgentModel>());
        Assert.False(DeterministicGovernance.Status.RealMoneyEnabled);Assert.False(DeterministicGovernance.Status.PaperActivationAllowed);
    }
    private static PaperOrderBook Book()=>new("BTCBRL",2000,1,[new(100,1),new(99.9m,2)],[new(100.1m,1),new(100.2m,2)],"fixture");
    [Fact] public void Book_fills_cross_the_observed_spread_and_depth_without_fixed_slippage() {
        var buy=BookExecution.Price(Book(),"BTCBRL","BUY",2,.01m,2001,1000);
        var sell=BookExecution.Price(Book(),"BTCBRL","SELL",2,.01m,2001,1000);
        Assert.True(buy.Allowed);Assert.Equal(100.15m,buy.Price);Assert.True(sell.Allowed);Assert.Equal(99.95m,sell.Price);
        Assert.False(BookExecution.Price(Book(),"BTCBRL","BUY",4,.01m,2001,1000).Allowed);
        Assert.False(BookExecution.Price(Book(),"BTCBRL","BUY",1,.01m,8000,1000).Allowed);
        Assert.False(BookExecution.Price(Book(),"BTCBRL","BUY",1,.01m,2001,2000).Allowed);
        Assert.False(BookExecution.Price(null,"BTCBRL","BUY",1,.01m,2001,1000).Allowed);
    }
}
