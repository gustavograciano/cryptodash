using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Infrastructure.External.Binance;

// No production URL setting exists. No automatic retry or redirect can repeat a trade
// or forward a signed request/API key to another host.
public sealed class BinanceSpotTestnetClient(HttpClient http, SpotTestnetOptions options) : ISpotTestnetClient
{
    public const string RestUrl = "https://testnet.binance.vision/";
    public const string SocketUrl = "wss://ws-api.testnet.binance.vision/ws-api/v3";
    private long clockSample;
    private long serverAtSample;
    private long blockedUntilTicks;
    private readonly SemaphoreSlim clockGate = new(1, 1);
    public static string Sign(string payload, string secret) => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    public static string Encode(IEnumerable<KeyValuePair<string, string>> values) => string.Join('&', values.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));
    private static string N(decimal n) => n.ToString("0.############################", CultureInfo.InvariantCulture);
    public async Task<long> ServerTimeAsync(CancellationToken ct)
    {
        await clockGate.WaitAsync(ct);
        try
        {
            if (clockSample != 0 && Stopwatch.GetElapsedTime(clockSample) < TimeSpan.FromMinutes(4))
                return serverAtSample + (long)Stopwatch.GetElapsedTime(clockSample).TotalMilliseconds;
            var started = Stopwatch.GetTimestamp();
            using var doc = await Send(HttpMethod.Get, "/api/v3/time", new(), false, ct);
            var elapsed = Stopwatch.GetElapsedTime(started);
            if (elapsed > TimeSpan.FromSeconds(3)) throw new SpotExchangeException(null, true, "Sincronização da Testnet com RTT excessivo.");
            serverAtSample = doc.RootElement.GetProperty("serverTime").GetInt64() + (long)elapsed.TotalMilliseconds / 2;
            clockSample = Stopwatch.GetTimestamp();
            return serverAtSample;
        }
        finally { clockGate.Release(); }
    }
    private async Task<JsonDocument> Send(HttpMethod method, string path, Dictionary<string, string> args, bool signed, CancellationToken ct)
    {
        if (Interlocked.Read(ref blockedUntilTicks) > DateTimeOffset.UtcNow.UtcTicks) throw new SpotExchangeException(429, false, "Testnet em cooldown por limite de requisições; aguarde o Retry-After.");
        if (signed)
        {
            if (!options.Enabled || !options.CredentialsPresent) throw new TradingValidationException("Credenciais Testnet ausentes ou adaptador desabilitado.");
            args["timestamp"] = (await ServerTimeAsync(ct)).ToString(CultureInfo.InvariantCulture);
            args["recvWindow"] = "5000";
        }
        var payload = Encode(args);
        if (signed) payload += "&signature=" + Sign(payload, options.ApiSecret);
        using var request = new HttpRequestMessage(method, RestUrl.TrimEnd('/') + path + (method == HttpMethod.Post || payload.Length == 0 ? "" : "?" + payload));
        if (method == HttpMethod.Post) request.Content = new StringContent(payload, Encoding.UTF8, "application/x-www-form-urlencoded");
        if (signed) request.Headers.Add("X-MBX-APIKEY", options.ApiKey);
        request.Headers.CacheControl = new() { NoCache = true, NoStore = true };
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                int? code = null;
                try { using var error = JsonDocument.Parse(body); if (error.RootElement.TryGetProperty("code", out var c)) code = c.GetInt32(); } catch (JsonException) { }
                if (code == -1021) clockSample = 0;
                if (response.StatusCode is HttpStatusCode.TooManyRequests or (HttpStatusCode)418)
                    Interlocked.Exchange(ref blockedUntilTicks, (response.Headers.RetryAfter?.Date ?? DateTimeOffset.UtcNow.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1))).UtcTicks);
                var uncertain = (int)response.StatusCode >= 500 || (int)response.StatusCode is >= 300 and < 400 || code is -1006 or -1007;
                throw new SpotExchangeException(code, uncertain, $"Testnet respondeu HTTP {(int)response.StatusCode}, código {code?.ToString() ?? "indisponível"}. Consulte o estado antes de repetir uma mutação.");
            }
            return JsonDocument.Parse(body);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new SpotExchangeException(null, true, "Timeout da Testnet; estado do envio desconhecido."); }
        catch (HttpRequestException)
        { throw new SpotExchangeException(null, true, "Falha de transporte da Testnet; estado do envio desconhecido."); }
        catch (JsonException)
        { throw new SpotExchangeException(null, true, "Resposta inválida da Testnet; estado do envio desconhecido."); }
    }
    public async Task<SpotRules> RulesAsync(CancellationToken ct)
    {
        using var doc = await Send(HttpMethod.Get, "/api/v3/exchangeInfo", new() { ["symbol"] = "BTCUSDT" }, false, ct);
        var s = doc.RootElement.GetProperty("symbols").EnumerateArray().Single();
        var filters = s.GetProperty("filters").EnumerateArray().ToDictionary(x => x.GetProperty("filterType").GetString()!);
        var price = filters["PRICE_FILTER"]; var lot = filters["LOT_SIZE"]; var market = filters.GetValueOrDefault("MARKET_LOT_SIZE", lot);
        var minimum = filters.TryGetValue("MIN_NOTIONAL", out var min) ? D(min, "minNotional") : 0;
        var maximum = 0m;
        if (filters.TryGetValue("NOTIONAL", out var notional)) { minimum = Math.Max(minimum, D(notional, "minNotional")); maximum = D(notional, "maxNotional"); }
        if (minimum <= 0) throw new TradingValidationException("Testnet sem filtro notional explícito; envio bloqueado.");
        return new(S(s, "symbol"), S(s, "status"), S(s, "baseAsset"), S(s, "quoteAsset"), s.GetProperty("orderTypes").EnumerateArray().Select(x => x.GetString()!).ToList(),
            D(price, "minPrice"), D(price, "maxPrice"), D(price, "tickSize"), D(lot, "minQty"), D(lot, "maxQty"), D(lot, "stepSize"),
            D(market, "minQty"), D(market, "maxQty"), D(market, "stepSize"), minimum, maximum, DateTimeOffset.UtcNow, s.GetRawText());
    }
    public async Task<SpotMarket> MarketAsync(CancellationToken ct)
    {
        using var doc = await Send(HttpMethod.Get, "/api/v3/ticker/price", new() { ["symbol"] = "BTCUSDT" }, false, ct);
        if (S(doc.RootElement, "symbol") != "BTCUSDT") throw new TradingValidationException("Preço de outro símbolo.");
        return new(D(doc.RootElement, "price"), await ServerTimeAsync(ct), DateTimeOffset.UtcNow);
    }
    public async Task<SpotAccount> AccountAsync(CancellationToken ct)
    {
        using var doc = await Send(HttpMethod.Get, "/api/v3/account", new(), true, ct);
        if (S(doc.RootElement, "accountType") != "SPOT") throw new TradingValidationException("Conta Testnet incompatível com Spot.");
        return new(doc.RootElement.GetProperty("canTrade").GetBoolean(), doc.RootElement.GetProperty("balances").EnumerateArray()
            .Select(b => new SpotBalance(S(b, "asset"), D(b, "free"), D(b, "locked"))).ToList());
    }
    public async Task<IReadOnlyList<SpotRemoteOrder>> OpenOrdersAsync(CancellationToken ct)
    {
        using var doc = await Send(HttpMethod.Get, "/api/v3/openOrders", new(), true, ct);
        return doc.RootElement.EnumerateArray().Select(ParseOrder).ToList();
    }
    public async Task<SpotRemoteOrder?> FindOrderAsync(string clientOrderId, CancellationToken ct)
    {
        try
        {
            using var doc = await Send(HttpMethod.Get, "/api/v3/order", new() { ["symbol"] = "BTCUSDT", ["origClientOrderId"] = clientOrderId }, true, ct);
            return ParseOrder(doc.RootElement);
        }
        catch (SpotExchangeException ex) when (ex.Code == -2013) { return null; }
    }
    public async Task<SpotRemoteOrder> PlaceAsync(SpotTestnetOrder o, CancellationToken ct)
    {
        var args = new Dictionary<string, string> { ["symbol"] = "BTCUSDT", ["side"] = o.Side, ["type"] = o.Type,
            ["quantity"] = N(o.Quantity), ["newClientOrderId"] = o.ClientOrderId, ["newOrderRespType"] = "RESULT" };
        if (o.Type == "LIMIT") { args["timeInForce"] = "GTC"; args["price"] = N(o.Price); }
        if (o.Type is "STOP_LOSS" or "TAKE_PROFIT") args["stopPrice"] = N(o.StopPrice);
        using var doc = await Send(HttpMethod.Post, "/api/v3/order", args, true, ct);
        return ParseOrder(doc.RootElement);
    }
    public async Task CancelAsync(string clientOrderId, CancellationToken ct)
    {
        using var doc = await Send(HttpMethod.Delete, "/api/v3/order", new() { ["symbol"] = "BTCUSDT", ["origClientOrderId"] = clientOrderId }, true, ct);
    }
    public async Task<IReadOnlyList<SpotRemoteTrade>> TradesAsync(long orderId, CancellationToken ct)
    {
        var trades = new List<SpotRemoteTrade>();
        long from = 0;
        while (true)
        {
            using var doc = await Send(HttpMethod.Get, "/api/v3/myTrades", new() { ["symbol"] = "BTCUSDT", ["orderId"] = orderId.ToString(CultureInfo.InvariantCulture), ["fromId"] = from.ToString(CultureInfo.InvariantCulture), ["limit"] = "1000" }, true, ct);
            var page = doc.RootElement.EnumerateArray().Select(t => new SpotRemoteTrade(t.GetProperty("id").GetInt64(), t.GetProperty("orderId").GetInt64(), D(t, "price"), D(t, "qty"), D(t, "quoteQty"), D(t, "commission"), S(t, "commissionAsset"), t.GetProperty("time").GetInt64(), t.GetProperty("isBuyer").GetBoolean())).ToList();
            if (page.Any(t => t.Id < from || t.OrderId != orderId)) throw new TradingValidationException("Página de execuções incompatível.");
            trades.AddRange(page);
            if (page.Count < 1000) return trades;
            from = checked(page.Max(t => t.Id) + 1);
        }
    }
    public static SpotRemoteOrder ParseOrder(JsonElement e)
    {
        if (S(e, "symbol") != "BTCUSDT") throw new TradingValidationException("Ordem externa fora do símbolo isolado.");
        return new(S(e, "clientOrderId"), e.GetProperty("orderId").GetInt64(), S(e, "side"), S(e, "type"), S(e, "status"), D(e, "origQty"), D(e, "executedQty"),
            e.TryGetProperty("updateTime", out var update) ? update.GetInt64() : e.TryGetProperty("transactTime", out var time) ? time.GetInt64() : 0);
    }
    internal static string S(JsonElement e, string key) => e.GetProperty(key).GetString()!;
    internal static decimal D(JsonElement e, string key) => decimal.Parse(S(e, key), CultureInfo.InvariantCulture);
}
