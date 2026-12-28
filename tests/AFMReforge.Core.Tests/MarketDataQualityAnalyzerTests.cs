using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class MarketDataQualityAnalyzerTests
{
    [Fact]
    public void ReportsLocationCoverageAndFreshnessFromLatestCapture()
    {
        var now = DateTimeOffset.Parse("2026-12-28T12:00:00Z");
        var rows = new[]
        {
            Row(1, "CITY_A", "ITEM_A", "2026-12-28T11:50:00Z"),
            Row(2, "CITY_A", "ITEM_B", "2026-12-28T11:40:00Z"),
            Row(3, "CITY_B", "ITEM_A", "2026-12-28T09:00:00Z"),
            Row(4, "CITY_C", "ITEM_C", null)
        };

        var report = new MarketDataQualityAnalyzer().Analyze(rows, 3, now);

        Assert.Equal(4, report.RecordCount);
        Assert.Equal(3, report.ObservationCount);
        Assert.Equal(3, report.DistinctLocationCount);
        Assert.Equal(3, report.DistinctItemCount);
        Assert.Equal("FRESH", report.Locations.Single(x => x.LocationId == "CITY_A").Freshness);
        Assert.Equal("STALE", report.Locations.Single(x => x.LocationId == "CITY_B").Freshness);
        Assert.Equal("UNKNOWN", report.Locations.Single(x => x.LocationId == "CITY_C").Freshness);
        Assert.Equal(2, report.Locations.Single(x => x.LocationId == "CITY_A").DistinctItemCount);
    }

    [Fact]
    public void CountsMissingAndInvalidFieldsAndResponseTypeMismatches()
    {
        var rows = new[]
        {
            Row(1, "CITY_A", "ITEM_A", "2026-12-28T11:50:00Z"),
            Row(2, null, null, null) with
            {
                UnitPriceSilver = "not-a-price",
                Amount = "not-an-amount",
                AuctionType = "Request"
            }
        };

        var report = new MarketDataQualityAnalyzer().Analyze(
            rows, 2, DateTimeOffset.Parse("2026-12-28T12:00:00Z"));

        Assert.Equal(1, report.MissingItemTypeCount);
        Assert.Equal(1, report.MissingLocationCount);
        Assert.Equal(1, report.MissingCapturedAtCount);
        Assert.Equal(1, report.InvalidPriceCount);
        Assert.Equal(1, report.InvalidAmountCount);
        Assert.Equal(1, report.ResponseAuctionTypeMismatchCount);
    }

    [Fact]
    public void DoesNotFlagUnknownAuctionTypeAsResponseMismatch()
    {
        var row = Row(1, "CITY_A", "ITEM_A", "2026-12-28T11:50:00Z") with
        {
            AuctionType = "Unknown"
        };

        var report = new MarketDataQualityAnalyzer().Analyze(
            [row], 1, DateTimeOffset.Parse("2026-12-28T12:00:00Z"));

        Assert.Equal(1, report.UnknownAuctionTypeCount);
        Assert.Equal(0, report.ResponseAuctionTypeMismatchCount);
    }

    private static MarketRecordView Row(long id, string? location, string? item, string? capturedAt)
        => new(
            id,
            "AuctionGetOffersResponse",
            MarketResponseKind.Offers,
            "1",
            capturedAt is null ? null : DateTimeOffset.Parse(capturedAt),
            id.ToString(),
            item,
            "GROUP",
            location,
            "4",
            "0",
            "1250",
            "2",
            "Offer",
            "2027-01-01T00:00:00Z",
            "0",
            null,
            Guid.NewGuid());
}
