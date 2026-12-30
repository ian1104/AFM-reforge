namespace AFMReforge.Core;

/// <summary>Where one side of a suggested trade got its price, best first.</summary>
public enum PriceSource
{
    /// <summary>Seen by this program recently.</summary>
    Captured,

    /// <summary>Current price shared by the Albion Data Project.</summary>
    Shared,

    /// <summary>Median of the last week of Albion Data Project trades.</summary>
    SharedHistory,

    /// <summary>Median of the last week of prices this program saw.</summary>
    CapturedHistory
}

public sealed record PriceEstimate(
    string LocationId, byte Quality, decimal PriceSilver, PriceSource Source, DateTimeOffset SeenAt, long Samples);

public sealed record PriceCheck(
    string ItemTypeId,
    byte EnchantmentLevel,
    PriceEstimate Buy,
    PriceEstimate Sell,
    decimal EstimatedProfitSilver,
    decimal EstimatedProfitPercent,
    long? BlackMarketWeeklyCount,
    bool Suspicious);

public sealed record SharedMarket(IReadOnlyCollection<AodpPrice> Prices, IReadOnlyCollection<AodpDay> Days)
{
    public static readonly SharedMarket Empty = new([], []);
}

/// <summary>
/// Suggests city-to-Black-Market trades worth looking up, when at least one side has a
/// current price and the other side's current or usual price suggests a profit.
/// Trades with both sides captured recently belong to the flip list, not here.
/// </summary>
public sealed class OneSidedPriceFinder
{
    private const string BlackMarket = BlackMarketFlipAnalyzer.BlackMarketLocationId;
    private static readonly TimeSpan HistoryLimit = TimeSpan.FromDays(7);

    // A current price this many times away from the usual one is probably a troll order or a mistake.
    private const decimal SuspicionRatio = 3m;

    /// <param name="live">Orders that are still considered open, one row per order.</param>
    /// <param name="history">All stored rows, used only for usual prices.</param>
    /// <param name="fresh">How recent a captured price must be to count as current.</param>
    /// <param name="sharedFresh">The same limit for shared prices.</param>
    public IReadOnlyList<PriceCheck> Find(
        IEnumerable<MarketRecordView> live, IEnumerable<MarketRecordView> history,
        bool premium, TimeSpan fresh, DateTimeOffset now,
        SharedMarket? shared = null, TimeSpan? sharedFresh = null)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(history);
        shared ??= SharedMarket.Empty;
        var externalLimit = sharedFresh ?? TimeSpan.FromHours(6);
        var keep = 1m - (premium ? BlackMarketFlipAnalyzer.PremiumTaxRate : BlackMarketFlipAnalyzer.StandardTaxRate);

        var sides = new Dictionary<(string Item, byte Enchant, string Location, byte Quality, bool Demand), Side>();
        Side Get(string item, byte enchant, string location, byte quality, bool demand)
        {
            var key = (item, enchant, location, quality, demand);
            if (!sides.TryGetValue(key, out var side))
                sides[key] = side = new Side();
            return side;
        }

        static bool Relevant(MarketOrderType type, string location)
            => type == MarketOrderType.Request ? location == BlackMarket : CityOrder.CityMarkets.Contains(location);

        foreach (var order in live.Select(x => CityOrder.Parse(x, now)).OfType<CityOrder>())
        {
            if (!Relevant(order.Type, order.LocationId) || now - order.CapturedAt > fresh)
                continue;

            var demand = order.Type == MarketOrderType.Request;
            var side = Get(order.ItemTypeId, order.Enchantment, order.LocationId, order.Quality, demand);
            if (side.Captured is null || Better(order.Price, side.Captured.PriceSilver, demand))
                side.Captured = new(order.LocationId, order.Quality, order.Price, PriceSource.Captured, order.CapturedAt, 1);
        }

        // Past orders may have expired or been filled since; they were still real prices.
        foreach (var order in history
            .Select(x => CityOrder.Parse(
                x with { LocationId = MarketRecordNormalizer.NormalizeLocationId(x.LocationId) },
                x.CapturedAt ?? now.AddYears(-100)))
            .OfType<CityOrder>())
        {
            if (!Relevant(order.Type, order.LocationId) || now - order.CapturedAt <= fresh || now - order.CapturedAt > HistoryLimit)
                continue;

            Get(order.ItemTypeId, order.Enchantment, order.LocationId, order.Quality, order.Type == MarketOrderType.Request)
                .Past.Add((order.Price, order.CapturedAt));
        }

        foreach (var price in shared.Prices)
        {
            var (item, enchant) = Split(price.ItemId);
            var demand = price.LocationId == BlackMarket;
            var value = demand ? price.BuyPriceMax : price.SellPriceMin;
            var date = demand ? price.BuyDate : price.SellDate;
            if (value <= 0 || date is null || now - date > externalLimit || !(demand || CityOrder.CityMarkets.Contains(price.LocationId)))
                continue;

            Get(item, enchant, price.LocationId, price.Quality, demand).Shared =
                new(price.LocationId, price.Quality, value, PriceSource.Shared, date.Value, 1);
        }

        foreach (var day in shared.Days.Where(x => now - x.Day <= HistoryLimit + TimeSpan.FromDays(1)))
        {
            var (item, enchant) = Split(day.ItemId);
            var demand = day.LocationId == BlackMarket;
            if (demand || CityOrder.CityMarkets.Contains(day.LocationId))
                Get(item, enchant, day.LocationId, day.Quality, demand).Days.Add(day);
        }

        var checks = new List<PriceCheck>();

        foreach (var item in sides.GroupBy(x => (x.Key.Item, x.Key.Enchant)))
        {
            var demands = item.Where(x => x.Key.Demand).Select(x => (x.Key.Quality, Side: x.Value, Estimate: x.Value.Best(BlackMarket, x.Key.Quality, true)))
                .Where(x => x.Estimate is not null).ToArray();
            if (demands.Length == 0)
                continue;

            var traded = item.Where(x => x.Key.Demand).SelectMany(x => x.Value.Days).ToArray();
            PriceCheck? best = null;

            foreach (var (key, side) in item.Where(x => !x.Key.Demand))
            {
                var buy = side.Best(key.Location, key.Quality, false);
                if (buy is null)
                    continue;

                // The Black Market accepts the requested quality or better.
                var sell = demands.Where(x => x.Quality <= key.Quality)
                    .OrderByDescending(x => x.Estimate!.PriceSilver)
                    .FirstOrDefault();
                if (sell.Estimate is null)
                    continue;

                var current = IsCurrent(buy) || IsCurrent(sell.Estimate);
                var bothCaptured = buy.Source == PriceSource.Captured && sell.Estimate.Source == PriceSource.Captured;
                var profit = sell.Estimate.PriceSilver * keep - buy.PriceSilver;
                if (!current || bothCaptured || profit <= 0)
                    continue;

                var suspicious = side.IsOdd(buy) || sell.Side.IsOdd(sell.Estimate);

                // A believable row wins over a larger but doubtful one.
                if (best is not null && (suspicious && !best.Suspicious
                    || suspicious == best.Suspicious && profit <= best.EstimatedProfitSilver))
                    continue;

                best = new PriceCheck(item.Key.Item, item.Key.Enchant, buy, sell.Estimate, profit,
                    profit / buy.PriceSilver * 100m,
                    traded.Length == 0 ? null : traded.Sum(x => x.Count), suspicious);
            }

            if (best is not null)
                checks.Add(best);
        }

        return checks.OrderByDescending(x => x.EstimatedProfitSilver).ToArray();
    }

    private static bool IsCurrent(PriceEstimate estimate)
        => estimate.Source is PriceSource.Captured or PriceSource.Shared;

    private static bool Better(decimal price, decimal other, bool demand) => demand ? price > other : price < other;

    private static (string Item, byte Enchant) Split(string itemId)
    {
        var at = itemId.LastIndexOf('@');
        return (itemId, at >= 0 && byte.TryParse(itemId[(at + 1)..], out var level) ? level : (byte)0);
    }

    private static decimal Median(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2m;
    }

    private sealed class Side
    {
        public PriceEstimate? Captured;
        public PriceEstimate? Shared;
        public readonly List<(decimal Price, DateTimeOffset At)> Past = [];
        public readonly List<AodpDay> Days = [];

        public PriceEstimate? Best(string location, byte quality, bool demand)
        {
            if (Captured is not null) return Captured;
            if (Shared is not null) return Shared;
            if (Days.Count > 0)
                return new(location, quality, Median(Days.Select(x => x.AveragePrice)), PriceSource.SharedHistory,
                    Days.Max(x => x.Day), Days.Sum(x => x.Count));
            if (Past.Count == 0) return null;

            // The best price of each hour, so one odd order does not decide.
            var hours = Past.GroupBy(x => x.At.UtcTicks / TimeSpan.TicksPerHour)
                .Select(g => demand ? g.Max(x => x.Price) : g.Min(x => x.Price)).ToArray();
            return new(location, quality, Median(hours), PriceSource.CapturedHistory, Past.Max(x => x.At), hours.Length);
        }

        /// <summary>A current price far from what was traded lately.</summary>
        public bool IsOdd(PriceEstimate estimate)
        {
            if (!IsCurrent(estimate) || Days.Count == 0) return false;
            var usual = Median(Days.Select(x => x.AveragePrice));
            return estimate.PriceSilver > usual * SuspicionRatio || estimate.PriceSilver * SuspicionRatio < usual;
        }
    }
}
