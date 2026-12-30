using System.Globalization;

namespace AFMReforge.Core;

/// <summary>Sorts stored records by one column. Missing values always come last.</summary>
public static class MarketRecordSorter
{
    public static IReadOnlyList<MarketRecordView> Sort(
        IEnumerable<MarketRecordView> rows, string? column, bool descending)
    {
        ArgumentNullException.ThrowIfNull(rows);

        Func<MarketRecordView, IComparable?>? key = column switch
        {
            "storageRecordId" => x => x.StorageRecordId,
            "orderId" => x => Number(x.OrderId),
            "itemTypeId" => x => Text(x.ItemTypeId),
            "itemGroupTypeId" => x => Text(x.ItemGroupTypeId),
            "locationId" => x => Text(x.LocationId),
            "qualityLevel" => x => Number(x.QualityLevel),
            "enchantmentLevel" => x => Number(x.EnchantmentLevel),
            "unitPriceSilver" => x => Number(x.UnitPriceSilver),
            "amount" => x => Number(x.Amount),
            "auctionType" => x => Text(x.AuctionType),
            "expires" => x => Text(x.Expires),
            "distanceFee" => x => Number(x.DistanceFee),
            "capturedAt" => x => x.CapturedAt,
            _ => null
        };

        if (key is null)
            return rows.ToArray();

        var keyed = rows.Select(x => (Row: x, Key: key(x))).ToArray();
        var present = keyed.Where(x => x.Key is not null);
        var ordered = descending
            ? present.OrderByDescending(x => x.Key)
            : present.OrderBy(x => x.Key);

        return ordered.Concat(keyed.Where(x => x.Key is null)).Select(x => x.Row).ToArray();
    }

    private static IComparable? Number(string? value)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static IComparable? Text(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;
}
