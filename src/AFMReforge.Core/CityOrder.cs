using System.Globalization;

namespace AFMReforge.Core;

/// <summary>A market order with its values parsed. Invalid or expired rows yield null.</summary>
internal sealed record CityOrder(
    string ItemTypeId, byte Enchantment, byte Quality, string LocationId,
    MarketOrderType Type, decimal Price, long Amount, DateTimeOffset CapturedAt,
    bool Shared = false)
{
    /// <summary>Royal cities and the Caerleon normal market.</summary>
    public static readonly IReadOnlySet<string> CityMarkets = new HashSet<string>(StringComparer.Ordinal)
    {
        "7", "1002", "2004", "3005", "3008", "4002", "5003"
    };

    public static CityOrder? Parse(MarketRecordView row, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(row.ItemTypeId)
            || string.IsNullOrWhiteSpace(row.LocationId)
            || row.CapturedAt is null
            || !byte.TryParse(row.EnchantmentLevel, out var enchantment)
            || !byte.TryParse(row.QualityLevel, out var quality)
            || !decimal.TryParse(row.UnitPriceSilver, NumberStyles.Number, CultureInfo.InvariantCulture, out var price)
            || price <= 0
            || !long.TryParse(row.Amount, out var amount)
            || amount <= 0
            || !Enum.TryParse<MarketOrderType>(row.AuctionType, true, out var type))
            return null;

        // Order expiry is UTC. An unreadable value does not exclude the order.
        if (DateTimeOffset.TryParse(row.Expires, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var expires) && expires <= now)
            return null;

        return new CityOrder(row.ItemTypeId, enchantment, quality, row.LocationId, type, price, amount, row.CapturedAt.Value);
    }
}
