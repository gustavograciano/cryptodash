using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public sealed class SpotTestnetService(ISpotTestnetRepository repository, ISpotTestnetClient exchange, SpotTestnetOptions options)
{
    private static DateTimeOffset Now => DateTimeOffset.UtcNow;
    public static bool Active(SpotTestnetOrder o) => o.Status is "Prepared" or "Unknown" or "NEW" or "PARTIALLY_FILLED" or "PENDING_CANCEL";
    private void Owner(int userId)
    { if (userId != options.OwnerUserId) throw new KeyNotFoundException(); }
    private void Enabled(int userId)
    {
        Owner(userId);
        if (!options.Enabled || !options.CredentialsPresent) throw new TradingValidationException("Testnet desabilitada ou sem credenciais exclusivas de teste.");
        SpotTestnetRules.ValidateOptions(options);
    }
    private string Fingerprint => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(options.ApiKey)));
    private async Task<SpotTestnetSession> Load(int userId, CancellationToken ct)
    {
        var a = await repository.LoadAsync(userId, ct) ?? throw new TradingValidationException("Conecte a sessão Testnet primeiro.");
        if (a.KeyFingerprint != Fingerprint) throw new TradingValidationException("Credencial diferente da sessão persistida; não é permitido trocar a conta silenciosamente.");
        return a;
    }
    public async Task<SpotTestnetStatus> StatusAsync(int userId, CancellationToken ct)
    { Owner(userId); return View(await repository.LoadAsync(userId, ct)); }
    public async Task<SpotTestnetStatus> ConnectAsync(int userId, CancellationToken ct)
    {
        Enabled(userId);
        var a = await repository.LoadAsync(userId, ct);
        if (a is null)
        {
            var remote = await exchange.AccountAsync(ct);
            if (!remote.CanTrade) throw new TradingValidationException("Conta de teste sem permissão Spot.");
            if ((await exchange.OpenOrdersAsync(ct)).Count > 0) throw new TradingValidationException("Use conta Testnet dedicada, sem ordens externas abertas.");
            a = new() { UserId = userId, KeyFingerprint = Fingerprint, CreatedAt = Now,
                BaselineJson = JsonSerializer.Serialize(remote.Balances.ToDictionary(b => b.Asset, b => b.Free + b.Locked)) };
            await repository.AddAsync(a, ct);
        }
        if (a.KeyFingerprint != Fingerprint) throw new TradingValidationException("Credencial não corresponde à sessão persistida.");
        await Reconcile(a, ct); return View(a);
    }
    public async Task<SpotTestnetStatus> ReconcileAsync(int userId, CancellationToken ct)
    { Enabled(userId); var a = await Load(userId, ct); await Reconcile(a, ct); return View(a); }

    public async Task<SpotTestnetStatus> CreateAsync(int userId, SpotOrderRequest request, CancellationToken ct)
    {
        Enabled(userId); var a = await Load(userId, ct);
        var previous = a.Orders.SingleOrDefault(o => o.IdempotencyKey == request.IdempotencyKey);
        if (previous is not null)
        {
            if (previous.Side != request.Side || previous.Type != request.Type || previous.Quantity != request.Quantity || previous.Price != request.Price || previous.StopPrice != request.StopPrice)
                throw new TradingValidationException("Chave de idempotência já usada com outro conteúdo.");
            return View(a); // Never re-send even a Prepared/Unknown intent.
        }
        if (!Regex.IsMatch(request.IdempotencyKey, "^[a-zA-Z0-9_-]{8,64}$")) throw new TradingValidationException("Chave de idempotência inválida.");
        await Reconcile(a, ct);
        if (a.State != "Ready") throw new TradingValidationException("Ordens exigem conciliação completa e recente.");
        if (a.Paused && request.Side == "BUY") throw new TradingValidationException("Entradas da Testnet pausadas.");
        if (request.Side == "BUY" && a.Orders.Count >= 100) throw new TradingValidationException("Limite de intenções para novas entradas desta sessão de aceite atingido; saídas continuam permitidas.");
        var rules = await exchange.RulesAsync(ct);
        var market = await exchange.MarketAsync(ct);
        var reference = SpotTestnetRules.Validate(request, rules, market, Now);
        var notional = request.Quantity * reference;
        // 2% budget cushion is a conservative test limit, not a guaranteed market execution price.
        var reserve = notional * 1.02m;
        var balances = JsonSerializer.Deserialize<List<SpotBalance>>(a.BalancesJson)!;
        if (request.Side == "BUY" && (notional > options.MaxOrderQuote || a.Orders.Count(o => o.CreatedAt.UtcDateTime.Date == Now.UtcDateTime.Date) >= options.MaxDailyOrders))
            throw new TradingValidationException("Teto por ordem ou contagem diária da Testnet excedido.");
        if (request.Side == "BUY")
        {
            if (ManagedBtc(a) * market.Price >= rules.MinNotional && !HasFullStop(a))
                throw new TradingValidationException("Posição existente sem stop integral confirmado na Testnet; novas entradas bloqueadas.");
            var exposure = ManagedBtc(a) * market.Price + a.Orders.Where(o => Active(o) && o.Side == "BUY").Sum(o => o.ReservedQuote);
            var daily = a.Orders.Where(o => o.Side == "BUY" && o.CreatedAt.UtcDateTime.Date == Now.UtcDateTime.Date).Sum(o => o.ReservedQuote);
            if (exposure + reserve > options.MaxExposureQuote || daily + reserve > options.MaxDailyBuyQuote || balances.SingleOrDefault(b => b.Asset == "USDT")?.Free < reserve || !balances.Any(b => b.Asset == "USDT"))
                throw new TradingValidationException("Exposição, orçamento diário ou USDT livre insuficiente.");
        }
        else
        {
            var reserved = a.Orders.Where(o => Active(o) && o.Side == "SELL").Sum(o => o.Quantity - o.ExecutedQuantity);
            if (ManagedBtc(a) - reserved < request.Quantity || (balances.SingleOrDefault(b => b.Asset == "BTC")?.Free ?? 0) < request.Quantity)
                throw new TradingValidationException("Venda excede posição gerida ou BTC livre. Sem short e sem dupla reserva de proteção.");
        }
        var order = new SpotTestnetOrder { SessionId = a.Id, IdempotencyKey = request.IdempotencyKey,
            Side = request.Side, Type = request.Type, Quantity = request.Quantity, Price = request.Price, StopPrice = request.StopPrice,
            ReferencePrice = reference, ReservedQuote = reserve, CreatedAt = Now, UpdatedAt = Now,
            RiskSnapshotJson = JsonSerializer.Serialize(new { source = "Binance Spot Testnet", symbol = "BTCUSDT", observedPrice = market.Price,
                market.ServerTime, rules.ReceivedAt, rules = JsonSerializer.Deserialize<JsonElement>(rules.RawJson),
                options.MaxOrderQuote, options.MaxExposureQuote, options.MaxDailyBuyQuote, options.MaxDailyOrders, approvedQuote = notional, reserve }) };
        a.Orders.Add(order);
        await repository.SaveAsync(a, ct); // Durable intent BEFORE any POST.
        order.Status = "Unknown"; order.Reason = "Envio iniciado; consultar pelo clientOrderId antes de qualquer nova ação.";
        a.State = "Recovering";
        await repository.SaveAsync(a, ct); // CAS also checks pause racing the dispatch.
        try { Apply(order, await exchange.PlaceAsync(order, ct)); }
        catch (SpotExchangeException ex)
        {
            order.Status = ex.Uncertain ? "Unknown" : "REJECTED"; order.Reason = ex.Message;
            if (ex.Uncertain) { a.Paused = true; a.Reason = "Envio incerto: entradas pausadas até consulta e conciliação."; }
        }
        catch (OperationCanceledException)
        { /* The persisted Unknown survives request cancellation/process termination. */ throw; }
        await repository.SaveAsync(a, ct);
        await Reconcile(a, ct);
        return View(a);
    }
    public async Task<SpotTestnetStatus> CancelAsync(int userId, Guid orderId, CancellationToken ct)
    {
        Enabled(userId); var a = await Load(userId, ct);
        var o = a.Orders.SingleOrDefault(o => o.Id == orderId) ?? throw new KeyNotFoundException();
        o.CancelRequested = true;
        if (o.Status == "Prepared") { o.Status = "CANCELED"; o.Reason = "Intenção cancelada antes do envio."; }
        await repository.SaveAsync(a, ct); await Reconcile(a, ct); return View(a);
    }
    public async Task<SpotTestnetStatus> PauseAsync(int userId, bool paused, CancellationToken ct)
    {
        Enabled(userId); var a = await Load(userId, ct);
        if (!paused)
        {
            await Reconcile(a, ct);
            if (a.State != "Ready") throw new TradingValidationException("Retomada exige conciliação completa.");
        }
        a.Paused = paused;
        if (paused) foreach (var o in a.Orders.Where(o => Active(o) && o.Side == "BUY"))
        {
            o.CancelRequested = true;
            if (o.Status == "Prepared") { o.Status = "CANCELED"; o.Reason = "Entrada cancelada antes do envio pela pausa."; }
        }
        a.Reason = paused ? "Pausa persistida; entradas em trânsito serão consultadas e canceladas. Saídas preservadas." : "Retomada autenticada após conciliação.";
        await repository.SaveAsync(a, ct);
        if (paused) await Reconcile(a, ct);
        return View(a);
    }

    private async Task Reconcile(SpotTestnetSession a, CancellationToken ct)
    {
        a.State = "Recovering";
        // A process that died between intent and dispatch must not replay that POST.
        foreach (var o in a.Orders.Where(o => o.Status == "Prepared"))
        { o.Status = "CANCELED"; o.Reason = "Intenção não enviada; cancelada na recuperação, sem reenvio automático."; }
        foreach (var o in a.Orders.Where(o => Active(o) || o.ExecutedQuantity != o.Trades.Sum(t => t.Quantity)).ToList())
        {
            if (a.Paused && o.Side == "BUY") o.CancelRequested = true;
            var remote = await exchange.FindOrderAsync(o.ClientOrderId, ct);
            if (remote is null) { o.Status = "Unknown"; o.Reason = "Consulta ainda não encontrou a ordem; sem reenvio automático."; continue; }
            Apply(o, remote);
            if (o.CancelRequested && Active(o))
            {
                try { await exchange.CancelAsync(o.ClientOrderId, ct); }
                catch (SpotExchangeException) { /* Query is authoritative after cancel/timeout/race with fill. */ }
                var after = await exchange.FindOrderAsync(o.ClientOrderId, ct);
                if (after is not null) Apply(o, after);
            }
            if (o.ExchangeOrderId is { } id)
                foreach (var trade in await exchange.TradesAsync(id, ct)) AddTrade(a, o, trade, "REST");
        }
        var open = await exchange.OpenOrdersAsync(ct);
        var remoteAccount = await exchange.AccountAsync(ct);
        var expected = JsonSerializer.Deserialize<Dictionary<string, decimal>>(a.BaselineJson)!;
        foreach (var o in a.Orders) foreach (var t in o.Trades)
        {
            Add(expected, "BTC", o.Side == "BUY" ? t.Quantity : -t.Quantity);
            Add(expected, "USDT", o.Side == "BUY" ? -t.QuoteQuantity : t.QuoteQuantity);
            Add(expected, t.CommissionAsset, -t.Commission);
        }
        var actual = remoteAccount.Balances.ToDictionary(b => b.Asset, b => b.Free + b.Locked);
        var mismatch = expected.Keys.Union(actual.Keys).Any(asset => Math.Abs(expected.GetValueOrDefault(asset) - actual.GetValueOrDefault(asset)) > .0000000001m);
        var unknown = a.Orders.Any(o => o.Status == "Unknown" || o.ExecutedQuantity != o.Trades.Sum(t => t.Quantity));
        var foreign = open.Any(r => !a.Orders.Any(o => o.ClientOrderId == r.ClientOrderId && (o.ExchangeOrderId is null || o.ExchangeOrderId == r.OrderId)));
        a.BalancesJson = JsonSerializer.Serialize(remoteAccount.Balances);
        a.State = !remoteAccount.CanTrade || mismatch || foreign ? "Conflict" : unknown ? "Unknown" : "Ready";
        a.Reason = a.State switch { "Ready" => "Ordens, fills e saldos Testnet conferidos.", "Unknown" => "Há intenção incerta ou fills ainda ausentes. Entradas bloqueadas; nenhum POST será repetido.", _ => "Divergência externa, reset da Testnet ou permissão ausente. Entradas bloqueadas para investigação." };
        if (a.State != "Ready") a.Paused = true;
        a.ReconciledAt = Now;
        await repository.SaveAsync(a, ct);
    }

    // REST and executionReport enter the same exchange-trade-id deduplication boundary.
    public async Task RecordExecutionAsync(int userId, SpotRemoteOrder remote, SpotRemoteTrade? trade, CancellationToken ct)
    {
        Enabled(userId); var a = await Load(userId, ct);
        var o = a.Orders.SingleOrDefault(o => o.ClientOrderId == remote.ClientOrderId || o.ExchangeOrderId == remote.OrderId);
        if (o is null) { a.State = "Conflict"; a.Paused = true; a.Reason = "Evento de ordem externa desconhecida na Testnet."; }
        else { Apply(o, remote); if (trade is not null) AddTrade(a, o, trade, "UserStream"); a.State = "Recovering"; }
        await repository.SaveAsync(a, ct);
    }
    private static void Apply(SpotTestnetOrder o, SpotRemoteOrder r)
    {
        if (o.ClientOrderId != r.ClientOrderId || o.Side != r.Side || o.Type != r.Type || o.Quantity != r.Quantity ||
            o.ExchangeOrderId is { } previous && previous != r.OrderId || r.OrderId < 0 || r.ExecutedQuantity < 0 || r.ExecutedQuantity > o.Quantity ||
            r.Status is not ("NEW" or "PARTIALLY_FILLED" or "FILLED" or "CANCELED" or "PENDING_CANCEL" or "REJECTED" or "EXPIRED" or "EXPIRED_IN_MATCH"))
            throw new TradingValidationException("Resposta da Testnet não corresponde à intenção persistida.");
        o.ExchangeOrderId = r.OrderId;
        // Old stream frames must never regress cumulative execution or terminal state.
        if (r.ExecutedQuantity < o.ExecutedQuantity) return;
        var terminal = !Active(o);
        o.ExecutedQuantity = r.ExecutedQuantity;
        if (!terminal || r.Status == "FILLED") o.Status = r.Status;
        o.UpdatedAt = Now;
        o.Reason = "Estado confirmado pela Testnet; proteção condicional só existe quando confirmada pela bolsa.";
    }
    private static void AddTrade(SpotTestnetSession a, SpotTestnetOrder o, SpotRemoteTrade t, string source)
    {
        if (t.OrderId != o.ExchangeOrderId || t.IsBuyer != (o.Side == "BUY") || t.Id < 0 || t.Quantity <= 0 || t.Price <= 0 || t.QuoteQuantity <= 0 || t.Commission < 0 || string.IsNullOrWhiteSpace(t.CommissionAsset))
            throw new TradingValidationException("Execução externa incompatível com a ordem.");
        var prior = a.Orders.SelectMany(x => x.Trades).SingleOrDefault(x => x.ExchangeTradeId == t.Id);
        if (prior is not null)
        {
            if (prior.OrderId != o.Id || prior.Quantity != t.Quantity || prior.QuoteQuantity != t.QuoteQuantity || prior.Commission != t.Commission || prior.CommissionAsset != t.CommissionAsset || prior.Price != t.Price)
                throw new TradingValidationException("Trade ID repetido com conteúdo divergente.");
            return;
        }
        o.Trades.Add(new() { SessionId = a.Id, OrderId = o.Id, ExchangeTradeId = t.Id, Time = t.Time, Price = t.Price,
            Quantity = t.Quantity, QuoteQuantity = t.QuoteQuantity, Commission = t.Commission, CommissionAsset = t.CommissionAsset, Source = source });
    }
    private static void Add(Dictionary<string, decimal> map, string asset, decimal delta) => map[asset] = map.GetValueOrDefault(asset) + delta;
    public static decimal ManagedBtc(SpotTestnetSession a) => a.Orders.Sum(o => o.Trades.Sum(t => (o.Side == "BUY" ? t.Quantity : -t.Quantity) - (t.CommissionAsset == "BTC" ? t.Commission : 0)));
    private static bool HasFullStop(SpotTestnetSession a) => a.Orders.Where(o => o.Side == "SELL" && o.Type == "STOP_LOSS" && o.ExchangeOrderId is not null && o.Status is "NEW" or "PARTIALLY_FILLED").Sum(o => o.Quantity - o.ExecutedQuantity) >= ManagedBtc(a);
    private SpotTestnetStatus View(SpotTestnetSession? a) => new(options.Enabled, options.CredentialsPresent, false, "Testnet",
        !options.Enabled ? "Disabled" : !options.CredentialsPresent ? "MissingCredentials" : a?.State == "Ready" && a.ReconciledAt < Now.AddSeconds(-2 * options.PollSeconds) ? "Stale" : a?.State ?? "NotConnected",
        !options.Enabled || !options.CredentialsPresent ? "Produção bloqueada. Configure exclusivamente credenciais Testnet no servidor para conectar." : a?.Reason ?? "Conexão exclusiva à Spot Testnet; contas paper não são promovidas.", !options.Enabled || !options.CredentialsPresent || (a?.Paused ?? true),
        a?.ReconciledAt, a is null ? 0 : ManagedBtc(a), a is null ? Array.Empty<SpotBalance>() : JsonSerializer.Deserialize<List<SpotBalance>>(a.BalancesJson)!,
        a?.Orders.OrderByDescending(Active).ThenByDescending(o => o.CreatedAt).Take(100).Select(o => new SpotOrderDto(o.Id, o.ClientOrderId, o.ExchangeOrderId,
            o.Side, o.Type, o.Status, o.Reason, o.Quantity, o.Price, o.StopPrice, o.ExecutedQuantity, o.CancelRequested, o.CreatedAt,
            o.Trades.Select(t => new SpotTradeDto(t.ExchangeTradeId, t.Time, t.Price, t.Quantity, t.QuoteQuantity, t.Commission, t.CommissionAsset, t.Source)).ToList(), o.RiskSnapshotJson)).ToList() ?? new(),
        a is null || ManagedBtc(a) <= 0 ? "Sem posição gerida." : HasFullStop(a) ? "Stop confirmado na Testnet para a posição gerida; execução e preço não são garantidos." : "Posição sem stop integral confirmado. Novas entradas bloqueadas acima do mínimo notional.");
}
