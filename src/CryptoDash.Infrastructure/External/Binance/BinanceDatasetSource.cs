using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Infrastructure.External.Binance;

public sealed class BinanceDatasetSource : ITradingDatasetSource
{
    public const string DemoChecksum = "CF873A185BD5B24B8E00034E49583FCB49928E0C3A45C6FC27A632A683655417";
    public const string DemoUrl = "https://data.binance.vision/data/spot/monthly/klines/BTCUSDT/1h/BTCUSDT-1h-2024-01.zip";
    public async Task<TradingDataset> DemoAsync(CancellationToken ct)
    {
        using var stream = typeof(BinanceDatasetSource).Assembly.GetManifestResourceStream("CryptoDash.BinanceDemo.zip")
            ?? throw new InvalidOperationException("Snapshot de demonstração ausente.");
        using var data = new MemoryStream();
        await stream.CopyToAsync(data, ct);
        var checksum = Convert.ToHexString(SHA256.HashData(data.ToArray()));
        if (checksum != DemoChecksum) throw new TradingValidationException("Checksum do arquivo histórico inválido.");
        data.Position = 0;
        using var archive = new ZipArchive(data, ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.Entries.Single().Open());
        var candles = new List<Candle>();
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            var f = line.Split(',');
            candles.Add(new(NormalizeTimestamp(long.Parse(f[0], CultureInfo.InvariantCulture)),
                NormalizeTimestamp(long.Parse(f[6], CultureInfo.InvariantCulture)),
                Decimal(f[1]), Decimal(f[2]), Decimal(f[3]), Decimal(f[4]), Decimal(f[5])));
        }
        TradingEngine.ValidateCandles(candles);
        return new TradingDataset { Id = checksum, SourceChecksum = checksum, Source = DemoUrl,
            CandlesJson = JsonSerializer.Serialize(candles), ImportedAt = DateTimeOffset.UtcNow };
    }
    // Official Spot archives changed to microseconds in 2025. Canonical storage is Unix milliseconds.
    public static long NormalizeTimestamp(long timestamp) => timestamp >= 100_000_000_000_000 ? timestamp / 1000 : timestamp;
    internal static decimal Decimal(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
