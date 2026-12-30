using System;
using System.Linq;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class CityTradeAnalyzerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);

    private static MarketRecordView Order(string location, string type, string price, string quality = "1", string amount = "10")
        => new(1, "T", MarketResponseKind.Offers, null, Now, "1", "T4_BAG", "BAG",
            location, quality, "0", price, amount, type, null, null, null, null);

    private static readonly MarketRecordView[] Market =
    {
        Order("1002", "Offer", "1000", amount: "5"), Order("1002", "Request", "800"),
        Order("3008", "Offer", "2000"), Order("3008", "Request", "1500", amount: "3")
    };

    private static CityTrade[] Run(TradeMethod buy, TradeMethod sell, string? from = "1002", string? to = "3008")
        => new CityTradeAnalyzer()
            .Analyze(Market, new CityTradeOptions(buy, sell, true, from, to), Now)
            .ToArray();

    [Fact]
    public void Instant_trades_pay_only_the_sales_tax()
    {
        var trade = Run(TradeMethod.Instant, TradeMethod.Instant).Single();
        Assert.Equal(1000m, trade.BuyPriceSilver);
        Assert.Equal(1500m, trade.SellPriceSilver);
        Assert.Equal(440m, trade.ProfitSilver);
        Assert.Equal(3L, trade.Amount);
    }

    [Fact]
    public void Own_orders_pay_the_setup_fee_on_each_side()
    {
        var trade = Run(TradeMethod.PlaceOrder, TradeMethod.PlaceOrder).Single();
        Assert.Equal(801m, trade.BuyPriceSilver);
        Assert.Equal(1999m, trade.SellPriceSilver);
        Assert.Equal(1999m * 0.935m - 801m * 1.025m, trade.ProfitSilver);
        Assert.True(trade.Amount is null);
    }

    [Fact]
    public void Without_cities_the_best_route_between_different_cities_is_chosen()
    {
        var trade = Run(TradeMethod.Instant, TradeMethod.Instant, null, null).Single();
        Assert.Equal("1002", trade.BuyLocationId);
        Assert.Equal("3008", trade.SellLocationId);
    }

    [Fact]
    public void A_buy_order_of_higher_quality_does_not_accept_a_lower_one()
    {
        var rows = new[] { Order("1002", "Offer", "100"), Order("3008", "Request", "900", quality: "3") };
        var options = new CityTradeOptions(TradeMethod.Instant, TradeMethod.Instant, true);
        Assert.Equal(0, new CityTradeAnalyzer().Analyze(rows, options, Now).Count);
    }
}
