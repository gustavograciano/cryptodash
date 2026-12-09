using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using System.Net;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External;
using CryptoDash.Infrastructure.External.Anthropic;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CryptoDash.Application.Tests;

public sealed class OfficeCryptoNewsTests
{
    const long Now = 1796670000000;
    static byte[] Feed(params XElement[] items) => Encoding.UTF8.GetBytes(new XElement("rss",new XElement("channel",items)).ToString());
    static XElement Item(string url,string title="Bitcoin market update",string excerpt="Bitcoin exchange security and market context.",long? published=null,string category="News") => new("item",
        new XElement("title",title),new XElement("link",url),new XElement("description",excerpt),new XElement("pubDate",DateTimeOffset.FromUnixTimeMilliseconds(published??Now-1000).ToString("ddd, dd MMM yyyy HH:mm:ss +0000",System.Globalization.CultureInfo.InvariantCulture)),new XElement("category",category));
    [Fact] public void Public_editorial_feeds_keep_attribution_short_excerpts_and_only_dated_crypto_content() {
        foreach(var feed in OfficeKnowledge.Feeds.Where(f=>f.Kind=="Editorial")) {
            var host=new Uri(feed.Url).Host;var url=$"https://{host}/bitcoin-story?id=2&utm_source=rss&fbclid=abc#fragment";
            var rows=OfficeKnowledge.Parse(feed,Feed(Item(url,excerpt:"<b>Bitcoin market</b> "+string.Join(' ',Enumerable.Repeat("external",200))),
                Item($"https://{host}/tv","Your television privacy setting","How a television uses your personal data."),
                Item($"https://{host}/ad",category:"Sponsored"),Item($"https://{host}/old",published:Now-49*3600000L),
                Item($"https://{host}/future",published:Now+1000),Item("https://evil.test/bitcoin")),Now);
            var row=Assert.Single(rows);Assert.Equal("Editorial",row.Kind);Assert.Contains("Bitcoin",row.Topics!);Assert.True(row.Excerpt.Length<=600);
            Assert.DoesNotContain('<',row.Excerpt);Assert.Equal($"https://{host}/bitcoin-story?id=2",row.Url);Assert.Equal(Now-1000+OfficeCryptoNews.EditorialRetentionMs,row.ExpiresAt);
        }
        var official=OfficeKnowledge.Feeds[0];Assert.Single(OfficeKnowledge.Parse(official,Feed(Item("https://www.federalreserve.gov/release",published:Now-3*86400000L)),Now));
    }
    [Fact] public void Tracking_changes_do_not_create_new_identities_but_meaningful_query_parameters_remain_distinct() {
        var feed=OfficeKnowledge.Feeds.Single(f=>f.Id=="cointelegraph");
        var a=Assert.Single(OfficeKnowledge.Parse(feed,Feed(Item("https://cointelegraph.com/news/story?id=1&utm_medium=rss")),Now));
        var b=Assert.Single(OfficeKnowledge.Parse(feed,Feed(Item("https://cointelegraph.com/news/story?utm_campaign=latest&id=1")),Now));
        var other=Assert.Single(OfficeKnowledge.Parse(feed,Feed(Item("https://cointelegraph.com/news/story?id=2")),Now));
        Assert.Equal(a.Id,b.Id);Assert.NotEqual(a.Url,other.Url);
    }
    static OfficeNewsItem News(string id,string source,string title,long? at=null) => new(id,source,title,$"https://{source}.test/{id}",at??Now-1000,Now,Now+3600000,"Bitcoin context",OfficeCryptoNews.EditorialSources.Contains(source)?"Editorial":"Official",OfficeCryptoNews.Topics(source,title,""));
    static string Context(IEnumerable<OfficeNewsItem> items,bool expanded=true) => JsonSerializer.Serialize(new { teamProtocol=OfficeSpecialists.Version,
        newsProtocol=expanded?OfficeCryptoNews.Version:"",knowledge=new OfficeKnowledgeSnapshot(true,Now,120,600,[],items.ToArray()) });
    [Fact] public void Selection_prioritizes_bitcoin_preserves_source_diversity_and_caps_each_paid_call() {
        var items=OfficeKnowledge.Feeds.SelectMany((f,n)=>Enumerable.Range(0,4).Select(i=>News($"{n}-{i}",f.Id,$"Bitcoin market report {n} {i}"))).ToArray();
        var selected=OfficeCryptoNews.Select(items,Now);Assert.Equal(8,selected.Count);Assert.Equal(8,selected.Select(x=>x.SourceId).Distinct().Count());Assert.All(selected.GroupBy(i=>i.SourceId),g=>Assert.True(g.Count()<=2));
        Assert.True(OfficeCryptoNews.Snapshot(items,Now).Count<=16);
        var duplicated=new[]{News("one","coindesk","Bitcoin security report"),News("two","decrypt","Bitcoin: security report!")};Assert.Single(OfficeCryptoNews.Select(duplicated,Now));
        var expired=items.Select(i=>i with{FetchedAt=Now-600001});Assert.Empty(OfficeCryptoNews.Select(expired,Now));
        Assert.Empty(OfficeCryptoNews.Select([News("old","coindesk","Bitcoin market",Now-49*3600000L)],Now));
        var ethereum=News("eth","decrypt","Ethereum market");var bitcoin=News("btc","cointelegraph","Bitcoin market");
        Assert.Equal("btc",OfficeCryptoNews.Select([ethereum,bitcoin],Now).First().Id);
    }
    [Fact] public void Expanded_specialist_scopes_route_topics_without_reinterpreting_archived_contexts() {
        var items=new[]{News("btc","coindesk","Bitcoin market volatility"),News("eth","decrypt","Ethereum network upgrade"),News("reg","cointelegraph","Bitcoin ETF regulation"),
            News("hack","decrypt","Crypto exchange hack"),News("fed","fed","Official release"),News("sec","sec","Official release")};
        var macro=OfficeSpecialists.ForCall(Context(items),"macro",false,Now);Assert.Contains("btc",OfficeSpecialists.EvidenceIds(macro));Assert.DoesNotContain("eth",OfficeSpecialists.EvidenceIds(macro));
        var bit=OfficeSpecialists.ForCall(Context(items),"bit",false,Now);Assert.Contains("btc",OfficeSpecialists.EvidenceIds(bit));Assert.DoesNotContain("eth",OfficeSpecialists.EvidenceIds(bit));Assert.DoesNotContain("hack",OfficeSpecialists.EvidenceIds(bit));
        var nomos=OfficeSpecialists.ForCall(Context(items),"nomos",false,Now);Assert.Contains("reg",OfficeSpecialists.EvidenceIds(nomos));Assert.DoesNotContain("btc",OfficeSpecialists.EvidenceIds(nomos));
        var relay=OfficeSpecialists.ForCall(Context(items),"relay",false,Now);Assert.Contains("hack",OfficeSpecialists.EvidenceIds(relay));Assert.DoesNotContain("btc",OfficeSpecialists.EvidenceIds(relay));
        Assert.Equal(new[]{"fed"},OfficeSpecialists.EvidenceIds(OfficeSpecialists.ForCall(Context(items,false),"macro",false,Now)));
        Assert.False(OfficeSpecialists.ValidEvidence(new(true,"","","",1,1,"",EvidenceIds:["eth"]),bit));
    }
    sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow()=>DateTimeOffset.FromUnixTimeMilliseconds(Now); }
    sealed class Feeds : HttpMessageHandler {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) {
            Calls++;var feed=OfficeKnowledge.Feeds.Single(f=>f.Url==request.RequestUri!.AbsoluteUri);
            if(feed.Id=="coindesk") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(Feed(Item($"https://{new Uri(feed.Url).Host}/bitcoin")))});
        }
    }
    [Fact] public async Task One_unavailable_publisher_does_not_hide_other_sources_or_change_the_paid_budget() {
        using var fixture=new TestDb();fixture.Db.Add(new OfficeAgentBudget{DayUtc="2026-12-07",SpentMicros=123456,ReservedMicros=403200});await fixture.Db.SaveChangesAsync();
        var handler=new Feeds();var service=new OfficeKnowledge(new HttpClient(handler),fixture.NewContext(),new(){Enabled=true},new(new Clock()));
        await service.RefreshAsync(default);var snapshot=await service.GetAsync(default);
        Assert.Equal("Unavailable",snapshot.Sources.Single(s=>s.Id=="coindesk").State);Assert.DoesNotContain(snapshot.Items,i=>i.SourceId=="coindesk");Assert.Contains(snapshot.Items,i=>i.SourceId=="cointelegraph");
        Assert.Equal(OfficeKnowledge.Feeds.Length,handler.Calls);var budget=await fixture.NewContext().Set<OfficeAgentBudget>().SingleAsync();Assert.Equal(123456,budget.SpentMicros);Assert.Equal(403200,budget.ReservedMicros);
    }
    sealed class Capture : HttpMessageHandler {
        public string Body="";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) {
            Body=await request.Content!.ReadAsStringAsync(ct);
            return new(HttpStatusCode.OK){Content=new StringContent("{\"id\":\"fixture\",\"usage\":{\"input_tokens\":10,\"output_tokens\":5},\"stop_reason\":\"end_turn\",\"content\":[]}")};
        }
    }
    [Fact] public async Task Citation_tool_offers_exact_headlines_and_cannot_request_a_quote_when_no_source_is_available() {
        var capture=new Capture();var model=new OfficeAgentModel(new HttpClient(capture),new(){ApiKey="isolated-fixture"});
        string ContextWith(OfficeNewsItem[] items)=>JsonSerializer.Serialize(new{paperMandate=new{policy=AiPaperPolicy.Version,paperOnly=true},teamProtocol=OfficeSpecialists.Version,analysisProtocol=OfficeLearningPolicy.Version,newsProtocol=OfficeCryptoNews.Version,
            knowledge=new OfficeKnowledgeSnapshot(true,Now,120,600,[],items),memory=Array.Empty<OfficeMemory>()});
        var item=News("btc","coindesk","Bitcoin source literal headline");
        await model.CompleteAsync("orion","Analista","bolt",ContextWith([item]),[],default);
        using(var json=JsonDocument.Parse(capture.Body)) {
            var evidence=json.RootElement.GetProperty("tools")[0].GetProperty("input_schema").GetProperty("properties").GetProperty("analysis").GetProperty("properties").GetProperty("evidence");
            var properties=evidence.GetProperty("items").GetProperty("properties");
            Assert.Equal(item.Title,Assert.Single(properties.GetProperty("quote").GetProperty("enum").EnumerateArray()).GetString());
            Assert.Equal(item.Id,Assert.Single(properties.GetProperty("evidence_id").GetProperty("enum").EnumerateArray()).GetString());
        }
        await model.CompleteAsync("orion","Analista","bolt",ContextWith([]),[],default);
        using(var json=JsonDocument.Parse(capture.Body)) Assert.Equal(0,json.RootElement.GetProperty("tools")[0].GetProperty("input_schema").GetProperty("properties").GetProperty("analysis").GetProperty("properties").GetProperty("evidence").GetProperty("maxItems").GetInt32());
    }
}
