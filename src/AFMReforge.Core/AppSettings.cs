namespace AFMReforge.Core;

public sealed record AodpSettings
{
    public bool Enabled { get; init; }
    public string Server { get; init; } = "east";
    public string[] Locations { get; init; } = ["3003", "3005", "1002"];
    public string[] Groups { get; init; } = ["weapons"];

    /// <summary>Weapon families such as "sword". Empty means every family.</summary>
    public string[] WeaponKinds { get; init; } = [];
    public int[] Tiers { get; init; } = [4, 5, 6, 7, 8];
    public int[] Enchants { get; init; } = [0, 1, 2, 3, 4];
    public int IntervalMinutes { get; init; } = 30;
}

public sealed record AppSettings
{
    public bool CaptureEnabled { get; init; } = true;
    public AodpSettings Aodp { get; init; } = new();

    /// <summary>Drops unknown values so a hand-edited file cannot break requests.</summary>
    public AppSettings Normalize()
    {
        var aodp = Aodp ?? new AodpSettings();
        return this with
        {
            Aodp = aodp with
            {
                Server = aodp.Server is not null && AodpApi.Hosts.ContainsKey(aodp.Server) ? aodp.Server : "east",
                Locations = (aodp.Locations ?? []).Where(AodpApi.Locations.ContainsKey).Distinct().ToArray(),
                Groups = (aodp.Groups ?? []).Where(ItemCatalog.Groups.ContainsKey).Distinct().ToArray(),
                WeaponKinds = (aodp.WeaponKinds ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray(),
                Tiers = (aodp.Tiers ?? []).Where(x => x is >= 4 and <= 8).Distinct().ToArray(),
                Enchants = (aodp.Enchants ?? []).Where(x => x is >= 0 and <= 4).Distinct().ToArray(),
                IntervalMinutes = Math.Clamp(aodp.IntervalMinutes, 10, 720)
            }
        };
    }
}
