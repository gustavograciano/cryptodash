using System.Text.Json;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public static class AiPaperDecisionPolicy
{
    public static bool Enabled(string context) {
        using var doc = JsonDocument.Parse(context);
        return doc.RootElement.TryGetProperty("paperMandate", out var m) && m.ValueKind == JsonValueKind.Object &&
            m.GetProperty("policy").GetString() == AiPaperPolicy.Version && m.GetProperty("paperOnly").GetBoolean();
    }
    public static bool Valid(AiPaperProposal? proposal, string context, OfficeAnalysis? analysis, string agent, string recipient) {
        if (!Enabled(context)) return proposal is null;
        if (agent != "aegis" && !(agent == "orion" && recipient == "bolt")) return proposal is null;
        if (proposal is null || proposal.Action is not ("HOLD" or "BUY" or "SELL") || proposal.RiskStance is not ("Veto" or "AllowPaperExperiment")) return false;
        if (agent == "aegis") return proposal.Action == "HOLD";
        if (proposal.Action == "HOLD") return true;
        if (analysis is null || analysis.Direction != (proposal.Action == "BUY" ? "Up" : "Down") || proposal.EvidenceIds.Length is < 1 or > 3 || proposal.MemoryIds.Length is < 1 or > 3) return false;
        // Every reference must have actually been cited in the final analyst's own validated analysis.
        return proposal.EvidenceIds.All(id => analysis.Evidence.Any(e => e.EvidenceId == id)) && proposal.MemoryIds.All(analysis.MemoryIds.Contains);
    }
    public static (string Action, string Reason) Evaluate(OfficeAgentRun run, long now, OfficeKnowledgeSnapshot current) {
        if (!Enabled(run.ContextJson) || run.State != "Completed" || OfficeAgentService.NeedsReview(run)) return ("HOLD", "Reunião incompleta ou parecer recusado.");
        if (run.CompletedAt is not { } completed || now - completed is < 0 or > 180000 || now - run.CreatedAt > 600000) return ("HOLD", "Proposta vencida; sem reexecução retrospectiva.");
        var turns = OfficeAgentService.Turns(run);
        var final = turns.LastOrDefault(t => t.AgentId == "orion" && t.RecipientId == "bolt" && t.Source == "Anthropic");
        if (final?.PaperProposal is not { } p || !Valid(p, run.ContextJson, final.Analysis, "orion", "bolt")) return ("HOLD", "Proposta ou vínculo com notícia e memória inválido.");
        var scopedContext = OfficeLearningPolicy.Context(OfficeSpecialists.ForCall(run.ContextJson, "orion", false, completed), "orion");
        if (!OfficeLearningPolicy.Valid(final.Analysis, scopedContext)) return ("HOLD", "Análise final sem vínculo verificável com as fontes e a memória.");
        if (p.Action == "HOLD") return ("HOLD", final.Analysis?.Hypothesis ?? "Analista decidiu aguardar.");
        if (turns.LastOrDefault(t => t.AgentId == "aegis" && t.Source == "Anthropic")?.PaperProposal?.RiskStance != "AllowPaperExperiment") return ("HOLD", "Revisor de risco vetou o experimento nesta reunião.");
        using var doc = JsonDocument.Parse(run.ContextJson);
        var news = doc.RootElement.GetProperty("knowledge").Deserialize<OfficeKnowledgeSnapshot>()!;
        if (p.EvidenceIds.Any(id => !news.Items.Any(x => x.Id == id && x.PublishedAt <= run.CreatedAt && x.ExpiresAt > now && x.FetchedAt + 600000 >= now) ||
            !current.Items.Any(x => x.Id == id && x.ExpiresAt > now && x.FetchedAt + 600000 >= now))) return ("HOLD", "Notícia citada indisponível, futura ou vencida.");
        var memories = doc.RootElement.GetProperty("memory").Deserialize<OfficeMemory[]>() ?? [];
        if (p.MemoryIds.Any(id => !memories.Any(m => m.Id.ToString() == id && m.AgentId == "orion" && m.CreatedAt < run.CreatedAt))) return ("HOLD", "Memória anterior do analista não encontrada.");
        return (p.Action, final.Analysis!.Hypothesis);
    }
}
