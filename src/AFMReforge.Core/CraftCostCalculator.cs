namespace AFMReforge.Core;

public sealed record CraftOptions(
    int EnchantmentLevel,
    bool Premium,
    bool Focus,
    string? CraftLocationId = null,
    string? BuyLocationId = null,
    decimal StationFeeSilver = 0,
    decimal FeePer100Nutrition = 0);

/// <summary>Cost is what the filled units cost before any resource return.</summary>
public sealed record CraftMaterialLine(
    string ItemTypeId,
    int Required,
    long Filled,
    bool Returnable,
    decimal CostSilver,
    decimal NetCostSilver,
    IReadOnlyList<string> LocationIds,
    DateTimeOffset? OldestCapturedAt,
    bool UsesShared = false)
{
    public bool Complete => Filled >= Required;
}

public sealed record CraftPath(
    string Kind,
    IReadOnlyList<CraftMaterialLine> Materials,
    decimal? TotalCostSilver,
    decimal? ProfitSilver,
    decimal? ProfitPercent,
    decimal FeeSilver = 0);

public sealed record CraftSale(
    decimal PriceSilver,
    decimal TaxSilver,
    decimal NetSilver,
    long Amount,
    DateTimeOffset CapturedAt);

public sealed record CraftQuote(
    string ItemTypeId,
    int EnchantmentLevel,
    string CraftLocationId,
    decimal ReturnRate,
    decimal StationFeeSilver,
    CraftSale? Sale,
    decimal? HigherQualityPriceSilver,
    IReadOnlyList<CraftPath> Paths);

/// <summary>How many crafts still make a profit, buying materials and selling order by order.</summary>
/// <param name="LimitedByMaterials">More could be sold at a profit, but the observed offers ran out.</param>
public sealed record CraftVolume(
    long Count,
    decimal TotalProfitSilver,
    DateTimeOffset? OldestSaleCapturedAt,
    bool LimitedByMaterials);

/// <summary>
/// Crafting cost from observed city sell orders, compared with selling into a
/// Black Market buy order. Missing prices are reported and never estimated.
/// </summary>
public sealed class CraftCostCalculator
{
    public const string Direct = "direct";
    public const string Upgrade = "upgrade";

    // Royal cities give an 18% production bonus, +15% for their specialty and +59% with focus.
    private const decimal CityBonus = 0.18m;
    private const decimal SpecialtyBonus = 0.15m;
    private const decimal FocusBonus = 0.59m;

    // A craft consumes this much station nutrition per point of item value.
    private const decimal NutritionPerItemValue = 0.1125m;

    public static decimal UsageFee(decimal itemValue, decimal feePer100Nutrition)
        => itemValue * NutritionPerItemValue * Math.Max(0, feePer100Nutrition) / 100;

    public static string SpecialtyLocationId(string category) => category switch
    {
        "axe" or "quarterstaff" or "froststaff" => "3008",
        "crossbow" or "dagger" or "cursestaff" => "2004",
        "sword" or "bow" or "arcanestaff" => "1002",
        "hammer" or "spear" or "holystaff" => "4002",
        "mace" or "naturestaff" or "firestaff" => "7",
        "knuckles" => "3005",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown weapon category.")
    };

    public static decimal ReturnRate(string category, string craftLocationId, bool focus)
    {
        var bonus = CityBonus
            + (craftLocationId == SpecialtyLocationId(category) ? SpecialtyBonus : 0)
            + (focus ? FocusBonus : 0);
        return bonus / (1 + bonus);
    }

    /// <param name="orders">One row per order, with city ids already unified.</param>
    public CraftQuote Calculate(
        CraftRecipe recipe, CraftOptions options, IEnumerable<MarketRecordView> orders, DateTimeOffset now,
        SharedMarket? shared = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(orders);
        var market = CraftMarket.From(orders, options.BuyLocationId, now);
        if (shared is not null)
            market = market.WithShared(shared, options.BuyLocationId, now);
        return Calculate(recipe, options, market);
    }

    /// <summary>The number of crafts is capped so that a huge order cannot stall the calculation.</summary>
    public const int VolumeLimit = 999;

    internal CraftVolume Volume(CraftRecipe recipe, CraftOptions options, CraftMarket market)
    {
        var level = options.EnchantmentLevel;
        var quote = Calculate(recipe, options, market);
        var taxRate = options.Premium
            ? BlackMarketFlipAnalyzer.PremiumTaxRate
            : BlackMarketFlipAnalyzer.StandardTaxRate;
        var demand = market.Demand(recipe.ItemTypeId, level).Where(x => x.Quality <= 1).ToArray();

        CraftVolume Run(CraftPath path)
        {
            var materials = path.Kind == Direct
                ? recipe.Levels[level]
                : recipe.Levels[0].Concat(recipe.Upgrades.Take(level)).ToArray();
            // Position in each material's offers: the order index and the units already taken from it.
            var cursors = new Dictionary<string, (int Index, long Used)>(StringComparer.Ordinal);
            var books = materials.Select(x => x.ItemTypeId).Distinct(StringComparer.Ordinal)
                .ToDictionary(x => x, x => market.Offers[x].ToArray(), StringComparer.Ordinal);

            bool TryBuy(out decimal cost)
            {
                cost = path.FeeSilver;
                foreach (var material in materials)
                {
                    var book = books[material.ItemTypeId];
                    var (index, used) = cursors.GetValueOrDefault(material.ItemTypeId);
                    long need = material.Count;
                    decimal gross = 0;
                    while (need > 0)
                    {
                        if (index >= book.Length)
                            return false;
                        var take = Math.Min(book[index].Amount - used, need);
                        gross += take * book[index].Price;
                        need -= take;
                        used += take;
                        if (used >= book[index].Amount)
                        {
                            index++;
                            used = 0;
                        }
                    }
                    cursors[material.ItemTypeId] = (index, used);
                    cost += material.Returnable ? gross * (1 - quote.ReturnRate) : gross;
                }
                return true;
            }

            long count = 0;
            decimal total = 0;
            DateTimeOffset? oldest = null;
            // Sale prices only fall and costs only rise, so the first loss ends the run.
            foreach (var request in demand)
            {
                for (long sold = 0; sold < request.Amount; sold++)
                {
                    if (count >= VolumeLimit)
                        return new CraftVolume(count, total, oldest, false);
                    if (!TryBuy(out var cost))
                        return new CraftVolume(count, total, oldest, true);
                    var profit = request.Price * (1 - taxRate) - cost;
                    if (profit <= 0)
                        return new CraftVolume(count, total, oldest, false);
                    count++;
                    total += profit;
                    if (oldest is null || request.CapturedAt < oldest)
                        oldest = request.CapturedAt;
                }
            }
            return new CraftVolume(count, total, oldest, false);
        }

        return quote.Paths.Where(x => x.TotalCostSilver is not null)
            .Select(Run)
            .OrderByDescending(x => x.TotalProfitSilver)
            .FirstOrDefault() ?? new CraftVolume(0, 0, null, false);
    }

    internal CraftQuote Calculate(CraftRecipe recipe, CraftOptions options, CraftMarket market)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentNullException.ThrowIfNull(options);
        if (!recipe.Levels.ContainsKey(options.EnchantmentLevel))
            throw new ArgumentOutOfRangeException(nameof(options), "No recipe for this enchantment level.");

        var craftLocation = string.IsNullOrWhiteSpace(options.CraftLocationId)
            ? SpecialtyLocationId(recipe.Category)
            : options.CraftLocationId;
        var returnRate = ReturnRate(recipe.Category, craftLocation, options.Focus);
        var fee = Math.Max(0, options.StationFeeSilver);

        var offers = market.Offers;
        var demand = market.Demand(recipe.ItemTypeId, options.EnchantmentLevel);

        // A crafted item is at least normal quality, so only a normal request is certain to accept it.
        var request = demand.FirstOrDefault(x => x.Quality <= 1);
        CraftSale? sale = null;
        if (request is not null)
        {
            var taxRate = options.Premium
                ? BlackMarketFlipAnalyzer.PremiumTaxRate
                : BlackMarketFlipAnalyzer.StandardTaxRate;
            var tax = request.Price * taxRate;
            sale = new CraftSale(request.Price, tax, request.Price - tax, request.Amount, request.CapturedAt);
        }

        var higher = demand.FirstOrDefault(x => x.Quality > 1 && x.Price > (request?.Price ?? 0));

        // StationFeeSilver is a fixed amount per craft; the usage fee is added from the item value.
        decimal Fee(int crafted)
            => fee + (recipe.ItemValues?.GetValueOrDefault(crafted) is { } value
                ? UsageFee(value, options.FeePer100Nutrition)
                : 0);

        CraftPath Build(string kind, IEnumerable<CraftMaterial> materials, int craftedLevel)
        {
            var pathFee = Fee(craftedLevel);
            var lines = materials.Select(m => Fill(m, offers[m.ItemTypeId], returnRate)).ToArray();
            decimal? total = lines.All(x => x.Complete) ? lines.Sum(x => x.NetCostSilver) + pathFee : null;
            decimal? profit = total is null || sale is null ? null : sale.NetSilver - total;
            return new CraftPath(kind, lines, total, profit, profit is null || total <= 0 ? null : profit / total * 100, pathFee);
        }

        var level = options.EnchantmentLevel;
        var paths = new List<CraftPath> { Build(Direct, recipe.Levels[level], level) };
        if (level > 0 && level <= recipe.Upgrades.Count)
            paths.Add(Build(Upgrade, recipe.Levels[0].Concat(recipe.Upgrades.Take(level)), 0));

        return new CraftQuote(recipe.ItemTypeId, level, craftLocation, returnRate, fee, sale, higher?.Price, paths);
    }

    /// <summary>Buys the required count from the cheapest orders first.</summary>
    private static CraftMaterialLine Fill(CraftMaterial material, IEnumerable<CityOrder> offers, decimal returnRate)
    {
        long filled = 0;
        decimal cost = 0;
        var locations = new SortedSet<string>(StringComparer.Ordinal);
        DateTimeOffset? oldest = null;
        var shared = false;

        foreach (var offer in offers)
        {
            if (filled >= material.Count)
                break;
            var take = Math.Min(offer.Amount, material.Count - filled);
            filled += take;
            cost += take * offer.Price;
            locations.Add(offer.LocationId);
            shared |= offer.Shared;
            if (oldest is null || offer.CapturedAt < oldest)
                oldest = offer.CapturedAt;
        }

        var net = material.Returnable ? cost * (1 - returnRate) : cost;
        return new CraftMaterialLine(material.ItemTypeId, material.Count, filled, material.Returnable,
            cost, net, locations.ToArray(), oldest, shared);
    }
}
