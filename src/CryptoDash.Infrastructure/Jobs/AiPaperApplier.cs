using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CryptoDash.Infrastructure.Jobs;

// Every application gets a NEW scope, after the potentially long paid meeting has finished.
public sealed class AiPaperApplier(IServiceScopeFactory scopes, AiPaperOptions options, OfficeAgentOptions agents, PaperOptions paperOptions, TimeProvider clock,
    ILogger<AiPaperApplier> logger) : BackgroundService, IAiPaperApplier
{
    protected override async Task ExecuteAsync(CancellationToken ct) {
        if (!options.Enabled) return;
        while (!ct.IsCancellationRequested) {
            try { await ApplyPendingAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("Paper AI application deferred: {FailureType}", e.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }
    public async Task ApplyPendingAsync(CancellationToken ct) {
        if (!options.Enabled) return;
        IReadOnlyList<OfficeAgentRun> runs;
        using (var scope = scopes.CreateScope()) runs = await scope.ServiceProvider.GetRequiredService<IAiPaperRepository>().PendingRunsAsync(agents.OwnerUserId, ct);
        foreach (var run in runs) {
            using var scope = scopes.CreateScope(); var sp = scope.ServiceProvider;
            var repo = sp.GetRequiredService<IAiPaperRepository>();
            if (await repo.IntentAsync(run.Id, ct) is not null) continue;
            var trading = sp.GetRequiredService<ITradingRepository>();
            var account = await trading.FindWalletAsync(run.UserId, run.WalletId, ct);
            if (account?.AiScenario is not { } scenario) continue;
            var wallet = account.Wallets.Single(w => w.Id == run.WalletId); var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
            var knowledge = await sp.GetRequiredService<IOfficeKnowledge>().GetAsync(ct);
            OfficeTechnicalSnapshot? currentTechnical = null;
            using (var context = JsonDocument.Parse(run.ContextJson)) {
                if (context.RootElement.TryGetProperty("evaluationProfile", out var profile) && profile.GetString() == OfficeMeetingSchedule.IntradayProfile) {
                    var data = await sp.GetRequiredService<IOfficeIntradayFeed>().GetAsync(ct);
                    var parameters = TradingEngine.Parameters(wallet);
                    currentTechnical = OfficeTechnicals.Compute(data, parameters, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(wallet.ParametersJson))), now);
                }
            }
            var (action, reason) = AiPaperDecisionPolicy.Evaluate(run, now, knowledge, currentTechnical);
            var requested = OfficeAgentService.Turns(run).LastOrDefault(t => t.AgentId == "orion" && t.RecipientId == "bolt" && t.Source == "Anthropic")?.PaperProposal?.Action ?? "HOLD";
            var session = account.Paper!;
            var totals = await sp.GetRequiredService<IPaperRepository>().LedgerAsync(account.Id, ct);
            var reconciled = TradingEngine.Reconciles(wallet, totals.Single(t => t.WalletId == wallet.Id));
            if (now >= scenario.EndsAt || account.Paused || !reconciled || session.State != "Ready" || session.LastEventTime is not { } last ||
                now - last < -5000 || now - last > paperOptions.MaxEventAgeSeconds * 1000L || clock is IPaperClockCalibration { IsSynchronized: false } || session.LastPrice <= 0) {
                action = "HOLD"; reason = "Período encerrado, conta pausada, feed vencido ou razão divergente; proposta não aplicada.";
            }
            var parameterVersion = AiPaperFrozenProfile.Hash(wallet.ParametersJson);
            if (await sp.GetRequiredService<IAiPaperFreezeGate>().IssueAsync(run.UserId, wallet.Id, parameterVersion, ct) is { } freezeIssue) {
                action = "HOLD"; reason = freezeIssue;
            }
            if (ParallelPaperPolicy.AgentFor(scenario) is not null && await sp.GetRequiredService<IParallelPaperRepository>().OrderSlotsAsync(run.UserId, OfficeAgentPolicy.Day(now), ct) >= ParallelPaperPolicy.MaxIntentsPerDay) {
                action = "HOLD"; reason = "Teto diário conjunto de seis intenções IA de Nova e Lyra atingido; proteções preservadas.";
            }
            var price = session.LastPrice > 0 ? session.LastPrice : scenario.LastPriceBrl;
            var financial = SignalFinancialProtocol.Enabled(run.ContextJson) ? TradingEngine.PreviewAiPaper(account, wallet, requested, price, now, reconciled) : null;
            var d = TradingEngine.RecordAiPaper(account, wallet, run.Id, action, price, now, reconciled, reason);
            var technicalSignal = OfficeTradingCriteria.Setups(OfficeTechnicals.Read(run.ContextJson)).SingleOrDefault(s => s.AgentId == ParallelPaperPolicy.AgentFor(scenario))?.CandidateAction ?? "HOLD";
            var trace = financial is null ? null : new AiPaperDecisionTrace(SignalFinancialProtocol.Version, technicalSignal, requested,
                d.Orders.Count > 0 ? requested : "HOLD", reason + " " + d.RiskReason, financial, d.Orders.Count > 0);
            var intent = new AiPaperIntent { Id = run.Id, UserId = run.UserId, WalletId = wallet.Id, CreatedAt = now, RequestedAction = requested,
                State = d.Orders.Count > 0 ? "PendingExecution" : requested == "HOLD" ? "Hold" : "Rejected", Reason = reason + " " + d.RiskReason,
                DecisionId = d.Id, EvidenceJson = JsonSerializer.Serialize(new { run.Id, run.CorrelationId, Trace = trace, Proposal = OfficeAgentService.Turns(run).LastOrDefault(t => t.AgentId == "orion" && t.RecipientId == "bolt" && t.Source == "Anthropic")?.PaperProposal }) };
            try { await repo.CommitAsync(intent, account, ct); }
            catch (TradingConflictException) { /* Fresh read on the next cycle; unique run key and account CAS prevent duplicate effects. */ }
        }
    }
}
