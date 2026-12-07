using CryptoDash.Application.Trading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CryptoDash.Infrastructure.Jobs;

public sealed class OfficeLearningWorker(IServiceScopeFactory scopes, OfficeAgentOptions options, ILogger<OfficeLearningWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct) {
        if (!options.Enabled) return;
        while (!ct.IsCancellationRequested) {
            try { using var scope = scopes.CreateScope(); await scope.ServiceProvider.GetRequiredService<IOfficeLearning>().SyncAsync(options.OwnerUserId, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception error) { logger.LogWarning("Office memory review failed: {FailureType}", error.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
        }
    }
}
