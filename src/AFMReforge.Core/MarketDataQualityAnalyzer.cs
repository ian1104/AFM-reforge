namespace AFMReforge.Core;

public sealed record MarketLocationCoverage(
    string LocationId,
    int RecordCount,
    int DistinctItemCount,
    int ObservationCount,
    DateTimeOffset? LatestCapturedAt,
    double? AgeMinutes,
    string Freshness);

public sealed record MarketDataQualityReport(
    int RecordCount,
    int ObservationCount,
    int DistinctItemCount,
    int DistinctLocationCount,
    int MissingItemTypeCount,
    int MissingLocationCount,
    int MissingCapturedAtCount,
    int InvalidPriceCount,
    int InvalidAmountCount,
    int UnknownAuctionTypeCount,
    int ResponseAuctionTypeMismatchCount,
    IReadOnlyList<MarketLocationCoverage> Locations);

/// <summary>
/// Summarizes the integrity and freshness of stored observations without
/// assuming that every known Albion city has already been visited.
/// </summary>
public sealed class MarketDataQualityAnalyzer
{
    public const int FreshWithinMinutes = 30;
    public const int StaleAfterMinutes = 120;

    public MarketDataQualityReport Analyze(
        IReadOnlyCollection<MarketRecordView> rows,
        int observationCount,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (observationCount < 0)
            throw new ArgumentOutOfRangeException(nameof(observationCount));

        var validItems = rows
            .Where(x => !string.IsNullOrWhiteSpace(x.ItemTypeId))
            .Select(x => x.ItemTypeId!)
            .Distinct(StringComparer.Ordinal)
            .Count();

        var locations = rows
            .Where(x => !string.IsNullOrWhiteSpace(x.LocationId))
            .GroupBy(x => x.LocationId!, StringComparer.Ordinal)
            .Select(group =>
            {
                var latest = group
                    .Where(x => x.CapturedAt.HasValue)
                    .Select(x => x.CapturedAt!.Value)
                    .DefaultIfEmpty()
                    .Max();
                DateTimeOffset? latestAt = latest == default ? null : latest;
                double? age = latestAt.HasValue
                    ? Math.Max(0, (now - latestAt.Value).TotalMinutes)
                    : null;
                var freshness = age switch
                {
                    null => "UNKNOWN",
                    <= FreshWithinMinutes => "FRESH",
                    <= StaleAfterMinutes => "AGING",
                    _ => "STALE"
                };

                return new MarketLocationCoverage(
                    group.Key,
                    group.Count(),
                    group.Where(x => !string.IsNullOrWhiteSpace(x.ItemTypeId))
                        .Select(x => x.ItemTypeId!)
                        .Distinct(StringComparer.Ordinal)
                        .Count(),
                    group.Where(x => x.ObservationId.HasValue)
                        .Select(x => x.ObservationId!.Value)
                        .Distinct()
                        .Count(),
                    latestAt,
                    age,
                    freshness);
            })
            .OrderBy(x => x.LocationId, StringComparer.Ordinal)
            .ToArray();

        var mismatchCount = rows.Count(row =>
        {
            var expected = row.ResponseKind switch
            {
                MarketResponseKind.Offers or MarketResponseKind.LoadoutOffers => "Offer",
                MarketResponseKind.Requests => "Request",
                _ => null
            };
            return expected is not null
                && !string.IsNullOrWhiteSpace(row.AuctionType)
                && !string.Equals(row.AuctionType, expected, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(row.AuctionType, "Unknown", StringComparison.OrdinalIgnoreCase);
        });

        return new MarketDataQualityReport(
            rows.Count,
            observationCount,
            validItems,
            locations.Length,
            rows.Count(x => string.IsNullOrWhiteSpace(x.ItemTypeId)),
            rows.Count(x => string.IsNullOrWhiteSpace(x.LocationId)),
            rows.Count(x => !x.CapturedAt.HasValue),
            rows.Count(x => !ulong.TryParse(x.UnitPriceSilver, out _)),
            rows.Count(x => !uint.TryParse(x.Amount, out _)),
            rows.Count(x => !Enum.TryParse<MarketOrderType>(x.AuctionType, true, out var type)
                || type == MarketOrderType.Unknown),
            mismatchCount,
            locations);
    }
}
