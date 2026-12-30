namespace AFMReforge.Core;

public sealed record ObservedPriceSpreadCandidate(
    string ItemTypeId,
    byte QualityLevel,
    byte EnchantmentLevel,
    MarketResponseKind ResponseKind,
    string AuctionType,
    int LocationCount,
    string LowestPriceLocationId,
    decimal LowestObservedUnitPriceSilver,
    string HighestPriceLocationId,
    decimal HighestObservedUnitPriceSilver,
    decimal ObservedSpreadSilver,
    decimal? ObservedSpreadPercent,
    DateTimeOffset LatestCapturedAt,
    int RecordCount);

/// <summary>
/// Finds cross-location price differences from each location's latest captured
/// response for the same item dimensions. These are research candidates only:
/// they do not imply buy/sell direction or executable arbitrage.
/// </summary>
public sealed class ObservedPriceSpreadAnalyzer
{
    public IReadOnlyList<ObservedPriceSpreadCandidate> Analyze(
        IReadOnlyCollection<MarketRecordView> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var eligible = rows
            .Where(x => !string.IsNullOrWhiteSpace(x.ItemTypeId)
                && !string.IsNullOrWhiteSpace(x.LocationId)
                && x.CapturedAt.HasValue
                && byte.TryParse(x.QualityLevel, out _)
                && byte.TryParse(x.EnchantmentLevel, out _)
                && decimal.TryParse(x.UnitPriceSilver, out _)
                && Enum.TryParse<MarketOrderType>(x.AuctionType, true, out var type)
                && type is MarketOrderType.Offer or MarketOrderType.Request)
            .ToArray();

        var results = new List<ObservedPriceSpreadCandidate>();

        foreach (var itemGroup in eligible.GroupBy(x => new
        {
            x.ItemTypeId,
            x.QualityLevel,
            x.EnchantmentLevel,
            x.ResponseKind,
            AuctionType = x.AuctionType
        }))
        {
            var latestByLocation = itemGroup
                .GroupBy(x => x.LocationId!, StringComparer.Ordinal)
                .Select(locationGroup =>
                {
                    var latestAt = locationGroup.Max(x => x.CapturedAt!.Value);
                    var latestRows = locationGroup
                        .Where(x => x.CapturedAt == latestAt)
                        .ToArray();
                    var prices = latestRows
                        .Select(x => decimal.Parse(x.UnitPriceSilver!, System.Globalization.CultureInfo.InvariantCulture))
                        .ToArray();
                    // The best price in each city: cheapest to buy, or highest to sell into.
                    var best = itemGroup.Key.AuctionType!.Equals("Offer", StringComparison.OrdinalIgnoreCase)
                        ? prices.Min()
                        : prices.Max();
                    return new
                    {
                        LocationId = locationGroup.Key,
                        LatestAt = latestAt,
                        Price = best,
                        Count = latestRows.Length
                    };
                })
                .ToArray();

            if (latestByLocation.Length < 2)
                continue;

            var lowest = latestByLocation.OrderBy(x => x.Price).First();
            var highest = latestByLocation.OrderByDescending(x => x.Price).First();
            var spread = highest.Price - lowest.Price;
            decimal? percent = lowest.Price == 0m ? null : spread / lowest.Price * 100m;

            results.Add(new ObservedPriceSpreadCandidate(
                itemGroup.Key.ItemTypeId!,
                byte.Parse(itemGroup.Key.QualityLevel!, System.Globalization.CultureInfo.InvariantCulture),
                byte.Parse(itemGroup.Key.EnchantmentLevel!, System.Globalization.CultureInfo.InvariantCulture),
                itemGroup.Key.ResponseKind,
                itemGroup.Key.AuctionType!,
                latestByLocation.Length,
                lowest.LocationId,
                lowest.Price,
                highest.LocationId,
                highest.Price,
                spread,
                percent,
                latestByLocation.Max(x => x.LatestAt),
                latestByLocation.Sum(x => x.Count)));
        }

        return results
            .OrderByDescending(x => x.ObservedSpreadPercent ?? -1m)
            .ThenByDescending(x => x.ObservedSpreadSilver)
            .ToArray();
    }
}
