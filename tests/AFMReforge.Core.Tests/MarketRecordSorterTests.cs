using System;
using System.Linq;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class MarketRecordSorterTests
{
    private static MarketRecordView Row(long id, string? price)
        => new(id, "T", MarketResponseKind.Offers, null, null, "1", "T4_BAG", "BAG",
            "1002", "1", "0", price, "1", "Offer", null, null, null, null);

    private static long[] Sort(string? column, bool descending)
        => MarketRecordSorter.Sort(new[] { Row(1, "900"), Row(2, null), Row(3, "1000") }, column, descending)
            .Select(x => x.StorageRecordId).ToArray();

    [Fact]
    public void Sorts_prices_as_numbers_with_missing_values_last()
    {
        Assert.Equal(new long[] { 1, 3, 2 }, Sort("unitPriceSilver", false));
        Assert.Equal(new long[] { 3, 1, 2 }, Sort("unitPriceSilver", true));
    }

    [Fact]
    public void Keeps_the_original_order_without_a_known_column()
        => Assert.Equal(new long[] { 1, 2, 3 }, Sort("unknown", true));
}
