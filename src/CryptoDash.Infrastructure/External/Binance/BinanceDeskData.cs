using System.Globalization;
using System.Text.Json;
using CryptoDash.Application.Trading;

namespace CryptoDash.Infrastructure.External.Binance;

// Velas diárias spot (data-api.binance.vision) e histórico de funding do perpétuo BTCUSDT (fapi.binance.com).
// Somente endpoints públicos de leitura, sem chave. Funding indisponível desliga apenas o agente de carry.
public sealed class BinanceDeskData(IHttpClientFactory factory, TimeProvider clock) : IStrategyDeskData
{
    public const string SpotClient = "StrategyDeskSpot", FuturesClient = "StrategyDeskFutures";
    public const long FirstDay = 1502928000000; // 2017-08-17, primeiro dia de BTCUSDT na Binance
    public const int MaxBytes = 1024 * 1024;

    public async Task<DeskMarketData> LoadAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        var bars = new Dictionary<string, IReadOnlyList<Candle>>();
        var spot = factory.CreateClient(SpotClient);
        foreach (var symbol in RelativeRotation.Universe) {
            try { bars[symbol] = await KlinesAsync(spot, symbol, now, ct); }
            catch (HttpRequestException) when (symbol != DeskMarket.Btc) { } // moeda ausente só sai da rotação
        }
        IReadOnlyList<FundingPoint> funding;
        var source = "Binance spot /api/v3/klines 1d";
        try { funding = await FundingAsync(factory.CreateClient(FuturesClient), now, ct); source += " · funding /fapi/v1/fundingRate"; }
        catch (Exception error) when (error is HttpRequestException or JsonException or FormatException or TaskCanceledException && !ct.IsCancellationRequested) {
            funding = []; source += " · funding indisponível";
        }
        return new(bars, funding, now, source);
    }

    private static async Task<JsonDocument> GetAsync(HttpClient http, string url, CancellationToken ct) {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct); using var buffer = new MemoryStream(); var chunk = new byte[8192]; int n;
        while ((n = await stream.ReadAsync(chunk, ct)) > 0) { if (buffer.Length + n > MaxBytes) throw new InvalidDataException("Resposta acima do limite."); buffer.Write(chunk, 0, n); }
        return JsonDocument.Parse(buffer.ToArray());
    }

    private static decimal Number(JsonElement e) => decimal.Parse(e.GetString()!, NumberStyles.Float, CultureInfo.InvariantCulture);

    public static async Task<IReadOnlyList<Candle>> KlinesAsync(HttpClient http, string symbol, long now, CancellationToken ct)
    {
        var result = new List<Candle>(); var cursor = FirstDay;
        for (var page = 0; page < 20 && cursor < now; page++) {
            using var doc = await GetAsync(http, $"/api/v3/klines?symbol={symbol}&interval=1d&timeZone=0&startTime={cursor}&limit=1000", ct);
            var rows = doc.RootElement.EnumerateArray().ToArray(); if (rows.Length == 0) break;
            foreach (var r in rows) {
                var c = new Candle(r[0].GetInt64(), r[6].GetInt64(), Number(r[1]), Number(r[2]), Number(r[3]), Number(r[4]), Number(r[5]));
                if (c.OpenTime % DeskMarket.Day != 0 || (result.Count > 0 && c.OpenTime <= result[^1].OpenTime)) throw new InvalidDataException("Vela diária fora de ordem.");
                result.Add(c);
            }
            cursor = result[^1].OpenTime + DeskMarket.Day;
            if (rows.Length < 1000) break;
        }
        return result;
    }

    public static async Task<IReadOnlyList<FundingPoint>> FundingAsync(HttpClient http, long now, CancellationToken ct)
    {
        var result = new List<FundingPoint>(); var cursor = FirstDay;
        for (var page = 0; page < 30 && cursor < now; page++) {
            using var doc = await GetAsync(http, $"/fapi/v1/fundingRate?symbol=BTCUSDT&startTime={cursor}&limit=1000", ct);
            var rows = doc.RootElement.EnumerateArray().ToArray(); if (rows.Length == 0) break;
            foreach (var r in rows) result.Add(new(r.GetProperty("fundingTime").GetInt64(), Number(r.GetProperty("fundingRate"))));
            cursor = result[^1].Time + 1;
            if (rows.Length < 1000) break;
        }
        return result;
    }
}
