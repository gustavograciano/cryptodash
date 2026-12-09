using System.Net;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Infrastructure.External.Binance;
using Xunit;

namespace CryptoDash.Application.Tests;

public class BinancePublicFeedTests
{
    [Fact] public async Task Public_depth_is_an_unsigned_GET_with_observed_timestamp_and_exact_decimal_levels() {
        var clock=new PaperTestClock(DateTimeOffset.Parse("2026-12-09T12:00:00Z"));
        using var handler=new Handler(q=>{Assert.Equal(HttpMethod.Get,q.Method);Assert.Equal("/api/v3/depth?symbol=BTCBRL&limit=100",q.RequestUri!.PathAndQuery);Assert.Null(q.Headers.Authorization);
            return new(HttpStatusCode.OK){Content=new StringContent("{\"lastUpdateId\":123,\"bids\":[[\"250000.10\",\"0.002\"]],\"asks\":[[\"250001.20\",\"0.003\"]]}")};});
        using var http=new HttpClient(handler){BaseAddress=new("https://data-api.binance.vision")};
        var book=await new BinancePublicFeed(http,new(),clock,"BTCBRL").BookAsync(default);
        Assert.Equal(clock.Now.ToUnixTimeMilliseconds(),book!.ObservedAt);Assert.Equal(250000.10m,book.Bids[0].Price);Assert.Equal(.003m,book.Asks[0].Quantity);
    }
    [Fact]
    public void Calibrated_clock_expires_and_rejects_slow_or_implausible_time_samples()
    {
        var host = new PaperTestClock(DateTimeOffset.Parse("2026-01-01T12:30:00Z"));
        var clock = new PaperMarketClock(host);
        Assert.False(clock.IsSynchronized);
        var sent = host.Now; var received = sent.AddMilliseconds(200);
        clock.Synchronize(sent.AddSeconds(47).AddMilliseconds(100).ToUnixTimeMilliseconds(), sent, received, TimeSpan.FromMilliseconds(200));
        Assert.True(clock.IsSynchronized); Assert.Equal(47000d, clock.OffsetMilliseconds);
        Assert.Equal(host.Now.AddSeconds(47), clock.GetUtcNow());
        host.Now = host.Now.AddMinutes(6); Assert.False(clock.IsSynchronized);
        Assert.Throws<IOException>(() => clock.Synchronize(host.Now.ToUnixTimeMilliseconds(), host.Now, host.Now.AddSeconds(6), TimeSpan.FromSeconds(6)));
        Assert.Throws<TradingValidationException>(() => clock.Synchronize(host.Now.AddMinutes(3).ToUnixTimeMilliseconds(), host.Now, host.Now, TimeSpan.Zero));
    }
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(respond(request));
    }

    [Fact]
    public async Task Rest_pagination_advances_after_last_open_and_keeps_exact_base_volume()
    {
        var requests = new List<string>();
        var start = 1_767_225_600_000L;
        using var handler = new Handler(request =>
        {
            requests.Add(request.RequestUri!.Query);
            Assert.Equal(HttpMethod.Get, request.Method); Assert.Null(request.Headers.Authorization);
            var offset = requests.Count == 1 ? 0 : 1000;
            var count = requests.Count == 1 ? 1000 : 500;
            var rows = Enumerable.Range(offset, count).Select(i => new object[] { start + i * TradingEngine.Hour, "100.00", "102.00", "99.00", "101.00", "0.12345678",
                start + (i + 1) * TradingEngine.Hour - 1, "12.34", 1, "0", "0", "0" });
            return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(rows)) };
        });
        using var http = new HttpClient(handler) { BaseAddress = new("https://data-api.binance.vision") };
        var feed = new BinancePublicFeed(http, new(), TimeProvider.System);
        var candles = new List<Candle>();
        await foreach (var page in feed.BackfillAsync(start, start + 1499 * TradingEngine.Hour, default)) candles.AddRange(page);
        Assert.Equal(2, requests.Count); Assert.Equal(1500, candles.Count);
        Assert.Contains($"startTime={start + 1000 * TradingEngine.Hour}", requests[1]);
        Assert.Equal(.12345678m, candles[^1].Volume); Assert.Equal(start + 1499 * TradingEngine.Hour, candles[^1].OpenTime);
    }

    [Fact]
    public void Parser_distinguishes_t_T_and_closed_flag_and_normalizes_microseconds()
    {
        var now = DateTimeOffset.Parse("2026-01-01T12:30:00Z"); var open = PaperData.HourFloor(now);
        var e = PaperTradingTests.Event(open, 100m, false, now);
        Assert.False(e.IsClosed); Assert.Equal(open + TradingEngine.Hour - 1, e.Candle.CloseTime);
        var root = System.Text.Json.Nodes.JsonNode.Parse(e.RawPayload)!;
        root["E"] = e.EventTime * 1000; root["k"]!["t"] = open * 1000; root["k"]!["T"] = e.Candle.CloseTime * 1000 + 999;
        var micros = BinancePublicFeed.Parse(root.ToJsonString(), now);
        Assert.Equal(e.Candle, micros.Candle); Assert.Equal(e.EventTime, micros.EventTime);
        Assert.NotEqual(e.Key, micros.Key); // Hash identifies raw source evidence, not a lossy normalized encoding.
    }

    [Theory]
    [InlineData("https://api.binance.com", "wss://data-stream.binance.vision/ws/btcusdt@kline_1h")]
    [InlineData("https://data-api.binance.vision", "wss://example.com/ws/btcusdt@kline_1h")]
    [InlineData("http://localhost:9000", "ws://localhost:9000/ws/btcusdt@kline_1h")]
    public void Runtime_options_cannot_point_to_private_trading_or_unapproved_hosts(string rest, string stream)
        => Assert.Throws<InvalidOperationException>(() => BinancePublicFeed.ValidateOptions(new() { RestBaseUrl = rest, StreamUrl = stream }));

    [Fact]
    public void Loopback_is_allowed_only_for_explicit_testing_and_wrong_pair_is_rejected()
    {
        BinancePublicFeed.ValidateOptions(new() { RestBaseUrl = "http://127.0.0.1:9000", StreamUrl = "ws://127.0.0.1:9000/ws/btcusdt@kline_1h" }, testing: true);
        var e = PaperTradingTests.Event(0, 100, false, DateTimeOffset.FromUnixTimeMilliseconds(1000));
        Assert.Throws<TradingValidationException>(() => BinancePublicFeed.Parse(e.RawPayload.Replace("BTCUSDT", "ETHUSDT"), e.ReceivedAt));
    }
}
