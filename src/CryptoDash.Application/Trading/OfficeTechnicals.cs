using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CryptoDash.Application.Trading;

public record OfficeSmaEvidence(string Id, decimal Fast, decimal Slow, decimal PreviousFast, decimal PreviousSlow,
    string Relation, string Cross);
public record OfficeBandEvidence(string Id, decimal Middle, decimal Lower, decimal Upper, decimal Fraction,
    string Position, decimal DistanceFromMeanPct);
public record OfficeTechnicalSnapshot(string Protocol, string Id, string State, string Reason, long ObservedAt,
    string DatasetId, string Symbol, string Interval, string ParameterVersion, int FastPeriod, int SlowPeriod,
    long? FirstOpenTime, long? LastCloseTime, int CandleCount, decimal? Close,
    OfficeSmaEvidence? Sma = null, OfficeBandEvidence? Bands = null);

// An immutable observation of closed bars, never a trading instruction or strategy promotion.
public static class OfficeTechnicals
{
    public const string Version = "closed-technicals-v1";
    public const long Hour = 3600000;
    public const string IntradayDatasetId = "BINANCE-SPOT-BTCBRL-15m-PUBLIC-v1";
    public static long Period(string interval) => interval == "15m" ? 900000 : interval == "1h" ? Hour : 0;
    public static OfficeTechnicalSnapshot Compute(DatasetDto dataset, TradingParameters p, string parameterVersion, long now)
    {
        OfficeTechnicalSnapshot Empty(string state, string reason) => new(Version,
            Hash($"{Version}/{dataset.Id}/{parameterVersion}/{state}"), state, reason, now, dataset.Id, dataset.Symbol,
            dataset.Interval, parameterVersion, p.FastPeriod, p.SlowPeriod, null, null, 0, null);
        var period = Period(dataset.Interval);
        if (dataset.Symbol != "BTCBRL" || dataset.QuoteAsset != "BRL" ||
            !(dataset.Id == AiPaperPolicy.DatasetId && dataset.Interval == "1h" || dataset.Id == IntradayDatasetId && dataset.Interval == "15m"))
            return Empty("Unavailable", "Indicadores exigem uma série pública BTCBRL autorizada: 1h ou 15m.");
        if (p.FastPeriod < 2 || p.SlowPeriod <= p.FastPeriod || p.SlowPeriod > 200 || p.MeanReversionBand is <= 0 or > .1m)
            return Empty("Invalid", "Parâmetros incompatíveis com o cálculo dos indicadores.");
        // An open/in-progress candle cannot influence either the values or the snapshot ID.
        var closed = dataset.Candles.Where(c => c.CloseTime <= now).OrderBy(c => c.OpenTime).ToArray();
        if (closed.Length == 0) return Empty("WarmingUp", "Ainda não há candles fechados.");
        var last = closed[^1];
        if (last.CloseTime < now - period - 60000) return Empty("Stale", "Último fechamento atrasado; não há evidência técnica atual utilizável.");
        var window = closed.TakeLast(p.SlowPeriod + 1).ToArray();
        if (window.Any(c => c.OpenTime < 0 || c.OpenTime % period != 0 || c.CloseTime != c.OpenTime + period - 1 ||
            c.Open <= 0 || c.Close <= 0 || c.Low <= 0 || c.High < Math.Max(c.Open, c.Close) || c.Low > Math.Min(c.Open, c.Close) || c.Volume < 0) ||
            window.Zip(window.Skip(1)).Any(pair => pair.Second.OpenTime - pair.First.OpenTime != period))
            return Empty("Invalid", "Janela com candle inválido, repetido ou lacuna; sem interpolação.");
        if (window.Length < p.SlowPeriod + 1) return Empty("WarmingUp", $"São necessários {p.SlowPeriod + 1} candles fechados consecutivos para comparar duas médias.");
        var fast = window.TakeLast(p.FastPeriod).Average(c => c.Close);
        var slow = window.TakeLast(p.SlowPeriod).Average(c => c.Close);
        var previous = window[..^1];
        var previousFast = previous.TakeLast(p.FastPeriod).Average(c => c.Close);
        var previousSlow = previous.TakeLast(p.SlowPeriod).Average(c => c.Close);
        var lower = slow * (1 - p.MeanReversionBand); var upper = slow * (1 + p.MeanReversionBand);
        var key = Hash(JsonSerializer.Serialize(new { Version, dataset.Id, parameterVersion, p.FastPeriod, p.SlowPeriod, p.MeanReversionBand, window }));
        var sma = new OfficeSmaEvidence(key + "/sma", fast, slow, previousFast, previousSlow,
            fast > slow ? "Above" : fast < slow ? "Below" : "Equal",
            previousFast <= previousSlow && fast > slow ? "CrossedAbove" : previousFast >= previousSlow && fast < slow ? "CrossedBelow" : "None");
        var bands = new OfficeBandEvidence(key + "/bands", slow, lower, upper, p.MeanReversionBand,
            last.Close < lower ? "BelowLower" : last.Close == lower ? "AtLower" : last.Close > upper ? "AboveUpper" : last.Close == upper ? "AtUpper" : "Inside",
            (last.Close / slow - 1) * 100);
        return new(Version, key, "Ready", $"SMA e envelope percentual calculados pelo backend sobre fechamentos consecutivos de {dataset.Interval}; não são ordens.",
            now, dataset.Id, dataset.Symbol, dataset.Interval, parameterVersion, p.FastPeriod, p.SlowPeriod,
            window[0].OpenTime, last.CloseTime, window.Length, last.Close, sma, bands);
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..20];
    public static OfficeTechnicalSnapshot? Read(string context) {
        using var doc = JsonDocument.Parse(context);
        return doc.RootElement.TryGetProperty("technicalProtocol", out var p) && p.GetString() == Version &&
            doc.RootElement.TryGetProperty("technical", out var t) && t.ValueKind == JsonValueKind.Object ? t.Deserialize<OfficeTechnicalSnapshot>() : null;
    }
    public static OfficeTechnicalSnapshot? Scope(OfficeTechnicalSnapshot? snapshot, string agent) => agent switch {
        "nova" => snapshot is null ? null : snapshot with { Bands = null },
        "lyra" => snapshot is null ? null : snapshot with { Sma = null },
        "orion" or "aegis" => snapshot,
        _ => null
    };
    public static string[] EvidenceIds(OfficeTechnicalSnapshot? snapshot) => snapshot?.State == "Ready"
        ? new[] { snapshot.Sma?.Id, snapshot.Bands?.Id }.Where(x => x is not null).Select(x => x!).ToArray() : [];
    public static bool ValidCitations(string[] ids, string context) {
        var snapshot = Read(context); var allowed = EvidenceIds(snapshot);
        if (ids.Length > 2 || ids.Distinct().Count() != ids.Length || ids.Any(id => !allowed.Contains(id))) return false;
        using var doc = JsonDocument.Parse(context);
        var role = doc.RootElement.TryGetProperty("technicalRole", out var r) ? r.GetString() : null;
        return snapshot?.State != "Ready" || (role switch {
            "nova" => ids.Contains(snapshot.Sma!.Id),
            "lyra" => ids.Contains(snapshot.Bands!.Id),
            _ => true
        });
    }
}
