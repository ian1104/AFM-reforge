namespace AFMReforge.Core;

public sealed record CraftBasketEntry(string ItemTypeId, int EnchantmentLevel, int Count);

/// <param name="ItemTypeId">The finished item including its enchantment suffix.</param>
/// <param name="Quality">The quality the Black Market buy order asks for.</param>
public sealed record FlipBasketEntry(string ItemTypeId, byte Quality, int Count);

/// <summary>What to buy of one thing in one city.</summary>
public sealed record BasketPurchase(
    string ItemTypeId, string LocationId, byte Quality, long Amount, decimal CostSilver,
    decimal HighestPriceSilver, DateTimeOffset OldestCapturedAt, bool UsesShared);

/// <summary>
/// One basket row. Cost and profit are null when the observed offers cannot fill it.
/// Sellable is how many of the planned units current Black Market orders would take.
/// </summary>
/// <param name="MinSalePriceSilver">Selling below this Black Market price loses money.</param>
public sealed record BasketItem(
    string ItemTypeId, int EnchantmentLevel, byte Quality, int Wanted, long Planned, long Sellable,
    decimal? CostSilver, decimal RevenueSilver, decimal? ProfitSilver, decimal? MinSalePriceSilver,
    DateTimeOffset? OldestSaleCapturedAt, string? PathKind = null, string? CraftLocationId = null);

public sealed record BasketMaterial(
    string ItemTypeId, long Required, long Filled, decimal ExpectedReturn);

public sealed record BasketPlan(
    IReadOnlyList<BasketItem> Items,
    IReadOnlyList<BasketMaterial> Materials,
    IReadOnlyList<BasketPurchase> Purchases,
    decimal CostSilver,
    decimal RevenueSilver,
    decimal ProfitSilver,
    int IncompleteItems);

/// <summary>
/// Plans several purchases together, so that two rows never count the same order twice.
/// Rows are filled in the order given: the first row gets the cheapest offers.
/// </summary>
public sealed class BasketPlanner
{
    public const int CountLimit = 999;

    /// <summary>Order books shared by every row of one plan.</summary>
    private sealed class Books
    {
        private readonly Dictionary<CityOrder, long> _used = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<(string, string, byte), BasketPurchase> _purchases = new();

        public long Left(CityOrder order) => order.Amount - _used.GetValueOrDefault(order);

        public void Use(CityOrder order, long amount) => _used[order] = _used.GetValueOrDefault(order) + amount;

        public void Buy(CityOrder order, long amount)
        {
            Use(order, amount);
            var key = (order.ItemTypeId, order.LocationId, order.Quality);
            _purchases[key] = _purchases.TryGetValue(key, out var line)
                ? line with
                {
                    Amount = line.Amount + amount,
                    CostSilver = line.CostSilver + amount * order.Price,
                    HighestPriceSilver = Math.Max(line.HighestPriceSilver, order.Price),
                    OldestCapturedAt = order.CapturedAt < line.OldestCapturedAt ? order.CapturedAt : line.OldestCapturedAt,
                    UsesShared = line.UsesShared || order.Shared
                }
                : new BasketPurchase(order.ItemTypeId, order.LocationId, order.Quality, amount,
                    amount * order.Price, order.Price, order.CapturedAt, order.Shared);
        }

        public IReadOnlyList<BasketPurchase> Purchases
            => _purchases.Values.OrderBy(x => x.LocationId, StringComparer.Ordinal)
                .ThenBy(x => x.ItemTypeId, StringComparer.Ordinal).ToArray();

        /// <summary>Sells up to the wanted units into the highest orders that are left.</summary>
        public (long Sold, decimal Revenue, DateTimeOffset? Oldest) Sell(
            IEnumerable<CityOrder> demand, long wanted, decimal taxRate)
        {
            long sold = 0;
            decimal revenue = 0;
            DateTimeOffset? oldest = null;
            foreach (var request in demand)
            {
                if (sold >= wanted)
                    break;
                var take = Math.Min(Left(request), wanted - sold);
                if (take <= 0)
                    continue;
                Use(request, take);
                sold += take;
                revenue += take * request.Price * (1 - taxRate);
                if (oldest is null || request.CapturedAt < oldest)
                    oldest = request.CapturedAt;
            }
            return (sold, revenue, oldest);
        }
    }

    /// <summary>Materials for every row, and what the Black Market would pay for the results.</summary>
    public BasketPlan PlanCraft(
        IReadOnlyDictionary<string, CraftRecipe> recipes, IEnumerable<CraftBasketEntry> entries,
        CraftOptions options, IEnumerable<MarketRecordView> orders, DateTimeOffset now,
        SharedMarket? shared = null)
    {
        ArgumentNullException.ThrowIfNull(recipes);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(orders);

        var market = CraftMarket.From(orders, options.BuyLocationId, now);
        if (shared is not null)
            market = market.WithShared(shared, options.BuyLocationId, now);
        var calculator = new CraftCostCalculator();
        var taxRate = TaxRate(options.Premium);
        var books = new Books();
        var offers = new Dictionary<string, CityOrder[]>(StringComparer.Ordinal);
        var materials = new Dictionary<string, BasketMaterial>(StringComparer.Ordinal);
        var items = new List<BasketItem>();

        foreach (var entry in entries)
        {
            if (!recipes.TryGetValue(entry.ItemTypeId, out var recipe) || !recipe.Levels.ContainsKey(entry.EnchantmentLevel))
                continue;

            var level = entry.EnchantmentLevel;
            var wanted = Math.Clamp(entry.Count, 1, CountLimit);
            var quote = calculator.Calculate(recipe, options with { EnchantmentLevel = level }, market);
            // The cheaper path per unit decides; without a complete one the direct materials are listed.
            var path = quote.Paths.Where(x => x.TotalCostSilver is not null).MinBy(x => x.TotalCostSilver)
                ?? quote.Paths[0];
            var needed = path.Kind == CraftCostCalculator.Direct
                ? recipe.Levels[level]
                : recipe.Levels[0].Concat(recipe.Upgrades.Take(level)).ToArray();

            var complete = true;
            var cost = path.FeeSilver * wanted;
            foreach (var material in needed)
            {
                if (!offers.TryGetValue(material.ItemTypeId, out var book))
                    offers[material.ItemTypeId] = book = market.Offers[material.ItemTypeId].ToArray();

                var required = (long)material.Count * wanted;
                long filled = 0;
                decimal gross = 0;
                foreach (var offer in book)
                {
                    if (filled >= required)
                        break;
                    var take = Math.Min(books.Left(offer), required - filled);
                    if (take <= 0)
                        continue;
                    books.Buy(offer, take);
                    filled += take;
                    gross += take * offer.Price;
                }

                complete &= filled >= required;
                cost += material.Returnable ? gross * (1 - quote.ReturnRate) : gross;

                var sum = materials.GetValueOrDefault(material.ItemTypeId)
                    ?? new BasketMaterial(material.ItemTypeId, 0, 0, 0);
                materials[material.ItemTypeId] = sum with
                {
                    Required = sum.Required + required,
                    Filled = sum.Filled + filled,
                    ExpectedReturn = sum.ExpectedReturn + (material.Returnable ? required * quote.ReturnRate : 0)
                };
            }

            // A crafted item is at least normal quality, so only normal requests are certain to accept it.
            var sale = books.Sell(
                market.Demand(recipe.ItemTypeId, level).Where(x => x.Quality <= 1), wanted, taxRate);
            var fullId = level == 0 ? recipe.ItemTypeId : $"{recipe.ItemTypeId}@{level}";
            items.Add(new BasketItem(
                fullId, level, 1, wanted, wanted, sale.Sold,
                complete ? cost : null, sale.Revenue,
                complete ? sale.Revenue - cost : null,
                complete ? cost / wanted / (1 - taxRate) : null,
                sale.Oldest, path.Kind, quote.CraftLocationId));
        }

        return Plan(items, materials.Values.OrderBy(x => x.ItemTypeId, StringComparer.Ordinal).ToArray(), books.Purchases);
    }

    /// <summary>
    /// Finished items bought from city sell orders and sold into the Black Market.
    /// A unit is only planned while its sale pays more than it costs.
    /// </summary>
    public BasketPlan PlanFlips(
        IEnumerable<FlipBasketEntry> entries, bool premium,
        IEnumerable<MarketRecordView> orders, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(orders);

        var parsed = orders.Select(x => CityOrder.Parse(x, now)).OfType<CityOrder>().ToArray();
        var offers = parsed
            .Where(x => x.Type == MarketOrderType.Offer && CityOrder.CityMarkets.Contains(x.LocationId))
            .OrderBy(x => x.Price).ThenByDescending(x => x.CapturedAt)
            .ToLookup(x => x.ItemTypeId, StringComparer.Ordinal);
        var demand = parsed
            .Where(x => x.Type == MarketOrderType.Request
                && x.LocationId == BlackMarketFlipAnalyzer.BlackMarketLocationId)
            .OrderByDescending(x => x.Price).ThenByDescending(x => x.CapturedAt)
            .ToLookup(x => x.ItemTypeId, StringComparer.Ordinal);

        var taxRate = TaxRate(premium);
        var books = new Books();
        var items = new List<BasketItem>();

        foreach (var entry in entries)
        {
            var wanted = Math.Clamp(entry.Count, 1, CountLimit);
            long planned = 0;
            decimal cost = 0, revenue = 0;
            DateTimeOffset? oldest = null;

            // The request must be for this quality; the item bought may be the same or better.
            foreach (var request in demand[entry.ItemTypeId].Where(x => x.Quality == entry.Quality))
            foreach (var offer in offers[entry.ItemTypeId].Where(x => x.Quality >= request.Quality))
            {
                var take = Math.Min(Math.Min(books.Left(offer), books.Left(request)), wanted - planned);
                var income = request.Price * (1 - taxRate);
                if (take <= 0 || income <= offer.Price)
                    continue;
                books.Buy(offer, take);
                books.Use(request, take);
                planned += take;
                cost += take * offer.Price;
                revenue += take * income;
                if (oldest is null || request.CapturedAt < oldest)
                    oldest = request.CapturedAt;
            }

            var at = entry.ItemTypeId.IndexOf('@');
            var level = at >= 0 && int.TryParse(entry.ItemTypeId[(at + 1)..], out var parsedLevel) ? parsedLevel : 0;
            items.Add(new BasketItem(
                entry.ItemTypeId, level, entry.Quality, wanted, planned, planned,
                planned > 0 ? cost : null, revenue,
                planned > 0 ? revenue - cost : null,
                planned > 0 ? cost / planned / (1 - taxRate) : null,
                oldest));
        }

        return Plan(items, Array.Empty<BasketMaterial>(), books.Purchases);
    }

    private static decimal TaxRate(bool premium)
        => premium ? BlackMarketFlipAnalyzer.PremiumTaxRate : BlackMarketFlipAnalyzer.StandardTaxRate;

    /// <summary>Totals cover only the rows that can be filled.</summary>
    private static BasketPlan Plan(
        IReadOnlyList<BasketItem> items, IReadOnlyList<BasketMaterial> materials,
        IReadOnlyList<BasketPurchase> purchases)
    {
        var complete = items.Where(x => x.CostSilver is not null).ToArray();
        return new BasketPlan(items, materials, purchases,
            complete.Sum(x => x.CostSilver!.Value), complete.Sum(x => x.RevenueSilver),
            complete.Sum(x => x.ProfitSilver!.Value), items.Count - complete.Length);
    }
}
