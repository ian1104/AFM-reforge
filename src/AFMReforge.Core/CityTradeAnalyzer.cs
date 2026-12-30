namespace AFMReforge.Core;

/// <summary>Instant takes an existing order. PlaceOrder leaves your own order and waits.</summary>
public enum TradeMethod
{
    Instant,
    PlaceOrder
}

public sealed record CityTradeOptions(
    TradeMethod Buy,
    TradeMethod Sell,
    bool Premium,
    string? FromLocationId = null,
    string? ToLocationId = null);

/// <param name="Amount">Units that can trade now, or null when your own orders are involved on both sides.</param>
public sealed record CityTrade(
    string ItemTypeId,
    byte EnchantmentLevel,
    byte QualityLevel,
    string BuyLocationId,
    decimal BuyPriceSilver,
    string SellLocationId,
    decimal SellPriceSilver,
    decimal FeeSilver,
    decimal ProfitSilver,
    decimal ProfitPercent,
    long? Amount,
    DateTimeOffset BuyCapturedAt,
    DateTimeOffset SellCapturedAt);

/// <summary>
/// The best route for each item and quality between two markets. Prices for your own
/// orders are one silver better than the current best order, and filling is not certain.
/// </summary>
public sealed class CityTradeAnalyzer
{
    public const decimal SetupFeeRate = 0.025m;

    private sealed record Quote(string LocationId, decimal Price, long? Amount, DateTimeOffset CapturedAt);

    public IReadOnlyList<CityTrade> Analyze(
        IEnumerable<MarketRecordView> orders, CityTradeOptions options, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(options);

        var from = string.IsNullOrWhiteSpace(options.FromLocationId) ? null : options.FromLocationId;
        var to = string.IsNullOrWhiteSpace(options.ToLocationId) ? null : options.ToLocationId;
        var taxRate = options.Premium
            ? BlackMarketFlipAnalyzer.PremiumTaxRate
            : BlackMarketFlipAnalyzer.StandardTaxRate;
        var buyFee = options.Buy == TradeMethod.PlaceOrder ? SetupFeeRate : 0;
        var sellFee = options.Sell == TradeMethod.PlaceOrder ? SetupFeeRate : 0;

        var parsed = orders.Select(x => CityOrder.Parse(x, now)).OfType<CityOrder>().ToArray();
        var trades = new List<CityTrade>();

        foreach (var item in parsed.GroupBy(x => (x.ItemTypeId, x.Enchantment)))
        foreach (var quality in item.Select(x => x.Quality).Distinct())
        {
            var same = item.Where(x => x.Quality == quality).ToArray();

            var buys = same
                .Where(x => CityOrder.CityMarkets.Contains(x.LocationId)
                    && (from is null || x.LocationId == from)
                    && x.Type == (options.Buy == TradeMethod.Instant ? MarketOrderType.Offer : MarketOrderType.Request))
                .GroupBy(x => x.LocationId)
                .Select(g => options.Buy == TradeMethod.Instant
                    ? Take(g.OrderBy(x => x.Price).ThenByDescending(x => x.CapturedAt).First(), 0, true)
                    : Take(g.OrderByDescending(x => x.Price).ThenByDescending(x => x.CapturedAt).First(), 1, false))
                .ToArray();
            if (buys.Length == 0)
                continue;

            // A buy order also accepts a better quality. The Black Market takes no sell orders from players here.
            var sells = item
                .Where(x => (to is null || x.LocationId == to)
                    && (options.Sell == TradeMethod.Instant
                        ? x.Type == MarketOrderType.Request && x.Quality <= quality
                            && (CityOrder.CityMarkets.Contains(x.LocationId)
                                || x.LocationId == BlackMarketFlipAnalyzer.BlackMarketLocationId)
                        : x.Type == MarketOrderType.Offer && x.Quality == quality
                            && CityOrder.CityMarkets.Contains(x.LocationId)))
                .GroupBy(x => x.LocationId)
                .Select(g => options.Sell == TradeMethod.Instant
                    ? Take(g.OrderByDescending(x => x.Price).ThenByDescending(x => x.CapturedAt).First(), 0, true)
                    : Take(g.OrderBy(x => x.Price).ThenByDescending(x => x.CapturedAt).First(), -1, false))
                .ToArray();

            CityTrade? best = null;
            foreach (var buy in buys)
            foreach (var sell in sells)
            {
                // Trading inside one city is only listed when it was asked for.
                if (buy.LocationId == sell.LocationId && (from is null || to is null))
                    continue;

                var cost = buy.Price * (1 + buyFee);
                var revenue = sell.Price * (1 - taxRate - sellFee);
                var profit = revenue - cost;
                if (best is not null && profit <= best.ProfitSilver)
                    continue;

                long? amount = (buy.Amount, sell.Amount) switch
                {
                    (long a, long b) => Math.Min(a, b),
                    (long a, null) => a,
                    (null, long b) => b,
                    _ => null
                };
                best = new CityTrade(
                    item.Key.ItemTypeId, item.Key.Enchantment, quality,
                    buy.LocationId, buy.Price, sell.LocationId, sell.Price,
                    cost - buy.Price + sell.Price - revenue, profit, profit / cost * 100,
                    amount, buy.CapturedAt, sell.CapturedAt);
            }

            if (best is not null)
                trades.Add(best);
        }

        return trades.OrderByDescending(x => x.ProfitSilver).ToArray();

        static Quote Take(CityOrder order, decimal step, bool available)
            => new(order.LocationId, Math.Max(1, order.Price + step), available ? order.Amount : null, order.CapturedAt);
    }
}
