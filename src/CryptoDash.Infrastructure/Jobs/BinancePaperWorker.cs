using CryptoDash.Application.Trading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CryptoDash.Infrastructure.Jobs;

public sealed class BinancePaperWorker(IServiceScopeFactory scopes, IPublicBinanceFeed feed, PaperOptions options,
    TimeProvider clock, ILogger<BinancePaperWorker> logger, string datasetId = PaperData.DatasetId) : BackgroundService
{
    internal Task RunFeedAsync(CancellationToken ct) => ExecuteAsync(ct);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        var failures = 0;
        var restart = true;
        while (!stoppingToken.IsCancellationRequested)
        {
            IReadOnlyList<Guid> ids = Array.Empty<Guid>();
            try
            {
                ids = await Accounts(stoppingToken);
                if (ids.Count == 0) { await Task.Delay(TimeSpan.FromSeconds(options.IdlePollSeconds), stoppingToken); continue; }
                await MarkAll(ids, restart ? "Recovering" : "Disconnected", restart
                    ? "Worker iniciado; conferindo razão e recompondo janela antes de novas entradas."
                    : "Conexão interrompida; entradas canceladas e aguardando recomposição.", stoppingToken);
                restart = false;
                await feed.SynchronizeClockAsync(stoppingToken);
                using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                lifetime.CancelAfter(TimeSpan.FromSeconds(options.ConnectionLifetimeSeconds));
                var first = true;
                await foreach (var e in feed.StreamAsync(lifetime.Token))
                {
                    var eventAge = clock.GetUtcNow().ToUnixTimeMilliseconds() - e.EventTime;
                    if (clock is IPaperClockCalibration calibration && (!calibration.IsSynchronized || eventAge < -5000 || eventAge > options.MaxEventAgeSeconds * 1000L))
                        await feed.SynchronizeClockAsync(stoppingToken);
                    ids = await Accounts(stoppingToken);
                    var recover = new List<Guid>();
                    foreach (var id in ids)
                    {
                        using var scope = scopes.CreateScope();
                        var a = await scope.ServiceProvider.GetRequiredService<IPaperRepository>().LoadAsync(id, stoppingToken);
                        if (a?.Paper?.State != "Conflict" && a is not null && (first || PaperService.NeedsRecovery(a, e))) recover.Add(id);
                    }
                    if (recover.Count > 0)
                    {
                        long from;
                        using (var scope = scopes.CreateScope()) from = await scope.ServiceProvider.GetRequiredService<PaperService>().RecoveryFromAsync(recover, stoppingToken);
                        var until = PaperData.HourFloor(clock.GetUtcNow()) - TradingEngine.Hour;
                        await foreach (var page in feed.BackfillAsync(from, until, stoppingToken))
                        {
                            using var scope = scopes.CreateScope();
                            await scope.ServiceProvider.GetRequiredService<IPaperRepository>().StoreCandlesAsync(datasetId, page, "Binance REST", clock.GetUtcNow(), stoppingToken);
                        }
                        foreach (var id in recover)
                        {
                            using var scope = scopes.CreateScope();
                            await scope.ServiceProvider.GetRequiredService<PaperService>().RecoverAsync(id, stoppingToken);
                        }
                    }
                    foreach (var id in ids)
                    {
                        try
                        {
                            using var scope = scopes.CreateScope();
                            var observed=e;
                            if(e.Symbol=="BTCBRL") {
                                var account=await scope.ServiceProvider.GetRequiredService<IPaperRepository>().LoadAsync(id,stoppingToken);
                                var needBook=account?.Wallets.Any(w=>w.Decisions.SelectMany(d=>d.Orders).Any(o=>o.Status=="Pending") ||
                                    w.Quantity>0 && (e.Candle.Close<=w.PositionStop || e.Candle.Close>=w.PositionTarget))==true;
                                if(needBook) {
                                    var book=await feed.BookAsync(stoppingToken);
                                    var raw=System.Text.Json.JsonSerializer.Serialize(new { OriginalEventKey=e.Key, MarketPayload=e.RawPayload, Book=book });
                                    var key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)));
                                    observed=e with {Book=book,RawPayload=raw,Key=key,ReceivedAt=clock.GetUtcNow()};
                                }
                            }
                            await scope.ServiceProvider.GetRequiredService<PaperService>().AcceptAsync(id, observed, stoppingToken);
                        }
                        catch (TradingConflictException)
                        {
                            // Another worker or authenticated pause won. Discard this scoped
                            // graph and let the next event reload authoritative account state.
                            logger.LogInformation("Paper: conflito de concorrência | Conta: {AccountId}", id);
                        }
                    }
                    first = false; failures = 0;
                    if (ids.Count == 0) break;
                }
                if (!stoppingToken.IsCancellationRequested) throw new IOException("Stream terminou; conexão será recomposta.");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Paper: feed indisponível; execução permanece virtual | Tentativa: {Attempt}", failures + 1);
                try
                {
                    await MarkAll(ids, ex is TradingValidationException ? "Conflict" : "Disconnected",
                        ex is TradingValidationException ? "Conflito de dados públicos; entradas bloqueadas para investigação." : "Feed indisponível; aguardando reconexão e recomposição.", stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception statusError) { logger.LogWarning(statusError, "Paper: banco indisponível ao registrar falha; recuperação será repetida"); }
                var delay = Math.Min(options.RetryMaxSeconds, Math.Pow(2, Math.Min(failures++, 8))) + Random.Shared.NextDouble();
                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);
            }
        }
        if (!stoppingToken.IsCancellationRequested) return;
        // Startup always performs durable recovery, including after an ungraceful kill.
    }

    private async Task<IReadOnlyList<Guid>> Accounts(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IPaperRepository>().AccountIdsForDatasetAsync(datasetId, ct);
    }
    private async Task MarkAll(IReadOnlyList<Guid> ids, string state, string reason, CancellationToken ct)
    {
        foreach (var id in ids)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<PaperService>().MarkUnavailableAsync(id, state, reason, ct);
            }
            catch (TradingConflictException) { logger.LogInformation("Paper: conta alterada durante recuperação | Conta: {AccountId}", id); }
        }
    }
}
