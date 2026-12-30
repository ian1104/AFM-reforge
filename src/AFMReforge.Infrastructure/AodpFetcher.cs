using System.Net;
using AFMReforge.Core;

namespace AFMReforge.Infrastructure;

public sealed record AodpStatus(
    bool Running, int Done, int Total, int Items,
    DateTimeOffset? LastSucceeded, DateTimeOffset? LastHistory, string? Error);

/// <summary>Downloads the chosen items' prices. Only reads from the service; nothing is uploaded.</summary>
public sealed class AodpFetcher
{
    // The service allows 180 requests a minute and 300 in five minutes.
    private static readonly TimeSpan Spacing = TimeSpan.FromMilliseconds(1100);
    private static readonly TimeSpan HistoryAge = TimeSpan.FromHours(6);

    private readonly HttpClient _client;
    private readonly AodpStore _store;
    private readonly TimeSpan _spacing;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Queue<DateTimeOffset> _sent = new();
    private AodpStatus _status = new(false, 0, 0, 0, null, null, null);
    private string? _historyKey;

    public AodpFetcher(HttpClient client, AodpStore store, TimeSpan? spacing = null)
    {
        _client = client;
        _store = store;
        _spacing = spacing ?? Spacing;
    }

    public AodpStatus Status => _status;

    /// <summary>Returns false when a download is already running.</summary>
    public async Task<bool> RunAsync(AodpSettings settings, IReadOnlyList<string> items, CancellationToken cancellationToken)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
            return false;

        try
        {
            var now = DateTimeOffset.UtcNow;
            var prices = AodpApi.Urls(settings.Server, false, items, settings.Locations);
            var key = settings.Server + "|" + string.Join(',', settings.Locations) + "|" + string.Join(',', items);
            var wantHistory = key != _historyKey || _status.LastHistory is null || now - _status.LastHistory > HistoryAge;
            var history = wantHistory ? AodpApi.Urls(settings.Server, true, items, settings.Locations) : [];

            if (prices.Count == 0 || items.Count == 0)
            {
                _status = _status with { Running = false, Error = "받아올 도시나 아이템이 선택되지 않았습니다." };
                return true;
            }

            _status = _status with { Running = true, Done = 0, Total = prices.Count + history.Count, Items = items.Count, Error = null };

            foreach (var url in prices)
            {
                _store.SavePrices(settings.Server, AodpApi.ParsePrices(await GetAsync(url, cancellationToken)));
                _status = _status with { Done = _status.Done + 1 };
            }

            foreach (var url in history)
            {
                _store.SaveDays(settings.Server, AodpApi.ParseHistory(await GetAsync(url, cancellationToken)), DateTimeOffset.UtcNow);
                _status = _status with { Done = _status.Done + 1 };
            }

            if (wantHistory)
                _historyKey = key;

            _status = _status with
            {
                Running = false,
                LastSucceeded = DateTimeOffset.UtcNow,
                LastHistory = wantHistory ? DateTimeOffset.UtcNow : _status.LastHistory
            };
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _status = _status with { Running = false, Error = "받아오기를 중단했습니다." };
            return true;
        }
        catch (Exception exception)
        {
            _status = _status with { Running = false, Error = exception.Message };
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string> GetAsync(string url, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await WaitForTurnAsync(cancellationToken);
            using var response = await _client.GetAsync(url, cancellationToken);
            if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < 3)
            {
                await Task.Delay(_spacing * 55, cancellationToken);
                continue;
            }
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"AODP 응답 {(int)response.StatusCode}");
            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
    }

    private async Task WaitForTurnAsync(CancellationToken cancellationToken)
    {
        var window = TimeSpan.FromMinutes(5);
        while (_sent.Count > 0 && DateTimeOffset.UtcNow - _sent.Peek() > window)
            _sent.Dequeue();

        // Stay under the five-minute limit with some room to spare.
        if (_sent.Count >= 280)
            await Task.Delay(window - (DateTimeOffset.UtcNow - _sent.Peek()) + TimeSpan.FromSeconds(1), cancellationToken);
        if (_sent.Count > 0)
            await Task.Delay(_spacing, cancellationToken);
        _sent.Enqueue(DateTimeOffset.UtcNow);
    }
}
