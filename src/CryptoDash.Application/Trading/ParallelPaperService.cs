using System.Text.Json;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public sealed class ParallelPaperService(IParallelPaperRepository repository, IParallelPaperParent parent, ITradingRepository trading,
    IAiPaperQuoteFeed quotes, AiPaperService reports, OfficeAgentService agents, AiPaperFrozenProfile profile,
    ParallelPaperOptions options, OfficeAgentOptions agentOptions, IOfficeAgentStore budget, TimeProvider clock)
{
    public async Task<ParallelPaperReport?> CurrentAsync(int userId, CancellationToken ct) {
        if (!options.Enabled || userId != agentOptions.OwnerUserId) throw new KeyNotFoundException();
        var experiment = await repository.FindAsync(userId, ct);
        if (experiment is null) return null;
        var sleeves = new List<ParallelPaperSleeve>();
        foreach (var (agent, wallet) in new[] { ("nova", experiment.NovaWalletId), ("lyra", experiment.LyraWalletId) }) {
            var report = await reports.GetAsync(userId, wallet, ct); var crew = await agents.GetAsync(userId, wallet, ct);
            IReadOnlyList<AiPaperFinancialGate>? previews = null;
            if (experiment.Protocol == SignalFinancialProtocol.Experiment) {
                var account = await trading.FindWalletAsync(userId, wallet, ct) ?? throw new KeyNotFoundException();
                var w = account.Wallets.Single(x => x.Id == wallet); var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
                var slots = await repository.OrderSlotsAsync(userId, OfficeAgentPolicy.Day(now), ct);
                previews = new[] { "BUY", "SELL" }.Select(action => {
                    var gate = TradingEngine.PreviewAiPaper(account, w, action, account.Paper?.LastPrice ?? 0, now, report.Wallet.Reconciled);
                    return report.Freeze?.State != "Frozen" ? gate with { Allowed = false, Code = "RulesChanged", Reason = "Congelamento divergente." } :
                        now >= experiment.EndsAt ? gate with { Allowed = false, Code = "ExperimentEnded", Reason = "Período encerrado." } :
                        clock is IPaperClockCalibration { IsSynchronized: false } ? gate with { Allowed = false, Code = "ClockUnsynchronized", Reason = "Relógio do mercado sem sincronização." } :
                        slots >= ParallelPaperPolicy.MaxIntentsPerDay ? gate with { Allowed = false, Code = "JointIntentLimit", Reason = "Teto conjunto de seis intenções IA atingido; proteções preservadas." } :
                        account.Paper?.State != "Ready" || report.MarkState != "Live" || account.Paper.LastEventTime is not { } at || now - at is < -5000 or > 15000
                            ? gate with { Allowed = false, Code = "QuoteStale", Reason = "Cotação ou sessão de execução indisponível; revalidar antes de ordenar." } : gate;
                }).ToArray();
            }
            sleeves.Add(new(agent, agent == "nova" ? "Nova" : "Lyra", agent == "nova" ? "Tendência · cruzamento SMA 5/20 · 15m" : "Reversão · bandas de ±1% sobre SMA20 · 15m", report, crew.AutoEvaluation, previews));
        }
        var b = await budget.BudgetAsync(OfficeAgentPolicy.Day(clock.GetUtcNow().ToUnixTimeMilliseconds()), ct);
        var a = sleeves.Select(x => x.Report.Attribution!).ToArray();
        return new(experiment, sleeves, new(1500, sleeves.Sum(x => x.Report.Scenario.LastEquityBrl), a.Sum(x => x.TradingResultBrl),
            a.Sum(x => x.RealizedBrl), a.Sum(x => x.UnrealizedBrl), a.Sum(x => x.AiCostBrl), a.Sum(x => x.UncertainAiCostBrl),
            a.Sum(x => x.ConservativeNetBrl), sleeves.Sum(x => x.Report.HoldBenchmarkBrl), a.Sum(x => x.IncrementalNetBrl),
            sleeves.Sum(x => x.Report.Wallet.Decisions.SelectMany(d => d.Orders).SelectMany(o => o.Fills).Count(f => f.Time <= x.Report.Scenario.LastMarkAt))),
            agentOptions.DailyBudgetUsd, b.SpentMicros / 1000000m, b.ReservedMicros / 1000000m);
    }
    public async Task<ParallelPaperReport> StartAsync(int userId, CancellationToken ct) {
        if (!options.Enabled || userId != agentOptions.OwnerUserId) throw new KeyNotFoundException();
        if (await repository.FindAsync(userId, ct) is not null) return (await CurrentAsync(userId, ct))!;
        if (agentOptions.DailyBudgetUsd != 10) throw new TradingValidationException("O paralelo exige teto compartilhado de US$10/dia UTC.");
        var anchor = await parent.AnchorAsync(userId, options.ParentWalletId, ct);
        var quote = await quotes.QuoteAsync(ct); var now = clock.GetUtcNow(); var at = now.ToUnixTimeMilliseconds();
        if (at >= anchor.EndsAt || anchor.EndsAt > at + 8L * 86400000 || at - quote.ObservedAt is < 0 or > 15000)
            throw new TradingValidationException("Período original ativo e cotação pública fresca são obrigatórios; sem execução retrospectiva.");
        if ((await trading.ListAsync(userId, ct)).Count > 18) throw new TradingValidationException("Sem capacidade para duas contas virtuais independentes.");
        if (await trading.DatasetAsync(AiPaperPolicy.DatasetId, ct) is null) await trading.AddDatasetAsync(AiPaperPolicy.Dataset(now), ct);
        var price = TradingEngine.Money((quote.Bid + quote.Ask) / 2); var quantity = TradingEngine.Money(250m / price);
        var accounts = new List<TradingAccount>(); var observations = new List<TradingObservation>(); var freezes = new List<AiPaperExtension>();
        foreach (var agent in new[] { "nova", "lyra" }) {
            var p = new TradingParameters { InitialCash = 750, MaxExposureFraction = .5m, MaxDailyLossFraction = .03m,
                MaxDrawdownFraction = .10m, MaxOrdersPerDay = 6, QuantityStep = quote.QuantityStep, PriceTick = quote.PriceTick, MinNotional = quote.MinNotional };
            TradingEngine.Validate(p);
            var account = new TradingAccount { UserId = userId, Environment = "Paper", Paper = new() { ActivatedAt = now } };
            account.Paper.AccountId = account.Id;
            var w = new TradingWallet { AccountId = account.Id, DatasetId = AiPaperPolicy.DatasetId, QuoteAsset = "BRL", StrategyVersion = AiPaperPolicy.Version,
                ParametersJson = JsonSerializer.Serialize(p), InitialCash = 750, InitialAssetCost = 250, InitialQuantity = quantity, Cash = 500, Quantity = quantity,
                CostBasis = 250, HighWater = 750, BenchmarkCash = 500, BenchmarkQuantity = quantity, UpdatedAt = now, FeedState = "Recovering",
                FeedReason = "Aguardando sincronização do experimento paralelo BTCBRL.", PositionStop = decimal.Floor(price * .98m / p.PriceTick) * p.PriceTick,
                PositionTarget = decimal.Floor(price * 1.04m / p.PriceTick) * p.PriceTick };
            var seed = new TradingDecision { WalletId = w.Id, OpenTime = at, CloseTime = at, Signal = "SALDO_INICIAL", Equity = 750, Cash = 500, Quantity = quantity,
                Benchmark = 750, Reason = $"{agent}: parcela virtual R$750 (R$250 BTC + R$500 caixa). Não é transferência nem compra.", RiskReason = "Novo paper prospectivo; teste congelado original preservado." };
            w.PositionDecisionId = seed.Id; w.Decisions.Add(seed); account.Wallets.Add(w);
            var s = new AiPaperScenario { UserId = userId, AccountId = account.Id, WalletId = w.Id, Name = agent == "nova" ? "Nova · R$750" : "Lyra · R$750",
                IdempotencyKey = options.Protocol + ":" + agent, PolicyVersion = AiPaperPolicy.Version, StartedAt = at, EndsAt = anchor.EndsAt,
                LocalDate = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, "America/Sao_Paulo").ToString("yyyy-MM-dd"), InitialBtcBrl = 250, InitialCashBrl = 500,
                SeedPrice = price, SeedQuantity = quantity, SeedQuoteJson = JsonSerializer.Serialize(quote), LastMarkAt = at, LastEquityBrl = 750, LastPriceBrl = price };
            account.AiScenario = s;
            var observation = new TradingObservation { Id = $"seed-{s.Id:N}", EventTime = at, Price = price, ReceivedAt = now, OpenTime = at, RawPayload = s.SeedQuoteJson };
            seed.ObservationId = observation.Id; w.BenchmarkObservationId = observation.Id; account.Paper.LastPrice = price;
            var rules = profile.Rules(AiPaperFrozenProfile.Hash(w.ParametersJson), agent);
            freezes.Add(new() { UserId = userId, WalletId = w.Id, FrozenAt = at, PreviousEndsAt = anchor.EndsAt, EndsAt = anchor.EndsAt,
                RulesJson = rules, RulesHash = AiPaperFrozenProfile.Hash(rules), BaselineJson = JsonSerializer.Serialize(new AiPaperBaseline(at,750,price,quantity,0)) });
            accounts.Add(account); observations.Add(observation);
        }
        var experiment = new ParallelPaperExperiment { UserId = userId, StartedAt = at, EndsAt = anchor.EndsAt, ParentWalletId = anchor.WalletId,
            Protocol = options.Protocol, ParentRulesHash = anchor.RulesHash, NovaWalletId = accounts[0].Wallets.Single().Id, LyraWalletId = accounts[1].Wallets.Single().Id };
        await repository.CreateAsync(experiment, accounts, observations, freezes, ct);
        return (await CurrentAsync(userId, ct))!;
    }
}
