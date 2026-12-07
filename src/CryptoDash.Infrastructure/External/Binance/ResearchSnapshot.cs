using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;

namespace CryptoDash.Infrastructure.External.Binance;

public static class ResearchSnapshot
{
    public const string Checksum = "F2DD0D40857AB03C9ED67F72B8C78E55CF9CB9AFCFBF9200A6EE2B41AA8563A9";
    public static (ResearchDatasetInfo Dataset, IReadOnlyList<Candle> Candles) Load()
    {
        using var source = typeof(ResearchSnapshot).Assembly.GetManifestResourceStream("CryptoDash.Research.csv.gz") ?? throw new InvalidOperationException("Snapshot de pesquisa ausente.");
        using var unzip = new GZipStream(source, CompressionMode.Decompress); using var buffer = new MemoryStream(); unzip.CopyTo(buffer);
        var bytes = buffer.ToArray(); var hash = Convert.ToHexString(SHA256.HashData(bytes));
        if (hash != Checksum) throw new TradingValidationException("Checksum do snapshot de pesquisa divergiu.");
        var candles = new List<Candle>();
        using var reader = new StringReader(Encoding.ASCII.GetString(bytes));
        while (reader.ReadLine() is { } line)
        {
            var p = line.Split(',');
            var c = new Candle(long.Parse(p[0], CultureInfo.InvariantCulture), long.Parse(p[1], CultureInfo.InvariantCulture), N(p[2]), N(p[3]), N(p[4]), N(p[5]), N(p[6]));
            TradingEngine.ValidateCandle(c); candles.Add(c);
        }
        if (candles.Count != 35063 || candles.Zip(candles.Skip(1)).Count(p => p.First.OpenTime + TradingEngine.Hour != p.Second.OpenTime) != 1)
            throw new TradingValidationException("Qualidade do snapshot difere do protocolo registrado.");
        return (new("BINANCE-BTCUSDT-1h-2022-2025-research-v1", hash, candles.Count, candles[0].OpenTime, candles[^1].CloseTime,
            "https://data.binance.vision/data/spot/monthly/klines/BTCUSDT/1h/", "CC BY-NC-SA 4.0; Binance Vision Dataset Terms"), candles);
    }
    private static decimal N(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);
}

public sealed class PublishedResearchStudy : IResearchStudy
{
    private readonly Lazy<(ResearchReport Report, string Hash)> published = new(() =>
    {
        var assembly = typeof(PublishedResearchStudy).Assembly;
        using var stream = assembly.GetManifestResourceStream("CryptoDash.Research.report.json") ?? throw new InvalidOperationException("Relatório de pesquisa não publicado.");
        using var buffer = new MemoryStream(); stream.CopyTo(buffer); var bytes = buffer.ToArray();
        using var checksum = new StreamReader(assembly.GetManifestResourceStream("CryptoDash.Research.report.sha256") ?? throw new InvalidOperationException("Checksum do relatório ausente."));
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        if (hash != checksum.ReadToEnd().Trim()) throw new TradingValidationException("Integridade do relatório de pesquisa inválida.");
        var report = JsonSerializer.Deserialize<ResearchReport>(bytes)!;
        if (report.ProtocolVersion != ResearchExperiment.Version || report.RealMoneyEnabled || report.Dataset.Sha256 != ResearchSnapshot.Checksum)
            throw new TradingValidationException("Relatório incompatível com a versão publicada.");
        return (report, hash);
    });
    public ResearchReport Report => published.Value.Report;
    public string ReportSha256 => published.Value.Hash;
}
