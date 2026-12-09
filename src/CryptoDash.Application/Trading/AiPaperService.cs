using System.Text.Json;
using CryptoDash.Domain.Entities;

namespace CryptoDash.Application.Trading;

public sealed class AiPaperService(IAiPaperRepository repository, ITradingRepository trading, TradingService view,
    IAiPaperQuoteFeed feed, AiPaperOptions options, OfficeAgentOptions agents, TimeProvider clock, AiPaperFrozenProfile? frozenProfile = null, ParallelPaperOptions? parallelOptions = null)
{
    public async Task<AiPaperReport?> CurrentAsync(int userId, CancellationToken ct) {
        var scenario = await repository.FindAsync(userId, null, "brl-1500-v1", ct);
        return scenario is null ? null : await GetAsync(userId, scenario.WalletId, ct);
    }
    public async Task<AiPaperReport> StartAsync(int userId, CreateAiPaperRequest request, CancellationToken ct) {
        if (userId != agents.OwnerUserId) throw new KeyNotFoundException();
        if (parallelOptions?.Enabled == true) throw new TradingValidationException("Esta instância aceita somente ativação conjunta de Nova e Lyra pelo experimento paralelo.");
        if (await repository.FindAsync(userId, null, "brl-1500-v1", ct) is { } existing) return await GetAsync(userId, existing.WalletId, ct);
        if (!options.Enabled) throw new TradingValidationException("Experimento paper IA desabilitado.");
        if ((await trading.ListAsync(userId, ct)).Count >= 20) throw new TradingValidationException("Limite de contas virtuais atingido.");
        var quote = await feed.QuoteAsync(ct); var now = clock.GetUtcNow(); var at = now.ToUnixTimeMilliseconds();
        if (at - quote.ObservedAt is < 0 or > 15000) throw new TradingValidationException("Cotação de ativação vencida.");
        var price = TradingEngine.Money((quote.Bid + quote.Ask) / 2);
        var p = new TradingParameters { InitialCash = 1500, MaxExposureFraction = .5m, MaxDailyLossFraction = .03m, MaxDrawdownFraction = .10m,
            MaxOrdersPerDay = 6, QuantityStep = quote.QuantityStep, PriceTick = quote.PriceTick, MinNotional = quote.MinNotional };
        TradingEngine.Validate(p);
        var quantity = TradingEngine.Money(500 / price);
        if (quantity <= 0) throw new TradingValidationException("Quantidade inicial inválida.");
        if (await trading.DatasetAsync(AiPaperPolicy.DatasetId, ct) is null) await trading.AddDatasetAsync(AiPaperPolicy.Dataset(now), ct);
        var account = new TradingAccount { UserId = userId, Environment = "Paper", Paper = new() { ActivatedAt = now } };
        account.Paper.AccountId = account.Id;
        var wallet = new TradingWallet { AccountId = account.Id, DatasetId = AiPaperPolicy.DatasetId, QuoteAsset = "BRL", StrategyVersion = AiPaperPolicy.Version,
            ParametersJson = JsonSerializer.Serialize(p), InitialCash = 1500, InitialAssetCost = 500, InitialQuantity = quantity, Cash = 1000, Quantity = quantity,
            CostBasis = 500, HighWater = 1500, BenchmarkCash = 1000, BenchmarkQuantity = quantity, UpdatedAt = now, FeedState = "Recovering",
            FeedReason = "Aguardando sincronização e stream público BTCBRL.", PositionStop = decimal.Floor(price * .98m / p.PriceTick) * p.PriceTick,
            PositionTarget = decimal.Floor(price * 1.04m / p.PriceTick) * p.PriceTick };
        var seed = new TradingDecision { WalletId = wallet.Id, OpenTime = at, CloseTime = at, Signal = "SALDO_INICIAL", Equity = 1500, Cash = 1000, Quantity = quantity,
            Benchmark = 1500, Reason = "Saldo virtual de abertura: R$ 500 em BTC e R$ 1.000 livres; não representa compra ou custo fiscal histórico.", RiskReason = "Experimento IA não validado; somente paper." };
        wallet.PositionDecisionId = seed.Id; wallet.Decisions.Add(seed); account.Wallets.Add(wallet);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); var local = TimeZoneInfo.ConvertTime(now, zone);
        var end = now.AddHours(24);
        var scenario = new AiPaperScenario { UserId = userId, AccountId = account.Id, WalletId = wallet.Id, Name = "Teste R$ 1.500", IdempotencyKey = "brl-1500-v1",
            PolicyVersion = AiPaperPolicy.Version, StartedAt = at, EndsAt = end.ToUnixTimeMilliseconds(), LocalDate = local.ToString("yyyy-MM-dd"),
            InitialBtcBrl = 500, InitialCashBrl = 1000, SeedPrice = price, SeedQuantity = quantity, SeedQuoteJson = JsonSerializer.Serialize(quote),
            LastMarkAt = at, LastEquityBrl = 1500, LastPriceBrl = price };
        account.AiScenario = scenario;
        var observation = new TradingObservation { Id = $"seed-{scenario.Id:N}", EventTime = at, Price = price, ReceivedAt = now, OpenTime = at, RawPayload = JsonSerializer.Serialize(quote) };
        seed.ObservationId = observation.Id; wallet.BenchmarkObservationId = observation.Id; account.Paper.LastPrice = price;
        await repository.CreateAsync(scenario, account, observation, ct);
        return await GetAsync(userId, wallet.Id, ct);
    }
    public async Task<AiPaperReport> Complete24HoursAsync(int userId, Guid walletId, CancellationToken ct) {
        var account = await trading.FindWalletAsync(userId, walletId, ct) ?? throw new KeyNotFoundException();
        if (account.AiScenario is not { } scenario || userId != agents.OwnerUserId) throw new KeyNotFoundException();
        var target = checked(scenario.StartedAt + 86400000L); var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        if (scenario.EndsAt == target) return await GetAsync(userId, walletId, ct);
        if (!options.Enabled || now >= scenario.EndsAt || now >= target || scenario.EndsAt > target)
            throw new TradingValidationException("Somente um experimento ativo pode completar vinte e quatro horas desde a abertura, sem reabrir período encerrado.");
        var wallet = account.Wallets.Single(w => w.Id == walletId); var previous = scenario.EndsAt;
        scenario.EndsAt = target;
        wallet.Decisions.Add(new TradingDecision { WalletId = wallet.Id, OpenTime = now, CloseTime = now, Signal = "PERIODO_ATUALIZADO",
            Equity = TradingEngine.Equity(wallet, scenario.LastPriceBrl), Cash = wallet.Cash + wallet.LockedCash, Quantity = wallet.Quantity + wallet.LockedQuantity,
            Benchmark = TradingEngine.Money(wallet.BenchmarkCash + wallet.BenchmarkQuantity * scenario.LastPriceBrl),
            Reason = $"Janela estendida de {previous} para {target}: vinte e quatro horas desde a abertura, sem reiniciar saldos, ordens, orçamento ou histórico.",
            RiskReason = "Alteração de período; nenhuma ordem criada e pausa preservada." });
        await trading.SaveAsync(account, ct);
        return await GetAsync(userId, walletId, ct);
    }
    public async Task<AiPaperReport> ExtendFrozenAsync(int userId, Guid walletId, CancellationToken ct) {
        if (userId != agents.OwnerUserId) throw new KeyNotFoundException();
        var account = await trading.FindWalletAsync(userId, walletId, ct) ?? throw new KeyNotFoundException();
        var scenario = account.AiScenario ?? throw new KeyNotFoundException();
        if (await repository.ExtensionAsync(userId, walletId, ct) is not null) return await GetAsync(userId, walletId, ct);
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        if (!options.Enabled || frozenProfile is null || now >= scenario.EndsAt || agents.DailyBudgetUsd != 10)
            throw new TradingValidationException("Extensão exige período ativo, perfil congelável e teto de US$ 10/dia; não reabre períodos encerrados.");
        var report = await GetAsync(userId, walletId, ct);
        if (!report.Wallet.Reconciled || report.MarkState != "Live") throw new TradingValidationException("Aguarde uma cotação fresca e a conciliação antes de congelar a extensão.");
        var w = account.Wallets.Single(x => x.Id == walletId);
        var rules = frozenProfile.Rules(report.Wallet.ParameterVersion);
        var extension = new AiPaperExtension { WalletId = walletId, UserId = userId, FrozenAt = now, PreviousEndsAt = scenario.EndsAt,
            EndsAt = checked(scenario.EndsAt + 7L * 86400000), RulesJson = rules, RulesHash = AiPaperFrozenProfile.Hash(rules),
            BaselineJson = JsonSerializer.Serialize(new AiPaperBaseline(scenario.LastMarkAt, scenario.LastEquityBrl, scenario.LastPriceBrl,
                w.Quantity + w.LockedQuantity, report.Attribution!.RealizedBrl)) };
        scenario.EndsAt = extension.EndsAt;
        w.Decisions.Add(new TradingDecision { WalletId = walletId, OpenTime = now, CloseTime = now, Signal = "REGRAS_CONGELADAS_7D",
            Equity = scenario.LastEquityBrl, Cash = w.Cash + w.LockedCash, Quantity = w.Quantity + w.LockedQuantity,
            Benchmark = report.HoldBenchmarkBrl, Reason = $"Mais sete dias, sem reiniciar saldos ou orçamento. SHA256 {extension.RulesHash}.",
            RiskReason = "Paper somente; regras e custo contábil congelados. Notícias e memória continuam evoluindo como entradas." });
        await repository.ExtendAsync(extension, account, ct);
        return await GetAsync(userId, walletId, ct);
    }
    public async Task<AiPaperExplanation> ExplainAsync(int userId, Guid walletId, Guid runId, CancellationToken ct) {
        _ = await repository.FindAsync(userId, walletId, null, ct) ?? throw new KeyNotFoundException();
        return AiPaperExplanation.From(await repository.RunAsync(userId, walletId, runId, ct) ?? throw new KeyNotFoundException());
    }
    public async Task<AiPaperReport> GetAsync(int userId, Guid walletId, CancellationToken ct) {
        var s = await repository.FindAsync(userId, walletId, null, ct) ?? throw new KeyNotFoundException();
        var detail = await view.GetAsync(userId, walletId, ct); var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        var ended = now >= s.EndsAt; var fresh = (ended ? s.EndsAt : now) - s.LastMarkAt <= 30000;
        var hold = TradingEngine.Money(s.InitialCashBrl + s.SeedQuantity * s.LastPriceBrl);
        var cutoff = Math.Min(now, s.EndsAt);
        var attribution = AiPaperAccounting.Calculate(s, detail, await repository.CostsAsync(userId, walletId, s.StartedAt, cutoff, ct));
        var frozen = await repository.ExtensionAsync(userId, walletId, ct);
        AiPaperFreezeReport? freeze = frozen is null ? null : new(frozen,
            frozenProfile is not null && frozen.RulesHash == AiPaperFrozenProfile.Hash(frozen.RulesJson) && frozen.RulesJson == frozenProfile.Rules(detail.ParameterVersion, ParallelPaperPolicy.AgentFor(s)) ? "Frozen" : "RulesChanged",
            AiPaperAccounting.Prospective(frozen, s, attribution, await repository.CostsAsync(userId, walletId, frozen.FrozenAt, cutoff, ct)));
        return new(s, detail, attribution.ConservativeNetBrl, hold, attribution.IncrementalNetBrl, ended,
            fresh ? ended ? "Ended" : "Live" : "Stale", await repository.IntentsAsync(userId, walletId, ct), DailyBudgetUsd: agents.DailyBudgetUsd, Attribution: attribution, Freeze: freeze);
    }
}
