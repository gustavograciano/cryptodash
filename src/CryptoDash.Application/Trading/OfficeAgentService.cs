using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoDash.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace CryptoDash.Application.Trading;

public sealed partial class OfficeAgentService(IOfficeAgentStore store, IOfficeAgentModel model, OfficeAgentOptions options,
    TradingService trading, IResearchStudy research, OfficeAgentClock clock, ILogger<OfficeAgentService>? logger = null, IOfficeKnowledge? knowledge = null, IOfficeLearning? learning = null, IAiPaperMandateReader? mandates = null, AiPaperOptions? paperOptions = null, IOfficeIntradayFeed? intraday = null, IAiPaperFreezeGate? frozenGate = null)
{
    public static IReadOnlyList<(string Id, string Name, string Role, int Floor, string Color, bool Ai)> Roster { get; } = new[] {
        ("atlas", "Atlas", "Central de dados", 2, "#54bad1", false), ("sigma", "Sigma", "Pesquisa quantitativa", 3, "#ae89d0", false),
        ("orion", "Orion", "Analista-chefe", 4, "#e9bc61", true), ("iris", "Íris", "Saúde do mercado", 5, "#65b7a8", false),
        ("macro", "Ceres", "Macroeconomia · Fed", 5, "#c7a665", true), ("nomos", "Nomos", "Regulação · SEC", 5, "#87b5cf", true),
        ("bit", "Satoshi", "Protocolo · Bitcoin Core", 3, "#daaa6e", true), ("relay", "Relay", "Infraestrutura · Coinbase", 13, "#9abcb6", true),
        ("vault", "Vault", "Tesouraria", 6, "#c6b99a", false), ("echo", "Echo", "Reprodução histórica", 7, "#899bb6", false),
        ("vera", "Vera", "Auditoria do razão", 8, "#b9c7d2", false), ("bolt", "Bolt", "Execução virtual", 9, "#e3a35c", false),
        ("aegis", "Aegis", "Revisor de risco", 10, "#e58487", true), ("lyra", "Lyra", "Reversão à média", 11, "#c184b4", true),
        ("nova", "Nova", "Tendência", 12, "#6398d7", true), ("pulse", "Pulse", "Mercado público / paper", 13, "#7ebf92", false),
        ("vega", "Vega", "Binance Testnet", 14, "#d8c274", false), ("athena", "Athena", "Mandato e orçamento", 15, "#bab6d7", false)
    };
    public static IReadOnlyList<OfficeAgentTurn> Turns(OfficeAgentRun run) => JsonSerializer.Deserialize<List<OfficeAgentTurn>>(run.TurnsJson) ?? new();
    public static string CallContext(string context, string agent, string recipient, bool canAsk, long now,
        IReadOnlyList<OfficeAgentTurn> turns, IEnumerable<string>? consulted = null) {
        var scoped = OfficeSpecialists.ForCall(context, agent, canAsk, now, consulted);
        if (OfficeLearningPolicy.Enabled(scoped)) scoped = OfficeLearningPolicy.Context(scoped, agent);
        return OfficeTradingCriteria.Context(scoped, agent, recipient, turns, now);
    }
    public static bool NeedsReview(OfficeAgentRun run) {
        if (OfficeSpecialists.LegacyUnverified(run.ContextJson)) return true;
        var turns = Turns(run);
        foreach (var turn in turns) {
            if (turn.Source == "AnthropicRejected") return true;
            if (turn.Source != "Anthropic") continue;
            var criteria = OfficeTradingCriteria.Enabled(run.ContextJson);
            var context = criteria ? CallContext(run.ContextJson, turn.AgentId, turn.RecipientId, false, turn.CreatedAt,
                turns.Where(t => t.Sequence < turn.Sequence).ToArray()) : run.ContextJson;
            if (AiPaperDecisionPolicy.AnalysisIssue(turn.Analysis, context) != "" || !OfficeAgentTextPolicy.Valid(turn.Text, turn.ReasonCode, context, turn.Stance) ||
                OfficeSpecialists.IsNew(context) && !OfficeSpecialists.ValidRecommendation(turn.AgentId, turn.Text, context) || criteria &&
                (!OfficeLearningPolicy.Valid(turn.Analysis, context) || !OfficeTradingCriteria.ValidMessage(turn.Analysis, turn.ReasonCode, context))) return true;
        }
        return false;
    }
    public static OfficeAgentRunDto Dto(OfficeAgentRun run) {
        using var doc = JsonDocument.Parse(run.ContextJson);
        var news = doc.RootElement.TryGetProperty("knowledge", out var k) && k.ValueKind == JsonValueKind.Object ? k.Deserialize<OfficeKnowledgeSnapshot>() : null;
        return new(run.Id, run.WalletId, run.CorrelationId, run.State is "Queued" or "Running" ? run.State : NeedsReview(run) ? "NeedsReview" : run.State,
            run.ActiveAgentId, run.CreatedAt, run.CompletedAt, run.ExecutionGate, Turns(run), news, OfficeTechnicals.Read(run.ContextJson),
            OfficeTradingCriteria.Enabled(run.ContextJson) ? OfficeTradingCriteria.Setups(OfficeTechnicals.Read(run.ContextJson)) : null);
    }
    public async Task<OfficeCrewSnapshot> GetAsync(int userId, Guid? walletId, CancellationToken ct)
    {
        var wallets = await trading.ListAsync(userId, ct);
        var selected = walletId is { } id ? wallets.SingleOrDefault(w => w.WalletId == id) ?? throw new KeyNotFoundException() : wallets.FirstOrDefault(w => w.Environment == "Paper") ?? wallets.FirstOrDefault();
        var detail = selected is null ? null : await trading.GetAsync(userId, selected.WalletId, ct);
        var runs = await store.RunsAsync(userId, selected?.WalletId, ct); var day = OfficeAgentPolicy.Day(clock.Now);
        var own = userId == options.OwnerUserId; var budget = own ? await store.BudgetAsync(day, ct) : new OfficeAgentBudget();
        var calls = await store.CallsAsync(userId, day, ct); var remaining = Math.Max(0, OfficeAgentPolicy.Limit(options) - budget.SpentMicros - budget.ReservedMicros);
        var state = !own ? "NotAuthorized" : !options.Enabled ? "Disabled" : !options.CredentialsPresent ? "MissingCredentials" : options.DailyBudgetUsd <= 0 ? "BudgetNotConfigured" : budget.Halted ? "BudgetReview" : remaining < OfficeAgentPolicy.MaxCallMicros ? "BudgetExhausted" : "Ready";
        var reason = state switch {
            "Disabled" => "Agentes Anthropic desativados no backend.", "MissingCredentials" => "Configure a chave Anthropic no ambiente privado do backend.",
            "BudgetNotConfigured" => "Defina o teto diário antes de ativar chamadas.", "BudgetReview" => "Envelope de uso divergente; chamadas bloqueadas para revisão.",
            "BudgetExhausted" => "Saldo insuficiente para reservar o custo máximo de outra chamada; chamadas suspensas.",
            "NotAuthorized" => "Os agentes desta instalação pertencem a outro usuário.", _ => "Anthropic configurada; coordenação consultiva com risco e execução separados." };
        var active = runs.FirstOrDefault(r => r.State is "Queued" or "Running");
        var hourly = detail?.Summary.StrategyVersion == AiPaperPolicy.Version ? OfficeTechnicals.Compute(detail.Dataset, detail.Parameters, detail.ParameterVersion, clock.Now) : null;
        var technical = detail is null || hourly is null ? null : await TechnicalAsync(detail, ct);
        var mandate = selected is null || mandates is null ? null : await mandates.FindAsync(userId, selected.WalletId, ct);
        var freezeIssue = detail is null || frozenGate is null ? null : await frozenGate.IssueAsync(userId, detail.Summary.WalletId, detail.ParameterVersion, ct);
        if (freezeIssue is not null) { state = "RulesChanged"; reason = freezeIssue; }
        var schedule = technical is null ? null : OfficeMeetingSchedule.Assess(technical, runs.Select(Dto).ToArray(), clock.Now,
            paperOptions?.TriggerCooldownSeconds ?? 120, state, detail is not null && !detail.Summary.Paused && detail.Reconciled && detail.Summary.FeedState == "Ready",
            mandate is not null && clock.Now >= mandate.EndsAt, ParallelPaperPolicy.AgentFor(mandate));
        return new(state, reason, options.Enabled && own, own && options.CredentialsPresent, OfficeAgentPolicy.Model,
            own ? options.DailyBudgetUsd : 0, budget.SpentMicros / 1000000m, budget.ReservedMicros / 1000000m, own ? remaining / 1000000m : 0,
            calls.Count(c => c.State != "Reserved"), clock.Now, Robots(wallets, detail, runs, calls, state, active, await trading.OfficeDesksAsync(userId, ct), technical), runs.Select(Dto).ToList(),
            knowledge is null ? OfficeKnowledgeSnapshot.Empty(clock.Now) : await knowledge.GetAsync(ct),
            technical, technical is not null ? OfficeTradingCriteria.Setups(technical).Where(x => ParallelPaperPolicy.AgentFor(mandate) is not { } strategy || x.AgentId == strategy).ToArray() : null,
            paperOptions?.IntradayEnabled == true ? hourly : null, schedule);
    }
    private async Task<OfficeTechnicalSnapshot> TechnicalAsync(TradingDetailDto detail, CancellationToken ct) {
        if (paperOptions?.IntradayEnabled != true) return OfficeTechnicals.Compute(detail.Dataset, detail.Parameters, detail.ParameterVersion, clock.Now);
        var data = intraday is null ? new DatasetDto(OfficeTechnicals.IntradayDatasetId, "Binance Spot", "BTCBRL", "15m", "BTC", "BRL", "BTC", "", "", 0, [])
            : await intraday.GetAsync(ct);
        return OfficeTechnicals.Compute(data, detail.Parameters, detail.ParameterVersion, clock.Now);
    }
    public async Task<OfficeAgentRunDto> RequestAsync(int userId, Guid walletId, CancellationToken ct)
    {
        // Ownership is checked before configuration or budget can be revealed.
        var detail = await trading.GetAsync(userId, walletId, ct);
        if (userId != options.OwnerUserId) throw new KeyNotFoundException();
        var snapshot = await GetAsync(userId, walletId, ct);
        if (snapshot.State != "Ready") throw new TradingValidationException(snapshot.Reason);
        var decision = detail.Decisions.LastOrDefault() ?? throw new TradingValidationException("Aguarde a primeira decisão da carteira.");
        var desks = new List<object>();
        foreach (var wallet in (await trading.ListAsync(userId, ct)).Where(w => w.AccountId == detail.Summary.AccountId).Take(4)) {
            var desk = wallet.WalletId == walletId ? detail : await trading.GetAsync(userId, wallet.WalletId, ct);
            var last = desk.Decisions.LastOrDefault();
            desks.Add(new { wallet.WalletId, wallet.StrategyVersion, wallet.Environment, wallet.Equity, wallet.RealizedPnl, wallet.Fees, wallet.Paused,
                desk.ParameterVersion, desk.Parameters,
                decision = last is null ? null : new { last.Signal, last.Fast, last.Slow, last.Reason, last.RiskAllowed, last.RiskReason, last.CloseTime } });
        }
        var mandate = mandates is null ? null : await mandates.FindAsync(userId, walletId, ct);
        if (mandate is not null && (detail.Summary.Paused || clock.Now >= mandate.EndsAt)) throw new TradingValidationException("Experimento pausado ou dia encerrado.");
        var newsSnapshot = snapshot.Knowledge is null ? null : snapshot.Knowledge with { Items = OfficeCryptoNews.Snapshot(snapshot.Knowledge.Items, clock.Now) };
        var technical = mandate is null ? null : snapshot.Technical;
        var intradayMode = mandate is not null && paperOptions?.IntradayEnabled == true;
        if (intradayMode && technical is not null && snapshot.Runs.FirstOrDefault(r => r.Technical is { } t &&
            t.DatasetId == technical.DatasetId && t.LastCloseTime == technical.LastCloseTime && t.ParameterVersion == technical.ParameterVersion) is { } attempted) return attempted;
        if (intradayMode && (technical?.State != "Ready" || snapshot.AutoEvaluation?.State is not ("Eligible" or "AlreadyEvaluated")))
            throw new TradingValidationException(snapshot.AutoEvaluation?.Reason ?? "Série intradiária indisponível.");
        var context = JsonSerializer.Serialize(new { decisionProtocol = SignalFinancialProtocol.IsV2(mandate?.IdempotencyKey) ? SignalFinancialProtocol.Version : null, strategyAgent = ParallelPaperPolicy.AgentFor(mandate), evaluationProfile = intradayMode ? OfficeMeetingSchedule.IntradayProfile : null, criteriaProtocol = mandate is null ? null : OfficeTradingCriteria.Version, technicalProtocol = technical?.Protocol, technical, newsProtocol = OfficeCryptoNews.Version, paperMandate = mandate is null ? null : new { policy = mandate.PolicyVersion, paperOnly = true, mandate.StartedAt, mandate.EndsAt, technicalSignals = technical?.State,
                rules = "HOLD por padrão. BUY/SELL exige notícia pertinente com citação exata, memória anterior própria e revisão Aegis. Não invente causa nem lucro. Limite por entrada 10%, exposição 50%, perda diária planejada 3%, seis intenções/dia. Memórias Pending são hipóteses sem resultado validado." }, observedAt = clock.Now, environment = detail.Summary.Environment,
            teamProtocol = OfficeSpecialists.Version,
            analysisProtocol = learning is null ? "" : OfficeLearningPolicy.Version,
            memory = learning is null ? [] : ParallelPaperPolicy.AgentFor(mandate) is not null ? await learning.ReadWalletAsync(userId, walletId, ct) : await learning.ReadAsync(userId, null, ct),
            learningDataset = new { detail.Dataset.Id, detail.Dataset.Symbol, detail.Dataset.Interval },
            knowledge = newsSnapshot,
            wallet = new { walletId, detail.Summary.StrategyVersion, detail.Summary.InitialCash, detail.Summary.Equity, detail.Summary.RealizedPnl, detail.Summary.Fees, detail.Summary.Paused, detail.ParameterVersion, detail.Parameters,
                detail.FreeCash, detail.FreeQuantity, detail.LockedCash, detail.LockedQuantity, detail.RemainingExposure },
            decision = new { decision.CorrelationId, decision.CloseTime, decision.Signal, decision.Reason, decision.RiskAllowed, decision.RiskReason },
            audit = new { detail.Reconciled, detail.ReconciliationReason }, feed = detail.Paper,
            strategyDesks = desks,
            research = research.Report.Strategies.Select(s => new { s.StrategyVersion, s.Verdict, s.Development.ReturnPct, s.Development.MaxDrawdownPct }),
            realMoneyEnabled = false, agentOrderAuthority = false });
        // News updates do not create more paid meetings for the same closed-candle decision.
        var newsKey = learning is null ? "" : string.Join('/', (newsSnapshot?.Items.Select(x => x.Id) ?? Enumerable.Empty<string>()).Order());
        var fingerprint = intradayMode ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{OfficeMeetingSchedule.IntradayProfile}/{userId}/{walletId}/{OfficeMeetingSchedule.BarKey(technical!)}"))) : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{OfficeAgentTextPolicy.Version}/{OfficeSpecialists.Version}/{OfficeTradingCriteria.Version}/{OfficeCryptoNews.Version}/{technical?.Id}/{(learning is null ? "" : OfficeLearningPolicy.Version)}/{newsKey}/{userId}/{walletId}/{decision.CorrelationId}/{research.Report.ProtocolVersion}/{OfficeAgentPolicy.Model}")));
        var turns = new List<OfficeAgentTurn> {
            new(0, "atlas", "orion", "System", "Recorded", $"Snapshot de {detail.Dataset.Symbol}, {detail.Summary.Environment}, moeda {detail.Dataset.QuoteAsset}. Sinal {decision.Signal}; pausa da conta: {(detail.Summary.Paused ? "sim" : "não")}; razão {(detail.Reconciled ? "conferido" : "divergente")}. As estratégias são independentes. Propostas no mandato paper experimental passam por validação determinística; dinheiro real permanece desabilitado.", "Discuss", clock.Now),
            new(1, "sigma", "orion", "System", "Recorded", "As duas estratégias publicadas reprovaram no protocolo de pesquisa. A reunião não promove regras nem autoriza dinheiro real.", "Blocked", clock.Now) };
        var run = await store.GetOrCreateAsync(new() { UserId = userId, WalletId = walletId, CorrelationId = decision.CorrelationId,
            Fingerprint = fingerprint, ContextJson = context, TurnsJson = JsonSerializer.Serialize(turns), CreatedAt = clock.Now,
            ExecutionGate = mandate is null ? "ResearchRejected" : "ExperimentalPaperOnly" }, ct);
        return Dto(run);
    }
    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        if (!options.Enabled || !options.CredentialsPresent || options.DailyBudgetUsd <= 0) return false;
        var run = await store.ClaimAsync(options.OwnerUserId, clock.Now, ct); if (run is null) return false;
        if (OfficeSpecialists.LegacyUnverified(run.ContextJson)) {
            run.State = "NeedsReview"; run.ActiveAgentId = null; run.CompletedAt = clock.Now;
            await store.SaveAsync(run, ct); return true; // Never continue a superseded free-form meeting.
        }
        var currentMandate = mandates is null ? null : await mandates.FindAsync(run.UserId, run.WalletId, ct);
        if (currentMandate is not null && clock.Now >= currentMandate.EndsAt) {
            run.State = "WindowEnded"; run.CompletedAt = clock.Now; run.ActiveAgentId = null; await store.SaveAsync(run, ct); return true;
        }
        if (frozenGate is not null) {
            var current = await trading.GetAsync(run.UserId, run.WalletId, ct);
            if (await frozenGate.IssueAsync(run.UserId, run.WalletId, current.ParameterVersion, ct) is not null) {
                run.State = "RulesChanged"; run.CompletedAt = clock.Now; run.ActiveAgentId = null; await store.SaveAsync(run, ct); return true;
            }
        }
        var turns = Turns(run).ToList(); var rejected = false;
        var modern = OfficeSpecialists.IsNew(run.ContextJson);
        var steps = (modern ? OfficeSpecialists.Steps : [("orion", "equipe"), ("nova", "orion"), ("lyra", "orion"), ("aegis", "orion"), ("orion", "bolt")])
            .Where(x => ParallelPaperPolicy.AgentFor(currentMandate) is not { } assigned || x.Item1 is not ("nova" or "lyra") || x.Item1 == assigned)
            .Select((x, i) => (Agent: x.Item1, Recipient: x.Item2, AllowConsultation: modern && i < (ParallelPaperPolicy.AgentFor(currentMandate) is null ? 8 : 7), ConsultationId: "")).ToList();
        var consulted = new HashSet<string>();
        try {
            for (var stepIndex = 0; stepIndex < steps.Count; stepIndex++) {
                var (agentId, recipient, allowConsultation, consultationId) = steps[stepIndex];
                if (currentMandate is not null && clock.Now >= currentMandate.EndsAt) { run.State = "WindowEnded"; break; }
                run.ActiveAgentId = agentId; run.LeaseUntil = clock.Now + 120000; await store.SaveAsync(run, ct);
                var call = await store.ReserveAsync(run, turns.Count, agentId, clock.Now, OfficeAgentPolicy.Limit(options), ct);
                if (call is null) { run.State = "BudgetExhausted"; break; }
                try {
                    await store.SentAsync(call, ct);
                    var role = Roster.Single(a => a.Id == agentId).Role;
                    var canAsk = allowConsultation && consulted.Count < OfficeSpecialists.MaxConsultations;
                    var context = modern ? CallContext(run.ContextJson, agentId, recipient, canAsk, clock.Now, turns, consulted) : run.ContextJson;
                    var result = await model.CompleteAsync(agentId, role, recipient, context, turns, ct);
                    var asks = result.ConsultationTarget != "";
                    var validQuestion = asks && canAsk && !consulted.Contains(result.ConsultationTarget) &&
                        OfficeSpecialists.CanConsult(agentId, result.ConsultationTarget) && ParallelPaperPolicy.AllowsConsultation(run.ContextJson, result.ConsultationTarget) && result.Text == OfficeSpecialists.Question(result.ConsultationTarget);
                    result = result with { Valid = result.Valid && OfficeSpecialists.ValidEvidence(result, context) &&
                        (asks ? validQuestion : OfficeAgentTextPolicy.Valid(result.Text, result.ReasonCode, context, result.Stance) &&
                            (!modern || OfficeSpecialists.ValidRecommendation(agentId, result.Text, context)) &&
                            (!OfficeLearningPolicy.Enabled(context) || OfficeLearningPolicy.Valid(result.Analysis, context)) &&
                            AiPaperDecisionPolicy.Valid(result.PaperProposal, context, result.Analysis, agentId, recipient) &&
                            OfficeTradingCriteria.ValidMessage(result.Analysis, result.ReasonCode, context)) };
                    await store.SettleAsync(call, result, ct);
                    if (!result.Valid) {
                        rejected = true;
                        turns.Add(new(turns.Count, agentId, recipient, "AnthropicRejected", "Rejected", result.Text, result.Stance, clock.Now,
                            result.InputTokens, result.OutputTokens, OfficeAgentPolicy.Cost(result.InputTokens, result.OutputTokens) / 1000000m, result.ReasonCode, Analysis: result.Analysis, PaperProposal: result.PaperProposal));
                        turns.Add(new(turns.Count, "athena", "equipe", "System", "Blocked", "Um parecer não passou pelo filtro de fidelidade. A fala foi preservada para revisão e não será usada como evidência pelas próximas avaliações.", "Blocked", clock.Now));
                        run.TurnsJson = JsonSerializer.Serialize(turns); await store.SaveAsync(run, ct); continue;
                    }
                    if (asks) {
                        var target = result.ConsultationTarget; consulted.Add(target);
                        var questionId = $"{run.Id:N}/{turns.Count}";
                        turns.Add(new(turns.Count, agentId, target, "AnthropicConsultation", "Question", result.Text, "Discuss", clock.Now,
                            result.InputTokens, result.OutputTokens, OfficeAgentPolicy.Cost(result.InputTokens, result.OutputTokens) / 1000000m,
                            "SpecialistConsultation", [], questionId));
                        // The answer and the resumed caller cannot recursively ask another specialist.
                        steps.Insert(stepIndex + 1, (target, agentId, false, questionId));
                        steps.Insert(stepIndex + 2, (agentId, recipient, false, questionId));
                    } else turns.Add(new(turns.Count, agentId, recipient, "Anthropic", "Recorded", result.Text, result.Stance, clock.Now,
                        result.InputTokens, result.OutputTokens, OfficeAgentPolicy.Cost(result.InputTokens, result.OutputTokens) / 1000000m,
                        result.ReasonCode, result.EvidenceIds ?? [], consultationId,
                        result.Analysis is null ? null : OfficeLearningPolicy.Enrich(result.Analysis, context), result.PaperProposal));
                    run.TurnsJson = JsonSerializer.Serialize(turns); await store.SaveAsync(run, ct);
                } catch {
                    // Never retry a possibly billed POST, including after process restart.
                    await store.UnknownAsync(call, CancellationToken.None); throw;
                }
            }
            if (run.State == "Running") run.State = rejected ? "NeedsReview" : "Completed";
        } catch (Exception error) when (error is not OperationCanceledException) {
            logger?.LogWarning("Office agent meeting {RunId} stopped with {FailureType}; no POST retry", run.Id, error.GetType().Name);
            run.State = "Failed";
            turns.Add(new(turns.Count, "athena", "orion", "System", "Blocked", "A chamada de IA falhou ou sua resposta foi recusada. Não houve reenvio. Reservas sem confirmação continuam retidas no orçamento.", "Blocked", clock.Now));
        } finally {
            run.ActiveAgentId = null; run.CompletedAt = clock.Now;
            turns.Add(new(turns.Count, "bolt", "orion", "System", "Blocked", AiPaperDecisionPolicy.Enabled(run.ContextJson) ? "Proposta registrada para validação pelo motor paper; consulte o resultado da aplicação na carteira IA. Pesquisa não validada e dinheiro real desabilitado." : "Nenhuma ordem foi criada por esta reunião. A pesquisa reprovada não foi promovida; paper e Testnet continuam sujeitos aos seus próprios controles.", "Blocked", clock.Now));
            run.TurnsJson = JsonSerializer.Serialize(turns);
            if (ct.IsCancellationRequested) run.State = "Interrupted";
            await store.SaveAsync(run, CancellationToken.None);
        }
        if (learning is not null && run.State == "Completed") await learning.SyncAsync(run.UserId, ct);
        return true;
    }
}
