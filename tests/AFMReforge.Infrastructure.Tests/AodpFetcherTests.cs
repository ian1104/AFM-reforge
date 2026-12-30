using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AFMReforge.Core;
using AFMReforge.Infrastructure;

namespace AFMReforge.Infrastructure.Tests;

public sealed class AodpFetcherTests
{
    private sealed class Fake : HttpMessageHandler
    {
        public int Calls;
        public HttpStatusCode Code = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var json = request.RequestUri!.AbsolutePath.Contains("/history/")
                ? "[{\"location\":\"Lymhurst\",\"item_id\":\"T4_BAG\",\"quality\":1,\"data\":[{\"item_count\":2,\"avg_price\":50,\"timestamp\":\"" + DateTime.UtcNow.ToString("yyyy-MM-dd") + "T00:00:00\"}]}]"
                : "[{\"item_id\":\"T4_BAG\",\"city\":\"Lymhurst\",\"quality\":1,\"sell_price_min\":60,\"sell_price_min_date\":\"2026-01-01T00:00:00\"}]";
            return Task.FromResult(new HttpResponseMessage(Code) { Content = new StringContent(json) });
        }
    }

    private static (AodpFetcher Fetcher, AodpStore Store, Fake Handler) Create()
    {
        var store = new AodpStore(Path.Combine(Path.GetTempPath(), "aodp-" + Guid.NewGuid().ToString("N") + ".db"));
        var handler = new Fake();
        return (new AodpFetcher(new HttpClient(handler), store, TimeSpan.Zero), store, handler);
    }

    [Fact]
    public async Task Downloads_are_stored_once_and_history_is_not_repeated()
    {
        var (fetcher, store, handler) = Create();
        var settings = new AodpSettings();

        await fetcher.RunAsync(settings, new[] { "T4_BAG" }, CancellationToken.None);
        await fetcher.RunAsync(settings, new[] { "T4_BAG" }, CancellationToken.None);

        Assert.Equal(3, handler.Calls);
        var market = store.Read("east");
        Assert.Equal(60m, market.Prices.Single().SellPriceMin);
        Assert.Equal(2L, market.Days.Single().Count);
        Assert.Empty(store.Read("west").Prices);
        Assert.Null(fetcher.Status.Error);
    }

    [Fact]
    public void A_price_that_is_gone_is_removed()
    {
        var (_, store, _) = Create();
        store.SavePrices("east", new[] { new AodpPrice("T4_BAG", "1002", 1, 60, DateTimeOffset.UtcNow, 0, null) });
        store.SavePrices("east", new[] { new AodpPrice("T4_BAG", "1002", 1, 0, null, 0, null) });
        Assert.Empty(store.Read("east").Prices);
    }

    [Fact]
    public async Task A_failed_request_is_reported()
    {
        var (fetcher, _, handler) = Create();
        handler.Code = HttpStatusCode.InternalServerError;

        await fetcher.RunAsync(new AodpSettings(), new[] { "T4_BAG" }, CancellationToken.None);

        Assert.False(fetcher.Status.Running);
        Assert.True(fetcher.Status.Error!.Contains("500"));
    }
}
