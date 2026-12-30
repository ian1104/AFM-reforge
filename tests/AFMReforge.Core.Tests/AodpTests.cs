using System;
using System.Collections.Generic;
using System.Linq;
using AFMReforge.Core;

namespace AFMReforge.Core.Tests;

public sealed class AodpTests
{
    [Fact]
    public void Prices_are_parsed_and_unknown_places_dropped()
    {
        var prices = AodpApi.ParsePrices("""
        [{"item_id":"T4_BAG","city":"Black Market","quality":1,"sell_price_min":0,"sell_price_min_date":"0001-01-01T00:00:00","buy_price_max":900,"buy_price_max_date":"2026-01-02T03:04:05"},
         {"item_id":"T4_BAG","city":"Lymhurst","quality":1,"sell_price_min":0,"buy_price_max":0},
         {"item_id":"T4_BAG","city":"Somewhere","quality":1,"sell_price_min":5}]
        """);

        Assert.Equal(2, prices.Count);
        var price = prices[0];
        Assert.Equal("3003", price.LocationId);
        Assert.Equal(900m, price.BuyPriceMax);
        Assert.Null(price.SellDate);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), price.BuyDate);
    }

    [Fact]
    public void History_is_parsed()
    {
        var days = AodpApi.ParseHistory("""
        [{"location":"Fort Sterling","item_id":"T4_BAG","quality":2,"data":[{"item_count":3,"avg_price":120,"timestamp":"2026-01-02T00:00:00"}]}]
        """);
        var day = Assert.Single(days);
        Assert.Equal("4002", day.LocationId);
        Assert.Equal(3L, day.Count);
    }

    [Fact]
    public void Long_item_lists_are_split_into_short_addresses()
    {
        var items = Enumerable.Range(0, 1000).Select(x => $"T4_MAIN_SWORD_{x}@1").ToArray();
        var urls = AodpApi.Urls("east", false, items, new[] { "3003", "4002" });

        Assert.True(urls.Count > 1);
        Assert.True(urls.All(x => x.Length <= 3600 && x.StartsWith("https://east.") && x.EndsWith("?locations=Black%20Market,Fort%20Sterling")));
        Assert.Equal(1000, urls.Sum(x => x.Split("/prices/")[1].Split(".json")[0].Split(',').Length));
        Assert.Empty(AodpApi.Urls("east", false, items, Array.Empty<string>()));
    }

    [Fact]
    public void Catalog_follows_groups_tiers_and_enchants()
    {
        var categories = new Dictionary<string, string[]>
        {
            ["T5_MAIN_AXE"] = new[] { "weapons", "axe" }, ["T5_MAIN_SWORD"] = new[] { "weapons", "sword" },
            ["T3_MAIN_AXE"] = new[] { "weapons", "axe" }, ["T5_PLANKS"] = new[] { "crafting", "refinedresources" },
            ["T5_PLANKS_LEVEL2"] = new[] { "crafting", "refinedresources" }, ["T5_ARTEFACT_2H_X"] = new[] { "artefacts", "weapons" }
        };
        var tradable = categories.Keys.ToHashSet();
        var settings = new AodpSettings { Groups = new[] { "weapons" }, WeaponKinds = new[] { "axe" }, Enchants = new[] { 0, 2 } };

        Assert.Equal(new[] { "T5_MAIN_AXE", "T5_MAIN_AXE@2" }, ItemCatalog.Select(categories, tradable, settings).ToArray());
        Assert.Equal(new[] { "T5_ARTEFACT_2H_X", "T5_PLANKS", "T5_PLANKS_LEVEL2@2" },
            ItemCatalog.Select(categories, tradable, settings with { Groups = new[] { "refined", "artefacts" } }).ToArray());
    }

    [Fact]
    public void Unknown_settings_are_dropped()
    {
        var settings = new AppSettings
        {
            Aodp = new AodpSettings { Server = "moon", Locations = new[] { "3003", "99" }, Tiers = new[] { 1, 5 }, IntervalMinutes = 1 }
        }.Normalize();

        Assert.Equal("east", settings.Aodp.Server);
        Assert.Equal(new[] { "3003" }, settings.Aodp.Locations);
        Assert.Equal(new[] { 5 }, settings.Aodp.Tiers);
        Assert.Equal(10, settings.Aodp.IntervalMinutes);
    }
}
