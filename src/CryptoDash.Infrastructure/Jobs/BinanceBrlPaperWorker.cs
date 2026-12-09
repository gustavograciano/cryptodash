using CryptoDash.Application.Trading;
using CryptoDash.Infrastructure.External.Binance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CryptoDash.Infrastructure.Jobs;

public sealed class BinanceBrlPaperWorker(IServiceScopeFactory scopes, IHttpClientFactory http, PaperOptions options,
    AiPaperOptions ai, TimeProvider clock, ILogger<BinancePaperWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct) {
        if (!ai.Enabled || !options.Enabled) return;
        var brl = new PaperOptions { Enabled = options.Enabled, RestBaseUrl = options.RestBaseUrl,
            StreamUrl = "wss://data-stream.binance.vision/ws/btcbrl@kline_1h", MaxEventAgeSeconds = options.MaxEventAgeSeconds,
            ConnectionLifetimeSeconds = options.ConnectionLifetimeSeconds, ReceiveTimeoutSeconds = options.ReceiveTimeoutSeconds,
            IdlePollSeconds = options.IdlePollSeconds, RetryMaxSeconds = options.RetryMaxSeconds };
        BinancePublicFeed.ValidateOptions(brl, symbol: AiPaperPolicy.Symbol);
        var client = http.CreateClient("AiPaperPublic"); client.BaseAddress = new Uri(brl.RestBaseUrl);
        var feed = new BinancePublicFeed(client, brl, clock, AiPaperPolicy.Symbol);
        using var worker = new BinancePaperWorker(scopes, feed, brl, clock, logger, AiPaperPolicy.DatasetId);
        await worker.RunFeedAsync(ct);
    }
}
