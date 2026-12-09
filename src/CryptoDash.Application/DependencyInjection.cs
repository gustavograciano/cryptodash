using CryptoDash.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CryptoDash.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<AuthService>();
        services.AddScoped<PortfolioService>();
        services.AddScoped<MarketService>();
        services.AddScoped<AportsService>();
        services.AddScoped<NewsService>();
        services.AddScoped<ReconciliationService>();
        services.AddScoped<Trading.TradingService>();
        services.AddScoped<Trading.PaperService>();
        services.AddScoped<Trading.AiPaperService>();
        services.AddScoped<Trading.ParallelPaperService>();
        services.AddScoped<Trading.SpotTestnetService>();
        services.AddScoped<Trading.TradingOfficeService>();
        services.AddScoped<Trading.OfficeAgentService>();
        return services;
    }
}
