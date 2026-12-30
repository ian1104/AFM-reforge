using System.Text.RegularExpressions;

namespace AFMReforge.Core;

/// <summary>Turns the chosen groups, tiers and enchants into market item ids.</summary>
public static partial class ItemCatalog
{
    private sealed record Group(string Category, string[]? SubCategories, bool Enchantable);

    public static readonly IReadOnlyList<string> GroupKeys =
    [
        "weapons", "offhands", "armors", "head", "shoes", "bags", "capes", "refined", "raw", "artefacts"
    ];

    private static readonly Dictionary<string, Group> Definitions = new()
    {
        ["weapons"] = new("weapons", null, true),
        ["offhands"] = new("offhands", null, true),
        ["armors"] = new("armors", null, true),
        ["head"] = new("head", null, true),
        ["shoes"] = new("shoes", null, true),
        ["bags"] = new("bags", null, true),
        ["capes"] = new("capes", null, true),
        ["refined"] = new("crafting", ["refinedresources"], false),
        ["raw"] = new("gathering", ["wood", "rock", "hide", "ore", "fiber"], false),
        ["artefacts"] = new("artefacts", ["weapons", "armors", "head", "offhands", "shoes"], false)
    };

    public static IReadOnlyDictionary<string, string> Groups { get; } =
        GroupKeys.ToDictionary(x => x, x => Definitions[x].Category);

    /// <param name="categories">Item id to [category, sub category].</param>
    /// <param name="tradable">Ids that have an in-game name.</param>
    public static IReadOnlyList<string> Select(
        IReadOnlyDictionary<string, string[]> categories, IReadOnlySet<string> tradable, AodpSettings settings)
    {
        var chosen = settings.Groups.Where(Definitions.ContainsKey).Select(x => (Key: x, Definitions[x])).ToArray();
        var result = new List<string>();

        foreach (var (id, category) in categories.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var match = TierPattern().Match(id);
            if (!match.Success || category.Length < 2 || !tradable.Contains(id)
                || !settings.Tiers.Contains(match.Groups[1].Value[0] - '0')
                || id.Contains("NONTRADABLE", StringComparison.Ordinal))
                continue;

            var found = chosen.FirstOrDefault(x => x.Item2.Category == category[0]
                && (x.Item2.SubCategories is null || x.Item2.SubCategories.Contains(category[1])));
            if (found.Item2 is null)
                continue;
            if (found.Key == "weapons" && settings.WeaponKinds.Length > 0 && !settings.WeaponKinds.Contains(category[1]))
                continue;

            if (found.Item2.Enchantable)
            {
                result.AddRange(settings.Enchants.Order().Select(x => x == 0 ? id : $"{id}@{x}"));
                continue;
            }

            // Enchanted materials are separate items: T5_PLANKS_LEVEL2@2.
            var level = LevelPattern().Match(id);
            var enchant = level.Success ? level.Groups[1].Value[0] - '0' : 0;
            if (found.Key == "artefacts" || settings.Enchants.Contains(enchant))
                result.Add(enchant == 0 ? id : $"{id}@{enchant}");
        }

        return result;
    }

    [GeneratedRegex("^T([4-8])_")]
    private static partial Regex TierPattern();

    [GeneratedRegex("_LEVEL([1-4])$")]
    private static partial Regex LevelPattern();
}
