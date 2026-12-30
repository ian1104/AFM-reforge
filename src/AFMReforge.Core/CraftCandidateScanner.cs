namespace AFMReforge.Core;

public sealed record CraftCandidate(
    string ItemTypeId,
    int EnchantmentLevel,
    string PathKind,
    string CraftLocationId,
    decimal CostSilver,
    decimal SaleSilver,
    decimal ProfitSilver,
    decimal ProfitPercent,
    long SaleAmount,
    DateTimeOffset SaleCapturedAt,
    DateTimeOffset? OldestMaterialCapturedAt,
    bool Stale,
    long SellCount = 0,
    decimal TotalProfitSilver = 0,
    bool LimitedByMaterials = false,
    bool UsesShared = false);

/// <summary>A market entry to look up in game.</summary>
/// <param name="Reason">"missing" (not observed or too few) or "stale".</param>
/// <param name="Weapons">Weapon recipes that this entry affects.</param>
/// <param name="OnlyMissing">Weapons for which this is the only missing material.</param>
public sealed record CraftLookupTask(
    string ItemTypeId,
    bool BlackMarket,
    string Reason,
    int Weapons,
    int OnlyMissing,
    decimal HighestSaleSilver);

public sealed record CraftScanResult(
    int Demanded,
    int Computable,
    IReadOnlyList<CraftCandidate> Candidates,
    IReadOnlyList<CraftLookupTask> Tasks);

/// <summary>Runs the craft calculation for every weapon that the Black Market wants.</summary>
public sealed class CraftCandidateScanner
{
    public static readonly TimeSpan MaterialStaleAfter = TimeSpan.FromMinutes(180);
    public static readonly TimeSpan SaleStaleAfter = TimeSpan.FromMinutes(45);

    private sealed record Need(string ItemTypeId, bool BlackMarket, string Reason, string Weapon, bool Only, decimal Sale);

    /// <param name="options">The enchantment level is ignored; every level is checked.
    /// Without a craft city, each weapon uses its own bonus city.</param>
    public CraftScanResult Scan(
        IEnumerable<CraftRecipe> recipes, CraftOptions options,
        IEnumerable<MarketRecordView> orders, DateTimeOffset now, SharedMarket? shared = null)
    {
        ArgumentNullException.ThrowIfNull(recipes);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(orders);

        var market = CraftMarket.From(orders, options.BuyLocationId, now);
        if (shared is not null)
            market = market.WithShared(shared, options.BuyLocationId, now);
        var calculator = new CraftCostCalculator();
        var candidates = new List<CraftCandidate>();
        var needs = new List<Need>();
        var demanded = 0;

        foreach (var recipe in recipes)
        foreach (var level in recipe.Levels.Keys)
        {
            var quote = calculator.Calculate(recipe, options with { EnchantmentLevel = level }, market);
            if (quote.Sale is not { } sale)
                continue;

            demanded++;
            var weapon = level == 0 ? recipe.ItemTypeId : $"{recipe.ItemTypeId}@{level}";
            var best = quote.Paths.Where(x => x.TotalCostSilver is not null).MinBy(x => x.TotalCostSilver);

            if (best is null)
            {
                // Report the path that is closest to being complete.
                var missing = quote.Paths
                    .Select(x => x.Materials.Where(m => !m.Complete).ToArray())
                    .MinBy(x => x.Length)!;
                needs.AddRange(missing.Select(m => new Need(
                    m.ItemTypeId, false, "missing", weapon, missing.Length == 1, sale.PriceSilver)));
                continue;
            }

            var volume = calculator.Volume(recipe, options with { EnchantmentLevel = level }, market);
            // The total is only as fresh as the oldest buy order it sells into.
            var saleStale = now - (volume.OldestSaleCapturedAt ?? sale.CapturedAt) > SaleStaleAfter;
            var staleMaterials = best.Materials
                .Where(m => m.OldestCapturedAt is { } at && now - at > MaterialStaleAfter)
                .ToArray();
            var oldest = best.Materials.Min(m => m.OldestCapturedAt);

            candidates.Add(new CraftCandidate(
                recipe.ItemTypeId, level, best.Kind, quote.CraftLocationId, best.TotalCostSilver!.Value,
                sale.PriceSilver, best.ProfitSilver!.Value, best.ProfitPercent ?? 0, sale.Amount,
                sale.CapturedAt, oldest, saleStale || staleMaterials.Length > 0,
                volume.Count, volume.TotalProfitSilver, volume.LimitedByMaterials,
                best.Materials.Any(m => m.UsesShared)));

            // Old prices are only worth checking again when the result would be a profit.
            if (best.ProfitSilver <= 0)
                continue;
            if (saleStale)
                needs.Add(new Need(weapon, true, "stale", weapon, false, sale.PriceSilver));
            needs.AddRange(staleMaterials.Select(m =>
                new Need(m.ItemTypeId, false, "stale", weapon, false, sale.PriceSilver)));
        }

        var tasks = needs
            .GroupBy(x => (x.ItemTypeId, x.BlackMarket, x.Reason))
            .Select(g => new CraftLookupTask(
                g.Key.ItemTypeId, g.Key.BlackMarket, g.Key.Reason,
                g.Select(x => x.Weapon).Distinct(StringComparer.Ordinal).Count(),
                g.Count(x => x.Only),
                g.Max(x => x.Sale)))
            .OrderByDescending(x => x.OnlyMissing)
            .ThenByDescending(x => x.Weapons)
            .ThenByDescending(x => x.HighestSaleSilver)
            .ToArray();

        return new CraftScanResult(
            demanded, candidates.Count,
            candidates.OrderByDescending(x => x.TotalProfitSilver).ThenByDescending(x => x.ProfitSilver).ToArray(), tasks);
    }
}
