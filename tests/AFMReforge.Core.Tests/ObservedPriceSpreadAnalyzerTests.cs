using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class ObservedPriceSpreadAnalyzerTests
{
    [Fact]
    public void ComparesLatestCapturedResponsesAcrossLocations()
    {
        var rows = new[]
        {
            Row(1, "CITY_A", 100, "2026-12-28T01:00:00Z"),
            Row(2, "CITY_A", 120, "2026-12-28T01:00:00Z"),
            Row(3, "CITY_A", 80, "2026-12-28T00:00:00Z"),
            Row(4, "CITY_B", 150, "2026-12-28T02:00:00Z")
        };

        var result = Assert.Single(new ObservedPriceSpreadAnalyzer().Analyze(rows));

        Assert.Equal("CITY_A", result.LowestPriceLocationId);
        Assert.Equal(100m, result.LowestObservedUnitPriceSilver);
        Assert.Equal("CITY_B", result.HighestPriceLocationId);
        Assert.Equal(150m, result.HighestObservedUnitPriceSilver);
        Assert.Equal(50m, result.ObservedSpreadSilver);
        Assert.Equal(50m, result.ObservedSpreadPercent);
        Assert.Equal(2, result.LocationCount);
        Assert.Equal(3, result.RecordCount);
    }

    [Fact]
    public void DoesNotCompareDifferentResponseKindsOrAuctionTypes()
    {
        var rows = new[]
        {
            Row(1, "CITY_A", 100, "2026-12-28T01:00:00Z"),
            Row(2, "CITY_B", 200, "2026-12-28T01:00:00Z", responseKind: MarketResponseKind.Requests),
            Row(3, "CITY_C", 300, "2026-12-28T01:00:00Z", auctionType: "Request")
        };

        Assert.Empty(new ObservedPriceSpreadAnalyzer().Analyze(rows));
    }

    [Fact]
    public void IgnoresUnknownOrMissingLocations()
    {
        var rows = new[]
        {
            Row(1, "", 100, "2026-12-28T01:00:00Z"),
            Row(2, "CITY_B", 200, "2026-12-28T01:00:00Z")
        };

        Assert.Empty(new ObservedPriceSpreadAnalyzer().Analyze(rows));
    }

    [Fact]
    public void DoesNotProduceCandidateWithOnlyOneLocation()
    {
        var rows = new[]
        {
            Row(1, "CITY_A", 100, "2026-12-28T01:00:00Z"),
            Row(2, "CITY_A", 200, "2026-12-28T02:00:00Z")
        };

        Assert.Empty(new ObservedPriceSpreadAnalyzer().Analyze(rows));
    }

    [Fact]
    public void ComparesTheBestPriceOfEachCity()
    {
        var rows = new[]
        {
            Row(1, "CITY_A", 100, "2026-12-28T01:00:00Z"),
            Row(2, "CITY_B", 150, "2026-12-28T01:00:00Z"),
            Row(3, "CITY_B", 999999, "2026-12-28T01:00:00Z")
        };

        var result = Assert.Single(new ObservedPriceSpreadAnalyzer().Analyze(rows));

        Assert.Equal(150m, result.HighestObservedUnitPriceSilver);
    }

    private static MarketRecordView Row(
        long id,
        string location,
        decimal price,
        string capturedAt,
        MarketResponseKind responseKind = MarketResponseKind.Offers,
        string auctionType = "Offer")
        => new(
            id,
            "AuctionGetOffersResponse",
            responseKind,
            "1",
            DateTimeOffset.Parse(capturedAt),
            id.ToString(),
            "T4_BAG",
            "BAG",
            location,
            "4",
            "0",
            price.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "2",
            auctionType,
            "2027-01-01T00:00:00Z",
            "0",
            null,
            Guid.NewGuid());
}
