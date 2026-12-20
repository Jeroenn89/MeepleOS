using MeepleOS.BusinessLayer.Repositories;
using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Repositories;
using MeepleOS.DataLayer.Data.Models;
using MeepleOS.Web.Components;
using MeepleOS.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Components.Authorization;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
var dbPath = Environment.GetEnvironmentVariable("MEEPLEOS_DB_PATH");
if (string.IsNullOrWhiteSpace(dbPath))
{
    throw new InvalidOperationException("Stel MEEPLEOS_DB_PATH expliciet in voor de website.");
}

dbPath = Path.GetFullPath(dbPath);
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
var root = Path.GetFullPath(Environment.GetEnvironmentVariable("MEEPLEOS_ROOT")
    ?? Path.Combine(builder.Environment.ContentRootPath, "..", ".."));
builder.Services.AddSingleton(new WebOptions(root, dbPath));
builder.Services.AddDataProtection().SetApplicationName("MeepleOS")
    .PersistKeysToFileSystem(new DirectoryInfo(dbPath + ".auth-keys"));
builder.Services.AddRazorComponents().AddInteractiveServerComponents()
    .AddHubOptions(options => options.MaximumReceiveMessageSize = 4 * 1024 * 1024);
builder.Services.AddCascadingAuthenticationState();
var connection = new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString();
builder.Services.AddDbContextFactory<MeepleDbContext>(options => options.UseSqlite(connection, sqlite => sqlite.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
builder.Services.AddIdentity<MeepleUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 12;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.MaxFailedAccessAttempts = 5;
    })
    .AddEntityFrameworkStores<MeepleDbContext>()
    .AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/login";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Admin", policy => policy.RequireRole("Admin"))
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().Build());
builder.Services.AddScoped<IAccountContext, BlazorAccountContext>();
builder.Services.AddScoped<IBoardgameRepository, BoardgameRepository>();
builder.Services.AddScoped<IGameExpansionRepository, GameExpansionRepository>();
builder.Services.AddScoped<IPlayerRepository, PlayerRepository>();
builder.Services.AddScoped<IGameSessionRepository, GameSessionRepository>();
builder.Services.AddScoped<BoardgameService>();
builder.Services.AddScoped<BoardgameCatalogService>();
builder.Services.AddScoped<GameExpansionService>();
builder.Services.AddScoped<PlayerService>();
builder.Services.AddScoped<PlayerPhotoService>();
builder.Services.AddScoped<BoardgamePhotoService>();
builder.Services.AddScoped<BoardgameDefaultPhotoService>();
builder.Services.AddScoped<ExpansionPhotoService>();
builder.Services.AddScoped<BoardgamePhotoSearchService>();
builder.Services.AddScoped<ExpansionPhotoSearchService>();
builder.Services.AddHostedService<BoardgamePhotoSearchWorker>();
builder.Services.AddScoped<GameSessionService>();
builder.Services.AddScoped<StatisticsService>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<ManualActivityLogger>();
builder.Services.AddHttpClient();
var app = builder.Build();
try
{
    await using var db = await app.Services.GetRequiredService<IDbContextFactory<MeepleDbContext>>().CreateDbContextAsync();
    // A routine start only needs a read. MigrateAsync takes a SQLite write lock even when
    // the schema is current, which conflicts with other local database users.
    if ((await db.Database.GetPendingMigrationsAsync()).Any())
    {
        await db.Database.MigrateAsync();
    }
}
catch (Exception ex)
{
    if ((ex as SqliteException ?? ex.GetBaseException() as SqliteException) is { } sqlite)
    {
        app.Logger.LogError(ex, "SQLite startup error {Code}/{ExtendedCode} for {DatabasePath}",
            sqlite.SqliteErrorCode, sqlite.SqliteExtendedErrorCode, dbPath);
    }

    throw;
}
await LegacyAccountBootstrap.RunAsync(app.Services);

var urls = (builder.Configuration["urls"] ?? Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://localhost:5000").Split(';');
var exposed = urls.Any(url => Uri.TryCreate(url.Replace("*", "0.0.0.0").Replace("+", "0.0.0.0"), UriKind.Absolute, out var uri)
    && uri.Host is not ("localhost" or "127.0.0.1" or "[::1]" or "::1"));
if (exposed && !urls.All(url => url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
{
    throw new InvalidOperationException("Gebruik HTTPS wanneer de website op het netwerk luistert.");
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
WebPhotoEndpoints.Map(app);
WebAccountEndpoints.Map(app);
app.MapStaticAssets().AllowAnonymous();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode().RequireAuthorization();
app.Run();
