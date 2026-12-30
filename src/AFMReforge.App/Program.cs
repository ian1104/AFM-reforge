using AFMReforge.Adapter.AFM;
using AFMReforge.Core;
using AFMReforge.Infrastructure;
using AFMReforge.App;

// The installer's shortcuts pass --open; "start with Windows" passes --minimized.
var openBrowser = args.Contains("--open");
var startMinimized = args.Contains("--minimized");
args = args.Where(x => x is not ("--open" or "--minimized")).ToArray();
var url = Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://localhost:5180";

// A second start only shows the screen of the one already running.
if (IsListening(url))
{
    if (!startMinimized)
        Browser.Open(url.Split(';')[0]);
    return;
}

// There is no console window on Windows, so a fatal error has to be shown.
if (OperatingSystem.IsWindows())
    AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    {
        if (OperatingSystem.IsWindows())
            ControlWindow.Error("AFM Reforge가 오류로 종료됩니다.\n" + (e.ExceptionObject as Exception)?.Message);
    };

static bool IsListening(string url)
{
    try
    {
        var address = new Uri(url.Split(';')[0]);
        using var client = new System.Net.Sockets.TcpClient();
        client.Connect(address.Host, address.Port);
        return true;
    }
    catch (Exception e) when (e is System.Net.Sockets.SocketException or UriFormatException)
    {
        return false;
    }
}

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

// Started by Windows, the current folder is not the program folder; find the web files next to the program.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot")) ? AppContext.BaseDirectory : null
});

var dataFolder = Path.GetDirectoryName(Path.GetFullPath(databasePath))!;
var settings = new SettingsStore(Path.Combine(dataFolder, demoMode ? "demo-settings.json" : "settings.json"));
var aodpStore = new AodpStore(Path.Combine(dataFolder, demoMode ? "aodp-demo.db" : "aodp-cache.db"));
var aodpClient = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
{
    Timeout = TimeSpan.FromSeconds(30)
};
aodpClient.DefaultRequestHeaders.UserAgent.ParseAdd("AFM-Reforge/1.0");
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<AlertWatch>();
builder.Services.AddSingleton(aodpStore);
builder.Services.AddSingleton(new AodpFetcher(aodpClient, aodpStore));
builder.Services.AddSingleton<AodpHostedService>();
builder.Services.AddHostedService(x => x.GetRequiredService<AodpHostedService>());
builder.Services.AddSingleton(diagnostics);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton<AfmMarketAdapter>(_ => new AfmMarketAdapter(diagnostics: diagnostics));
builder.Services.AddSingleton<MarketProcessing>(_ =>
    new MarketProcessing(new MarketObservationState(), store, new MarketObservationFactory(), diagnostics));

if (!demoMode)
    builder.Services.AddHostedService<AfmRuntimeHostedService>();

builder.WebHost.UseUrls(url);

var app = builder.Build();
diagnostics.MarkAppProcessStarted();
app.Lifetime.ApplicationStarted.Register(diagnostics.MarkHttpUiStarted);

if (openBrowser)
    app.Lifetime.ApplicationStarted.Register(() => Browser.Open(url.Split(';')[0]));

if (OperatingSystem.IsWindows())
{
    var window = new ControlWindow(
        settings, diagnostics, app.Services.GetRequiredService<AlertWatch>(),
        url, startMinimized, app.Lifetime.StopApplication);
    app.Lifetime.ApplicationStarted.Register(window.Show);
    app.Lifetime.ApplicationStopping.Register(window.Close);
}

if (demoMode)
    DemoDataSeeder.SeedIfEmpty(store);

app.MapStaticAssets();
app.MapGet("/", () => Results.Redirect("/index.html"));
ReforgeUiEndpoints.Map(app, store);
SettingsEndpoints.Map(app);

app.MapGet("/api/status", () => Results.Ok(new
{
    application = "AFM Reforge",
    mode = demoMode ? "DEMO" : "RUNTIME",
    runtimeIntegration = diagnostics.Snapshot().RuntimeSummary,
    databasePath
}));

app.Run();
