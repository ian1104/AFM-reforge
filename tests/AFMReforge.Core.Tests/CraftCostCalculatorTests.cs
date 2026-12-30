using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class CraftCostCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private const string Json = """
        {"recipes":[{"id":"T4_MAIN_AXE","category":"axe",
          "levels":{"0":[["T4_PLANKS",10,true],["T4_ART",1,false]],
                    "1":[["T4_PLANKS_LEVEL1",10,true],["T4_ART",1,false]]},
          "upgrades":[["T4_RUNE",5]]}]}
        """;

    private static CraftRecipe Recipe()
        => CraftRecipe.Load(new MemoryStream(Encoding.UTF8.GetBytes(Json)))["T4_MAIN_AXE"];

    private static MarketRecordView Row(string item, string type, string price, string amount = "999",
        string location = "1002", string quality = "1", string enchant = "0")
        => new(1, "T", MarketResponseKind.Offers, null, Now, "1", item, item,
            location, quality, enchant, price, amount, type, "2026-02-01T00:00:00", "0", null, null);

    private static List<MarketRecordView> Market() => new()
    {
        Row("T4_PLANKS", "Offer", "100"), Row("T4_ART", "Offer", "2000"),
        Row("T4_PLANKS_LEVEL1@1", "Offer", "300", enchant: "1"), Row("T4_RUNE", "Offer", "10"),
        Row("T4_MAIN_AXE@1", "Request", "10000", location: "3003", enchant: "1")
    };

    private static CraftQuote Run(IEnumerable<MarketRecordView> rows, int level = 1, bool focus = false,
        string? craftCity = null, decimal fee = 0)
        => new CraftCostCalculator().Calculate(
            Recipe(), new CraftOptions(level, true, focus, craftCity, null, fee), rows, Now);

    [Fact]
    public void Return_rate_follows_city_and_focus()
    {
        static decimal Percent(string city, bool focus)
            => Math.Round(CraftCostCalculator.ReturnRate("axe", city, focus) * 100, 1);

        Assert.Equal(24.8m, Percent("3008", false));
        Assert.Equal(47.9m, Percent("3008", true));
        Assert.Equal(15.3m, Percent("1002", false));
        Assert.Equal(43.5m, Percent("1002", true));
    }

    [Fact]
    public void Returnable_materials_are_discounted_and_artifacts_are_not()
    {
        var quote = Run(Market(), fee: 100);
        var rate = quote.ReturnRate;
        Assert.Equal(3000m * (1 - rate) + 2000m + 100m, quote.Paths[0].TotalCostSilver);
        Assert.Equal(1000m * (1 - rate) + 2000m + 50m + 100m, quote.Paths[1].TotalCostSilver);
        Assert.Equal(9600m - quote.Paths[1].TotalCostSilver, quote.Paths[1].ProfitSilver);
    }

    [Fact]
    public void Cheapest_orders_fill_the_count_first()
    {
        var rows = Market();
        rows.Add(Row("T4_PLANKS_LEVEL1@1", "Offer", "200", amount: "4", location: "3005", enchant: "1"));
        var planks = Run(rows).Paths[0].Materials[0];
        Assert.Equal(4 * 200m + 6 * 300m, planks.CostSilver);
        Assert.Equal(new[] { "1002", "3005" }, planks.LocationIds.ToArray());
    }

    [Fact]
    public void Short_supply_gives_no_total_or_profit()
    {
        var rows = Market().Where(x => x.ItemTypeId != "T4_ART").ToList();
        rows.Add(Row("T4_PLANKS", "Request", "1"));
        var path = Run(rows).Paths[0];
        Assert.Null(path.TotalCostSilver);
        Assert.Null(path.ProfitSilver);
        Assert.False(path.Materials[1].Complete);
    }

    [Fact]
    public void Only_a_normal_quality_request_counts_as_the_sale()
    {
        var rows = Market();
        rows.Add(Row("T4_MAIN_AXE@1", "Request", "20000", location: "3003", quality: "3", enchant: "1"));
        var quote = Run(rows);
        Assert.Equal(10000m, quote.Sale!.PriceSilver);
        Assert.Equal(20000m, quote.HigherQualityPriceSilver);
    }

    [Fact]
    public void Usage_fee_follows_the_item_value_of_what_is_crafted()
    {
        Assert.Equal(213.12m, CraftCostCalculator.UsageFee(512, 370));

        var recipe = Recipe() with { ItemValues = new Dictionary<int, decimal> { [0] = 800, [1] = 1600 } };
        var quote = new CraftCostCalculator().Calculate(
            recipe, new CraftOptions(1, true, false, null, null, 0, 100), Market(), Now);

        Assert.Equal(180m, quote.Paths[0].FeeSilver);
        // Enchanting an already crafted item pays the fee of the plain item only.
        Assert.Equal(90m, quote.Paths[1].FeeSilver);
    }
}
