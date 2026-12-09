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
        throw new TradingValidationException("Snapshot legado contém 2025 já avaliado historicamente. Reabertura bloqueada; use somente o desenvolvimento pré-2025.");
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
