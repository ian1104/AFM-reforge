using System.Text.Json;
using AFMReforge.Core;
using AFMReforge.Infrastructure;

namespace AFMReforge.App;

/// <summary>Settings saved next to the database, so replacing the program folder keeps them.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _path;
    private readonly object _gate = new();
    private AppSettings _current;

    public SettingsStore(string path)
    {
        _path = path;
        try
        {
            _current = File.Exists(path)
                ? (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? new()).Normalize()
                : new();
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            _current = new();
        }
    }

    public event Action? Changed;

    public AppSettings Current { get { lock (_gate) return _current; } }

    public AppSettings Save(AppSettings settings)
    {
        var next = settings.Normalize();
        lock (_gate)
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(next, Json));
            _current = next;
        }
        Changed?.Invoke();
        return next;
    }
}

/// <summary>Runs the download on a timer while it is switched on, or once on request.</summary>
public sealed class AodpHostedService : BackgroundService
{
    private readonly SettingsStore _settings;
    private readonly AodpFetcher _fetcher;
    private readonly Lazy<(IReadOnlyDictionary<string, string[]> Categories, IReadOnlySet<string> Tradable)> _catalog;
    private readonly SemaphoreSlim _wake = new(0);
    private CancellationTokenSource _run = new();
    private volatile bool _requested;
    private volatile bool _changed;

    public AodpHostedService(SettingsStore settings, AodpFetcher fetcher)
    {
        _settings = settings;
        _fetcher = fetcher;
        _catalog = new(() =>
        {
            var categories = Load<Dictionary<string, string[]>>("item-categories.json");
            var names = Load<Dictionary<string, string>>("item-names-ko.json");
            return (categories, names.Keys.ToHashSet(StringComparer.Ordinal));
        });
        _settings.Changed += OnSettingsChanged;
    }

    public IReadOnlyList<string> Items(AodpSettings settings)
        => ItemCatalog.Select(_catalog.Value.Categories, _catalog.Value.Tradable, settings);

    public void RequestRun()
    {
        _requested = true;
        _wake.Release();
    }

    // A download for the old choices is stopped; the loop then starts over.
    private void OnSettingsChanged()
    {
        _changed = true;
        Interlocked.Exchange(ref _run, new CancellationTokenSource()).Cancel();
        _wake.Release();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var next = DateTimeOffset.UtcNow.AddSeconds(10);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var settings = _settings.Current.Aodp;
                var due = settings.Enabled && DateTimeOffset.UtcNow >= next;

                if (_requested || due)
                {
                    _requested = false;
                    _changed = false;
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, _run.Token);
                    await _fetcher.RunAsync(settings, Items(settings), linked.Token);
                    next = DateTimeOffset.UtcNow.AddMinutes(settings.IntervalMinutes);
                    continue;
                }

                var wait = settings.Enabled ? next - DateTimeOffset.UtcNow : TimeSpan.FromHours(1);
                await _wake.WaitAsync(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, stoppingToken);
                if (_changed && !_requested)
                {
                    _changed = false;
                    next = DateTimeOffset.UtcNow.AddSeconds(2);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private static T Load<T>(string name)
    {
        using var stream = typeof(AodpHostedService).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("Resource is missing: " + name);
        return JsonSerializer.Deserialize<T>(stream)!;
    }
}
