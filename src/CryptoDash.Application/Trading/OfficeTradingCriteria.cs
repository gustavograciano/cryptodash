using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CryptoDash.Application.Trading;

public record OfficeCriterionAssessment(string Action, string NewsEffect, string MemoryEffect, string ReasonCode);
public record OfficeTradeSetup(string AgentId, string CandidateAction, string ReasonCode, string BuyWhen, string SellWhen,
    string Invalidation, string? TechnicalId);
public record OfficeCriterionContext(string Role, string CandidateAction, string? BaseReason, string[] NewsIds,
    string[] MemoryIds, string[] AdverseMemoryIds, string[] AllowedReasons, IReadOnlyList<OfficeTradeSetup> Setups);
public record OfficeCriterionUse(string AgentId, OfficeCriterionAssessment Assessment);
public record OfficeCriterionOutcome(string Action, string Direction, string NewsEffect, string MemoryEffect, string ReasonCode);

// Versioned engineering hypotheses for the paper experiment, not validated financial strategies.
public static class OfficeTradingCriteria
{
    public const string Version = "paper-criteria-v1";
    public static bool Enabled(string context) {
        using var doc = JsonDocument.Parse(context);
        return doc.RootElement.TryGetProperty("criteriaProtocol", out var p) && p.GetString() == Version && AiPaperDecisionPolicy.Enabled(context);
    }
    public static OfficeCriterionContext? Read(string context) {
        if (!Enabled(context)) return null;
        using var doc = JsonDocument.Parse(context);
        return doc.RootElement.TryGetProperty("tradeCriteria", out var c) && c.ValueKind == JsonValueKind.Object ? c.Deserialize<OfficeCriterionContext>() : null;
    }
    public static IReadOnlyList<OfficeTradeSetup> Setups(OfficeTechnicalSnapshot? technical) {
        var sma = technical?.State == "Ready" ? technical.Sma : null;
        var bands = technical?.State == "Ready" ? technical.Bands : null;
        return [new("nova", sma?.Cross == "CrossedAbove" ? "BUY" : sma?.Cross == "CrossedBelow" ? "SELL" : "HOLD",
                sma is null ? "TechnicalUnavailable" : sma.Cross == "None" ? "NoTechnicalTrigger" : "TechnicalTrigger",
                $"Novo cruzamento no fechamento de {technical?.Interval ?? "1h"}: SMA rápida anterior menor ou igual à lenta, e rápida atual maior que a lenta.",
                $"Novo cruzamento no fechamento de {technical?.Interval ?? "1h"}: SMA rápida anterior maior ou igual à lenta, e rápida atual menor que a lenta.",
                "O cruzamento pertence ao fechamento registrado; um novo fechamento sem esse gatilho exige nova avaliação.", sma?.Id),
            new("lyra", technical?.Close is { } close && bands is not null ? close <= bands.Lower ? "BUY" : close >= bands.Upper ? "SELL" : "HOLD" : "HOLD",
                bands is null ? "TechnicalUnavailable" : bands.Position == "Inside" ? "NoTechnicalTrigger" : "TechnicalTrigger",
                $"Fechamento de {technical?.Interval ?? "1h"} na banda inferior ou abaixo dela; avaliar compra de reversão, sem presumir recuperação.",
                $"Fechamento de {technical?.Interval ?? "1h"} na banda superior ou acima dela; avaliar venda apenas do BTC livre.",
                "Fechamento dentro das bandas remove o gatilho; movimento adverso ou evidência contrária exige reavaliação.", bands?.Id)];
    }
    public static string Context(string context, string agent, string recipient, IReadOnlyList<OfficeAgentTurn> priorTurns, long now) {
        if (!Enabled(context) || !(agent is "nova" or "lyra" or "aegis" || agent == "orion" && recipient == "bolt")) return context;
        var root = JsonNode.Parse(context)!.AsObject(); var technical = OfficeTechnicals.Read(context); var selectedAgent = ParallelPaperPolicy.AgentIn(context); var setups = Setups(technical).Where(s => selectedAgent is null || s.AgentId == selectedAgent).ToArray();
        var own = setups.SingleOrDefault(s => s.AgentId == agent);
        // Only accepted, explicitly assessed advice from this meeting can support the coordinator.
        var peers = priorTurns.Where(t => t.Source == "Anthropic" && t.AgentId is "nova" or "lyra").Where(t => selectedAgent is null || t.AgentId == selectedAgent)
            .GroupBy(t => t.AgentId).Select(g => g.Last()).Select(t => t.Analysis?.Assessment?.Action)
            .Where(a => a is "BUY" or "SELL").Distinct().ToArray();
        var candidate = own?.CandidateAction ?? (peers.Length == 1 ? peers[0]! : "HOLD");
        var initialReason = own is not null ? own.CandidateAction == "HOLD" ? own.ReasonCode : null
            : peers.Length > 1 ? "ConflictingSetups" : peers.Length == 0 ? "NoEligibleSetup" : null;
        var items = root["knowledge"]?["Items"]?.Deserialize<OfficeNewsItem[]>() ?? [];
        var news = items.Where(i => i.PublishedAt <= now && i.ExpiresAt > now && i.FetchedAt + 600000 >= now &&
            ((i.Topics ?? []).Contains("Bitcoin") || Regex.IsMatch(i.Title + " " + i.Excerpt, @"\b(bitcoin|btc|satoshi|lightning)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))).Select(i => i.Id).ToArray();
        var walletId = root["wallet"]?["walletId"]?.GetValue<string>();
        var records = (root["memory"] as JsonArray ?? []).OfType<JsonObject>().Where(m =>
            m["AgentId"]?.GetValue<string>() == agent && m["WalletId"]?.GetValue<string>() == walletId &&
            m["Symbol"]?.GetValue<string>() == "BTCBRL" && m["Environment"]?.GetValue<string>() == "Paper" &&
            m["StrategyVersion"]?.GetValue<string>() == AiPaperPolicy.Version && m["CreatedAt"]!.GetValue<long>() < root["observedAt"]!.GetValue<long>()).ToArray();
        var memories = records.Select(m => m["Id"]!.GetValue<string>()).ToArray();
        var adverse = records.Where(m => m["State"]?.GetValue<string>() == "Reviewed" && m["DirectionMatched"]?.GetValue<bool>() == false)
            .Select(m => m["Id"]!.GetValue<string>()).ToArray();
        if (own is null && initialReason is null && (root["wallet"]?["Paused"]?.GetValue<bool>() == true ||
            root["audit"]?["Reconciled"]?.GetValue<bool>() == false || root["feed"]?["State"]?.GetValue<string>() != "Ready")) initialReason = "OperationalRisk";
        if (agent == "orion" && initialReason is null && priorTurns.LastOrDefault(t => t.AgentId == "aegis" && t.Source == "Anthropic")?.PaperProposal?.RiskStance != "AllowPaperExperiment") initialReason = "RiskVeto";
        if (initialReason is null && news.Length == 0) initialReason = "NoRelevantNews";
        if (initialReason is null && memories.Length == 0) initialReason = "MemoryUnavailable";
        var reasons = initialReason is not null ? new[] { initialReason } : new[] { agent == "aegis" ? "RiskAllowed" : "CriteriaMet", "NewsConflict" }
            .Concat(adverse.Length > 0 ? ["AdverseReviewedMemory"] : Array.Empty<string>()).ToArray();
        root["tradeCriteria"] = JsonSerializer.SerializeToNode(new OfficeCriterionContext(agent, candidate, initialReason, news, memories, adverse, reasons, setups));
        return root.ToJsonString();
    }
    public static bool Valid(OfficeAnalysis analysis, string context) {
        var c = Read(context); if (c is null) return analysis.Assessment is null;
        if (analysis.Assessment is not { } a || analysis.Evidence is null || analysis.MemoryIds is null ||
            !c.AllowedReasons.Contains(a.ReasonCode) || a.NewsEffect is not ("Supports" or "Neutral" or "Conflicts" or "Unavailable") ||
            a.MemoryEffect is not ("Considered" or "AdverseReviewed" or "Unavailable")) return false;
        if (c.NewsIds.Length == 0 ? a.NewsEffect != "Unavailable" || analysis.Evidence.Length != 0
            : a.NewsEffect == "Unavailable" || analysis.Evidence.Length == 0 || analysis.Evidence.Any(q => !c.NewsIds.Contains(q.EvidenceId))) return false;
        if (c.MemoryIds.Length == 0 ? a.MemoryEffect != "Unavailable" || analysis.MemoryIds.Length != 0
            : a.MemoryEffect == "Unavailable" || analysis.MemoryIds.Length == 0 || analysis.MemoryIds.Any(id => !c.MemoryIds.Contains(id))) return false;
        if (a.MemoryEffect == "AdverseReviewed" && !analysis.MemoryIds.Any(c.AdverseMemoryIds.Contains)) return false;
        var outcome = Outcome(c, a.NewsEffect, a.MemoryEffect);
        var reason = outcome.ReasonCode;
        if (a.ReasonCode != reason || a.Action != outcome.Action || analysis.Direction != outcome.Direction) return false;
        if (OfficeTechnicals.Read(context)?.State == "Ready" && (analysis.TechnicalIds?.Length ?? 0) == 0) return false;
        // Missing Fed statements are not contradictory evidence about Bitcoin.
        if (reason == "NewsConflict" && Regex.IsMatch(analysis.Hypothesis + " " + analysis.Uncertainty,
            @"\b(?:aguardar|esperar|faltam?|aus[eê]ncia|enquanto)\b.{0,70}\b(?:Fed|juros)\b|\bFed\b.{0,35}n[aã]o.{0,30}pronunci",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return false;
        return true;
    }
    private static OfficeCriterionOutcome Outcome(OfficeCriterionContext c, string news, string memory) {
        var reason = c.BaseReason ?? (news == "Conflicts" ? "NewsConflict" : memory == "AdverseReviewed" ? "AdverseReviewedMemory" : c.Role == "aegis" ? "RiskAllowed" : "CriteriaMet");
        var action = reason == "CriteriaMet" ? c.CandidateAction : "HOLD";
        return new(action, action == "BUY" ? "Up" : action == "SELL" ? "Down" : "Uncertain", news, memory, reason);
    }
    public static IReadOnlyList<OfficeCriterionOutcome> Outcomes(OfficeCriterionContext c) {
        var news = c.NewsIds.Length == 0 ? new[] { "Unavailable" } : new[] { "Supports", "Neutral", "Conflicts" };
        var memory = c.MemoryIds.Length == 0 ? new[] { "Unavailable" } : c.AdverseMemoryIds.Length == 0 ? new[] { "Considered" } : new[] { "Considered", "AdverseReviewed" };
        return news.SelectMany(n => memory.Select(m => Outcome(c, n, m))).Where(o => c.AllowedReasons.Contains(o.ReasonCode)).ToArray();
    }
    public static bool ValidMessage(OfficeAnalysis? analysis, string reason, string context) => Read(context) is null || analysis?.Assessment?.ReasonCode == reason;
    public static string Reason(string code) => code switch {
        "NoTechnicalTrigger" => "Sem gatilho técnico no fechamento registrado.",
        "TechnicalUnavailable" => "Indicadores indisponíveis, atrasados ou janela inválida.",
        "NoEligibleSetup" => "Nenhum parecer especializado liberou uma proposta elegível nesta reunião; consulte os critérios e as avaliações individuais.",
        "ConflictingSetups" => "Os pareceres especializados propõem ações opostas na mesma carteira.",
        "OperationalRisk" => "Estado operacional, feed ou conciliação exige revisão.",
        "RiskVeto" => "Aegis não permitiu a proposta nesta reunião.",
        "NoRelevantNews" => "Não há notícia pertinente de Bitcoin disponível para citação.",
        "MemoryUnavailable" => "Não há caso próprio anterior disponível para esta proposta.",
        "NewsConflict" => "A notícia citada foi avaliada como contrária à proposta técnica.",
        "AdverseReviewedMemory" => "O caso próprio citado tem resultado direcional revisado incompatível.",
        "CriteriaMet" => "Gatilho especializado, notícia compatível ou neutra e memória própria citada conferidos; revisão de risco e limites do motor continuam obrigatórios.",
        "RiskAllowed" => "Aegis permite o experimento paper, sujeito à validação financeira do motor.",
        _ => "Critério sem classificação conhecida."
    };
    public static string? DecisionReason(OfficeAnalysis? analysis, string context) => Enabled(context) && analysis?.Assessment is { } a ? Reason(a.ReasonCode) : null;
    public static bool MentionsFedDependency(OfficeAnalysis analysis) => Regex.IsMatch(analysis.Hypothesis + " " + analysis.Uncertainty + " " + analysis.NextLesson,
        @"\b(?:aguardar|esperar|faltam?|aus[eê]ncia|enquanto|at[eé])\b.{0,80}\b(?:Fed|juros)\b|\bFed\b.{0,35}n[aã]o.{0,30}pronunci",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
