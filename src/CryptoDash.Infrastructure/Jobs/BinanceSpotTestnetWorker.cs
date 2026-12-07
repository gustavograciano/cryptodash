using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Infrastructure.External.Binance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CryptoDash.Infrastructure.Jobs;

public sealed class BinanceSpotTestnetWorker(IServiceScopeFactory scopes, SpotTestnetOptions options,
    BinanceSpotTestnetClient client, ILogger<BinanceSpotTestnetWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => !options.Enabled || !options.CredentialsPresent
        ? Task.CompletedTask : Task.WhenAll(Poll(stoppingToken), Stream(stoppingToken));
    private async Task Poll(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var repo = scope.ServiceProvider.GetRequiredService<ISpotTestnetRepository>();
                if (await repo.LoadAsync(options.OwnerUserId, ct) is not null)
                    await scope.ServiceProvider.GetRequiredService<SpotTestnetService>().ReconcileAsync(options.OwnerUserId, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // Never log HttpRequestException objects/URIs, signatures or remote bodies.
                logger.LogWarning("Testnet: recuperação pendente | Tipo: {ErrorType}", ex.GetType().Name);
                await Block(ct);
            }
            try { await Task.Delay(TimeSpan.FromSeconds(options.PollSeconds), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
        }
    }
    private async Task Block(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope(); var repo = scope.ServiceProvider.GetRequiredService<ISpotTestnetRepository>();
            var a = await repo.LoadAsync(options.OwnerUserId, ct);
            if (a is null) return;
            a.State = "Recovering"; a.Paused = true; a.Reason = "Falha ao conferir Testnet; novas entradas bloqueadas até recuperação e retomada autenticada.";
            await repo.SaveAsync(a, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { logger.LogWarning("Testnet: falha ao persistir bloqueio | Tipo: {ErrorType}", ex.GetType().Name); }
    }
    private async Task Stream(CancellationToken ct)
    {
        var failures = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                if (await scope.ServiceProvider.GetRequiredService<ISpotTestnetRepository>().LoadAsync(options.OwnerUserId, ct) is null)
                { await Task.Delay(TimeSpan.FromSeconds(options.PollSeconds), ct); continue; }
                using var connection = CancellationTokenSource.CreateLinkedTokenSource(ct);
                connection.CancelAfter(TimeSpan.FromHours(23));
                using var socket = new ClientWebSocket(); socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                using (var connect = CancellationTokenSource.CreateLinkedTokenSource(connection.Token))
                { connect.CancelAfter(TimeSpan.FromSeconds(15)); await socket.ConnectAsync(new(BinanceSpotTestnetClient.SocketUrl), connect.Token); }
                var timestamp = await client.ServerTimeAsync(ct);
                var parameters = new SortedDictionary<string, string> { ["apiKey"] = options.ApiKey, ["recvWindow"] = "5000", ["timestamp"] = timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                var signature = BinanceSpotTestnetClient.Sign(string.Join('&', parameters.Select(p => $"{p.Key}={p.Value}")), options.ApiSecret);
                var payload = JsonSerializer.SerializeToUtf8Bytes(new { id = "cryptodash-testnet", method = "userDataStream.subscribe.signature",
                    @params = new { apiKey = options.ApiKey, recvWindow = 5000, timestamp, signature } });
                await socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, connection.Token);
                while (!connection.IsCancellationRequested)
                {
                    var json = await Receive(socket, connection.Token);
                    using var doc = JsonDocument.Parse(json); var root = doc.RootElement;
                    if (root.TryGetProperty("status", out var status))
                    { if (status.GetInt32() != 200) throw new IOException("Assinatura da stream Testnet recusada."); failures = 0; continue; }
                    var body = root.TryGetProperty("event", out var wrapped) ? wrapped : root;
                    if (!body.TryGetProperty("e", out var kind)) continue;
                    if (kind.GetString() == "eventStreamTerminated") throw new IOException("Assinatura encerrada.");
                    if (kind.GetString() != "executionReport" || body.GetProperty("s").GetString() != "BTCUSDT") continue;
                    var (order, trade) = ParseExecution(body);
                    try
                    {
                        using var eventScope = scopes.CreateScope();
                        await eventScope.ServiceProvider.GetRequiredService<SpotTestnetService>().RecordExecutionAsync(options.OwnerUserId, order, trade, ct);
                    }
                    catch (TradingConflictException) { /* Polling reloads/reconciles; never replay POST. */ }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("Testnet: stream será reconectada; REST continua autoritativo | Tipo: {ErrorType}", ex.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, Math.Pow(2, Math.Min(failures++, 6))) + Random.Shared.NextDouble()), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
        }
    }
    private static async Task<string> Receive(ClientWebSocket socket, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(90));
        using var payload = new MemoryStream(); var buffer = new byte[8192]; WebSocketReceiveResult read;
        do
        {
            read = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
            if (read.MessageType != WebSocketMessageType.Text || payload.Length + read.Count > 1048576) throw new IOException("Frame Testnet incompatível.");
            payload.Write(buffer, 0, read.Count);
        } while (!read.EndOfMessage);
        return Encoding.UTF8.GetString(payload.ToArray());
    }
    public static (SpotRemoteOrder Order, SpotRemoteTrade? Trade) ParseExecution(JsonElement e)
    {
        if (e.GetProperty("s").GetString() != "BTCUSDT") throw new TradingValidationException("Evento fora de BTCUSDT.");
        var client = BinanceSpotTestnetClient.S(e, "c");
        if (e.TryGetProperty("C", out var original) && !string.IsNullOrEmpty(original.GetString())) client = original.GetString()!;
        var order = new SpotRemoteOrder(client, e.GetProperty("i").GetInt64(), BinanceSpotTestnetClient.S(e, "S"), BinanceSpotTestnetClient.S(e, "o"),
            BinanceSpotTestnetClient.S(e, "X"), BinanceSpotTestnetClient.D(e, "q"), BinanceSpotTestnetClient.D(e, "z"), e.GetProperty("T").GetInt64());
        SpotRemoteTrade? trade = e.GetProperty("x").GetString() != "TRADE" ? null : new(e.GetProperty("t").GetInt64(), order.OrderId,
            BinanceSpotTestnetClient.D(e, "L"), BinanceSpotTestnetClient.D(e, "l"), BinanceSpotTestnetClient.D(e, "Y"),
            BinanceSpotTestnetClient.D(e, "n"), BinanceSpotTestnetClient.S(e, "N"), order.Time, order.Side == "BUY");
        return (order, trade);
    }
}
