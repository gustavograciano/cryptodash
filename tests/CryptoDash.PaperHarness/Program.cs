// Acceptance-only host. Production has no clock overrides or fixture authentication.
using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using CryptoDash.Api.Controllers;
using CryptoDash.Application;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure;
using CryptoDash.Infrastructure.Persistence;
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
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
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
