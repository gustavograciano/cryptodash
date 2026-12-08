using System.Text.Json;
using CryptoDash.Domain.Entities;
using System.Text.RegularExpressions;

namespace CryptoDash.Application.Trading;

public static class AiPaperDecisionPolicy
{
    // Narrow checks for observable contradictions, not a certification of economic meaning.
    public static string AnalysisIssue(OfficeAnalysis? analysis, string context) {
        if (analysis is null || !Enabled(context)) return "";
        using var doc = JsonDocument.Parse(context); var root = doc.RootElement;
        var text = analysis.Hypothesis + " " + analysis.Uncertainty;
        const RegexOptions flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        if (root.TryGetProperty("feed", out var feed) && feed.ValueKind == JsonValueKind.Object && feed.GetProperty("State").GetString() == "Ready" &&
            Regex.IsMatch(text, @"\b(?:o\s+)?feed\s+(?:de mercado\s+|Binance\s+|BTCBRL\s+)?(?:est[aá]|permanece|segue)\s+(?:em recupera[cç][aã]o|desconectado|atrasado|indispon[ií]vel)", flags))
            return "A fala descreve o feed como indisponível ou em recuperação, mas o snapshot do motor estava Ready.";
        if (root.TryGetProperty("strategyDesks", out var desks) && desks.GetArrayLength() == 1 && Regex.IsMatch(text, @"\b(?:ambas as|duas) carteiras\s+(?:mant[eê]m|est[aã]o|possuem)", flags))
            return "A fala descreve duas carteiras, mas o snapshot desta conta contém uma.";
        if (OfficeTechnicals.Read(context)?.State != "Ready" && Regex.IsMatch(analysis.Hypothesis, @"\ba regra de (?:tend[eê]ncia|revers[aã]o.{0,15}m[eé]dia).{0,30}(?:permanece|mant[eé]m|est[aá])|m[eé]dia m[oó]vel r[aá]pida n[aã]o cruza", flags))
            return "A fala afirma estado técnico de outra estratégia sem indicadores calculados no mandato IA. Isso não comprova ausência de cruzamento ou sinal.";
        return "";
    }
    public static bool Enabled(string context) {
        using var doc = JsonDocument.Parse(context);
        return doc.RootElement.TryGetProperty("paperMandate", out var m) && m.ValueKind == JsonValueKind.Object &&
            m.GetProperty("policy").GetString() == AiPaperPolicy.Version && m.GetProperty("paperOnly").GetBoolean();
    }
    public static bool Valid(AiPaperProposal? proposal, string context, OfficeAnalysis? analysis, string agent, string recipient) {
        if (!Enabled(context)) return proposal is null;
        if (agent != "aegis" && !(agent == "orion" && recipient == "bolt")) return proposal is null;
        if (proposal is null || proposal.Action is not ("HOLD" or "BUY" or "SELL") || proposal.RiskStance is not ("Veto" or "AllowPaperExperiment")) return false;
        if (OfficeTradingCriteria.Read(context) is not null) {
            if (analysis?.Assessment is not { } review || !OfficeTradingCriteria.Valid(analysis, context)) return false;
            if (agent == "aegis") return proposal.Action == "HOLD" && proposal.RiskStance == (review.ReasonCode == "RiskAllowed" ? "AllowPaperExperiment" : "Veto");
            if (proposal.Action != review.Action) return false;
        }
        if (agent == "aegis") return proposal.Action == "HOLD";
        if (proposal.Action == "HOLD") return true;
        if (analysis is null || analysis.Direction != (proposal.Action == "BUY" ? "Up" : "Down") || proposal.EvidenceIds.Length is < 1 or > 3 || proposal.MemoryIds.Length is < 1 or > 3) return false;
        // Every reference must have actually been cited in the final analyst's own validated analysis.
        return proposal.EvidenceIds.All(id => analysis.Evidence.Any(e => e.EvidenceId == id)) && proposal.MemoryIds.All(analysis.MemoryIds.Contains);
    }
    public static (string Action, string Reason) Evaluate(OfficeAgentRun run, long now, OfficeKnowledgeSnapshot current, OfficeTechnicalSnapshot? currentTechnical = null) {
        if (!Enabled(run.ContextJson) || run.State != "Completed" || OfficeAgentService.NeedsReview(run)) return ("HOLD", "Reunião incompleta ou parecer recusado.");
        if (run.CompletedAt is not { } completed || now - completed is < 0 or > 180000 || now - run.CreatedAt > 600000) return ("HOLD", "Proposta vencida; sem reexecução retrospectiva.");
        using var profileDoc = JsonDocument.Parse(run.ContextJson);
        if (profileDoc.RootElement.TryGetProperty("evaluationProfile", out var profile) && profile.ValueKind == JsonValueKind.String) {
            if (profile.GetString() != OfficeMeetingSchedule.IntradayProfile) return ("HOLD", "Perfil de análise desconhecido.");
            if (OfficeMeetingSchedule.CurrentIssue(OfficeTechnicals.Read(run.ContextJson), currentTechnical, now) is { } issue) return ("HOLD", issue);
        }
        var turns = OfficeAgentService.Turns(run);
        var final = turns.LastOrDefault(t => t.AgentId == "orion" && t.RecipientId == "bolt" && t.Source == "Anthropic");
        if (final?.PaperProposal is not { } p) return ("HOLD", "Proposta ausente.");
        var scopedContext = OfficeAgentService.CallContext(run.ContextJson, "orion", "bolt", false, completed,
            turns.Where(t => t.Sequence < final.Sequence).ToArray());
        if (!Valid(p, scopedContext, final.Analysis, "orion", "bolt")) return ("HOLD", "Proposta ou vínculo com notícia e memória inválido.");
        if (!OfficeLearningPolicy.Valid(final.Analysis, scopedContext)) return ("HOLD", "Análise final sem vínculo verificável com as fontes e a memória.");
        if (p.Action == "HOLD") return ("HOLD", OfficeTradingCriteria.DecisionReason(final.Analysis, run.ContextJson) ?? final.Analysis?.Hypothesis ?? "Analista decidiu aguardar.");
        if (turns.LastOrDefault(t => t.AgentId == "aegis" && t.Source == "Anthropic")?.PaperProposal?.RiskStance != "AllowPaperExperiment") return ("HOLD", "Revisor de risco vetou o experimento nesta reunião.");
        using var doc = JsonDocument.Parse(run.ContextJson);
        var news = doc.RootElement.GetProperty("knowledge").Deserialize<OfficeKnowledgeSnapshot>()!;
        if (p.EvidenceIds.Any(id => !news.Items.Any(x => x.Id == id && x.PublishedAt <= run.CreatedAt && x.ExpiresAt > now && x.FetchedAt + 600000 >= now) ||
            !current.Items.Any(x => x.Id == id && x.ExpiresAt > now && x.FetchedAt + 600000 >= now))) return ("HOLD", "Notícia citada indisponível, futura ou vencida.");
        var memories = doc.RootElement.GetProperty("memory").Deserialize<OfficeMemory[]>() ?? [];
        if (p.MemoryIds.Any(id => !memories.Any(m => m.Id.ToString() == id && m.AgentId == "orion" && m.CreatedAt < run.CreatedAt))) return ("HOLD", "Memória anterior do analista não encontrada.");
        return (p.Action, OfficeTradingCriteria.DecisionReason(final.Analysis, run.ContextJson) ?? final.Analysis!.Hypothesis);
    }
}
