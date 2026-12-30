using System;
using System.Collections.Generic;
using System.Linq;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class AlertFinderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);

    private static MarketRecordView Order(string location, string type, string price, int minutesAgo)
        => new(1, "T", MarketResponseKind.Offers, null, Now.AddMinutes(-minutesAgo), "1", "T4_A", "G",
            location, "1", "0", price, "1", type, null, null, null, null);

    private static IReadOnlyList<ProfitAlert> Find(decimal minProfit, params MarketRecordView[] orders)
        => new AlertFinder().Find(
            Array.Empty<CraftRecipe>(),
            new AlertOptions(true, true, minProfit, 0, TimeSpan.FromMinutes(60), new CraftOptions(0, true, false)),
            orders, Now);

    [Fact]
    public void Needs_both_sides_to_be_recent()
    {
        Assert.Equal(1, Find(0, Order("1002", "Offer", "100", 30), Order("3003", "Request", "1000", 1)).Count);
        Assert.Equal(0, Find(0, Order("1002", "Offer", "100", 90), Order("3003", "Request", "1000", 1)).Count);
        Assert.Equal(0, Find(0, Order("3003", "Request", "1000", 1)).Count);
    }

    [Fact]
    public void An_old_higher_price_does_not_replace_the_recent_one()
    {
        var alert = Find(0,
            Order("1002", "Offer", "100", 1),
            Order("3003", "Request", "5000", 600),
            Order("3003", "Request", "1000", 1)).Single();

        Assert.Equal(1000m, alert.SalePriceSilver);
        Assert.Equal(860m, alert.ProfitSilver);
    }

    [Fact]
    public void Respects_the_minimum_profit()
        => Assert.Equal(0, Find(900, Order("1002", "Offer", "100", 1), Order("3003", "Request", "1000", 1)).Count);
}
