using System;
using System.Collections.Generic;
using System.Linq;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class BasketPlannerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);

    private static CraftRecipe Recipe(string id)
        => new(id, "axe",
            new Dictionary<int, IReadOnlyList<CraftMaterial>>
            {
                [0] = new[] { new CraftMaterial("T4_PLANKS", 2, false) }
            },
            Array.Empty<CraftMaterial>());

    private static readonly Dictionary<string, CraftRecipe> Recipes =
        new() { ["T4_A"] = Recipe("T4_A"), ["T4_B"] = Recipe("T4_B") };

    private static MarketRecordView Order(
        string item, string location, string type, string price, int amount, string quality = "1")
        => new(1, "T", MarketResponseKind.Offers, null, Now.AddMinutes(-1), "1", item, "G",
            location, quality, "0", price, amount.ToString(), type, null, null, null, null);

    [Fact]
    public void Rows_do_not_buy_the_same_material_twice()
    {
        var plan = new BasketPlanner().PlanCraft(
            Recipes,
            new[] { new CraftBasketEntry("T4_A", 0, 1), new CraftBasketEntry("T4_B", 0, 1) },
            new CraftOptions(0, true, false),
            new[]
            {
                Order("T4_PLANKS", "1002", "Offer", "100", 2),
                Order("T4_PLANKS", "3008", "Offer", "200", 10),
                Order("T4_A", "3003", "Request", "1000", 1),
                Order("T4_B", "3003", "Request", "1000", 1)
            },
            Now);

        Assert.Equal(200m, plan.Items[0].CostSilver!.Value);
        Assert.Equal(400m, plan.Items[1].CostSilver!.Value);
        Assert.Equal(1320m, plan.ProfitSilver);
        Assert.Equal(2, plan.Purchases.Count);
        Assert.Equal(4L, plan.Materials.Single().Required);
    }

    [Fact]
    public void Reports_units_without_a_buyer_and_missing_materials()
    {
        var plan = new BasketPlanner().PlanCraft(
            Recipes,
            new[] { new CraftBasketEntry("T4_A", 0, 3), new CraftBasketEntry("T4_B", 0, 1) },
            new CraftOptions(0, true, false),
            new[]
            {
                Order("T4_PLANKS", "1002", "Offer", "100", 6),
                Order("T4_A", "3003", "Request", "1000", 1)
            },
            Now);

        Assert.Equal(1L, plan.Items[0].Sellable);
        Assert.Equal(360m, plan.Items[0].ProfitSilver!.Value);
        Assert.Null(plan.Items[1].ProfitSilver);
        Assert.Equal(1, plan.IncompleteItems);
    }

    [Fact]
    public void Flips_stop_before_a_loss_and_accept_better_quality()
    {
        var plan = new BasketPlanner().PlanFlips(
            new[] { new FlipBasketEntry("T4_A", 2, 5) }, true,
            new[]
            {
                Order("T4_A", "1002", "Offer", "100", 1, "1"),
                Order("T4_A", "1002", "Offer", "500", 1, "3"),
                Order("T4_A", "3008", "Offer", "900", 1, "2"),
                Order("T4_A", "3008", "Offer", "2000", 5, "2"),
                Order("T4_A", "3003", "Request", "1000", 10, "2")
            },
            Now);

        var item = plan.Items.Single();
        Assert.Equal(2L, item.Planned);
        Assert.Equal(1400m, item.CostSilver!.Value);
        Assert.Equal(520m, item.ProfitSilver!.Value);
        Assert.Equal(2, plan.Purchases.Count);
    }
}
