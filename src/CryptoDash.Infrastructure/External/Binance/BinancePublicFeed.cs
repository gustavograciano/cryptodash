using System.Globalization;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;

namespace CryptoDash.Infrastructure.External.Binance;

public sealed class BinancePublicFeed(HttpClient http, PaperOptions options, TimeProvider clock, string symbol = "BTCUSDT") : IPublicBinanceFeed
{
    public async Task<PaperOrderBook?> BookAsync(CancellationToken ct) {
        using var response=await http.GetAsync($"/api/v3/depth?symbol={symbol}&limit=100",HttpCompletionOption.ResponseHeadersRead,ct);
        response.EnsureSuccessStatusCode();
        await using var stream=await response.Content.ReadAsStreamAsync(ct);using var buffer=new MemoryStream();var chunk=new byte[4096];int n;
        while((n=await stream.ReadAsync(chunk,ct))>0){if(buffer.Length+n>65536)throw new InvalidDataException("Book excedeu tamanho permitido.");buffer.Write(chunk,0,n);}
        using var doc=JsonDocument.Parse(buffer.ToArray());var r=doc.RootElement;
        BookLevel[] Levels(string name)=>r.GetProperty(name).EnumerateArray().Select(l=>new BookLevel(Number(l[0]),Number(l[1]))).ToArray();
        return new(symbol,clock.GetUtcNow().ToUnixTimeMilliseconds(),r.GetProperty("lastUpdateId").GetInt64(),Levels("bids"),Levels("asks"),"Binance public REST /api/v3/depth limit=100");
    }
    public async Task SynchronizeClockAsync(CancellationToken ct)
    {
        if (clock is not IPaperClockCalibration calibration) return; // Explicit fixture TimeProvider in tests.
        var sent = calibration.HostUtcNow;
        var timestamp = Stopwatch.GetTimestamp();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v3/time");
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        calibration.Synchronize(body.RootElement.GetProperty("serverTime").GetInt64(), sent, calibration.HostUtcNow, Stopwatch.GetElapsedTime(timestamp));
    }
    public static void ValidateOptions(PaperOptions p, bool testing = false, string symbol = "BTCUSDT")
    {
        var rest = new Uri(p.RestBaseUrl); var stream = new Uri(p.StreamUrl);
        var loopbackFixture = testing && rest.IsLoopback && stream.IsLoopback;
        if (symbol is not ("BTCUSDT" or "BTCBRL") || rest.UserInfo.Length > 0 || stream.UserInfo.Length > 0 || rest.Query.Length > 0 || stream.Query.Length > 0 ||
            (!loopbackFixture && (rest.Scheme != "https" || rest.Host != "data-api.binance.vision" || !rest.IsDefaultPort ||
             stream.Scheme != "wss" || stream.Host != "data-stream.binance.vision" || !stream.IsDefaultPort)) ||
            rest.AbsolutePath != "/" || stream.AbsolutePath != $"/ws/{symbol.ToLowerInvariant()}@kline_1h")
            throw new InvalidOperationException("Paper aceita somente os endpoints oficiais de dados públicos; fixtures de loopback exigem ambiente Testing.");
        if (p.MaxEventAgeSeconds is < 1 or > 120 || p.ReceiveTimeoutSeconds is < 1 or > 120 ||
            p.IdlePollSeconds is < 1 or > 60 || p.ConnectionLifetimeSeconds is < 5 or > 23 * 3600 || p.RetryMaxSeconds is < 1 or > 300)
            throw new InvalidOperationException("Configuração de tempo do worker paper inválida.");
    }

    public async IAsyncEnumerable<IReadOnlyList<Candle>> BackfillAsync(long fromOpenTime, long untilOpenTime, [EnumeratorCancellation] CancellationToken ct)
    {
        var cursor = fromOpenTime;
        while (cursor <= untilOpenTime)
        {
            using var response = await http.GetAsync($"/api/v3/klines?symbol={symbol}&interval=1h&timeZone=0&startTime={cursor}&endTime={untilOpenTime + TradingEngine.Hour - 1}&limit=1000", ct);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var candles = new List<Candle>();
            foreach (var row in document.RootElement.EnumerateArray())
            {
                var c = new Candle(Timestamp(row[0]), Timestamp(row[6]), Number(row[1]), Number(row[2]), Number(row[3]), Number(row[4]), Number(row[5]));
                TradingEngine.ValidateCandle(c);
                if (c.OpenTime < cursor || c.OpenTime > untilOpenTime || (candles.Count > 0 && candles[^1].OpenTime >= c.OpenTime))
                    throw new TradingValidationException("REST retornou candle fora do intervalo ou fora de ordem.");
                candles.Add(c);
            }
            if (candles.Count == 0) yield break;
            cursor = checked(candles[^1].OpenTime + TradingEngine.Hour);
            yield return candles;
        }
    }

    public async IAsyncEnumerable<PaperMarketEvent> StreamAsync([EnumeratorCancellation] CancellationToken ct)
    {
        using var socket = new ClientWebSocket();
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        using (var connect = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            connect.CancelAfter(TimeSpan.FromSeconds(15));
            await socket.ConnectAsync(new Uri(options.StreamUrl), connect.Token);
        }
        var buffer = new byte[8192];
        while (!ct.IsCancellationRequested)
        {
            using var payload = new MemoryStream();
            WebSocketReceiveResult result;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(options.ReceiveTimeoutSeconds));
                do
                {
                    result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                    if (result.MessageType == WebSocketMessageType.Close) throw new IOException("Stream público encerrou a conexão.");
                    if (result.MessageType != WebSocketMessageType.Text || payload.Length + result.Count > 65536)
                        throw new TradingValidationException("Mensagem do stream inválida ou acima de 64 KiB.");
                    payload.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);
            }
            yield return Parse(Encoding.UTF8.GetString(payload.ToArray()), clock.GetUtcNow(), symbol);
        }
    }

    public static PaperMarketEvent Parse(string json, DateTimeOffset receivedAt, string symbol = "BTCUSDT")
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var k = root.GetProperty("k");
        if (symbol is not ("BTCUSDT" or "BTCBRL") || root.GetProperty("e").GetString() != "kline" || root.GetProperty("s").GetString() != symbol ||
            k.GetProperty("s").GetString() != symbol || k.GetProperty("i").GetString() != "1h")
            throw new TradingValidationException("Stream de mercado diferente de BTCUSDT/1h.");
        var c = new Candle(Timestamp(k.GetProperty("t")), Timestamp(k.GetProperty("T")), Number(k.GetProperty("o")),
            Number(k.GetProperty("h")), Number(k.GetProperty("l")), Number(k.GetProperty("c")), Number(k.GetProperty("v")));
        TradingEngine.ValidateCandle(c);
        return new(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))), Timestamp(root.GetProperty("E")),
            k.GetProperty("x").GetBoolean(), c, json, receivedAt, symbol);
    }
    private static long Timestamp(JsonElement e) => BinanceDatasetSource.NormalizeTimestamp(e.GetInt64());
    private static decimal Number(JsonElement e) => decimal.Parse(e.GetString()!, CultureInfo.InvariantCulture);
}
