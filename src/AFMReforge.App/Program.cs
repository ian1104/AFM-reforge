using AFMReforge.Adapter.AFM;
using AFMReforge.Core;
using AFMReforge.Infrastructure;
using AFMReforge.App;

var demoMode = string.Equals(Environment.GetEnvironmentVariable("AFM_REFORGE_DEMO"), "1", StringComparison.OrdinalIgnoreCase);
var databasePath = ResolveDatabasePath(demoMode);

static string ResolveDatabasePath(bool demoMode)
{
    var configuredPath = Environment.GetEnvironmentVariable("AFM_REFORGE_DB");
    if (!string.IsNullOrWhiteSpace(configuredPath))
    {
        var fullPath = Path.GetFullPath(configuredPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        return fullPath;
    }

    if (demoMode)
        return Path.Combine(AppContext.BaseDirectory, "afm-reforge-demo.db");

    // Keep user data outside the extracted application folder so replacing the
    // downloaded ZIP does not replace the market database.
    var dataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AFM Reforge");
    Directory.CreateDirectory(dataDirectory);

    var persistentPath = Path.Combine(dataDirectory, "afm-reforge.db");
    var legacyPath = Path.Combine(AppContext.BaseDirectory, "afm-reforge.db");

    // One-time migration from older releases that stored the DB beside the EXE.
    if (!File.Exists(persistentPath) && File.Exists(legacyPath))
    {
        File.Copy(legacyPath, persistentPath);
        var legacyWal = legacyPath + "-wal";
        if (File.Exists(legacyWal))
            File.Copy(legacyWal, persistentPath + "-wal");
    }

    return persistentPath;
}

var diagnostics = new RuntimeDiagnosticsState();
var store = new SqliteMarketObservationStore(databasePath, diagnostics);

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(diagnostics);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton<AfmMarketAdapter>(_ => new AfmMarketAdapter(diagnostics: diagnostics));
builder.Services.AddSingleton<MarketProcessing>(_ =>
    new MarketProcessing(new MarketObservationState(), store, new MarketObservationFactory(), diagnostics));

if (!demoMode)
    builder.Services.AddHostedService<AfmRuntimeHostedService>();

builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://localhost:5180");

var app = builder.Build();
diagnostics.MarkAppProcessStarted();
app.Lifetime.ApplicationStarted.Register(diagnostics.MarkHttpUiStarted);

if (demoMode)
    DemoDataSeeder.SeedIfEmpty(store);

app.MapStaticAssets();
app.MapGet("/", () => Results.Redirect("/index.html"));
ReforgeUiEndpoints.Map(app, store);

app.MapGet("/api/status", () => Results.Ok(new
{
    application = "AFM Reforge",
    mode = demoMode ? "DEMO" : "RUNTIME",
    runtimeIntegration = diagnostics.Snapshot().RuntimeSummary,
    databasePath
}));

app.Run();
