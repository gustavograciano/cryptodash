using System.Globalization;
using System.Text.Json;
using CryptoDash.Application.Trading;

namespace CryptoDash.Infrastructure.External.Binance;

// Public GET only, fixed pair/interval/origin. One shared cache, including failures.
public sealed class OfficeIntradayFeed(IHttpClientFactory clients, TimeProvider clock) : IOfficeIntradayFeed
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private DatasetDto? cached;
    private long fetchedAt = long.MinValue;
    public async Task<DatasetDto> GetAsync(CancellationToken ct) {
        await gate.WaitAsync(ct);
        try {
            var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
            if (cached is not null && now >= fetchedAt && now - fetchedAt < 30000 && now / 900000 == fetchedAt / 900000) return cached;
            DatasetDto Data(IReadOnlyList<Candle> bars) => new(OfficeTechnicals.IntradayDatasetId, "Binance Spot", "BTCBRL", "15m", "BTC", "BRL", "BTC",
                "https://data-api.binance.vision/api/v3/klines?symbol=BTCBRL&interval=15m&limit=22", "Live public GET; closed bars only", bars.Count, bars);
            try {
                using var response = await clients.CreateClient("AiPaperPublic").GetAsync(
                    "https://data-api.binance.vision/api/v3/klines?symbol=BTCBRL&interval=15m&limit=22", HttpCompletionOption.ResponseHeadersRead, ct);
                response.EnsureSuccessStatusCode();
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var buffer = new MemoryStream(); var chunk = new byte[4096]; int n;
                while ((n = await stream.ReadAsync(chunk, ct)) > 0) {
                    if (buffer.Length + n > 65536) throw new InvalidDataException("Série intradiária excede limite.");
                    buffer.Write(chunk, 0, n);
                }
                using var doc = JsonDocument.Parse(buffer.ToArray());
                if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() > 22) throw new InvalidDataException("Série inválida.");
                var bars = doc.RootElement.EnumerateArray().Select(row => {
                    decimal D(int i) => decimal.Parse(row[i].GetString()!, CultureInfo.InvariantCulture);
                    return new Candle(row[0].GetInt64(), row[6].GetInt64(), D(1), D(2), D(3), D(4), D(5));
                }).Where(c => c.CloseTime <= now).ToArray();
                cached = Data(bars);
            } catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException or FormatException or InvalidOperationException or IndexOutOfRangeException) {
                // Never use an old successful series after a failed refresh.
                cached = Data([]);
            }
            fetchedAt = now; return cached;
        } finally { gate.Release(); }
    }
}
