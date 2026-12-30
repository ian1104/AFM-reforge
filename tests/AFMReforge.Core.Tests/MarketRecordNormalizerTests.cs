using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class MarketRecordNormalizerTests
{
    private static MarketRecordView Row(long id, string? orderId, string? location, int minute, string price = "100")
        => new(id, "T", MarketResponseKind.Offers, null, new DateTimeOffset(2026, 1, 1, 0, minute, 0, TimeSpan.Zero),
            orderId, "T4_MAIN_AXE", "T4_MAIN_AXE", location, "1", "0", price, "1", "Offer", "", "0", null, null);

    [Fact]
    public void Portal_and_padded_ids_map_to_city()
    {
        Assert.Equal("1002", MarketRecordNormalizer.NormalizeLocationId("1301"));
        Assert.Equal("7", MarketRecordNormalizer.NormalizeLocationId("0007"));
        Assert.Equal("3003", MarketRecordNormalizer.NormalizeLocationId("3003"));
        Assert.Equal("@ISLAND@x", MarketRecordNormalizer.NormalizeLocationId("@ISLAND@x"));
        Assert.Null(MarketRecordNormalizer.NormalizeLocationId(null));
    }

    [Fact]
    public void Same_order_keeps_newest_row()
    {
        var result = MarketRecordNormalizer.LatestPerOrder(new[] { Row(1, "9", "3003", 1, "100"), Row(2, "9", "3003", 2, "90") });
        Assert.Equal("90", Assert.Single(result).UnitPriceSilver);
    }

    [Fact]
    public void Missing_location_is_taken_from_the_same_order()
    {
        var result = MarketRecordNormalizer.LatestPerOrder(new[] { Row(1, "9", "1301", 1), Row(2, "9", "", 2) });
        Assert.Equal("1002", Assert.Single(result).LocationId);
    }

    [Fact]
    public void Rows_without_order_id_are_all_kept()
    {
        var result = MarketRecordNormalizer.LatestPerOrder(new[] { Row(1, "0", "7", 1), Row(2, "0", "7", 1), Row(3, null, "7", 1) });
        Assert.Equal(3, result.Count);
    }

    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();

    private static MarketRecordView Order(long id, Guid response, string orderId, int minute, string price,
        string quality = "1", string side = "Request", string location = "3003")
        => Row(id, orderId, location, minute, price) with { ObservationId = response, QualityLevel = quality, AuctionType = side };

    private static string[] Live(params MarketRecordView[] rows)
        => MarketRecordNormalizer.LiveOrders(rows).Select(x => x.OrderId!).OrderBy(x => x).ToArray();

    [Fact]
    public void Filled_buy_order_is_dropped_when_a_lower_one_is_listed_later()
        => Assert.Equal(new[] { "2" }, Live(
            Order(1, First, "1", 1, "430650"), Order(2, Second, "2", 9, "3915")));

    [Fact]
    public void Bought_sell_order_is_dropped_when_a_dearer_one_is_listed_later()
        => Assert.Equal(new[] { "2" }, Live(
            Order(1, First, "1", 1, "100", side: "Offer"), Order(2, Second, "2", 9, "150", side: "Offer")));

    [Fact]
    public void Another_quality_city_or_side_says_nothing_about_an_order()
    {
        Assert.Equal(new[] { "1", "2" }, Live(Order(1, First, "1", 1, "500"), Order(2, Second, "2", 9, "100", quality: "4")));
        Assert.Equal(new[] { "1", "2" }, Live(Order(1, First, "1", 1, "500"), Order(2, Second, "2", 9, "100", location: "3005")));
        Assert.Equal(new[] { "1", "2" }, Live(Order(1, First, "1", 1, "500"), Order(2, Second, "2", 9, "100", side: "Offer")));
    }

    [Fact]
    public void Better_order_is_kept_when_it_may_be_on_the_previous_page()
        => Assert.Equal(new[] { "1", "2" }, Live(
            Order(1, First, "1", 1, "500"), Order(2, Second, "2", 1, "100") with { CapturedAt = new DateTimeOffset(2026, 1, 1, 0, 1, 5, TimeSpan.Zero) }));

    [Fact]
    public void Short_response_with_several_qualities_lists_every_order_of_the_item()
        => Assert.Equal(new[] { "2", "3" }, Live(
            Order(1, First, "1", 1, "500"),
            Order(2, Second, "2", 9, "300", quality: "4"), Order(3, Second, "3", 9, "200", quality: "2")));
}
