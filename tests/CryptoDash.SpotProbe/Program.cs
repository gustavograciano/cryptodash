// Explicit acceptance runner. Only BinanceSpotTestnetClient, never a production URL.
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

string? Argument(string name) { var index = Array.IndexOf(args, name); return index >= 0 && index + 1 < args.Length ? args[index + 1] : null; }
var authenticated = args.Contains("--authenticated");
var options = new SpotTestnetOptions { Enabled = authenticated,
    ApiKey = Environment.GetEnvironmentVariable("BinanceSpotTestnet__ApiKey") ?? "",
    ApiSecret = Environment.GetEnvironmentVariable("BinanceSpotTestnet__ApiSecret") ?? "" };
SpotTestnetRules.ValidateOptions(options);
using var handler = new SocketsHttpHandler { AllowAutoRedirect = false };
using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
var client = new BinanceSpotTestnetClient(http, options);
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var ct = timeout.Token;
var rules = await client.RulesAsync(ct); var market = await client.MarketAsync(ct);
var report = new Dictionary<string, object?> { ["source"] = "official-Binance-Spot-Testnet", ["observedAt"] = DateTimeOffset.UtcNow,
    ["host"] = BinanceSpotTestnetClient.RestUrl, ["symbol"] = rules.Symbol, ["status"] = rules.Status, ["orderTypes"] = rules.OrderTypes,
    ["price"] = market.Price, ["serverTime"] = market.ServerTime, ["minNotional"] = rules.MinNotional,
    ["quantityStep"] = rules.StepSize, ["priceTick"] = rules.TickSize, ["realMoneyEnabled"] = false,
    ["authenticatedAcceptance"] = "not-executed; testnet credentials required", ["partialFillAndLostResponse"] = "controlled-contract-tests-only" };
if (authenticated)
{
    if (!options.CredentialsPresent) throw new InvalidOperationException("Configure somente as duas credenciais Spot Testnet no ambiente; não use chaves de produção.");
    var database = Argument("--database") ?? throw new InvalidOperationException("Forneça --database com um caminho persistente de teste; preserve-o para recuperar após falha.");
    var contextOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={Path.GetFullPath(database)}").Options;
    await using (var db = new AppDbContext(contextOptions))
    {
        await db.Database.EnsureCreatedAsync(ct);
        if (!await db.Users.AnyAsync(ct)) { db.Users.Add(new User { Id = 1, Email = "spot-probe@quant.local", PasswordHash = "not-a-login" }); await db.SaveChangesAsync(ct); }
    }
    async Task<SpotTestnetStatus> Use(Func<SpotTestnetService, Task<SpotTestnetStatus>> action)
    { await using var db = new AppDbContext(contextOptions); return await action(new(new SpotTestnetRepository(db), client, options)); }
    try
    {
        var state = await Use(s => s.ConnectAsync(1, ct));
        if (state.State != "Ready" || state.Orders.Any(o => o.Status is "Unknown" or "NEW" or "PARTIALLY_FILLED"))
            throw new InvalidOperationException("Sessão anterior ainda exposta/incerta; recupere e cancele suas ordens antes de outro aceite.");
        await Use(s => s.PauseAsync(1, false, ct));
        var prefix = Guid.NewGuid().ToString("N");
        var amount = Math.Max(rules.MinNotional * 2, 15m);
        var qty = decimal.Ceiling(amount / market.Price / rules.StepSize) * rules.StepSize;
        var limit = decimal.Floor(market.Price * .99m / rules.TickSize) * rules.TickSize;
        var entry = await Use(s => s.CreateAsync(1, new() { IdempotencyKey = prefix + "-limit", Quantity = qty, Price = limit }, ct));
        var limitOrder = entry.Orders.First();
        var canceled = await Use(s => s.CancelAsync(1, limitOrder.Id, ct));
        var buy = await Use(s => s.CreateAsync(1, new() { IdempotencyKey = prefix + "-market", Type = "MARKET", Quantity = qty }, ct));
        // Separate DbContext/client process invocations can recover this durable journal.
        var recovered = await Use(s => s.ReconcileAsync(1, ct));
        var sellQty = decimal.Floor(recovered.ManagedBtc / rules.StepSize) * rules.StepSize;
        if (sellQty <= 0) throw new InvalidOperationException("Compra ainda sem quantidade confirmada; diário preservado para consulta.");
        foreach (var kind in new[] { "STOP_LOSS", "TAKE_PROFIT" })
        {
            if (!rules.OrderTypes.Contains(kind)) { report[kind] = "not-supported-by-current-symbol-metadata"; continue; }
            market = await client.MarketAsync(ct);
            var trigger = decimal.Floor(market.Price * (kind == "STOP_LOSS" ? .98m : 1.02m) / rules.TickSize) * rules.TickSize;
            var protectedState = await Use(s => s.CreateAsync(1, new() { IdempotencyKey = prefix + "-" + kind, Side = "SELL", Type = kind, Quantity = sellQty, StopPrice = trigger }, ct));
            var protection = protectedState.Orders.First();
            await Use(s => s.CancelAsync(1, protection.Id, ct));
            report[kind] = protection.Status; // Confirmation is recorded, not assumed to be triggered.
        }
        recovered = await Use(s => s.ReconcileAsync(1, ct));
        sellQty = decimal.Floor(recovered.ManagedBtc / rules.StepSize) * rules.StepSize;
        if (sellQty > 0)
            await Use(s => s.CreateAsync(1, new() { IdempotencyKey = prefix + "-sell", Side = "SELL", Type = "MARKET", Quantity = sellQty }, ct));
        var final = await Use(s => s.PauseAsync(1, true, ct));
        report["authenticatedAcceptance"] = final.State == "Ready" ? "passed" : "needs-investigation";
        report["limitCancelStatus"] = canceled.Orders.Single(o => o.Id == limitOrder.Id).Status;
        report["confirmedTrades"] = final.Orders.Sum(o => o.Trades.Count);
        report["managedBtcDust"] = final.ManagedBtc;
        report["paused"] = final.Paused;
    }
    finally
    {
        // A failure must not leave new entry orders intentionally enabled. Keep valid
        // SELL protections and the journal; an uncertain cancellation still needs recovery.
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await using var db = new AppDbContext(contextOptions);
            await new SpotTestnetService(new SpotTestnetRepository(db), client, options).PauseAsync(1, true, cleanup.Token);
        }
        catch (Exception ex) { Console.Error.WriteLine($"Pausa Testnet exige consulta posterior; diário preservado. Tipo: {ex.GetType().Name}"); }
    }
}
var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
Console.WriteLine(json);
if (Argument("--output") is { } output) await File.WriteAllTextAsync(output, json + Environment.NewLine, ct);
