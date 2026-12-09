using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public sealed class TradingService(ITradingRepository repository, ITradingDatasetSource source,
    IPaperRepository? paper = null, TimeProvider? clock = null, PaperOptions? paperOptions = null)
{
    public async Task<IReadOnlyList<TradingSummaryDto>> ListAsync(int userId, CancellationToken ct)
        => (await repository.ListAsync(userId, ct)).SelectMany(a => a.Wallets.Select(w => Summary(a, w))).ToList();

    // Compact, owner-scoped view: the repository loads only the latest decision per
    // wallet. Do not fetch historical candles/ledgers separately for every robot.
    public async Task<IReadOnlyList<OfficeWalletDesk>> OfficeDesksAsync(int userId, CancellationToken ct)
    {
        var desks = new List<OfficeWalletDesk>();
        foreach (var account in await repository.ListAsync(userId, ct)) {
            if (account.Wallets.Count == 0) continue;
            var summaries = account.Wallets.ToDictionary(w => w.Id, w => Summary(account, w));
            var capital = account.Wallets.Sum(w => w.InitialCash);
            var accountLimit = capital * account.Wallets.Min(w => TradingEngine.Parameters(w).MaxExposureFraction);
            var exposure = account.Wallets.Sum(w => summaries[w.Id].Equity - w.Cash);
            var dailyLimit = capital * account.Wallets.Min(w => TradingEngine.Parameters(w).MaxDailyLossFraction);
            var ordersLimit = account.Wallets.Min(w => TradingEngine.Parameters(w).MaxOrdersPerDay);
            foreach (var wallet in account.Wallets.OrderBy(w => w.Id)) {
                var summary = summaries[wallet.Id]; var p = TradingEngine.Parameters(wallet);
                var decision = wallet.Decisions.MaxBy(d => d.OpenTime);
                var feed = wallet.FeedState;
                if (account.Environment == "Paper" && account.Paper is { } session && feed == "Ready") {
                    var options = paperOptions ?? new();
                    feed = !options.Enabled || !session.Enabled ? "Disabled" : session.State;
                    if (feed == "Ready" && (session.LastEventTime is null ||
                        (clock ?? TimeProvider.System).GetUtcNow().ToUnixTimeMilliseconds() - session.LastEventTime > options.MaxEventAgeSeconds * 1000L ||
                        clock is IPaperClockCalibration { IsSynchronized: false })) feed = "Stale";
                }
                var state = account.Paused ? "Paused" : feed is not ("Replay" or "Ready") ? "FeedBlocked" :
                    decision is null ? "WaitingData" : decision.Signal == "AGUARDAR" ? "WaitingSignal" :
                    decision.Signal == "COMPRAR" && !decision.RiskAllowed ? "RiskBlocked" : "Monitoring";
                var ownExposure = summary.Equity - wallet.Cash;
                var remaining = Math.Max(0, Math.Min(Math.Min(wallet.InitialCash, summary.Equity) * p.MaxExposureFraction - ownExposure, accountLimit - exposure));
                desks.Add(new(wallet.Id, account.Id, account.Environment, wallet.StrategyVersion, summary.Symbol, summary.Interval,
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(wallet.ParametersJson))), p,
                    wallet.InitialCash, summary.Equity, TradingEngine.Money(summary.Equity - wallet.InitialCash), wallet.RealizedPnl,
                    TradingEngine.Money(summary.Equity - wallet.Cash - wallet.LockedCash - wallet.CostBasis), wallet.Fees,
                    wallet.Cash, wallet.LockedCash, wallet.Quantity, wallet.LockedQuantity, TradingEngine.Money(remaining),
                    TradingEngine.Money(accountLimit), TradingEngine.Money(exposure), TradingEngine.Money(dailyLimit), ordersLimit,
                    account.Paused, feed, state, decision?.Signal ?? "SEM_DECISAO", decision?.Reason ?? "Aguardando a primeira decisão da carteira.",
                    decision?.RiskReason ?? "Nenhuma avaliação de entrada registrada.", decision?.CloseTime, wallet.UpdatedAt));
            }
        }
        return desks.OrderBy(d => d.WalletId).ToList();
    }

    public async Task<TradingDetailDto> CreateAsync(int userId, CreateTradingWalletRequest req, CancellationToken ct)
    {
        TradingEngine.Validate(req.Parameters);
        if (req.StrategyVersion is not ("trend-sma-v1" or "mean-reversion-v1")) throw new TradingValidationException("Estratégia desconhecida.");
        if (req.AccountId is null && (await repository.ListAsync(userId, ct)).Count >= 20)
            throw new TradingValidationException("Máximo de vinte contas de replay neste incremento.");
        var dataset = await source.DemoAsync(ct);
        TradingEngine.ValidateCandles(Candles(dataset));
        if (await repository.DatasetAsync(dataset.Id, ct) is null) await repository.AddDatasetAsync(dataset, ct);
        var account = req.AccountId is { } id ? await repository.GetAsync(userId, id, ct) ?? throw new KeyNotFoundException() :
            new TradingAccount { UserId = userId };
        if (account.Environment != "Replay") throw new TradingValidationException("Carteiras paper são criadas juntas em uma conta própria.");
        if (account.Wallets.Count >= 4) throw new TradingValidationException("Máximo de quatro carteiras neste incremento.");
        if (account.Wallets.Any(w => w.LastOpenTime is not null))
            throw new TradingValidationException("Crie as estratégias da mesma conta antes de iniciar o replay. Para outro início, use uma nova conta.");
        if (account.Wallets.Any(w => w.StrategyVersion == req.StrategyVersion))
            throw new TradingValidationException("Use uma conta separada para outra versão de parâmetros da mesma estratégia.");
        var wallet = new TradingWallet { AccountId = account.Id, DatasetId = dataset.Id, StrategyVersion = req.StrategyVersion,
            ParametersJson = JsonSerializer.Serialize(req.Parameters), InitialCash = req.Parameters.InitialCash,
            Cash = req.Parameters.InitialCash, HighWater = req.Parameters.InitialCash, UpdatedAt = DateTimeOffset.UtcNow };
        account.Wallets.Add(wallet);
        if (req.AccountId is null) await repository.AddAccountAsync(account, ct); else await repository.SaveAsync(account, ct);
        return Detail(account, wallet, dataset);
    }

    public async Task<TradingDetailDto> GetAsync(int userId, Guid walletId, CancellationToken ct)
    {
        var (a, w, d) = await Load(userId, walletId, ct);
        return a.Environment == "Paper" ? await PaperDetail(a, w, d, ct) : Detail(a, w, d);
    }

    public async Task<TradingDetailDto> ReplayAsync(int userId, Guid walletId, int events, CancellationToken ct)
    {
        if (events is < 1 or > 2000) throw new TradingValidationException("Quantidade de eventos deve estar entre 1 e 2000.");
        var (a, w, d) = await Load(userId, walletId, ct);
        RequireReplay(a);
        var candles = Candles(d);
        var next = 0;
        while (next < candles.Count && candles[next].OpenTime <= w.LastOpenTime) next++;
        // Bounded batches allow pause to win between events. Each event is durable on its own.
        for (var i = next; i < Math.Min(candles.Count, next + events); i++)
        {
            ct.ThrowIfCancellationRequested();
            // All strategies in one account share the same simulated clock. Advancing one
            // cannot let another strategy use balances or positions from its future.
            foreach (var wallet in a.Wallets.OrderBy(x => x.StrategyVersion, StringComparer.Ordinal))
            {
                TradingEngine.Process(a, wallet, candles, i);
                wallet.UpdatedAt = DateTimeOffset.UtcNow;
            }
            await repository.SaveAsync(a, ct);
        }
        return Detail(a, w, d);
    }

    public async Task<TradingDetailDto> RepeatAsync(int userId, Guid walletId, CancellationToken ct)
    {
        var (a, w, d) = await Load(userId, walletId, ct);
        RequireReplay(a);
        var candles = Candles(d);
        var i = candles.ToList().FindIndex(x => x.OpenTime == w.LastOpenTime);
        if (i >= 0 && TradingEngine.Process(a, w, candles, i)) await repository.SaveAsync(a, ct);
        return Detail(a, w, d);
    }

    public async Task<TradingDetailDto> PauseAsync(int userId, Guid walletId, bool paused, CancellationToken ct)
    {
        var (a, w, d) = await Load(userId, walletId, ct);
        var reconciled = a.Environment == "Paper" ? await PaperReconciles(a, ct) : a.Wallets.All(TradingEngine.Reconciles);
        var freshPaper = (paperOptions ?? new()).Enabled && clock is not IPaperClockCalibration { IsSynchronized: false } && a.Paper?.LastEventTime is { } time && (clock ?? TimeProvider.System).GetUtcNow().ToUnixTimeMilliseconds() - time <= (paperOptions ?? new()).MaxEventAgeSeconds * 1000L;
        if (!paused && (!reconciled || a.Wallets.Any(x => x.FeedState is not ("Replay" or "Ready")) || (a.Environment == "Paper" && !freshPaper)))
            throw new TradingValidationException("Retomada exige conciliação e recomposição do feed de todas as carteiras.");
        a.Paused = paused; a.PauseReason = paused ? "Pausa de emergência solicitada pelo operador autenticado." : "";
        foreach (var wallet in a.Wallets)
        {
            wallet.UpdatedAt = DateTimeOffset.UtcNow;
            if (paused) TradingEngine.CancelEntries(wallet, a.PauseReason);
        }
        await repository.SaveAsync(a, ct);
        return a.Environment == "Paper" ? await PaperDetail(a, w, d, ct) : Detail(a, w, d);
    }

    public async Task<TradingDetailDto> FeedTestAsync(int userId, Guid walletId, bool disconnected, CancellationToken ct)
    {
        var (a, w, d) = await Load(userId, walletId, ct);
        RequireReplay(a);
        var candles = Candles(d);
        if (!disconnected && candles.Zip(candles.Skip(1)).Any(x => x.First.OpenTime + TradingEngine.Hour != x.Second.OpenTime))
            throw new TradingValidationException("Snapshot contém lacunas; recomposição indisponível.");
        w.FeedState = disconnected ? "Disconnected" : "Replay";
        w.UpdatedAt = DateTimeOffset.UtcNow;
        w.FeedReason = disconnected ? "Perda de conexão injetada no replay. Entradas bloqueadas; proteções simuladas preservadas." :
            "Janela recomposta a partir do snapshot imutável. Este ambiente continua sendo replay.";
        if (disconnected) TradingEngine.CancelEntries(w, w.FeedReason);
        await repository.SaveAsync(a, ct);
        return Detail(a, w, d);
    }

    private async Task<(TradingAccount, TradingWallet, TradingDataset)> Load(int userId, Guid walletId, CancellationToken ct)
    {
        var a = await repository.FindWalletAsync(userId, walletId, ct) ?? throw new KeyNotFoundException();
        var w = a.Wallets.Single(x => x.Id == walletId);
        var d = await repository.DatasetAsync(w.DatasetId, ct) ?? throw new InvalidOperationException("Snapshot ausente.");
        // Never rely on collection ordering returned by a database.
        foreach (var wallet in a.Wallets)
        {
            wallet.Decisions = wallet.Decisions.OrderBy(x => x.OpenTime).ToList();
            foreach (var decision in wallet.Decisions) decision.Orders = decision.Orders.OrderBy(x => x.EligibleOpenTime).ToList();
        }
        return (a, w, d);
    }
    public static IReadOnlyList<Candle> Candles(TradingDataset d) => JsonSerializer.Deserialize<List<Candle>>(d.CandlesJson)!;
    private static TradingSummaryDto Summary(TradingAccount a, TradingWallet w) => new(a.Id, w.Id, a.Environment,
        w.StrategyVersion, w.QuoteAsset == "BRL" ? "BTCBRL" : "BTCUSDT", "1h", w.InitialCash, a.Paper is { LastPrice: > 0 } p ? TradingEngine.Equity(w, p.LastPrice) : w.Decisions.MaxBy(x => x.OpenTime)?.Equity ?? w.InitialCash,
        w.RealizedPnl, w.Fees, a.Paused, w.FeedState, w.LastOpenTime, w.UpdatedAt);
    private static TradingDetailDto Detail(TradingAccount a, TradingWallet w, TradingDataset d, bool? reconciledOverride = null, PaperStatusDto? status = null)
    {
        var candles = Candles(d);
        var price = a.Paper is { LastPrice: > 0 } session ? session.LastPrice : candles.FirstOrDefault(x => x.OpenTime == w.LastOpenTime)?.Close ?? 0m;
        var p = TradingEngine.Parameters(w);
        var reconciled = reconciledOverride ?? a.Wallets.All(TradingEngine.Reconciles);
        var walletExposure = (w.Quantity + w.LockedQuantity) * price + w.LockedCash;
        var accountExposure = a.Wallets.Sum(x => (x.Quantity + x.LockedQuantity) * price + x.LockedCash);
        var accountLimit = a.Wallets.Sum(x => x.InitialCash) * a.Wallets.Min(x => TradingEngine.Parameters(x).MaxExposureFraction);
        var remaining = Math.Max(0, Math.Min(Math.Min(w.InitialCash, TradingEngine.Equity(w, price)) * p.MaxExposureFraction - walletExposure,
            accountLimit - accountExposure));
        return new(Summary(a, w), w.FeedReason, p, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(w.ParametersJson))),
            w.Cash, w.LockedCash, w.Quantity, w.LockedQuantity, TradingEngine.Money((w.Quantity + w.LockedQuantity) * price - w.CostBasis),
            TradingEngine.Money(remaining),
            reconciled, reconciled ? "Caixa, ativos, reservas, taxas e resultado conferem com as execuções." : "Divergência no razão. Novas entradas bloqueadas.",
            w.Quantity + w.LockedQuantity > 0 ? "Proteção simulada pelo replay; nenhuma confirmação de corretora." : "Sem posição aberta.",
            0m, new(d.Id, d.Exchange, d.Symbol, d.Interval, d.BaseAsset, d.QuoteAsset, d.VolumeUnit, d.Source, d.SourceChecksum, candles.Count, candles),
            w.Decisions.OrderBy(x => x.OpenTime).Select(x => new DecisionDto(x.Id, x.OpenTime, x.CloseTime, x.Signal, x.Reason, x.Fast, x.Slow,
                x.RiskAllowed, x.RiskReason, x.PlannedLoss, x.Equity, x.Benchmark, x.DrawdownPct, x.Cash, x.Quantity,
                x.Orders.OrderBy(o => o.EligibleOpenTime).Select(o => new OrderDto(o.Id, o.Side, o.Kind, o.Status, o.Reason, o.Quantity, o.ReservedCash, o.StopPrice,
                    o.TargetPrice, o.EligibleOpenTime, o.Fills.Select(f => new FillDto(f.Id, f.Time, f.Price, f.Quantity, f.Commission,
                        f.CommissionAsset, f.CashDelta, f.AssetDelta, f.RealizedPnl, f.ObservationId, f.ReferencePrice)).ToList())).ToList(), x.ObservationId)).ToList(), status);
    }

    private static void RequireReplay(TradingAccount a)
    { if (a.Environment != "Replay") throw new TradingValidationException("Reprodução e falha injetada são exclusivas de Replay. O paper é dirigido pelo feed público."); }

    private async Task<bool> PaperReconciles(TradingAccount a, CancellationToken ct)
    {
        var totals = await paper!.LedgerAsync(a.Id, ct);
        return a.Wallets.All(w => TradingEngine.Reconciles(w, totals.Single(t => t.WalletId == w.Id)));
    }
    private async Task<TradingDetailDto> PaperDetail(TradingAccount a, TradingWallet w, TradingDataset d, CancellationToken ct)
    {
        var s = a.Paper!; var now = (clock ?? TimeProvider.System).GetUtcNow(); var options = paperOptions ?? new();
        var age = s.LastEventTime is { } time ? (now.ToUnixTimeMilliseconds() - time) / 1000d : (double?)null;
        var calibration = clock as IPaperClockCalibration;
        var state = !options.Enabled ? "Disabled" : s.State == "Ready" && (age is null || age > options.MaxEventAgeSeconds || calibration?.IsSynchronized == false) ? "Stale" : s.State;
        var reason = state == "Stale" ? "Sem evento fresco; novas entradas exigem feed e janela completos." : s.Reason;
        var candles = await paper!.WindowAsync(d.Id, PaperData.HourFloor(now), 300, ct);
        var view = new TradingDataset { Id = d.Id, Exchange = d.Exchange, Symbol = d.Symbol, Interval = d.Interval,
            BaseAsset = d.BaseAsset, QuoteAsset = d.QuoteAsset, VolumeUnit = d.VolumeUnit, Source = d.Source,
            SourceChecksum = d.SourceChecksum, CandlesJson = JsonSerializer.Serialize(candles), ImportedAt = d.ImportedAt };
        return Detail(a, w, view, await PaperReconciles(a, ct), new(state, reason, s.ActivatedAt, s.LastReceivedAt,
            s.LastEventTime, s.LastRecoveryAt, s.LastPrice, age, s.Reconnections, s.DuplicateEvents, s.RejectedEvents, options.Enabled,
            calibration?.OffsetMilliseconds, calibration?.IsSynchronized ?? true));
    }

    public async Task<TradingObservation> ObservationAsync(int userId, Guid walletId, string observationId, CancellationToken ct)
    {
        var (_, w, _) = await Load(userId, walletId, ct);
        if (w.BenchmarkObservationId != observationId && !w.Decisions.Any(d => d.ObservationId == observationId || d.Orders.Any(o => o.Fills.Any(f => f.ObservationId == observationId))))
            throw new KeyNotFoundException();
        return await paper!.ObservationAsync(observationId, ct) ?? throw new KeyNotFoundException();
    }
}
