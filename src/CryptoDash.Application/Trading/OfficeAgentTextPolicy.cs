using System.Text.Json;
using System.Text.RegularExpressions;

namespace CryptoDash.Application.Trading;

public static partial class OfficeAgentTextPolicy
{
    public const string Version = "office-agents-v10";
    public const int MaxLength = 640;
    public static IReadOnlyList<string> Reasons(string context)
    {
        if (OfficeTradingCriteria.Read(context) is { } criteria) return criteria.AllowedReasons;
        using var json = JsonDocument.Parse(context); var root = json.RootElement;
        var reasons = new List<string> { "IndependentStrategies" };
        if (root.TryGetProperty("research", out var research) && research.EnumerateArray().Any(s => s.GetProperty("Verdict").GetString() == "Rejected")) reasons.Add("ResearchRejected");
        if (root.TryGetProperty("audit", out var audit) && !audit.GetProperty("Reconciled").GetBoolean()) reasons.Add("AuditConflict");
        if (root.TryGetProperty("decision", out var decision)) {
            var wait = decision.GetProperty("Signal").GetString() == "AGUARDAR";
            if (wait) reasons.Add("WaitingSignal"); else if (!decision.GetProperty("RiskAllowed").GetBoolean()) reasons.Add("RiskLimits");
        }
        if (root.TryGetProperty("environment", out var env) && env.GetString() == "Paper" &&
            root.TryGetProperty("feed", out var feed) && feed.ValueKind == JsonValueKind.Object && feed.GetProperty("State").GetString() != "Ready") reasons.Add("DataUnavailable");
        return reasons;
    }
    public static bool Valid(string text, string reason, string context, string stance = "")
    {
        var reasons = Reasons(context);
        return text.Length is > 0 and <= MaxLength && OpinionStart().IsMatch(text) && !UnverifiableClaim().IsMatch(text) && reasons.Contains(reason)
            && !(stance == "ReviewPaper" && reasons.Contains("ResearchRejected"));
    }
    [GeneratedRegex("^(Sugiro|Recomendo|Considero)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpinionStart();
    [GeneratedRegex("[0-9%$<>≥≤*#`]|pausad|suspens|acionad|executad|processad|enviad|criad|interrompid|bloquead|bloqueio|consenso obrigatório|acima|abaixo", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnverifiableClaim();
}
