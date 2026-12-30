namespace AFMReforge.Core;

public sealed record BlackMarketFlip(
    string ItemTypeId,
    byte EnchantmentLevel,
    string BuyLocationId,
    byte BuyQualityLevel,
    decimal BuyPriceSilver,
    byte SellQualityLevel,
    decimal SellPriceSilver,
    decimal TaxSilver,
    decimal ProfitSilver,
    decimal ProfitPercent,
    long Amount,
    DateTimeOffset BuyCapturedAt,
    DateTimeOffset SellCapturedAt);

/// <summary>
/// Buy instantly from a city sell order, then sell instantly into a Black Market
/// buy order. Instant trades pay no setup fee; only the sales tax applies.
/// </summary>
public sealed class BlackMarketFlipAnalyzer
{
    public const string BlackMarketLocationId = "3003";
    public const decimal PremiumTaxRate = 0.04m;
    public const decimal StandardTaxRate = 0.08m;

    /// <param name="orders">One row per order, with city ids already unified.</param>
    /// <returns>The most profitable pair for each item and buy city, best first.</returns>
    public IReadOnlyList<BlackMarketFlip> Analyze(
        IEnumerable<MarketRecordView> orders, bool premium, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(orders);

        var taxRate = premium ? PremiumTaxRate : StandardTaxRate;
        var parsed = orders.Select(x => CityOrder.Parse(x, now)).OfType<CityOrder>().ToArray();

        var requests = parsed
            .Where(x => x.Type == MarketOrderType.Request && x.LocationId == BlackMarketLocationId)
            .ToLookup(x => (x.ItemTypeId, x.Enchantment));

        var flips = new List<BlackMarketFlip>();

        foreach (var group in parsed
            .Where(x => x.Type == MarketOrderType.Offer && CityOrder.CityMarkets.Contains(x.LocationId))
            .GroupBy(x => (x.ItemTypeId, x.Enchantment, x.LocationId)))
        {
            var buyers = requests[(group.Key.ItemTypeId, group.Key.Enchantment)].ToArray();
            BlackMarketFlip? best = null;

            foreach (var offer in group)
            {
                // The Black Market accepts the requested quality or better.
                var request = buyers
                    .Where(r => r.Quality <= offer.Quality)
                    .OrderByDescending(r => r.Price)
                    .ThenByDescending(r => r.CapturedAt)
                    .FirstOrDefault();
                if (request is null)
                    continue;

                var tax = request.Price * taxRate;
                var profit = request.Price - tax - offer.Price;
                if (best is not null && profit <= best.ProfitSilver)
                    continue;

                best = new BlackMarketFlip(
                    offer.ItemTypeId, offer.Enchantment, offer.LocationId,
                    offer.Quality, offer.Price, request.Quality, request.Price,
                    tax, profit, profit / offer.Price * 100m,
                    Math.Min(offer.Amount, request.Amount),
                    offer.CapturedAt, request.CapturedAt);
            }

            if (best is not null)
                flips.Add(best);
        }

        return flips.OrderByDescending(x => x.ProfitSilver).ToArray();
    }
}
