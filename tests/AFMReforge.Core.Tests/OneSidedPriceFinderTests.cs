using System;
using System.Collections.Generic;
using System.Linq;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class OneSidedPriceFinderTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 9, 12, 0, 0, TimeSpan.Zero);
    private const string Item = "T5_MAIN_AXE";

    private static MarketRecordView Row(long id, string location, string side, string price, int minutesAgo, string quality = "1")
        => new(id, "T", MarketResponseKind.Offers, null, Now.AddMinutes(-minutesAgo), id.ToString(), Item, Item,
            location, quality, "0", price, "1", side, "", "0", null, null);

    private static PriceCheck[] Find(params MarketRecordView[] rows)
        => new OneSidedPriceFinder().Find(rows, rows, true, TimeSpan.FromMinutes(60), Now).ToArray();

    private static PriceCheck[] Find(AodpPrice[] prices, AodpDay[] days, params MarketRecordView[] rows)
        => new OneSidedPriceFinder().Find(rows, rows, true, TimeSpan.FromMinutes(60), Now, new SharedMarket(prices, days)).ToArray();

    private static AodpPrice Sell(string location, decimal price, int minutesAgo = 30, byte quality = 1)
        => new(Item, location, quality, price, Now.AddMinutes(-minutesAgo), 0, null);

    private static AodpPrice Demand(decimal price, int minutesAgo = 30, byte quality = 1)
        => new(Item, "3003", quality, 0, null, price, Now.AddMinutes(-minutesAgo));

    private static AodpDay Day(string location, decimal price, int daysAgo, long count = 1, byte quality = 1)
        => new(Item, location, quality, Now.AddDays(-daysAgo), price, count);

    [Fact]
    public void Captured_black_market_price_uses_the_usually_cheap_city()
    {
        var check = Assert.Single(Find(
            Row(1, "3003", "Request", "1000", 5),
            Row(2, "1002", "Offer", "500", 180), Row(3, "1002", "Offer", "700", 300), Row(4, "1002", "Offer", "600", 400),
            Row(5, "3008", "Offer", "900", 180)));

        Assert.Equal("1002", check.Buy.LocationId);
        Assert.Equal(PriceSource.CapturedHistory, check.Buy.Source);
        Assert.Equal(600m, check.Buy.PriceSilver);
        Assert.Equal(3L, check.Buy.Samples);
        Assert.Equal(360m, check.EstimatedProfitSilver);
    }

    [Fact]
    public void Captured_city_price_uses_the_past_black_market_price()
    {
        var check = Assert.Single(Find(Row(1, "1002", "Offer", "500", 5), Row(2, "3003", "Request", "1000", 180)));
        Assert.Equal(PriceSource.CapturedHistory, check.Sell.Source);
        Assert.Equal(460m, check.EstimatedProfitSilver);
    }

    [Fact]
    public void Trades_with_both_sides_captured_or_no_current_side_are_not_listed()
    {
        Assert.Empty(Find(Row(1, "1002", "Offer", "500", 5), Row(2, "3003", "Request", "1000", 5)));
        Assert.Empty(Find(Row(1, "3003", "Request", "1000", 5)));
        Assert.Empty(Find(Row(1, "1002", "Offer", "500", 200), Row(2, "3003", "Request", "1000", 200)));
    }

    [Fact]
    public void Lower_quality_offer_cannot_fill_a_higher_quality_request()
        => Assert.Empty(Find(Row(1, "3003", "Request", "1000", 5, "3"), Row(2, "1002", "Offer", "500", 180, "1")));

    [Fact]
    public void Shared_prices_alone_suggest_a_trade_with_traded_count()
    {
        var check = Assert.Single(Find(new[] { Sell("1002", 500), Demand(1000) },
            new[] { Day("3003", 1000, 1, 4), Day("3003", 900, 2, 3) }));
        Assert.Equal(PriceSource.Shared, check.Sell.Source);
        Assert.Equal(460m, check.EstimatedProfitSilver);
        Assert.Equal(7L, check.BlackMarketWeeklyCount);
        Assert.False(check.Suspicious);
    }

    [Fact]
    public void Old_shared_prices_are_not_current()
        => Assert.Empty(Find(new[] { Sell("1002", 500, 600), Demand(1000, 600) }, Array.Empty<AodpDay>()));

    [Fact]
    public void Own_capture_wins_over_shared_price()
    {
        var check = Assert.Single(Find(new[] { Demand(5000), Sell("1002", 500) }, Array.Empty<AodpDay>(),
            Row(1, "3003", "Request", "1000", 5)));
        Assert.Equal(PriceSource.Captured, check.Sell.Source);
        Assert.Equal(1000m, check.Sell.PriceSilver);
    }

    [Fact]
    public void Far_from_usual_price_is_marked_and_a_believable_city_wins()
    {
        var days = new[] { Day("1002", 500, 1), Day("3008", 600, 1), Day("3003", 1000, 1) };
        var check = Assert.Single(Find(new[] { Sell("1002", 10), Sell("3008", 600), Demand(1000) }, days));
        Assert.Equal("3008", check.Buy.LocationId);
        Assert.False(check.Suspicious);

        Assert.True(Assert.Single(Find(new[] { Sell("1002", 10), Demand(1000) }, days.Where(x => x.LocationId != "3008").ToArray())).Suspicious);
    }
}
