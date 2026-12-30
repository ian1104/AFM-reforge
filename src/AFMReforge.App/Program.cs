using AFMReforge.Adapter.AFM;
using AFMReforge.Core;
using AFMReforge.Infrastructure;
using AFMReforge.App;

// The shortcuts made by the installer pass --open to show the screen in the browser.
var openBrowser = args.Contains("--open");
args = args.Where(x => x != "--open").ToArray();
var url = Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://localhost:5180";

// A second start from the shortcut only shows the screen of the one already running.
if (openBrowser && IsListening(url))
{
    Open(url);
    return;
}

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

static void Open(string url)
{
    try
    {
        System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(url.Split(';')[0]) { UseShellExecute = true });
    }
    catch (Exception e)
    {
        Console.WriteLine($"Open {url} in a browser. ({e.Message})");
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
    app.Lifetime.ApplicationStarted.Register(() => Open(url));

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
