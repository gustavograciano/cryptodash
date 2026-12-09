namespace CryptoDash.Application.Trading;

public record OfficeAutoEvaluation(string State, string Reason, string Interval, long? CloseTime, long? NextCheckAt = null,
    string? AttemptState = null, Guid? RunId = null);

// Pure admission policy. Runs, including failed ones, are the durable attempt journal.
public static class OfficeMeetingSchedule
{
    public const string IntradayProfile = "intraday-15m-v1";
    public static OfficeAutoEvaluation Assess(OfficeTechnicalSnapshot? technical, IReadOnlyList<OfficeAgentRunDto> runs,
        long now, int cooldownSeconds, string crewState, bool operational, bool ended, string? strategyAgent = null)
    {
        OfficeAutoEvaluation State(string state, string reason, long? next = null) => new(state, reason, technical?.Interval ?? "", technical?.LastCloseTime, next);
        if (ended) return State("Ended", "Período do experimento encerrado; sem novas reuniões.");
        if (crewState != "Ready") return State(crewState, "Chamadas suspensas pela configuração ou pelo orçamento global.");
        if (!operational) return State("OperationalHold", "Pausa, feed ou conciliação impedem nova avaliação operacional.");
        if (technical?.State != "Ready" || technical.LastCloseTime is not { } close || OfficeTechnicals.Period(technical.Interval) == 0 ||
            close != now / OfficeTechnicals.Period(technical.Interval) * OfficeTechnicals.Period(technical.Interval) - 1)
            return State("WaitingData", "Aguardando o fechamento mais recente, completo e consecutivo; sem substituir por candles antigos.");
        if (runs.Any(r => r.State is "Queued" or "Running")) return State("InProgress", "Já existe uma reunião em andamento; sem chamadas concorrentes.");
        if (runs.FirstOrDefault(r => r.Technical is { } t && t.DatasetId == technical.DatasetId && t.LastCloseTime == close && t.ParameterVersion == technical.ParameterVersion) is { } attempted)
            return State("AlreadyEvaluated", attempted.State == "Completed"
                ? "Este fechamento já teve uma tentativa. Notícias e reinício não repetem a reunião paga."
                : "A tentativa deste fechamento não concluiu uma decisão validada. Não será repetida no mesmo candle; consulte o parecer recusado ou o bloqueio na reunião.")
                with { AttemptState = attempted.State, RunId = attempted.Id };
        if (!OfficeTradingCriteria.Setups(technical).Where(s => strategyAgent is null || s.AgentId == strategyAgent).Any(s => s.CandidateAction is "BUY" or "SELL"))
            return State("NoTrigger", "Sem gatilho de compra ou venda neste fechamento; monitoramento continua sem consumir IA.");
        var last = runs.Count == 0 ? (long?)null : runs.Max(r => r.CreatedAt);
        if (last is { } at && now - at < cooldownSeconds * 1000L)
            return State("Cooldown", "Intervalo mínimo entre reuniões; o gatilho será reavaliado se ainda estiver atual.", at + cooldownSeconds * 1000L);
        return State("Eligible", "Novo gatilho técnico: avaliação automática elegível, sujeita a notícias, memória, orçamento e risco.");
    }

    // Stable across news refreshes, model revisions and process restarts for this bar.
    public static string BarKey(OfficeTechnicalSnapshot technical) => $"{technical.DatasetId}/{technical.LastCloseTime}/{technical.ParameterVersion}";
    public static string? CurrentIssue(OfficeTechnicalSnapshot? recorded, OfficeTechnicalSnapshot? current, long now) {
        if (recorded is null || current is null || current.State != "Ready" || recorded.Id != current.Id ||
            recorded.LastCloseTime is not { } close || OfficeTechnicals.Period(recorded.Interval) is not (> 0) ||
            close != now / OfficeTechnicals.Period(recorded.Interval) * OfficeTechnicals.Period(recorded.Interval) - 1)
            return "Gatilho técnico mudou, venceu ou ficou indisponível durante a reunião; sem aplicar uma proposta antiga.";
        return null;
    }
}
