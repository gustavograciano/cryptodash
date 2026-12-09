using CryptoDash.Application.Trading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CryptoDash.Infrastructure.Jobs;

public sealed class OfficeKnowledgeWorker(IServiceScopeFactory scopes, OfficeKnowledgeOptions options, ILogger<OfficeKnowledgeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!options.Enabled) return;
        while (!ct.IsCancellationRequested) {
            try { using var scope = scopes.CreateScope(); await scope.ServiceProvider.GetRequiredService<IOfficeKnowledge>().RefreshAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception error) { logger.LogWarning("Office public news refresh failed: {FailureType}", error.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(120), ct);
        }
    }
}
