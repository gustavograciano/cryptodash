using CryptoDash.Application.Trading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CryptoDash.Infrastructure.Jobs;

public sealed class OfficeAgentWorker(IServiceScopeFactory scopes, OfficeAgentOptions options, ILogger<OfficeAgentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!options.Enabled || !options.CredentialsPresent || options.DailyBudgetUsd <= 0) return;
        var nextAuto = DateTimeOffset.MinValue;
        while (!ct.IsCancellationRequested) {
            try {
                using var scope = scopes.CreateScope(); var agents = scope.ServiceProvider.GetRequiredService<OfficeAgentService>();
                await agents.ProcessNextAsync(ct);
                if (options.AutoMeetings && DateTimeOffset.UtcNow >= nextAuto) {
                    nextAuto = DateTimeOffset.UtcNow.AddSeconds(30);
                    var trading = scope.ServiceProvider.GetRequiredService<TradingService>();
                    var wallets = await trading.ListAsync(options.OwnerUserId, ct);
                    var parallel = scope.ServiceProvider.GetRequiredService<ParallelPaperOptions>();
                    if (parallel.Enabled) {
                        var plan = await scope.ServiceProvider.GetRequiredService<IParallelPaperRepository>().FindAsync(options.OwnerUserId, ct);
                        if (plan is not null) {
                            var candidates = new List<(Guid Id, OfficeCrewSnapshot Snapshot)>();
                            foreach (var id in new[] { plan.NovaWalletId, plan.LyraWalletId }) {
                                if (wallets.Any(w => w.WalletId == id && !w.Paused && w.FeedState == "Ready")) candidates.Add((id, await agents.GetAsync(options.OwnerUserId, id, ct)));
                            }
                            foreach (var (id,status) in candidates.OrderBy(x => x.Snapshot.Runs.Count == 0 ? 0 : x.Snapshot.Runs.Max(r => r.CreatedAt)))
                                if (status.State == "Ready" && status.AutoEvaluation?.State == "Eligible" && status.Knowledge?.Sources.Any(s => s.State == "NeverFetched") != true)
                                    await agents.RequestAsync(options.OwnerUserId, id, ct);
                        }
                        continue;
                    }
                    var experiment = wallets.FirstOrDefault(w => w.StrategyVersion == AiPaperPolicy.Version);
                    var wallet = experiment is not null ? (!experiment.Paused && experiment.FeedState == "Ready" ? experiment : null) : wallets.FirstOrDefault(w => w.Environment == "Paper" && w.LastOpenTime is not null);
                    if (wallet is not null) {
                        var status = await agents.GetAsync(options.OwnerUserId, wallet.WalletId, ct);
                        var waitingForFirstNewsFetch = status.Knowledge is { Enabled: true } news && news.Sources.Any(s => s.State == "NeverFetched");
                        if (status.State == "Ready" && !waitingForFirstNewsFetch && (experiment is null || status.AutoEvaluation?.State == "Eligible")) await agents.RequestAsync(options.OwnerUserId, wallet.WalletId, ct);
                    }
                }
            } catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception error) { logger.LogWarning("Office agents cycle failed with {FailureType}; no automatic POST retry", error.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }
}
