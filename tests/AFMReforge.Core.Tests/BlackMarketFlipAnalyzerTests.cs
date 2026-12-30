using System.Collections.Generic;
using System;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class BlackMarketFlipAnalyzerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static MarketRecordView Row(string location, string type, string price, string quality = "1",
        string expires = "2026-02-01T00:00:00", string amount = "1")
        => new(1, "T", MarketResponseKind.Offers, null, Now, "1", "T4_MAIN_AXE", "T4_MAIN_AXE",
            location, quality, "0", price, amount, type, expires, "0", null, null);

    private static IReadOnlyList<BlackMarketFlip> Run(bool premium, params MarketRecordView[] rows)
        => new BlackMarketFlipAnalyzer().Analyze(rows, premium, Now);

    [Fact]
    public void Profit_subtracts_sales_tax()
    {
        var rows = new[] { Row("1002", "Offer", "800"), Row("3003", "Request", "1000") };
        Assert.Equal(160m, Assert.Single(Run(true, rows)).ProfitSilver);
        Assert.Equal(120m, Assert.Single(Run(false, rows)).ProfitSilver);
    }

    [Fact]
    public void City_buy_order_is_not_a_purchase_price()
        => Assert.Empty(Run(true, Row("1002", "Request", "10"), Row("3003", "Request", "1000")));

    [Fact]
    public void Higher_quality_can_fill_a_lower_quality_request_only()
    {
        var flip = Assert.Single(Run(true, Row("1002", "Offer", "500", "3"), Row("3003", "Request", "900", "1")));
        Assert.Equal((byte)1, flip.SellQualityLevel);
        Assert.Empty(Run(true, Row("1002", "Offer", "500", "1"), Row("3003", "Request", "900", "3")));
    }

    [Fact]
    public void Cheapest_offer_and_best_request_are_paired()
    {
        var flip = Assert.Single(Run(true,
            Row("7", "Offer", "700"), Row("7", "Offer", "600"),
            Row("3003", "Request", "800"), Row("3003", "Request", "1000")));
        Assert.Equal(600m, flip.BuyPriceSilver);
        Assert.Equal(1000m, flip.SellPriceSilver);
    }

    [Fact]
    public void Expired_orders_are_ignored()
        => Assert.Empty(Run(true,
            Row("7", "Offer", "600", expires: "2025-12-31T00:00:00"), Row("3003", "Request", "1000")));
}
