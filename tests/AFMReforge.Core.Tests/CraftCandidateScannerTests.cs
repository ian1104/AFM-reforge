using System;
using System.Collections.Generic;
using System.Linq;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class CraftCandidateScannerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);

    private static CraftRecipe Recipe(string id)
        => new(id, "axe",
            new Dictionary<int, IReadOnlyList<CraftMaterial>>
            {
                [0] = new[] { new CraftMaterial("T4_PLANKS", 2, false), new CraftMaterial("T4_METALBAR", 1, false) }
            },
            Array.Empty<CraftMaterial>());

    private static MarketRecordView Order(string item, string location, string type, string price, int minutesAgo = 1)
        => new(1, "T", MarketResponseKind.Offers, null, Now.AddMinutes(-minutesAgo), "1", item, "G",
            location, "1", "0", price, "10", type, null, null, null, null);

    private static CraftScanResult Scan(params MarketRecordView[] orders)
        => new CraftCandidateScanner().Scan(
            new[] { Recipe("T4_A"), Recipe("T4_B") }, new CraftOptions(0, true, false), orders, Now);

    [Fact]
    public void Lists_only_weapons_that_the_black_market_wants()
    {
        var result = Scan(
            Order("T4_PLANKS", "1002", "Offer", "100"),
            Order("T4_METALBAR", "1002", "Offer", "100"),
            Order("T4_A", "3003", "Request", "1000"));

        Assert.Equal(1, result.Demanded);
        var candidate = result.Candidates.Single();
        Assert.Equal("T4_A", candidate.ItemTypeId);
        Assert.Equal(660m, candidate.ProfitSilver);
        Assert.False(candidate.Stale);
        Assert.Equal(0, result.Tasks.Count);
    }

    [Fact]
    public void Reports_the_missing_material_that_blocks_weapons()
    {
        var result = Scan(
            Order("T4_PLANKS", "1002", "Offer", "100"),
            Order("T4_A", "3003", "Request", "1000"),
            Order("T4_B", "3003", "Request", "2000"));

        Assert.Equal(0, result.Computable);
        var task = result.Tasks.Single();
        Assert.Equal("T4_METALBAR", task.ItemTypeId);
        Assert.Equal("missing", task.Reason);
        Assert.Equal(2, task.Weapons);
        Assert.Equal(2, task.OnlyMissing);
        Assert.Equal(2000m, task.HighestSaleSilver);
    }

    [Fact]
    public void Asks_to_check_old_prices_of_profitable_weapons()
    {
        var result = Scan(
            Order("T4_PLANKS", "1002", "Offer", "100", 200),
            Order("T4_METALBAR", "1002", "Offer", "100"),
            Order("T4_A", "3003", "Request", "1000", 60));

        Assert.True(result.Candidates.Single().Stale);
        Assert.Equal(2, result.Tasks.Count);
        Assert.True(result.Tasks.Any(x => x.BlackMarket && x.ItemTypeId == "T4_A"));
        Assert.True(result.Tasks.Any(x => !x.BlackMarket && x.ItemTypeId == "T4_PLANKS"));
    }

    private static MarketRecordView Stock(string item, string location, string type, string price, int amount)
        => new(1, "T", MarketResponseKind.Offers, null, Now.AddMinutes(-1), "1", item, "G",
            location, "1", "0", price, amount.ToString(), type, null, null, null, null);

    // One craft needs 2 planks and 1 bar; the return rate without focus in the bonus city is 33/133.
    [Fact]
    public void Counts_the_sales_that_still_make_a_profit()
    {
        var result = Scan(
            Stock("T4_PLANKS", "1002", "Offer", "100", 1000),
            Stock("T4_METALBAR", "1002", "Offer", "100", 1000),
            Stock("T4_A", "3003", "Request", "2000", 1),
            Stock("T4_A", "3003", "Request", "1000", 3),
            Stock("T4_A", "3003", "Request", "200", 10));

        var candidate = result.Candidates.Single();
        Assert.Equal(4L, candidate.SellCount);
        // 2000*0.96 - 300 + 3 * (1000*0.96 - 300)
        Assert.Equal(3600m, candidate.TotalProfitSilver);
        Assert.False(candidate.LimitedByMaterials);
    }

    [Fact]
    public void Stops_when_the_observed_materials_run_out()
    {
        var result = Scan(
            Stock("T4_PLANKS", "1002", "Offer", "100", 5),
            Stock("T4_METALBAR", "1002", "Offer", "100", 1000),
            Stock("T4_A", "3003", "Request", "1000", 10));

        var candidate = result.Candidates.Single();
        Assert.Equal(2L, candidate.SellCount);
        Assert.True(candidate.LimitedByMaterials);
    }

    [Fact]
    public void Shared_prices_fill_only_materials_that_were_never_captured()
    {
        var shared = new SharedMarket(
            new[]
            {
                new AodpPrice("T4_PLANKS", "1002", 1, 1m, Now.AddHours(-1), 0m, null),
                new AodpPrice("T4_METALBAR", "1002", 1, 100m, Now.AddHours(-1), 0m, null)
            },
            Array.Empty<AodpDay>());
        var orders = new[]
        {
            Stock("T4_PLANKS", "1002", "Offer", "100", 1000),
            Stock("T4_A", "3003", "Request", "1000", 2)
        };

        var result = new CraftCandidateScanner().Scan(
            new[] { Recipe("T4_A") }, new CraftOptions(0, true, false), orders, Now, shared);

        var candidate = result.Candidates.Single();
        Assert.True(candidate.UsesShared);
        Assert.Equal(660m, candidate.ProfitSilver);
        Assert.Equal(2L, candidate.SellCount);
    }
}
