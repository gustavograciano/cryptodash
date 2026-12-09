// Acceptance-only host. Production has no clock overrides or fixture authentication.
using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using CryptoDash.Api.Controllers;
using CryptoDash.Application;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure;
using CryptoDash.Infrastructure.Persistence;
using CryptoDash.Application.Trading;
using CryptoDash.Infrastructure.External.Binance;
using CryptoDash.Infrastructure.Jobs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
if (!builder.Environment.IsEnvironment("Testing") ||
    !new Uri(builder.Configuration["PaperTrading:RestBaseUrl"]!).IsLoopback ||
    !new Uri(builder.Configuration["PaperTrading:StreamUrl"]!).IsLoopback ||
    !Uri.TryCreate(builder.Configuration["ASPNETCORE_URLS"], UriKind.Absolute, out var listener) ||
    !listener.IsLoopback || listener.Scheme != "http" || (builder.Configuration["ASPNETCORE_URLS"] ?? "").Contains(';'))
    throw new InvalidOperationException("The acceptance host requires Testing and loopback-only endpoints.");
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var spotFixture = builder.Configuration["SPOT_TEST_FIXTURE_URL"];
if (spotFixture is null) builder.Configuration["BinanceSpotTestnet:Enabled"] = "false";
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
// Legacy transport tests only. Never registered by the production API.
if (spotFixture is null) builder.Services.AddHostedService<BinancePaperWorker>();
if (spotFixture is not null)
{
    if (!Uri.TryCreate(spotFixture, UriKind.Absolute, out var fixture) || !fixture.IsLoopback || fixture.Scheme != "http" ||
        fixture.AbsolutePath != "/" || fixture.Query.Length != 0 || fixture.UserInfo.Length != 0 ||
        builder.Configuration["BinanceSpotTestnet:ApiKey"] != "fixture-testnet-key" || builder.Configuration["BinanceSpotTestnet:ApiSecret"] != "fixture-testnet-secret")
        throw new InvalidOperationException("Spot fixture requires loopback and hardcoded fixture credentials, never real keys.");
    var spotWorker = builder.Services.Single(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(BinanceSpotTestnetWorker));
    builder.Services.Remove(spotWorker); // No authenticated external WebSocket from a controlled fixture.
    builder.Services.AddSingleton<BinanceSpotTestnetClient>(sp => new(new HttpClient(new FixtureForwarder(fixture)) { Timeout = TimeSpan.FromSeconds(5) }, sp.GetRequiredService<SpotTestnetOptions>()));
}
builder.Services.AddSingleton<TimeProvider>(new FileClock(builder.Configuration["PAPER_TEST_CLOCK_FILE"]!));
builder.Services.AddAuthentication("Fixture").AddScheme<AuthenticationSchemeOptions, FixtureAuthentication>("Fixture", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddControllers().AddApplicationPart(typeof(TradingController).Assembly);
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.IsNpgsql()) await db.Database.MigrateAsync(); else await db.Database.EnsureCreatedAsync();
    if (!await db.Users.AnyAsync()) { db.Users.Add(new User { Id = 1, Email = "fixture@quant.local", PasswordHash = "not-a-login" }); await db.SaveChangesAsync(); }
}
app.UseAuthentication(); app.UseAuthorization(); app.MapControllers();
app.MapPost("/fixture/paper", async (CreatePaperRequest request, PaperService paper, TradingService trading, HttpContext context, CancellationToken ct) => {
    var user=int.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var account=await paper.CreateAsync(user,request,ct);
    return Results.Ok(await trading.GetAsync(user,account.Wallets[0].Id,ct));
}).RequireAuthorization();
app.MapGet("/health", () => new { source = "controlled-loopback-fixture" });
await app.RunAsync();

sealed class FileClock(string file) : TimeProvider
{
    public override DateTimeOffset GetUtcNow()
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(reader.ReadToEnd(), CultureInfo.InvariantCulture));
    }
}
sealed class FixtureForwarder(Uri endpoint) : DelegatingHandler(new SocketsHttpHandler { AllowAutoRedirect = false })
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.RequestUri?.Host != "testnet.binance.vision") throw new InvalidOperationException("Unexpected adapter target.");
        request.RequestUri = new Uri(endpoint, request.RequestUri.PathAndQuery);
        return base.SendAsync(request, ct);
    }
}
sealed class FixtureAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Request.Headers.Authorization.ToString();
        if (token is not ("Bearer paper-fixture" or "Bearer other-fixture")) return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, token == "Bearer paper-fixture" ? "1" : "2") };
        return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
    }
}
