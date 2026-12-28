using AFMReforge.Adapter.AFM;
using AFMReforge.Core;
using AFMReforge.Infrastructure;
using AFMReforge.App;

var demoMode = string.Equals(Environment.GetEnvironmentVariable("AFM_REFORGE_DEMO"), "1", StringComparison.OrdinalIgnoreCase);
var databasePath = Environment.GetEnvironmentVariable("AFM_REFORGE_DB")
    ?? Path.Combine(AppContext.BaseDirectory, demoMode ? "afm-reforge-demo.db" : "afm-reforge.db");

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
