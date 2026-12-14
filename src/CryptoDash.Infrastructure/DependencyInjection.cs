using CryptoDash.Application.Abstractions;
using CryptoDash.Infrastructure.Auth;
using CryptoDash.Infrastructure.External;
using CryptoDash.Infrastructure.External.AlternativeMe;
using CryptoDash.Infrastructure.External.Anthropic;
using CryptoDash.Infrastructure.External.CoinGecko;
using CryptoDash.Infrastructure.External.CryptoPanic;
using CryptoDash.Infrastructure.Jobs;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Quartz;
using Refit;

namespace CryptoDash.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var conn = config.GetConnectionString("Default")
                   ?? throw new InvalidOperationException("ConnectionStrings:Default ausente");

        var provider = config["Database:Provider"] ?? "Npgsql";
        if (provider.Equals("Sqlite",StringComparison.OrdinalIgnoreCase)) {
            var file=Path.GetFileName(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(conn).DataSource).ToLowerInvariant();
            if(new[]{"cryptodash-office-demo-runtime.db","cryptodash-parallel-nova-lyra.db","cryptodash-signal-financial-v2.db"}.Contains(file))
                throw new InvalidOperationException("Banco congelado legado: use somente seu executável preservado ou o relatório externo de leitura; não migrar nesta versão.");
        }
        services.AddDbContext<AppDbContext>(opts =>
        {
            if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
                opts.UseSqlite(conn);
            else
                opts.UseNpgsql(conn).UseSnakeCaseNamingConvention();
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<CryptoDash.Application.Trading.ITradingRepository, TradingRepository>();
        services.AddSingleton<CryptoDash.Application.Trading.ITradingDatasetSource, CryptoDash.Infrastructure.External.Binance.BinanceDatasetSource>();
        services.AddSingleton<CryptoDash.Application.Trading.IResearchStudy, CryptoDash.Infrastructure.External.Binance.PublishedResearchStudy>();
        services.AddSingleton<TimeProvider>(new CryptoDash.Infrastructure.External.Binance.PaperMarketClock(TimeProvider.System));
        var paperOptions = new CryptoDash.Application.Trading.PaperOptions();
        config.GetSection("PaperTrading").Bind(paperOptions);
        CryptoDash.Infrastructure.External.Binance.BinancePublicFeed.ValidateOptions(paperOptions,
            Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Testing");
        services.AddSingleton(paperOptions);
        services.AddScoped<CryptoDash.Application.Trading.IPaperRepository, PaperRepository>();
        ResilienciaHttp.Aplicar(services.AddHttpClient<CryptoDash.Application.Trading.IPublicBinanceFeed, CryptoDash.Infrastructure.External.Binance.BinancePublicFeed>(c =>
        {
            c.BaseAddress = new Uri(paperOptions.RestBaseUrl);
            c.Timeout = TimeSpan.FromSeconds(15);
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }),
            tentativas: 2, atrasoBase: TimeSpan.FromSeconds(2), timeoutTotal: TimeSpan.FromSeconds(45));
        // Mesa multiestratégia: 10 agentes paper determinísticos, um por regra; leitura pública, sem worker nem ordens.
        var desk = new CryptoDash.Application.Trading.StrategyDeskOptions(); config.GetSection("StrategyDesk").Bind(desk); desk.Validate(); services.AddSingleton(desk);
        ResilienciaHttp.Aplicar(services.AddHttpClient(CryptoDash.Infrastructure.External.Binance.BinanceDeskData.SpotClient, c => {
            c.BaseAddress = new Uri("https://data-api.binance.vision"); c.Timeout = TimeSpan.FromSeconds(15); }),
            tentativas: 2, atrasoBase: TimeSpan.FromSeconds(2), timeoutTotal: TimeSpan.FromSeconds(45));
        ResilienciaHttp.Aplicar(services.AddHttpClient(CryptoDash.Infrastructure.External.Binance.BinanceDeskData.FuturesClient, c => {
            c.BaseAddress = new Uri("https://fapi.binance.com"); c.Timeout = TimeSpan.FromSeconds(15); }),
            tentativas: 1, atrasoBase: TimeSpan.FromSeconds(2), timeoutTotal: TimeSpan.FromSeconds(30));
        services.AddSingleton<CryptoDash.Application.Trading.IStrategyDeskData, CryptoDash.Infrastructure.External.Binance.BinanceDeskData>();
        services.AddSingleton<CryptoDash.Application.Trading.StrategyDeskService>();
        // Andar B3 (WIN/WDO): lê barras de 1 min do coletor MT5 em disco; agente de controle em paper, sem ordens.
        var b3 = new CryptoDash.Application.Trading.B3.B3FloorOptions(); config.GetSection("B3Floor").Bind(b3); b3.Validate(); services.AddSingleton(b3);
        services.AddSingleton<CryptoDash.Application.Trading.B3.IB3BarSource, CryptoDash.Infrastructure.External.B3.B3CsvBarSource>();
        services.AddSingleton<CryptoDash.Application.Trading.B3.B3FloorService>();
        // BinancePaperWorker: historical component only; never registered in the deterministic product.
        var aiPaper = new CryptoDash.Application.Trading.AiPaperOptions(); config.GetSection("AiPaper").Bind(aiPaper); aiPaper.Validate(); services.AddSingleton(aiPaper);
        var parallel = new CryptoDash.Application.Trading.ParallelPaperOptions(); config.GetSection("ParallelPaper").Bind(parallel); services.AddSingleton(parallel);
        services.AddScoped<CryptoDash.Application.Trading.IParallelPaperRepository, ParallelPaperRepository>();
        services.AddSingleton<CryptoDash.Application.Trading.IParallelPaperParent, CryptoDash.Application.Trading.DisabledParallelPaperParent>();
        if (parallel.Enabled) {
            if (parallel.Protocol is not (CryptoDash.Application.Trading.ParallelPaperPolicy.Version or CryptoDash.Application.Trading.SignalFinancialProtocol.Experiment)) throw new InvalidOperationException("Unknown paper protocol.");
            if (!provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase) || parallel.ParentWalletId == Guid.Empty || string.IsNullOrWhiteSpace(parallel.SharedBudgetConnectionString))
                throw new InvalidOperationException("Paralelo exige SQLite isolado, carteira original e orçamento compartilhado existente.");
            var ownPath = System.IO.Path.GetFullPath(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(conn).DataSource);
            var sharedPath = System.IO.Path.GetFullPath(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(parallel.SharedBudgetConnectionString).DataSource);
            if (ownPath.Equals(sharedPath, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Banco paralelo deve ser separado do banco congelado.");
            services.AddSingleton(new SharedOfficeBudget(parallel.SharedBudgetConnectionString));
            services.AddSingleton<CryptoDash.Application.Trading.ISharedOfficeBudget>(sp => sp.GetRequiredService<SharedOfficeBudget>());
            services.AddSingleton<CryptoDash.Application.Trading.IParallelPaperParent>(sp => sp.GetRequiredService<SharedOfficeBudget>());
        }
        services.AddScoped<AiPaperRepository>();
        services.AddScoped<CryptoDash.Application.Trading.IAiPaperRepository>(sp => sp.GetRequiredService<AiPaperRepository>());
        services.AddScoped<CryptoDash.Application.Trading.IAiPaperMandateReader>(sp => sp.GetRequiredService<AiPaperRepository>());
        services.AddHttpClient("AiPaperPublic", c => c.Timeout = TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddHttpClient<CryptoDash.Application.Trading.IAiPaperQuoteFeed, CryptoDash.Infrastructure.External.Binance.AiPaperQuoteFeed>(c => c.Timeout = TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddSingleton<CryptoDash.Application.Trading.IOfficeIntradayFeed, CryptoDash.Infrastructure.External.Binance.OfficeIntradayFeed>();
        // BinanceBrlPaperWorker: historical component only; never registered in the deterministic product.
        // AiPaperApplier: historical component only; never registered in the deterministic product.

        var testnet = new CryptoDash.Application.Trading.SpotTestnetOptions();
        config.GetSection("BinanceSpotTestnet").Bind(testnet);
        CryptoDash.Application.Trading.SpotTestnetRules.ValidateOptions(testnet);
        if (testnet.Enabled && !(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Testing" &&
            testnet.ApiKey=="fixture-testnet-key" && testnet.ApiSecret=="fixture-testnet-secret"))
            throw new InvalidOperationException("Testnet permanece bloqueada até aprovação do holdout e do paper prospectivo.");
        services.AddSingleton(testnet);
        // Signed query strings must never enter HttpClient's automatic URL logs.
        // Mutating requests have no retry policy and redirects are prohibited.
        services.AddHttpClient("BinanceSpotTestnet", c => c.Timeout = TimeSpan.FromSeconds(15))
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        services.AddSingleton<CryptoDash.Infrastructure.External.Binance.BinanceSpotTestnetClient>(sp => new(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient("BinanceSpotTestnet"), testnet));
        services.AddSingleton<CryptoDash.Application.Trading.ISpotTestnetClient>(sp => sp.GetRequiredService<CryptoDash.Infrastructure.External.Binance.BinanceSpotTestnetClient>());
        services.AddScoped<CryptoDash.Application.Trading.ISpotTestnetRepository, SpotTestnetRepository>();
        services.AddHostedService<BinanceSpotTestnetWorker>();

        var officeAgents = new CryptoDash.Application.Trading.OfficeAgentOptions();
        config.GetSection("OfficeAgents").Bind(officeAgents); officeAgents.Validate();
        officeAgents.Enabled=false;officeAgents.AutoMeetings=false;officeAgents.DailyBudgetUsd=0;services.AddSingleton(officeAgents);
        services.AddSingleton(new CryptoDash.Application.Trading.OfficeAgentClock(TimeProvider.System));
        services.AddScoped<CryptoDash.Application.Trading.IOfficeAgentStore, OfficeAgentStore>();
        services.AddScoped<CryptoDash.Application.Trading.IOfficeLearning, OfficeLearningStore>();
        services.AddSingleton<CryptoDash.Application.Trading.IOfficeAgentModel, CryptoDash.Application.Trading.RetiredOfficeAgentModel>();
        // OfficeAgentWorker: historical component only; never registered in the deterministic product.
        // OfficeLearningWorker: historical component only; never registered in the deterministic product.
        var knowledge = new CryptoDash.Application.Trading.OfficeKnowledgeOptions();
        config.GetSection("OfficeKnowledge").Bind(knowledge); services.AddSingleton(knowledge);
        services.AddSingleton(new CryptoDash.Application.Trading.AiPaperFrozenProfile(System.Text.Json.JsonSerializer.Serialize(new {
            code = new[] { typeof(CryptoDash.Application.Trading.AiPaperPolicy).Assembly, typeof(DependencyInjection).Assembly, typeof(CryptoDash.Domain.Entities.TradingWallet).Assembly }
                .Select(a => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.IO.File.ReadAllBytes(a.Location)))).ToArray(),
            paperOptions, aiPaper, knowledge.Enabled,
            parallel = new { parallel.Enabled, parallel.ParentWalletId, budgetSourceHash = CryptoDash.Application.Trading.AiPaperFrozenProfile.Hash(parallel.SharedBudgetConnectionString), protocol = parallel.Protocol },
            agents = new { officeAgents.Enabled, officeAgents.AutoMeetings, officeAgents.Model, officeAgents.OwnerUserId, officeAgents.DailyBudgetUsd },
            accounting = new { CryptoDash.Application.Trading.AiPaperAccounting.UsdBrlRate, CryptoDash.Application.Trading.AiPaperAccounting.FxDate, CryptoDash.Application.Trading.AiPaperAccounting.FxSource },
            realMoneyEnabled = false, testnetEnabled = testnet.Enabled, liveEnabled = testnet.LiveEnabled
        })));
        services.AddScoped<CryptoDash.Application.Trading.IAiPaperFreezeGate, CryptoDash.Application.Trading.AiPaperFreezeGate>();
        services.AddHttpClient<CryptoDash.Application.Trading.IOfficeKnowledge, OfficeKnowledge>(c => c.Timeout = TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        // OfficeKnowledgeWorker: historical component only; never registered in the deterministic product.

        services.AddMemoryCache();
        services.AddScoped<IPasswordHasher, BCryptPasswordHasher>();

        services.Configure<JwtOptions>(config.GetSection("Jwt"));
        services.AddScoped<IJwtTokenService, JwtTokenService>();

        var coingeckoBase = config["CoinGecko:BaseUrl"] ?? "https://api.coingecko.com/api/v3";
        ResilienciaHttp.Aplicar(services.AddRefitClient<ICoinGeckoApi>()
            .ConfigureHttpClient(c =>
            {
                // Timeout por tentativa; o total fica a cargo da política.
                c.BaseAddress = new Uri(coingeckoBase);
                c.Timeout = TimeSpan.FromSeconds(15);
                c.DefaultRequestHeaders.Add("User-Agent", "CryptoDash/1.0");
                c.DefaultRequestHeaders.Add("Accept", "application/json");
            }), tentativas: 3, atrasoBase: TimeSpan.FromSeconds(2), timeoutTotal: TimeSpan.FromSeconds(60));
        services.AddScoped<IPriceFeed, CoinGeckoPriceFeed>();
        services.AddScoped<IMarketDataFeed, CoinGeckoMarketDataFeed>();

        var altBase = config["AlternativeMe:BaseUrl"] ?? "https://api.alternative.me";
        ResilienciaHttp.Aplicar(services.AddRefitClient<IAlternativeMeApi>()
            .ConfigureHttpClient(c =>
            {
                c.BaseAddress = new Uri(altBase);
                c.Timeout = TimeSpan.FromSeconds(15);
            }), tentativas: 3, atrasoBase: TimeSpan.FromSeconds(2), timeoutTotal: TimeSpan.FromSeconds(60));
        services.AddScoped<IFearGreedFeed, AlternativeMeFearGreedFeed>();

        var cpBase = config["CryptoPanic:BaseUrl"] ?? "https://cryptopanic.com/api/v1";
        ResilienciaHttp.Aplicar(services.AddRefitClient<ICryptoPanicApi>()
            .ConfigureHttpClient(c => { c.BaseAddress = new Uri(cpBase); c.Timeout = TimeSpan.FromSeconds(15); }),
            tentativas: 2, atrasoBase: TimeSpan.FromSeconds(3), timeoutTotal: TimeSpan.FromSeconds(60));
        services.AddScoped<INewsFeed, CryptoPanicNewsFeed>();

        // The legacy paid portfolio generator has no registration or automatic scheduler.
        var digest = new CryptoDash.Application.Trading.DailyDigestOptions();
        config.GetSection("DailyDigest").Bind(digest); digest.Validate(); services.AddSingleton(digest);
        if (digest.Enabled) {
            services.AddHttpClient("DailyDigest", c => c.Timeout=TimeSpan.FromSeconds(20)).RemoveAllLoggers()
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect=false });
            services.AddHostedService<DailyDigestWorker>();
        }

        // Offline replay must not invoke market jobs or the paid digest generator.
        if (config["Jobs:Enabled"]?.Equals("false", StringComparison.OrdinalIgnoreCase) == true) return services;

        services.AddQuartz(q =>
        {
            // Sem listener, exceção em job vira silêncio: o dado do dia não existe e nada
            // indica por quê.
            q.AddJobListener<JobFailureListener>();

            var snapKey = new JobKey("PriceSnapshotJob");
            q.AddJob<PriceSnapshotJob>(opts => opts.WithIdentity(snapKey));
            q.AddTrigger(t => t.ForJob(snapKey)
                .WithIdentity("PriceSnapshotJob-trigger")
                .StartNow()
                .WithSimpleSchedule(s => s.WithIntervalInMinutes(15).RepeatForever()));

            var histKey = new JobKey("PriceHistoryJob");
            q.AddJob<PriceHistoryJob>(opts => opts.WithIdentity(histKey));
            q.AddTrigger(t => t.ForJob(histKey)
                .WithIdentity("PriceHistoryJob-trigger")
                .StartAt(DateTimeOffset.UtcNow.AddMinutes(2))
                .WithCronSchedule("0 0 1 * * ?"));

            var mktKey = new JobKey("MarketIndicatorsJob");
            q.AddJob<MarketIndicatorsJob>(opts => opts.WithIdentity(mktKey));
            q.AddTrigger(t => t.ForJob(mktKey)
                .WithIdentity("MarketIndicatorsJob-trigger")
                .StartAt(DateTimeOffset.UtcNow.AddMinutes(3))
                .WithCronSchedule("0 0 2 * * ?"));

            var newsKey = new JobKey("NewsFetchJob");
            q.AddJob<NewsFetchJob>(opts => opts.WithIdentity(newsKey));
            q.AddTrigger(t => t.ForJob(newsKey)
                .WithIdentity("NewsFetchJob-trigger")
                .WithCronSchedule("0 0 */2 * * ?"));

            var recKey = new JobKey("ReconciliationJob");
            q.AddJob<ReconciliationJob>(opts => opts.WithIdentity(recKey));
            q.AddTrigger(t => t.ForJob(recKey)
                .WithIdentity("ReconciliationJob-trigger")
                .StartAt(DateTimeOffset.UtcNow.AddMinutes(5))
                .WithCronSchedule("0 30 * * * ?"));

            var remKey = new JobKey("AportReminderJob");
            q.AddJob<AportReminderJob>(opts => opts.WithIdentity(remKey));
            q.AddTrigger(t => t.ForJob(remKey)
                .WithIdentity("AportReminderJob-trigger")
                .WithCronSchedule("0 0 9 * * ?"));
        });
        services.AddSingleton<JobFailureListener>();
        services.AddQuartzHostedService(o => o.WaitForJobsToComplete = true);

        return services;
    }
}
