using AFMReforge.Core;
using AFMReforge.Infrastructure;

namespace AFMReforge.App;

public static class SettingsEndpoints
{
    private sealed record SettingsRequest(AppSettings Settings, bool? StartWithWindows);

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/settings", (SettingsStore settings, AodpHostedService service) =>
            Results.Ok(View(settings.Current, service)));

        app.MapPost("/api/settings", (HttpRequest request, SettingsRequest body, SettingsStore settings, AodpHostedService service) =>
        {
            if (!FromOwnPage(request)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (body.Settings is null) return Results.BadRequest();

            var saved = settings.Save(body.Settings);
            if (body.StartWithWindows is { } start)
                StartupRegistration.Set(start);
            return Results.Ok(View(saved, service));
        });

        // Counts the items and requests of choices that are not saved yet.
        app.MapPost("/api/settings/preview", (HttpRequest request, AppSettings body, AodpHostedService service) =>
        {
            if (!FromOwnPage(request)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var aodp = body.Normalize().Aodp;
            var items = service.Items(aodp);
            return Results.Ok(new { items = items.Count, requests = AodpApi.Urls(aodp.Server, false, items, aodp.Locations).Count * 2 });
        });

        app.MapGet("/api/aodp/status", (AodpFetcher fetcher) => Results.Ok(fetcher.Status));

        app.MapPost("/api/aodp/run", (HttpRequest request, AodpHostedService service) =>
        {
            if (!FromOwnPage(request)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            service.RequestRun();
            return Results.Accepted();
        });

        // Only the chosen items and places are listed.
        app.MapGet("/api/aodp/prices", (SettingsStore settings, AodpStore store, AodpHostedService service) =>
        {
            var aodp = settings.Current.Aodp;
            var now = DateTimeOffset.UtcNow;
            var items = service.Items(aodp).ToHashSet(StringComparer.Ordinal);
            double? Age(DateTimeOffset? at) => at is { } value ? Math.Max(0, (now - value).TotalMinutes) : null;

            return Results.Ok(store.Read(aodp.Server).Prices
                .Where(x => items.Contains(x.ItemId) && aodp.Locations.Contains(x.LocationId))
                .Select(x => new
                {
                    itemTypeId = x.ItemId,
                    x.LocationId,
                    x.Quality,
                    x.SellPriceMin,
                    sellAgeMinutes = Age(x.SellDate),
                    x.BuyPriceMax,
                    buyAgeMinutes = Age(x.BuyDate)
                }));
        });
    }

    private static object View(AppSettings settings, AodpHostedService service) => new
    {
        settings,
        items = service.Items(settings.Aodp).Count,
        startupSupported = StartupRegistration.Supported,
        startWithWindows = StartupRegistration.IsEnabled()
    };

    // Other web sites must not be able to change this program through the browser.
    // A custom header forces a permission check that this server never grants to them.
    private static bool FromOwnPage(HttpRequest request)
        => request.Headers["X-AFM-Reforge"] == "1"
            && request.Host.Host is "localhost" or "127.0.0.1" or "[::1]";
}
