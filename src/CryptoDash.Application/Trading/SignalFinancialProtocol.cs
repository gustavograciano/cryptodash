using System.Text.Json;
using System.Text.Json.Nodes;

namespace CryptoDash.Application.Trading;

// v2 accepts interpretations, not duplicated model-generated execution fields.
public static class SignalFinancialProtocol
{
    public const string Version = "signal-financial-v2";
    public const string Experiment = "nova-lyra-split-v2";
    public static bool Enabled(string context) => JsonNode.Parse(context)?["decisionProtocol"]?.GetValue<string>() == Version;
    public static bool IsV2(string? key) => key is "nova-lyra-split-v2:nova" or "nova-lyra-split-v2:lyra";

    public static JsonObject Schema(JsonObject legacyAnalysis, OfficeCriterionContext criteria) {
        var analysis = legacyAnalysis.DeepClone().AsObject();
        foreach (var field in new[] { "direction", "assessment" }) {
            analysis["properties"]!.AsObject().Remove(field);
            var item = analysis["required"]!.AsArray().FirstOrDefault(x => x?.GetValue<string>() == field);
            if (item is not null) analysis["required"]!.AsArray().Remove(item);
        }
        var outcomes = OfficeTradingCriteria.Outcomes(criteria);
        return new JsonObject {
            ["type"] = "object", ["additionalProperties"] = false,
            ["properties"] = new JsonObject {
                ["analysis"] = analysis,
                ["news_effect"] = JsonSerializer.SerializeToNode(new { type = "string", @enum = outcomes.Select(x => x.NewsEffect).Distinct().ToArray() }),
                ["memory_effect"] = JsonSerializer.SerializeToNode(new { type = "string", @enum = outcomes.Select(x => x.MemoryEffect).Distinct().ToArray() })
            },
            ["required"] = new JsonArray("analysis", "news_effect", "memory_effect")
        };
    }

    public static (OfficeAnalysis Analysis, AiPaperProposal? Proposal)? Interpret(JsonElement decision, string context, string agent, string recipient) {
        if (!Enabled(context) || OfficeTradingCriteria.Read(context) is not { } criteria || criteria.Role != agent) return null;
        try {
            // Do not silently repair a rejected v1 action/proposal, or accept undeclared executable fields.
            if (decision.ValueKind != JsonValueKind.Object || decision.EnumerateObject().Count() != 3 ||
                decision.EnumerateObject().Any(p => p.Name is not ("analysis" or "news_effect" or "memory_effect"))) return null;
            var input = decision.GetProperty("analysis");
            if (input.ValueKind != JsonValueKind.Object || input.EnumerateObject().Select(p => p.Name).Distinct().Count() != input.EnumerateObject().Count() ||
                input.EnumerateObject().Any(p => p.Name is not ("hypothesis" or "uncertainty" or "next_lesson" or "evidence" or "memory_ids" or "technical_ids"))) return null;
            var news = decision.GetProperty("news_effect").GetString(); var memory = decision.GetProperty("memory_effect").GetString();
            var outcome = OfficeTradingCriteria.Outcomes(criteria).SingleOrDefault(o => o.NewsEffect == news && o.MemoryEffect == memory);
            if (outcome is null) return null;
            var derived = JsonNode.Parse(input.GetRawText())!.AsObject();
            derived["direction"] = outcome.Direction;
            derived["assessment"] = JsonSerializer.SerializeToNode(new { action = outcome.Action, news_effect = news, memory_effect = memory, reason_code = outcome.ReasonCode });
            using var parsed = JsonDocument.Parse(derived.ToJsonString());
            var analysis = OfficeLearningPolicy.Parse(parsed.RootElement);
            if (!OfficeLearningPolicy.Valid(analysis, context)) return null;
            AiPaperProposal? proposal = agent == "aegis" || agent == "orion" && recipient == "bolt"
                ? new(outcome.Action, analysis!.Evidence.Select(e => e.EvidenceId).Distinct().ToArray(), analysis.MemoryIds,
                    agent == "aegis" && outcome.ReasonCode == "RiskAllowed" ? "AllowPaperExperiment" : "Veto") : null;
            if (!AiPaperDecisionPolicy.Valid(proposal, context, analysis, agent, recipient)) return null;
            return (analysis!, proposal);
        } catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { return null; }
    }
}
