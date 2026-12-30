using System.Text.Json;

namespace AFMReforge.Core;

public sealed record CraftMaterial(string ItemTypeId, int Count, bool Returnable);

public sealed record CraftRecipe(
    string ItemTypeId,
    string Category,
    IReadOnlyDictionary<int, IReadOnlyList<CraftMaterial>> Levels,
    IReadOnlyList<CraftMaterial> Upgrades,
    IReadOnlyDictionary<int, decimal>? ItemValues = null)
{
    /// <summary>Reads the recipe file produced by tools/generate_weapon_recipes.py.</summary>
    public static IReadOnlyDictionary<string, CraftRecipe> Load(Stream json)
    {
        using var document = JsonDocument.Parse(json);
        var recipes = new Dictionary<string, CraftRecipe>(StringComparer.Ordinal);

        foreach (var entry in document.RootElement.GetProperty("recipes").EnumerateArray())
        {
            var id = entry.GetProperty("id").GetString()!;
            var levels = entry.GetProperty("levels").EnumerateObject().ToDictionary(
                x => int.Parse(x.Name),
                x => (IReadOnlyList<CraftMaterial>)x.Value.EnumerateArray()
                    .Select(m => new CraftMaterial(m[0].GetString()!, m[1].GetInt32(), m[2].GetBoolean()))
                    .ToArray());
            var upgrades = entry.GetProperty("upgrades").EnumerateArray()
                .Select(m => new CraftMaterial(m[0].GetString()!, m[1].GetInt32(), false))
                .ToArray();

            var values = entry.TryGetProperty("values", out var map)
                ? map.EnumerateObject().ToDictionary(x => int.Parse(x.Name), x => x.Value.GetDecimal())
                : null;

            recipes[id] = new CraftRecipe(id, entry.GetProperty("category").GetString()!, levels, upgrades, values);
        }

        return recipes;
    }
}
