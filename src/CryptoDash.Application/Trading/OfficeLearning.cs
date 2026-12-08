using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CryptoDash.Application.Trading;

public record OfficeEvidenceQuote(string EvidenceId, string Quote, string Url = "", long PublishedAt = 0);
// These are model interpretations, never verified facts or execution instructions.
public record OfficeAnalysis(string Hypothesis, string Uncertainty, string NextLesson, string Direction,
    OfficeEvidenceQuote[] Evidence, string[] MemoryIds, string[]? TechnicalIds = null, OfficeCriterionAssessment? Assessment = null);
public record OfficeMemory(Guid Id, Guid WalletId, string AgentId, long CreatedAt, string Environment, string Symbol,
    string StrategyVersion, OfficeAnalysis Analysis, string State, decimal? MarketReturnPct, bool? DirectionMatched,
    long? AnchorCloseTime, long? ReviewedAt, string ReviewNote);
public interface IOfficeLearning
{
    Task SyncAsync(int userId, CancellationToken ct);
    Task<IReadOnlyList<OfficeMemory>> ReadAsync(int userId, string? agentId, CancellationToken ct);
    async Task<IReadOnlyList<OfficeMemory>> ReadWalletAsync(int userId, Guid walletId, CancellationToken ct) => (await ReadAsync(userId, null, ct)).Where(x => x.WalletId == walletId).ToArray();
}
public static partial class OfficeLearningPolicy
{
    public const string Version = "analysis-v1";
    public static bool Enabled(string context) => JsonNode.Parse(context)?["analysisProtocol"]?.GetValue<string>() == Version;
    public static OfficeAnalysis? Parse(JsonElement input) {
        try { return new(input.GetProperty("hypothesis").GetString()!, input.GetProperty("uncertainty").GetString()!,
            input.GetProperty("next_lesson").GetString()!, input.GetProperty("direction").GetString()!,
            input.GetProperty("evidence").EnumerateArray().Select(x => new OfficeEvidenceQuote(x.GetProperty("evidence_id").GetString()!, x.GetProperty("quote").GetString()!)).ToArray(),
            input.GetProperty("memory_ids").EnumerateArray().Select(x => x.GetString()!).ToArray(),
            input.TryGetProperty("technical_ids", out var technical) ? technical.EnumerateArray().Select(x => x.GetString()!).ToArray() : [],
            input.TryGetProperty("assessment", out var a) ? new(a.GetProperty("action").GetString()!, a.GetProperty("news_effect").GetString()!, a.GetProperty("memory_effect").GetString()!, a.GetProperty("reason_code").GetString()!) : null); }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or JsonException) { return null; }
    }
    public static bool Valid(OfficeAnalysis? analysis, string context) {
        if (analysis is null) return false;
        if (!OfficeTradingCriteria.Valid(analysis, context)) return false;
        if (!OfficeTechnicals.ValidCitations(analysis.TechnicalIds ?? [], context)) return false;
        if (AiPaperDecisionPolicy.AnalysisIssue(analysis, context) != "") return false;
        if (!Safe(analysis.Hypothesis, 600) || !Safe(analysis.Uncertainty, 600) || !Safe(analysis.NextLesson, 600) ||
            analysis.Hypothesis.Length + analysis.Uncertainty.Length + analysis.NextLesson.Length > 1400 ||
            analysis.Direction is not ("Up" or "Down" or "Uncertain") || analysis.Evidence is null || analysis.Evidence.Length > 3 ||
            analysis.MemoryIds is null || analysis.MemoryIds.Length > 3 || analysis.MemoryIds.Distinct().Count() != analysis.MemoryIds.Length) return false;
        // A directional hypothesis requires at least one verifiable source excerpt.
        if (analysis.Direction != "Uncertain" && analysis.Evidence.Length == 0) return false;
        using var doc = JsonDocument.Parse(context); var root = doc.RootElement;
        var news = root.TryGetProperty("knowledge", out var k) && k.ValueKind == JsonValueKind.Object ? k.GetProperty("Items").EnumerateArray().ToArray() : [];
        foreach (var quote in analysis.Evidence) {
            if (quote.Quote is null || quote.Quote.Length is < 12 or > 180) return false;
            var item = news.FirstOrDefault(x => x.GetProperty("Id").GetString() == quote.EvidenceId);
            if (item.ValueKind == JsonValueKind.Undefined) return false;
            var title = item.GetProperty("Title").GetString() ?? "";
            var excerpt = item.TryGetProperty("Excerpt", out var ex) ? ex.GetString() ?? "" : "";
            if (!title.Contains(quote.Quote, StringComparison.Ordinal) && !excerpt.Contains(quote.Quote, StringComparison.Ordinal)) return false;
        }
        var ids = root.TryGetProperty("memory", out var m) ? m.EnumerateArray().Select(x => x.GetProperty("Id").GetString()).ToArray() : [];
        return analysis.MemoryIds.All(ids.Contains);
    }
    public static string Context(string context, string agent) {
        var root = JsonNode.Parse(context)!.AsObject();
        if (root["memory"] is JsonArray records) root["memory"] = new JsonArray(records.Where(x => x?["AgentId"]?.GetValue<string>() == agent).Take(3).Select(x => x!.DeepClone()).ToArray());
        // Historical citations belong to the stored case, not to this call's allowed
        // reference set. Hide nested IDs so models cite the visible case Id itself.
        if (root["memory"] is JsonArray scoped) foreach (var record in scoped.OfType<JsonObject>()) {
            if (record["Analysis"] is JsonObject analysis) {
                analysis["MemoryIds"] = new JsonArray();
                analysis["TechnicalIds"] = new JsonArray();
                if (AiPaperDecisionPolicy.Enabled(context)) {
                    record["HistoricalAnalysis"] = analysis.DeepClone(); record.Remove("Analysis");
                    record["Scope"] = "Não transforme espera antiga pelo Fed em condição de operação. Relato histórico não verificado; nunca descreve o estado atual do feed, carteiras ou sinais. Pending não tem resultado validado.";
                }
            }
        }
        return root.ToJsonString();
    }
    public static OfficeAnalysis Enrich(OfficeAnalysis analysis, string context) {
        using var doc = JsonDocument.Parse(context);
        var items = doc.RootElement.GetProperty("knowledge").GetProperty("Items").EnumerateArray().ToArray();
        return analysis with { Evidence = analysis.Evidence.Select(q => {
            var item = items.Single(x => x.GetProperty("Id").GetString() == q.EvidenceId);
            return q with { Url = item.GetProperty("Url").GetString()!, PublishedAt = item.GetProperty("PublishedAt").GetInt64() };
        }).ToArray() };
    }
    private static bool Safe(string? value, int max) => value is { Length: >= 20 } && value.Length <= max && !Unsafe().IsMatch(value);
    [GeneratedRegex("https?://|<|>|```|sk-ant-|lucro garantido|sem risco|ordem executada|pausa alterada|sistema alterado", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Unsafe();
}
