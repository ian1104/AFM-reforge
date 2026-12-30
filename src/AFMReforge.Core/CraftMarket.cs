namespace AFMReforge.Core;

/// <summary>Orders parsed once and indexed for crafting calculations.</summary>
internal sealed class CraftMarket
{
    private readonly ILookup<(string Item, int Level), CityOrder> _demand;

    private CraftMarket(ILookup<string, CityOrder> offers, ILookup<(string, int), CityOrder> demand)
    {
        Offers = offers;
        _demand = demand;
    }

    /// <summary>City sell orders by item id without the enchantment suffix, cheapest first.</summary>
    public ILookup<string, CityOrder> Offers { get; }

    /// <summary>Black Market buy orders, highest price first.</summary>
    public IReadOnlyList<CityOrder> Demand(string itemTypeId, int level)
        => _demand[(itemTypeId, level)].ToArray();

    public static CraftMarket From(IEnumerable<MarketRecordView> orders, string? buyLocationId, DateTimeOffset now)
    {
        var parsed = orders.Select(x => CityOrder.Parse(x, now)).OfType<CityOrder>().ToArray();

        var offers = parsed
            .Where(x => x.Type == MarketOrderType.Offer
                && CityOrder.CityMarkets.Contains(x.LocationId)
                && (string.IsNullOrWhiteSpace(buyLocationId) || x.LocationId == buyLocationId))
            .OrderBy(x => x.Price)
            .ThenByDescending(x => x.CapturedAt)
            .ToLookup(x => BaseId(x.ItemTypeId), StringComparer.Ordinal);

        var demand = parsed
            .Where(x => x.Type == MarketOrderType.Request
                && x.LocationId == BlackMarketFlipAnalyzer.BlackMarketLocationId)
            .OrderByDescending(x => x.Price)
            .ThenByDescending(x => x.CapturedAt)
            .ToLookup(x => (BaseId(x.ItemTypeId), (int)x.Enchantment));

        return new CraftMarket(offers, demand);
    }

    /// <summary>
    /// Adds shared city sell prices for items that have no captured offer at all. They carry no
    /// quantity, so they never limit how many can be made.
    /// </summary>
    public CraftMarket WithShared(SharedMarket shared, string? buyLocationId, DateTimeOffset now)
    {
        var added = shared.Prices
            .Where(x => x.Quality <= 1
                && x.SellPriceMin > 0
                && x.SellDate is { } at && now - at <= SharedStaleAfter
                && CityOrder.CityMarkets.Contains(x.LocationId)
                && (string.IsNullOrWhiteSpace(buyLocationId) || x.LocationId == buyLocationId)
                && !Offers.Contains(BaseId(x.ItemId)))
            .Select(x => new CityOrder(x.ItemId, 0, 1, x.LocationId, MarketOrderType.Offer,
                x.SellPriceMin, int.MaxValue, x.SellDate!.Value, true));

        var offers = Offers.SelectMany(x => x)
            .Concat(added.OrderBy(x => x.Price).ThenByDescending(x => x.CapturedAt))
            .ToLookup(x => BaseId(x.ItemTypeId), StringComparer.Ordinal);
        return new CraftMarket(offers, _demand);
    }

    public static readonly TimeSpan SharedStaleAfter = TimeSpan.FromHours(24);

    public static string BaseId(string itemTypeId)
    {
        var at = itemTypeId.IndexOf('@');
        return at < 0 ? itemTypeId : itemTypeId[..at];
    }
}
