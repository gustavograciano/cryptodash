using System.Text.Json;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public record AiPaperNewsUse(string AgentId, string SourceId, string Title, string Url, long PublishedAt, string Quote, string Kind = "Official", string[]? Topics = null);
public record AiPaperMemoryUse(string AgentId, OfficeMemory Case);
public record AiPaperTechnicalUse(string AgentId, string EvidenceId, string Kind);
public record AiPaperExplanation(Guid RunId, long CreatedAt, long? CompletedAt, string RecordedState, string ReviewState,
    string Action, string RiskStance, OfficeAnalysis? FinalAnalysis, string[] FinalEvidenceIds, string[] FinalMemoryIds,
    IReadOnlyList<AiPaperNewsUse> NewsCited, IReadOnlyList<AiPaperMemoryUse> MemoriesCited,
    IReadOnlyList<OfficeNewsItem> AvailableNews, IReadOnlyList<OfficeNewsSource> Sources, string[] AuditWarnings,
    OfficeTechnicalSnapshot? Technical = null, IReadOnlyList<AiPaperTechnicalUse>? TechnicalCited = null,
    IReadOnlyList<OfficeTradeSetup>? TradeSetups = null, IReadOnlyList<OfficeCriterionUse>? CriterionReviews = null, string? CriterionReason = null)
{
    public static AiPaperExplanation From(OfficeAgentRun run) {
        if (!AiPaperDecisionPolicy.Enabled(run.ContextJson)) throw new KeyNotFoundException();
        using var doc = JsonDocument.Parse(run.ContextJson); var root = doc.RootElement;
        var knowledge = root.GetProperty("knowledge").Deserialize<OfficeKnowledgeSnapshot>()!;
        var memories = root.GetProperty("memory").Deserialize<OfficeMemory[]>() ?? [];
        var turns = OfficeAgentService.Turns(run).Where(t => t.Source == "Anthropic").ToArray();
        var final = turns.LastOrDefault(t => t.AgentId == "orion" && t.RecipientId == "bolt");
        var technical = OfficeTechnicals.Read(run.ContextJson);
        var technicalUses = turns.SelectMany(t => (t.Analysis?.TechnicalIds ?? []).Where(OfficeTechnicals.EvidenceIds(technical).Contains)
            .Select(id => new AiPaperTechnicalUse(t.AgentId, id, id == technical?.Sma?.Id ? "SMA" : "Bands"))).Distinct().ToArray();
        var newsUses = new List<AiPaperNewsUse>(); var memoryUses = new List<AiPaperMemoryUse>(); var warnings = new List<string>();
        foreach (var turn in turns) {
            if (OfficeTradingCriteria.Enabled(run.ContextJson) && turn.Analysis?.Assessment is not null && OfficeTradingCriteria.MentionsFedDependency(turn.Analysis))
                warnings.Add($"{turn.AgentId}: o texto livre sugere espera pelo Fed; essa dependência não pertence aos critérios executáveis. Consulte o motivo verificável e os gatilhos registrados.");
            var issue = AiPaperDecisionPolicy.AnalysisIssue(turn.Analysis, run.ContextJson);
            if (issue != "") warnings.Add($"{turn.AgentId}: {issue}");
            foreach (var q in turn.Analysis?.Evidence ?? []) {
                var item = knowledge.Items.SingleOrDefault(n => n.Id == q.EvidenceId);
                if (item is not null) newsUses.Add(new(turn.AgentId, item.SourceId, item.Title, item.Url, item.PublishedAt, q.Quote, item.Kind, item.Topics));
            }
            foreach (var id in turn.Analysis?.MemoryIds ?? []) {
                var item = memories.SingleOrDefault(m => m.Id.ToString() == id && m.AgentId == turn.AgentId);
                if (item is not null) memoryUses.Add(new(turn.AgentId, item));
            }
        }
        if ((final?.Analysis?.MemoryIds.Length ?? 0) == 0) warnings.Add("Orion não citou explicitamente memória na análise final. Contexto disponível não comprova uso de cada caso.");
        if (memoryUses.Any(x => x.Case.State != "Reviewed")) warnings.Add("Há memória citada sem resultado prospectivo revisado; ela não demonstra acerto nem aprendizado com lucro.");
        foreach (var source in knowledge.Sources.Where(s => s.State == "Ready" && s.AvailableItems == 0))
            warnings.Add($"{source.Name}: consulta respondeu, mas não havia itens na janela selecionada. Isso não significa indisponibilidade da fonte.");
        return new(run.Id, run.CreatedAt, run.CompletedAt, run.State, OfficeAgentService.Dto(run).State,
            final?.PaperProposal?.Action ?? "HOLD", turns.LastOrDefault(t => t.AgentId == "aegis")?.PaperProposal?.RiskStance ?? "Veto",
            final?.Analysis, final?.Analysis?.Evidence.Select(q => q.EvidenceId).Distinct().ToArray() ?? [], final?.Analysis?.MemoryIds ?? [],
            newsUses.Distinct().ToArray(), memoryUses.DistinctBy(m => (m.AgentId, m.Case.Id)).ToArray(), knowledge.Items, knowledge.Sources, warnings.Distinct().ToArray(), technical, technicalUses,
            OfficeTradingCriteria.Enabled(run.ContextJson) ? OfficeTradingCriteria.Setups(technical) : null,
            turns.Where(t => t.Analysis?.Assessment is not null).Select(t => new OfficeCriterionUse(t.AgentId, t.Analysis!.Assessment!)).ToArray(),
            OfficeTradingCriteria.DecisionReason(final?.Analysis, run.ContextJson));
    }
}
