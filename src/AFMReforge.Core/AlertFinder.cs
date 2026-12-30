namespace AFMReforge.Core;

/// <param name="Kind">"flip" (finished item bought in a city) or "craft".</param>
/// <param name="CityId">Where to buy (flip) or craft (craft).</param>
public sealed record ProfitAlert(
    string Kind, string ItemTypeId, decimal CostSilver, decimal SalePriceSilver,
    decimal ProfitSilver, decimal ProfitPercent, string CityId);

public sealed record AlertOptions(
    bool Flips, bool Crafts, decimal MinProfitSilver, decimal MinPercent, TimeSpan MaxAge,
    CraftOptions Craft);

/// <summary>
/// Profits where both the Black Market and the buying side were observed recently.
/// Only captured orders are used, never shared prices.
/// </summary>
public sealed class AlertFinder
{
    public IReadOnlyList<ProfitAlert> Find(
        IEnumerable<CraftRecipe> recipes, AlertOptions options,
        IEnumerable<MarketRecordView> orders, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(recipes);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(orders);

        // Old orders are dropped first, so an old high price cannot hide a recent pair.
        var recent = orders.Where(x => x.CapturedAt is { } at && now - at <= options.MaxAge).ToArray();
        var alerts = new List<ProfitAlert>();

        if (options.Flips)
            alerts.AddRange(new BlackMarketFlipAnalyzer()
                .Analyze(recent, options.Craft.Premium, now)
                .GroupBy(x => x.ItemTypeId, StringComparer.Ordinal)
                .Select(g => g.MaxBy(x => x.ProfitSilver)!)
                .Select(x => new ProfitAlert(
                    "flip", x.ItemTypeId, x.BuyPriceSilver, x.SellPriceSilver,
                    x.ProfitSilver, x.ProfitPercent, x.BuyLocationId)));

        if (options.Crafts)
            alerts.AddRange(new CraftCandidateScanner()
                .Scan(recipes, options.Craft, recent, now).Candidates
                .Select(x => new ProfitAlert(
                    "craft", x.EnchantmentLevel == 0 ? x.ItemTypeId : $"{x.ItemTypeId}@{x.EnchantmentLevel}",
                    x.CostSilver, x.SaleSilver, x.ProfitSilver, x.ProfitPercent, x.CraftLocationId)));

        return alerts
            .Where(x => x.ProfitSilver > 0
                && x.ProfitSilver >= options.MinProfitSilver
                && x.ProfitPercent >= options.MinPercent)
            .OrderByDescending(x => x.ProfitSilver)
            .ToArray();
    }
}
