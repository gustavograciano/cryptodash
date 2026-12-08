using System.Text.Json;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public sealed class PaperService(ITradingRepository trading, IPaperRepository repository, TimeProvider clock, PaperOptions options, IAiPaperFreezeGate? frozenGate = null)
{
    public async Task<TradingAccount> CreateAsync(int userId, CreatePaperRequest request, CancellationToken ct)
    {
        if (!options.Enabled) throw new TradingValidationException("Worker paper desabilitado nesta instalação.");
        TradingEngine.Validate(request.Parameters);
        if ((await trading.ListAsync(userId, ct)).Count >= 20) throw new TradingValidationException("Limite de vinte contas virtuais atingido.");
        var now = clock.GetUtcNow();
        if (await trading.DatasetAsync(PaperData.DatasetId, ct) is null) await trading.AddDatasetAsync(PaperData.Dataset(now), ct);
        var account = new TradingAccount { UserId = userId, Environment = "Paper", Paper = new() { ActivatedAt = now } };
        foreach (var strategy in new[] { "trend-sma-v1", "mean-reversion-v1" })
            account.Wallets.Add(new TradingWallet { AccountId = account.Id, DatasetId = PaperData.DatasetId, StrategyVersion = strategy,
                ParametersJson = JsonSerializer.Serialize(request.Parameters), InitialCash = request.Parameters.InitialCash,
                Cash = request.Parameters.InitialCash, HighWater = request.Parameters.InitialCash, BenchmarkCash = request.Parameters.InitialCash,
                FeedState = "Recovering", FeedReason = account.Paper.Reason, UpdatedAt = now });
        account.Paper.AccountId = account.Id;
        await trading.AddAccountAsync(account, ct);
        return account;
    }

    public static bool NeedsRecovery(TradingAccount a, PaperMarketEvent e)
    {
        var p = a.Paper!;
        if (p.State != "Ready") return true;
        if (e.IsClosed && p.LastClosedOpenTime >= e.Candle.OpenTime) return false;
        return p.LastClosedOpenTime != e.Candle.OpenTime - TradingEngine.Hour;
    }

    public async Task<long> RecoveryFromAsync(IReadOnlyList<Guid> accounts, CancellationToken ct)
    {
        var from = PaperData.HourFloor(clock.GetUtcNow()) - 201 * TradingEngine.Hour;
        foreach (var id in accounts)
        {
            var a = await repository.LoadAsync(id, ct);
            if (a?.Paper?.LastClosedOpenTime is { } last) from = Math.Min(from, last - 200 * TradingEngine.Hour);
        }
        return Math.Max(0, from);
    }

    public async Task MarkUnavailableAsync(Guid id, string state, string reason, CancellationToken ct)
    {
        var a = await repository.LoadAsync(id, ct);
        if (a?.Paper is null) return;
        if (a.Paper.State == "Conflict" && state != "Conflict") return;
        if (state == "Disconnected" && a.Paper.State != "Disconnected") a.Paper.Reconnections++;
        SetState(a, state, reason);
        foreach (var w in a.Wallets) TradingEngine.CancelEntries(w, reason);
        await trading.SaveAsync(a, ct);
    }

    public async Task<bool> RecoverAsync(Guid id, CancellationToken ct)
    {
        var a = await repository.LoadAsync(id, ct);
        if (a?.Paper is null) return false;
        var datasetId = a.Wallets.Select(w => w.DatasetId).Distinct().Single();
        if (a.Paper.State == "Conflict") return false;
        if (clock is IPaperClockCalibration { IsSynchronized: false })
        { SetState(a, "Recovering", "Aguardando sincronização válida do horário público."); await trading.SaveAsync(a, ct); return false; }
        var now = clock.GetUtcNow();
        var latest = PaperData.HourFloor(now) - TradingEngine.Hour;
        var maxPeriod = a.Wallets.Max(w => TradingEngine.Parameters(w).SlowPeriod);
        var from = a.Paper.LastClosedOpenTime is { } last ? last + TradingEngine.Hour : latest - maxPeriod * TradingEngine.Hour;
        var rows = await repository.RangeAsync(datasetId, from, latest, ct);
        var window = (await repository.WindowAsync(datasetId, from - TradingEngine.Hour, maxPeriod, ct)).ToList();
        var totals = await repository.LedgerAsync(id, ct);
        var reconciled = a.Wallets.All(w => TradingEngine.Reconciles(w, totals.Single(t => t.WalletId == w.Id)));
        SetState(a, reconciled ? "Recovering" : "Conflict", reconciled
            ? "Recompondo candles fechados; ordens históricas não são executadas." : "Divergência no razão da conta paper.");
        foreach (var w in a.Wallets) TradingEngine.CancelEntries(w, a.Paper.Reason);
        var expected = from;
        foreach (var c in rows)
        {
            if (c.OpenTime != expected) break;
            window.Add(c);
            foreach (var w in a.Wallets.OrderBy(w => w.StrategyVersion, StringComparer.Ordinal))
            {
                if (AiPaperPolicy.Is(w)) w.LastOpenTime = c.OpenTime;
                else TradingEngine.RecordClosed(a, w, window, window.Count - 1, reconciled, allowOrders: false);
                w.UpdatedAt = now;
            }
            a.Paper.LastClosedOpenTime = c.OpenTime;
            await trading.SaveAsync(a, ct);
            if (window.Count > maxPeriod) window.RemoveAt(0);
            expected += TradingEngine.Hour;
        }
        var tail = await repository.WindowAsync(datasetId, latest, maxPeriod, ct);
        var complete = reconciled && a.Paper.LastClosedOpenTime == latest && tail.Count == maxPeriod &&
            tail[^1].OpenTime == latest && !tail.Zip(tail.Skip(1)).Any(x => x.First.OpenTime + TradingEngine.Hour != x.Second.OpenTime);
        if (a.Paper.State != "Conflict") SetState(a, complete ? "Ready" : rows.Count == 256 ? "Recovering" : "Gap", complete
            ? "Janela recomposta e razão conferido. Aguardando observação pública fresca." : "Histórico incompleto; novas entradas bloqueadas até recomposição.");
        a.Paper.LastRecoveryAt = now;
        await trading.SaveAsync(a, ct);
        return complete;
    }

    public async Task<bool> AcceptAsync(Guid id, PaperMarketEvent e, CancellationToken ct)
    {
        TradingEngine.ValidateCandle(e.Candle);
        var now = clock.GetUtcNow();
        var age = now.ToUnixTimeMilliseconds() - e.EventTime;
        var fresh = clock is not IPaperClockCalibration { IsSynchronized: false } && age >= -5000 && age <= options.MaxEventAgeSeconds * 1000L && e.EventTime >= e.Candle.OpenTime &&
            (e.IsClosed ? e.EventTime >= e.Candle.CloseTime && e.EventTime - e.Candle.CloseTime <= options.MaxEventAgeSeconds * 1000L
                        : e.EventTime <= e.Candle.CloseTime + 5000);
        var a = await repository.LoadAsync(id, ct);
        if (a?.Paper is null) return false;
        var session = a.Paper;
        var datasetId = e.Symbol switch { "BTCUSDT" => PaperData.DatasetId, "BTCBRL" => AiPaperPolicy.DatasetId, _ => "" };
        if (datasetId == "" || a.Wallets.Any(w => w.DatasetId != datasetId)) {
            session.RejectedEvents++; await trading.SaveAsync(a, ct); return false;
        }
        // Public rows commit separately after pair validation, before financial changes.
        // Account concurrency still protects the later economic commit.
        if (fresh && e.IsClosed) await repository.StoreCandlesAsync(datasetId, new[] { e.Candle }, "Binance WebSocket", now, ct);
        if (session.State == "Conflict" || e.EventTime < session.ActivatedAt.ToUnixTimeMilliseconds())
        {
            session.RejectedEvents++;
            await trading.SaveAsync(a, ct); return false;
        }
        if (!fresh)
        {
            session.RejectedEvents++; SetState(a, "Stale", "Evento vencido ou futuro; preço não autorizado para novas entradas.");
            foreach (var w in a.Wallets) TradingEngine.CancelEntries(w, session.Reason);
            await trading.SaveAsync(a, ct); return false;
        }
        if (session.LastEventTime >= e.EventTime)
        {
            session.DuplicateEvents++;
            await trading.SaveAsync(a, ct); return false;
        }
        if (NeedsRecovery(a, e))
        {
            if (session.State == "Ready") SetState(a, "Gap", "Fechamento ausente no stream. Novas entradas aguardam REST e recomposição.");
            foreach (var w in a.Wallets) TradingEngine.CancelEntries(w, session.Reason);
        }
        var totals = await repository.LedgerAsync(id, ct);
        var reconciled = a.Wallets.All(w => TradingEngine.Reconciles(w, totals.Single(t => t.WalletId == w.Id)));
        if (!reconciled) SetState(a, "Conflict", "Divergência no razão da conta paper. Intervenção necessária.");
        if (a.AiScenario is { } expired && e.EventTime >= expired.EndsAt) {
            a.Paused = true;
            foreach (var w in a.Wallets) TradingEngine.CancelAiPaperIntents(w);
        }
        if (a.AiScenario is not null && frozenGate is not null) {
            foreach (var wallet in a.Wallets)
                if (await frozenGate.IssueAsync(a.UserId, wallet.Id, AiPaperFrozenProfile.Hash(wallet.ParametersJson), ct) is not null) {
                    a.Paused = true; TradingEngine.CancelAiPaperIntents(wallet);
                }
        }
        var traced = false;
        if (reconciled && session.State != "Conflict")
        {
            foreach (var w in a.Wallets.OrderBy(w => w.StrategyVersion, StringComparer.Ordinal))
                traced |= TradingEngine.ObservePaper(a, w, e, reconciled);
            if (e.IsClosed && session.State == "Ready" && session.LastClosedOpenTime < e.Candle.OpenTime)
            {
                var period = a.Wallets.Max(w => TradingEngine.Parameters(w).SlowPeriod);
                var history = await repository.WindowAsync(datasetId, e.Candle.OpenTime, period, ct);
                foreach (var w in a.Wallets.OrderBy(w => w.StrategyVersion, StringComparer.Ordinal)) {
                    if (AiPaperPolicy.Is(w)) w.LastOpenTime = e.Candle.OpenTime;
                    else TradingEngine.RecordClosed(a, w, history, history.Count - 1, reconciled, observationId: e.Key);
                }
                session.LastClosedOpenTime = e.Candle.OpenTime; traced = true;
            }
        }
        if (a.AiScenario is { } scenario && e.EventTime < scenario.EndsAt) {
            scenario.LastMarkAt = e.EventTime; scenario.LastPriceBrl = e.Candle.Close;
            scenario.LastEquityBrl = TradingEngine.Equity(a.Wallets.Single(), e.Candle.Close);
        }
        if (traced) await repository.StageObservationAsync(e, ct);
        session.LastEventTime = e.EventTime; session.LastReceivedAt = now; session.LastPrice = e.Candle.Close;
        foreach (var w in a.Wallets) w.UpdatedAt = now;
        await trading.SaveAsync(a, ct);
        return traced;
    }

    private static void SetState(TradingAccount a, string state, string reason)
    {
        a.Paper!.State = state; a.Paper.Reason = reason;
        foreach (var w in a.Wallets) { w.FeedState = state; w.FeedReason = reason; }
    }
}
