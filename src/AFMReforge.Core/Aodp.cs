using System.Globalization;
using System.Text.Json;

namespace AFMReforge.Core;

/// <summary>Current best prices of one item, quality and place, as shared by the Albion Data Project.</summary>
public sealed record AodpPrice(
    string ItemId, string LocationId, byte Quality,
    decimal SellPriceMin, DateTimeOffset? SellDate,
    decimal BuyPriceMax, DateTimeOffset? BuyDate);

/// <summary>Average traded price and traded count of one day.</summary>
public sealed record AodpDay(string ItemId, string LocationId, byte Quality, DateTimeOffset Day, decimal AveragePrice, long Count);

public static class AodpApi
{
    public static readonly IReadOnlyDictionary<string, string> Hosts = new Dictionary<string, string>
    {
        ["east"] = "https://east.albion-online-data.com",
        ["west"] = "https://west.albion-online-data.com",
        ["europe"] = "https://europe.albion-online-data.com"
    };

    /// <summary>Location id used by this program, and the name the API uses.</summary>
    public static readonly IReadOnlyDictionary<string, string> Locations = new Dictionary<string, string>
    {
        ["3003"] = "Black Market", ["3005"] = "Caerleon", ["1002"] = "Lymhurst", ["2004"] = "Bridgewatch",
        ["3008"] = "Martlock", ["4002"] = "Fort Sterling", ["7"] = "Thetford", ["5003"] = "Brecilien"
    };

    // The service limits the length of a request address.
    private const int MaxUrlLength = 3500;

    public static IReadOnlyList<string> Urls(string server, bool history, IEnumerable<string> items, IEnumerable<string> locationIds)
    {
        var host = Hosts[server];
        var places = string.Join(',', locationIds.Where(Locations.ContainsKey).Select(x => Uri.EscapeDataString(Locations[x])));
        if (places.Length == 0)
            return [];

        var head = host + (history ? "/api/v2/stats/history/" : "/api/v2/stats/prices/");
        var tail = ".json?locations=" + places + (history ? "&time-scale=24" : "");
        var urls = new List<string>();
        var batch = new List<string>();
        var length = head.Length + tail.Length;

        foreach (var item in items)
        {
            var text = Uri.EscapeDataString(item).Replace("%40", "@");
            if (batch.Count > 0 && length + text.Length + 1 > MaxUrlLength)
            {
                urls.Add(head + string.Join(',', batch) + tail);
                batch.Clear();
                length = head.Length + tail.Length;
            }
            batch.Add(text);
            length += text.Length + 1;
        }

        if (batch.Count > 0)
            urls.Add(head + string.Join(',', batch) + tail);
        return urls;
    }

    public static IReadOnlyList<AodpPrice> ParsePrices(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<AodpPrice>();

        foreach (var row in document.RootElement.EnumerateArray())
        {
            var item = Text(row, "item_id");
            var location = LocationId(Text(row, "city"));
            var quality = (byte)Math.Clamp(Number(row, "quality"), 0, 255);
            var sell = Number(row, "sell_price_min");
            var buy = Number(row, "buy_price_max");
            // Entries without any price are kept: they replace a price that is gone.
            if (item is null || location is null)
                continue;

            result.Add(new AodpPrice(item, location, quality,
                sell, sell > 0 ? Date(row, "sell_price_min_date") : null,
                buy, buy > 0 ? Date(row, "buy_price_max_date") : null));
        }

        return result;
    }

    public static IReadOnlyList<AodpDay> ParseHistory(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<AodpDay>();

        foreach (var row in document.RootElement.EnumerateArray())
        {
            var item = Text(row, "item_id");
            var location = LocationId(Text(row, "location"));
            var quality = (byte)Math.Clamp(Number(row, "quality"), 0, 255);
            if (item is null || location is null || !row.TryGetProperty("data", out var data))
                continue;

            foreach (var point in data.EnumerateArray())
            {
                var price = Number(point, "avg_price");
                var day = Date(point, "timestamp");
                if (price > 0 && day is not null)
                    result.Add(new AodpDay(item, location, quality, day.Value, price, (long)Number(point, "item_count")));
            }
        }

        return result;
    }

    private static string? LocationId(string? name)
        => Locations.FirstOrDefault(x => string.Equals(x.Value, name, StringComparison.OrdinalIgnoreCase)).Key;

    private static string? Text(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static decimal Number(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)
            ? number : 0m;

    // Times have no zone and are UTC. Year 1 means "never".
    private static DateTimeOffset? Date(JsonElement row, string name)
        => DateTimeOffset.TryParse(Text(row, name), CultureInfo.InvariantCulture,
               DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date) && date.Year > 2000
            ? date : null;
}
