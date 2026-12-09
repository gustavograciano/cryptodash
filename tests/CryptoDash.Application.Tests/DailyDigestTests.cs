using System.Net;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Infrastructure.Jobs;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
namespace CryptoDash.Application.Tests;
public class DailyDigestTests {
    sealed class News:IOfficeKnowledge {
        public Task RefreshAsync(CancellationToken ct)=>Task.CompletedTask;
        public Task<OfficeKnowledgeSnapshot> GetAsync(CancellationToken ct)=>Task.FromResult(OfficeKnowledgeSnapshot.Empty(0));
    }
    sealed class Handler(bool unknown):HttpMessageHandler,IHttpClientFactory {
        public int PaidCalls;public HttpClient CreateClient(string name)=>new(this,false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage q,CancellationToken ct) {
            if(q.RequestUri!.AbsolutePath.EndsWith("count_tokens"))return Reply("{\"input_tokens\":200}");
            PaidCalls++;if(unknown)throw new HttpRequestException("Response lost after send");
            return Reply("{\"usage\":{\"input_tokens\":200,\"output_tokens\":10},\"content\":[{\"type\":\"text\",\"text\":\"Candidata em pré-registro. Sem operações.\"}]}");
        }
        static Task<HttpResponseMessage> Reply(string s)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(s,Encoding.UTF8,"application/json")});
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task Daily_generation_is_once_across_restart_and_unknown_retains_the_global_reservation(bool unknown) {
        var dir=Path.Combine(Path.GetTempPath(),"digest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        var conn=$"Data Source={Path.Combine(dir,"global.db")};Pooling=False";
        var clock=new PaperTestClock(DateTimeOffset.Parse("2026-12-09T12:00:00Z"));
        try {
            await using(var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options))await db.Database.EnsureCreatedAsync();
            using var fixture=new TestDb();var services=new ServiceCollection();services.AddSingleton<IOfficeKnowledge>(new News());
            services.AddSingleton<ITradingRepository>(new TradingRepository(fixture.Db,clock));using var provider=services.BuildServiceProvider();
            var handler=new Handler(unknown);var opts=new DailyDigestOptions{Enabled=true,ApiKey="fixture-only",SharedBudgetConnectionString=conn,Directory=dir};opts.Validate();
            DailyDigestWorker Worker()=>new(provider.GetRequiredService<IServiceScopeFactory>(),handler,opts,clock,NullLogger<DailyDigestWorker>.Instance);
            await Worker().GenerateAsync(default);await Worker().GenerateAsync(default);Assert.Equal(1,handler.PaidCalls);
            var budget=await new SharedOfficeBudget(conn).BudgetAsync("2026-12-09",default);
            Assert.Equal(unknown?10000L:0L,budget.ReservedMicros);Assert.Equal(unknown?0L:250L,budget.SpentMicros);
            using var report=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dir,"2026-12-09.json")));
            Assert.Equal(unknown?"UnknownNoRetry":"Succeeded",report.RootElement.GetProperty("state").GetString());
        }finally{Directory.Delete(dir,true);}
    }
    [Fact] public void Oversized_input_cannot_spend_and_default_digest_is_off() {
        Assert.False(new DailyDigestOptions().Enabled);Assert.True(DailyDigestPolicy.WithinEnvelope(4000));Assert.False(DailyDigestPolicy.WithinEnvelope(5000));
    }
}
