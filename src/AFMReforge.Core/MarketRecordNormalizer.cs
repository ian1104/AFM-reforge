using System.Globalization;

namespace AFMReforge.Core;

/// <summary>
/// Read-time cleanup for analysis. Stored rows are never changed.
/// </summary>
public static class MarketRecordNormalizer
{
    // Same portal-to-city table as AFMDataClientCore/Locations/AlbionLocations.cs.
    private static readonly Dictionary<int, int> PortalToCity = new()
    {
        { 301, 7 }, { 1301, 1002 }, { 2301, 2004 }, { 3301, 3008 }, { 4301, 4002 }, { 3013, 3005 }
    };

    public static string? NormalizeLocationId(string? locationId)
    {
        if (!int.TryParse(locationId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            return locationId;

        return (PortalToCity.TryGetValue(id, out var city) ? city : id).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Keeps the newest row of each order. Rows without an order id are all kept.
    /// </summary>
    public static IReadOnlyList<MarketRecordView> LatestPerOrder(IEnumerable<MarketRecordView> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var normalized = rows.Select(x => x with { LocationId = NormalizeLocationId(x.LocationId) }).ToArray();

        var withoutOrderId = normalized.Where(x => !HasOrderId(x));
        var latest = normalized
            .Where(HasOrderId)
            .GroupBy(x => x.OrderId!, StringComparer.Ordinal)
            .Select(group =>
            {
                var newestFirst = group
                    .OrderByDescending(x => x.CapturedAt)
                    .ThenByDescending(x => x.StorageRecordId)
                    .ToArray();
                var newest = newestFirst[0];

                // An order cannot move, so an earlier known location still applies.
                return string.IsNullOrWhiteSpace(newest.LocationId)
                    ? newest with { LocationId = newestFirst.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.LocationId))?.LocationId }
                    : newest;
            });

        return latest.Concat(withoutOrderId).OrderByDescending(x => x.StorageRecordId).ToArray();
    }

    /// <summary>A market search returns at most this many orders.</summary>
    private const int ResponsePageSize = 50;

    // Pages of one search arrive seconds apart; this protects orders seen on an earlier page.
    private static readonly TimeSpan PagingGrace = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The newest row of each order, without the orders that a later response shows to be gone
    /// (filled or cancelled). The game never reports removal, so it is inferred:
    /// 1) a later response lists a worse price for the same item, enchant and quality, but not the order;
    /// 2) a later response ended before the page limit, listed several qualities of the item
    ///    (so no quality filter was applied), but not the order.
    /// Stored rows are never changed.
    /// </summary>
    public static IReadOnlyList<MarketRecordView> LiveOrders(IReadOnlyCollection<MarketRecordView> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var latest = LatestPerOrder(rows);
        var byKey = latest
            .Where(x => HasOrderId(x) && x.CapturedAt is not null && TryPrice(x, out _))
            .ToLookup(x => (x.LocationId, Side(x), x.ItemTypeId, x.EnchantmentLevel));
        var gone = new HashSet<string>(StringComparer.Ordinal);

        var responses = rows
            .Where(x => x.ObservationId is not null && x.CapturedAt is not null && TryPrice(x, out _))
            .GroupBy(x => (x.ObservationId, Location: NormalizeLocationId(x.LocationId), Side: Side(x)));

        foreach (var response in responses)
        {
            var (_, location, side) = response.Key;
            if (string.IsNullOrWhiteSpace(location) || side is null)
                continue;

            var page = response.OrderBy(x => x.StorageRecordId).ToArray();
            var prices = page.Select(Price).ToArray();
            var request = side == MarketOrderType.Request;

            // Nothing can be inferred from a response that is not sorted best price first.
            var sorted = request ? prices.OrderByDescending(x => x) : prices.OrderBy(x => x);
            if (!prices.SequenceEqual(sorted))
                continue;

            var time = page.Max(x => x.CapturedAt!.Value);
            var listed = page.Select(x => x.OrderId).ToHashSet(StringComparer.Ordinal);
            var best = prices[0];

            foreach (var item in page.GroupBy(x => (x.ItemTypeId, x.EnchantmentLevel)))
            {
                var qualities = item.GroupBy(x => x.QualityLevel).ToDictionary(
                    g => g.Key ?? "",
                    g => request ? g.Min(Price) : g.Max(Price));
                var complete = page.Length < ResponsePageSize && qualities.Count > 1;

                foreach (var order in byKey[(location, side, item.Key.ItemTypeId, item.Key.EnchantmentLevel)])
                {
                    if (order.CapturedAt >= time || listed.Contains(order.OrderId))
                        continue;

                    var price = Price(order);
                    var earlierPagePossible = time - order.CapturedAt!.Value <= PagingGrace;

                    if (qualities.TryGetValue(order.QualityLevel ?? "", out var worst)
                        && (request ? price > worst : price < worst)
                        && ((request ? price <= best : price >= best) || !earlierPagePossible))
                        gone.Add(order.OrderId!);
                    else if (complete && !earlierPagePossible)
                        gone.Add(order.OrderId!);
                }
            }
        }

        return latest.Where(x => !HasOrderId(x) || !gone.Contains(x.OrderId!)).ToArray();
    }

    private static MarketOrderType? Side(MarketRecordView row)
        => Enum.TryParse<MarketOrderType>(row.AuctionType, true, out var side) ? side : null;

    private static bool TryPrice(MarketRecordView row, out decimal price)
        => decimal.TryParse(row.UnitPriceSilver, NumberStyles.Number, CultureInfo.InvariantCulture, out price) && price > 0;

    private static decimal Price(MarketRecordView row)
        => TryPrice(row, out var price) ? price : 0;

    private static bool HasOrderId(MarketRecordView row)
        => !string.IsNullOrWhiteSpace(row.OrderId) && row.OrderId != "0";
}
