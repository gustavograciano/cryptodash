using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Jobs;
using CryptoDash.Infrastructure.Persistence;
using Xunit;

namespace CryptoDash.Application.Tests;

// The real signing/HTTP/parser/service/EF path; only the external matching engine is controlled.
public sealed class SpotTestnetFixture : IDisposable
{
    public TestDb Db { get; } = new();
    public SpotTestnetOptions Options { get; } = new() { Enabled = true, ApiKey = "fixture-testnet-key", ApiSecret = "fixture-testnet-secret" };
    public SpotExchangeHandler Exchange { get; }
    public SpotTestnetFixture()
    {
        Db.Db.Users.Add(new User { Id = 1, Email = "testnet@fixture.local", PasswordHash = "not-a-login" }); Db.Db.SaveChanges();
        Exchange = new(Options);
    }
    public SpotTestnetService Service() => new(new SpotTestnetRepository(Db.NewContext()), Client(), Options);
    public BinanceSpotTestnetClient Client() => new(new HttpClient(Exchange, false), Options);
    public async Task Ready() { await Service().ConnectAsync(1, default); await Service().PauseAsync(1, false, default); }
    public static SpotOrderRequest Buy(string key = "fixture-buy-001") => new() { IdempotencyKey = key, Side = "BUY", Type = "LIMIT", Quantity = .001m, Price = 50000m };
    public Task<SpotTestnetSession?> Load() => new SpotTestnetRepository(Db.NewContext()).LoadAsync(1, default);
    public void Dispose() { Db.Dispose(); Exchange.Dispose(); }
}

public sealed class SpotExchangeHandler(SpotTestnetOptions options) : HttpMessageHandler
{
    public Dictionary<string, SpotRemoteOrder> Orders { get; } = new();
    public List<SpotRemoteTrade> Trades { get; } = new();
    public Dictionary<string, decimal> Balances { get; } = new() { ["BTC"] = 0, ["USDT"] = 10000, ["BNB"] = 1 };
    public bool LoseAcceptedResponse { get; set; }
    public bool RejectNext { get; set; }
    public bool HideOrders { get; set; }
    public bool Partial { get; set; }
    public bool MarketImmediately { get; set; }
    public bool RateLimit { get; set; }
    public string FeeAsset { get; set; } = "USDT";
    public int Posts { get; private set; }
    public int Requests { get; private set; }
    public Func<Task>? BeforePlace { get; set; }
    public List<Uri> Targets { get; } = new();
    private static string F(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    private static HttpResponseMessage Json(object body, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
    public static Dictionary<string, object> OrderJson(SpotRemoteOrder o) => new() { ["symbol"] = "BTCUSDT", ["clientOrderId"] = o.ClientOrderId,
        ["orderId"] = o.OrderId, ["side"] = o.Side, ["type"] = o.Type, ["status"] = o.Status, ["origQty"] = F(o.Quantity), ["executedQty"] = F(o.ExecutedQuantity), ["updateTime"] = o.Time };
    public void Fill(string client, decimal qty, string status)
    {
        var o = Orders[client]; var price = 50000m; var quote = qty * price;
        var fee = FeeAsset == "USDT" ? quote * .001m : FeeAsset == "BTC" ? qty * .001m : .0001m;
        Trades.Add(new(Trades.Count + 1, o.OrderId, price, qty, quote, fee, FeeAsset, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), o.Side == "BUY"));
        Balances["BTC"] += o.Side == "BUY" ? qty : -qty; Balances["USDT"] += o.Side == "BUY" ? -quote : quote; Balances[FeeAsset] -= fee;
        Orders[client] = o with { ExecutedQuantity = o.ExecutedQuantity + qty, Status = status };
    }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests++; Targets.Add(request.RequestUri!);
        Assert.Equal("testnet.binance.vision", request.RequestUri!.Host);
        Assert.Equal("https", request.RequestUri.Scheme);
        var payload = request.Method == HttpMethod.Post ? await request.Content!.ReadAsStringAsync(ct) : request.RequestUri.Query.TrimStart('?');
        var args = payload.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1]));
        var path = request.RequestUri.AbsolutePath;
        var signed = path is "/api/v3/account" or "/api/v3/openOrders" or "/api/v3/order" or "/api/v3/myTrades";
        if (signed)
        {
            Assert.Equal(options.ApiKey, request.Headers.GetValues("X-MBX-APIKEY").Single());
            var original = payload[..payload.LastIndexOf("&signature=", StringComparison.Ordinal)];
            var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.ApiSecret), Encoding.UTF8.GetBytes(original))).ToLowerInvariant();
            Assert.Equal(expected, args["signature"]); Assert.Equal("5000", args["recvWindow"]);
        }
        else Assert.False(request.Headers.Contains("X-MBX-APIKEY"));
        if (RateLimit)
        { var limited = Json(new { code = -1003 }, HttpStatusCode.TooManyRequests); limited.Headers.RetryAfter = new(TimeSpan.FromSeconds(60)); return limited; }
        if (path == "/api/v3/time") return Json(new { serverTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        if (path == "/api/v3/ticker/price") return Json(new { symbol = "BTCUSDT", price = "50000" });
        if (path == "/api/v3/exchangeInfo") return Json(new { symbols = new[] { new { symbol = "BTCUSDT", status = "TRADING", baseAsset = "BTC", quoteAsset = "USDT", orderTypes = new[] { "LIMIT", "MARKET", "STOP_LOSS", "TAKE_PROFIT" }, filters = new object[] {
            new { filterType = "PRICE_FILTER", minPrice = "0.01", maxPrice = "1000000", tickSize = "0.01" },
            new { filterType = "LOT_SIZE", minQty = "0.00001", maxQty = "100", stepSize = "0.00001" },
            new { filterType = "MARKET_LOT_SIZE", minQty = "0", maxQty = "100", stepSize = "0" },
            new { filterType = "NOTIONAL", minNotional = "5", maxNotional = "1000000" } } } } });
        if (path == "/api/v3/account") return Json(new { accountType = "SPOT", canTrade = true, balances = Balances.Select(b => new { asset = b.Key, free = F(b.Value), locked = "0" }) });
        if (path == "/api/v3/openOrders") return Json(Orders.Values.Where(o => o.Status is "NEW" or "PARTIALLY_FILLED").Select(OrderJson));
        if (path == "/api/v3/myTrades") return Json(Trades.Where(t => t.OrderId == long.Parse(args["orderId"]) && t.Id >= long.Parse(args["fromId"])).Select(t => new { id = t.Id, orderId = t.OrderId, price = F(t.Price), qty = F(t.Quantity), quoteQty = F(t.QuoteQuantity), commission = F(t.Commission), commissionAsset = t.CommissionAsset, time = t.Time, isBuyer = t.IsBuyer }));
        if (path == "/api/v3/order" && request.Method == HttpMethod.Post)
        {
            Posts++; if (BeforePlace is not null) await BeforePlace();
            if (RejectNext) { RejectNext = false; return Json(new { code = -2010 }, HttpStatusCode.BadRequest); }
            var id = args["newClientOrderId"];
            Orders[id] = new(id, Orders.Count + 1, args["side"], args["type"], "NEW", decimal.Parse(args["quantity"], CultureInfo.InvariantCulture), 0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (Partial) Fill(id, Orders[id].Quantity / 2, "PARTIALLY_FILLED");
            else if (MarketImmediately || args["type"] == "MARKET") Fill(id, Orders[id].Quantity, "FILLED");
            if (LoseAcceptedResponse) { LoseAcceptedResponse = false; throw new HttpRequestException("Synthetic lost response after matching-engine acceptance"); }
            return Json(OrderJson(Orders[id]));
        }
        if (path == "/api/v3/order")
        {
            if (HideOrders || !Orders.TryGetValue(args["origClientOrderId"], out var order)) return Json(new { code = -2013 }, HttpStatusCode.BadRequest);
            if (request.Method == HttpMethod.Delete) { order = order with { Status = "CANCELED" }; Orders[order.ClientOrderId] = order; }
            return Json(OrderJson(order));
        }
        throw new InvalidOperationException("Unexpected contract path: " + path);
    }
}

public class SpotTestnetTests
{
    [Fact] public async Task Disabled_and_wrong_owner_cannot_send_and_live_cannot_be_enabled()
    {
        using var f = new SpotTestnetFixture(); f.Options.Enabled = false;
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().ConnectAsync(1, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => f.Service().StatusAsync(2, default));
        f.Options.LiveEnabled = true; Assert.Throws<InvalidOperationException>(() => SpotTestnetRules.ValidateOptions(f.Options));
        Assert.Equal(0, f.Exchange.Posts);
    }
    [Fact] public async Task Signed_order_is_persisted_before_send_and_idempotency_survives_new_context()
    {
        using var f = new SpotTestnetFixture(); await f.Ready();
        f.Exchange.BeforePlace = async () => { var saved = await f.Load(); Assert.Equal("Unknown", Assert.Single(saved!.Orders).Status); };
        var result = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        Assert.Equal("NEW", Assert.Single(result.Orders).Status);
        await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        Assert.Equal(1, f.Exchange.Posts);
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().CreateAsync(1, SpotTestnetFixture.Buy() with { Quantity = .002m }, default));
    }
    [Fact] public async Task Accepted_response_lost_restart_queries_same_client_id_and_does_not_repeat_post()
    {
        using var f = new SpotTestnetFixture(); await f.Ready(); f.Exchange.LoseAcceptedResponse = true; f.Exchange.MarketImmediately = true;
        var first = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        Assert.True(first.Paused); Assert.Equal("FILLED", Assert.Single(first.Orders).Status);
        Assert.Single(first.Orders[0].Trades);
        var recovered = await f.Service().ReconcileAsync(1, default);
        await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        Assert.Equal(1, f.Exchange.Posts); Assert.Equal(first.ManagedBtc, recovered.ManagedBtc);
        Assert.Equal("Ready", recovered.State);
    }
    [Fact] public async Task Unknown_not_found_remains_blocked_and_is_never_resent()
    {
        using var f = new SpotTestnetFixture(); await f.Ready(); f.Exchange.LoseAcceptedResponse = true; f.Exchange.HideOrders = true;
        var result = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        Assert.True(result.Paused); Assert.Equal("Unknown", result.State);
        await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        Assert.Equal(1, f.Exchange.Posts);
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().PauseAsync(1, false, default));
    }
    [Theory] [InlineData("USDT")] [InlineData("BTC")] [InlineData("BNB")]
    public async Task Partial_fill_cancel_and_actual_commission_asset_reconcile(string feeAsset)
    {
        using var f = new SpotTestnetFixture(); await f.Ready(); f.Exchange.Partial = true; f.Exchange.FeeAsset = feeAsset;
        var created = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        var order = Assert.Single(created.Orders); Assert.Equal("PARTIALLY_FILLED", order.Status);
        Assert.Equal(feeAsset, Assert.Single(order.Trades).CommissionAsset);
        var canceled = await f.Service().CancelAsync(1, order.Id, default);
        Assert.Equal("CANCELED", Assert.Single(canceled.Orders).Status); Assert.True(canceled.ManagedBtc > 0);
        Assert.Equal("Ready", canceled.State);
    }
    [Fact] public async Task Stream_and_rest_same_trade_are_recorded_once_even_when_repeated()
    {
        using var f = new SpotTestnetFixture(); await f.Ready(); f.Exchange.Partial = true;
        var result = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        var r = f.Exchange.Orders.Values.Single(); var trade = f.Exchange.Trades.Single();
        await f.Service().RecordExecutionAsync(1, r, trade, default);
        await f.Service().RecordExecutionAsync(1, r, trade, default);
        var reconciled = await f.Service().ReconcileAsync(1, default);
        Assert.Single(Assert.Single(reconciled.Orders).Trades); Assert.Equal(result.ManagedBtc, reconciled.ManagedBtc);
    }
    [Fact] public async Task Pause_racing_an_in_flight_send_survives_and_cancels_the_accepted_entry()
    {
        using var f = new SpotTestnetFixture(); await f.Ready();
        f.Exchange.BeforePlace = () => f.Service().PauseAsync(1, true, default);
        await Assert.ThrowsAsync<TradingConflictException>(() => f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default));
        var recovered = await f.Service().ReconcileAsync(1, default);
        Assert.True(recovered.Paused); Assert.Equal("CANCELED", Assert.Single(recovered.Orders).Status);
        Assert.Equal(1, f.Exchange.Posts);
    }
    [Fact] public async Task Pause_preserves_conditional_exit_and_prevents_duplicate_reservation()
    {
        using var f = new SpotTestnetFixture(); await f.Ready(); f.Exchange.MarketImmediately = true;
        var entry = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default); f.Exchange.MarketImmediately = false;
        var exit = new SpotOrderRequest { IdempotencyKey = "protect-stop-001", Side = "SELL", Type = "STOP_LOSS", Quantity = entry.ManagedBtc, StopPrice = 49000 };
        var protectedState = await f.Service().CreateAsync(1, exit, default);
        var stop = protectedState.Orders.Single(o => o.Side == "SELL"); Assert.Equal("NEW", stop.Status);
        var paused = await f.Service().PauseAsync(1, true, default);
        Assert.Equal("NEW", paused.Orders.Single(o => o.Side == "SELL").Status);
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().CreateAsync(1, exit with { IdempotencyKey = "protect-target-001", Type = "TAKE_PROFIT", StopPrice = 52000 }, default));
    }
    [Fact] public async Task Rejection_is_terminal_and_external_balance_change_blocks_new_entries()
    {
        using var f = new SpotTestnetFixture(); await f.Ready(); f.Exchange.RejectNext = true;
        var result = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        Assert.Equal("REJECTED", Assert.Single(result.Orders).Status);
        f.Exchange.Balances["USDT"] += 10;
        var mismatch = await f.Service().ReconcileAsync(1, default); Assert.Equal("Conflict", mismatch.State); Assert.True(mismatch.Paused);
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().CreateAsync(1, SpotTestnetFixture.Buy("another-entry-002"), default));
    }
    [Fact] public async Task Current_filters_and_explicit_limits_block_invalid_orders_before_post()
    {
        using var f = new SpotTestnetFixture(); await f.Ready();
        foreach (var bad in new[] { SpotTestnetFixture.Buy() with { Quantity = .000001m }, SpotTestnetFixture.Buy() with { Price = 50000.001m },
                     SpotTestnetFixture.Buy() with { Quantity = .003m }, SpotTestnetFixture.Buy() with { Side = "SELL" } })
            await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().CreateAsync(1, bad, default));
        Assert.Equal(0, f.Exchange.Posts);
        var rules = await f.Client().RulesAsync(default); var market = await f.Client().MarketAsync(default);
        Assert.Throws<TradingValidationException>(() => SpotTestnetRules.Validate(SpotTestnetFixture.Buy(), rules with { ReceivedAt = DateTimeOffset.UtcNow.AddMinutes(-1) }, market, DateTimeOffset.UtcNow));
    }
    [Fact] public async Task Rate_limit_honors_cooldown_without_automatic_retry()
    {
        using var f = new SpotTestnetFixture(); var client = f.Client(); f.Exchange.RateLimit = true;
        await Assert.ThrowsAsync<SpotExchangeException>(() => client.RulesAsync(default)); var count = f.Exchange.Requests;
        await Assert.ThrowsAsync<SpotExchangeException>(() => client.RulesAsync(default)); Assert.Equal(count, f.Exchange.Requests);
    }
    [Fact] public void Execution_report_parser_uses_original_client_id_for_cancellation()
    {
        using var doc = JsonDocument.Parse("""{"s":"BTCUSDT","c":"cancel-generated","C":"cdt-original","i":4,"S":"SELL","o":"STOP_LOSS","X":"CANCELED","q":"0.1","z":"0","T":123,"x":"CANCELED"}""");
        var (order, trade) = BinanceSpotTestnetWorker.ParseExecution(doc.RootElement);
        Assert.Equal("cdt-original", order.ClientOrderId); Assert.Null(trade);
    }
    [Fact] public async Task Prepared_intent_from_an_interrupted_process_is_canceled_without_any_post()
    {
        using var f = new SpotTestnetFixture(); await f.Ready();
        var db = f.Db.NewContext(); var repo = new SpotTestnetRepository(db); var session = (await repo.LoadAsync(1, default))!;
        session.Orders.Add(new() { SessionId = session.Id, IdempotencyKey = "unsent-intent-001", Quantity = .001m, Price = 50000m, CreatedAt = DateTimeOffset.UtcNow });
        await repo.SaveAsync(session, default);
        var recovered = await f.Service().ReconcileAsync(1, default);
        Assert.Equal("CANCELED", Assert.Single(recovered.Orders).Status); Assert.Equal(0, f.Exchange.Posts);
    }
    [Fact] public async Task Aggregate_exposure_and_daily_order_cap_apply_to_separate_intents()
    {
        using var f = new SpotTestnetFixture(); f.Options.MaxExposureQuote = 100; await f.Ready();
        var first = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().CreateAsync(1, SpotTestnetFixture.Buy("second-intent-002"), default));
        await f.Service().CancelAsync(1, first.Orders[0].Id, default);
        f.Options.MaxDailyOrders = 1;
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().CreateAsync(1, SpotTestnetFixture.Buy("third-intent-003"), default));
        Assert.Equal(1, f.Exchange.Posts);
    }
    [Fact] public async Task Changed_credentials_cannot_silently_rebind_an_existing_session()
    {
        using var f = new SpotTestnetFixture(); await f.Ready(); f.Options.ApiKey = "another-testnet-account";
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().ReconcileAsync(1, default));
        Assert.Equal(0, f.Exchange.Posts);
    }
    [Fact] public async Task Rejected_protection_does_not_invent_a_protected_or_closed_position()
    {
        using var f = new SpotTestnetFixture(); await f.Ready(); f.Exchange.MarketImmediately = true;
        var buy = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default); f.Exchange.RejectNext = true;
        var failed = await f.Service().CreateAsync(1, new() { IdempotencyKey = "rejected-stop-001", Side = "SELL", Type = "STOP_LOSS", Quantity = buy.ManagedBtc, StopPrice = 49000 }, default);
        Assert.Equal("REJECTED", failed.Orders.Single(o => o.Side == "SELL").Status);
        Assert.Equal(buy.ManagedBtc, failed.ManagedBtc); Assert.Single(failed.Orders.SelectMany(o => o.Trades));
        Assert.Contains("sem stop", failed.ProtectionState);
        await Assert.ThrowsAsync<TradingValidationException>(() => f.Service().CreateAsync(1, SpotTestnetFixture.Buy("blocked-after-stop-rejection"), default));
    }
    [Fact] public async Task Entry_count_cap_does_not_prevent_a_reduce_only_exit()
    {
        using var f = new SpotTestnetFixture(); f.Options.MaxDailyOrders = 1; await f.Ready(); f.Exchange.MarketImmediately = true;
        var buy = await f.Service().CreateAsync(1, SpotTestnetFixture.Buy(), default);
        var exit = await f.Service().CreateAsync(1, new() { IdempotencyKey = "exit-after-daily-cap", Side = "SELL", Type = "MARKET", Quantity = buy.ManagedBtc }, default);
        Assert.Equal(0, exit.ManagedBtc); Assert.Equal("Ready", exit.State);
    }
}
