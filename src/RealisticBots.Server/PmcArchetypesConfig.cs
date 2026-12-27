using System.Text.Json.Serialization;

namespace RealisticBots.Server;

public sealed class PmcArchetypesConfig
{
    public bool Enabled { get; set; } = true;
    public bool AutoDisableLoadoutsWithApbs { get; set; } = true;
    public bool AutoDisableLoadoutsAndWavesWithGravity { get; set; } = true;
    public bool DisableLevelBasedEquipmentScaling { get; set; } = true;
    public bool DisablePmcSpawnLoot { get; set; } = true;
    public bool ForceAllPmcsHostile { get; set; } = true;
    public bool TunePmcResponsiveness { get; set; } = true;
    public bool EnableOptionalWttPools { get; set; } = true;
    public bool ValidateOptionalItemsOnStartup { get; set; } = true;

    /// <summary>
    /// Closed/indoor CQB maps that use CQB weapon pools, 1x optics only, high suppressor & tactical device chances.
    /// </summary>
    public List<string> CqbMaps { get; set; } =
    [
        "factory4_day",
        "factory4_night",
        "factory_event",
        "laboratory",
        "laboratory_dark",
        "laboratory_event",
        "labyrinth",
        "terminal"
    ];

    /// <summary>
    /// Maps that are always dark/night regardless of time-of-day selector.
    /// </summary>
    public List<string> NightMaps { get; set; } =
    [
        "factory4_night",
        "laboratory_dark"
    ];

    public Dictionary<string, Dictionary<string, int>> ArchetypeSpawnWeightsByMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, MapBotCapOverride> MapBotCapOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<CustomPmcWaveConfig>> CustomPmcWavesByMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<CustomPmcWaveConfig>> AdditionalPmcWavesByMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, PmcArchetypeProfile> Archetypes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class MapBotCapOverride
{
    public int? MaxBotCap { get; set; }
    public int? MaxBotPerZone { get; set; }
    public int? BotMaxPvE { get; set; }
}

public sealed class CustomPmcWaveConfig
{
    public string Faction { get; set; } = "pmcUSEC";
    public double Chance { get; set; } = 100;
    public string Difficulty { get; set; } = "normal";
    public string EscortAmount { get; set; } = "1,1,2,2";
    public string Zone { get; set; } = string.Empty;
    public double Time { get; set; } = -1;
    public double Delay { get; set; } = 0;
    public bool IgnoreMaxBots { get; set; } = true;
    public bool RandomTimeSpawn { get; set; } = false;
}

public sealed class PmcArchetypeProfile
{
    public string DisplayName { get; set; } = string.Empty;
    public List<string> AllowedMaps { get; set; } = ["*"];
    public List<string> ExcludedMaps { get; set; } = [];
    public int SquadSizeMin { get; set; } = 1;
    public int SquadSizeMax { get; set; } = 1;

    public double SuppressorChancePercent { get; set; } = 35;
    public double OpticChancePercent { get; set; } = 70;
    public double TacticalDeviceChancePercent { get; set; } = 50;

    // CQB environment overrides (applied automatically on CqbMaps)
    public double? CqbSuppressorChancePercent { get; set; }
    public double? CqbOpticChancePercent { get; set; }
    public double? CqbTacticalDeviceChancePercent { get; set; }
    public bool CqbOnlyOneXOptics { get; set; } = true;

    // Night raid overrides (applied on NightMaps or whenever RaidConfiguration.IsNightRaid is true)
    public double? NightSuppressorChancePercent { get; set; }
    public double? NightTacticalDeviceChancePercent { get; set; }
    public double NightNvgChancePercent { get; set; } = 85;
    public double NightThermalChancePercent { get; set; } = 15;

    public double ArmorOrArmoredRigChancePercent { get; set; } = 100;
    public double ArmoredRigVsVestRatioPercent { get; set; } = 50;
    public double HelmetChancePercent { get; set; } = 80;
    public double NonArmorHeadwearChancePercent { get; set; } = 0;
    public double HeadsetChancePercent { get; set; } = 90;
    public double FaceCoverChancePercent { get; set; } = 70;
    public double BackpackChancePercent { get; set; } = 75;
    public double SidearmChancePercent { get; set; } = 50;
    public double SecondarySmgInsteadOfPistolChancePercent { get; set; } = 0;

    public PmcGenerationCounts Generation { get; set; } = new();
    public Dictionary<string, PmcFactionLoadout> Factions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class PmcGenerationCounts
{
    public CountRange PrimaryMagazines { get; set; } = new() { Min = 3, Max = 4 };
    public CountRange SecondaryMagazines { get; set; } = new() { Min = 1, Max = 2 };
    public CountRange Grenades { get; set; } = new() { Min = 1, Max = 3 };
    public CountRange Medkits { get; set; } = new() { Min = 1, Max = 1 };
    public CountRange Tourniquets { get; set; } = new() { Min = 1, Max = 1 };
    public CountRange Bandages { get; set; } = new() { Min = 1, Max = 1 };
    public CountRange Splints { get; set; } = new() { Min = 0, Max = 1 };
    public CountRange Drugs { get; set; } = new() { Min = 0, Max = 1 };
    public CountRange Stims { get; set; } = new() { Min = 0, Max = 1 };
    public CountRange Drinks { get; set; } = new() { Min = 0, Max = 1 };
    public CountRange Food { get; set; } = new() { Min = 0, Max = 1 };
}

public sealed class CountRange
{
    public int Min { get; set; }
    public int Max { get; set; }
}

public sealed class PmcFactionLoadout
{
    public bool StrictFactionGear { get; set; }

    public List<string> PrimaryWeapons { get; set; } = [];
    public List<string> CqbPrimaryWeapons { get; set; } = [];
    public List<string> OpenPrimaryWeapons { get; set; } = [];
    public List<string> OptionalWttPrimaryWeapons { get; set; } = [];
    public List<string> SecondarySmgs { get; set; } = [];
    public List<string> Sidearms { get; set; } = [];
    public List<string> OptionalWttSidearms { get; set; } = [];

    public List<string> ArmoredRigs { get; set; } = [];
    public List<string> OptionalWttArmoredRigs { get; set; } = [];
    public List<string> ArmorVests { get; set; } = [];
    public List<string> OptionalWttArmorVests { get; set; } = [];
    public List<string> UnarmoredRigs { get; set; } = [];
    public List<string> OptionalWttUnarmoredRigs { get; set; } = [];

    public List<string> Helmets { get; set; } = [];
    public List<string> OptionalWttHelmets { get; set; } = [];
    public List<string> NonArmorHeadwear { get; set; } = [];

    public List<string> Headsets { get; set; } = [];
    public List<string> OptionalWttHeadsets { get; set; } = [];
    public List<string> FaceCovers { get; set; } = [];
    public List<string> Backpacks { get; set; } = [];
    public List<string> OptionalWttBackpacks { get; set; } = [];

    public List<string> ClothingBody { get; set; } = [];
    public List<string> ClothingFeet { get; set; } = [];
    public List<string> ClothingBodyBear { get; set; } = [];
    public List<string> ClothingFeetBear { get; set; } = [];
    public List<string> ClothingBodyUsec { get; set; } = [];
    public List<string> ClothingFeetUsec { get; set; } = [];

    /// <summary>
    /// Equal-weight fallback ammo pools by caliber. Prefer AmmoWeights for rarity-weighted ammo tiers.
    /// </summary>
    public Dictionary<string, List<string>> Ammo { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Weighted ammo pools by caliber (caliber -> { ammoTemplateId: relativeWeight }).
    /// Takes precedence over Ammo when populated for a caliber.
    /// </summary>
    public Dictionary<string, Dictionary<string, int>> AmmoWeights { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Grenades { get; set; } = [];
    public List<string> Medkits { get; set; } = [];
    public List<string> Tourniquets { get; set; } = [];
    public List<string> Bandages { get; set; } = [];
    public List<string> Splints { get; set; } = [];
    public List<string> Drugs { get; set; } = [];
    public List<string> Stims { get; set; } = [];
    public List<string> Drinks { get; set; } = [];
    public List<string> Food { get; set; } = [];
}

public sealed class PmcValidationSummary
{
    public int BaseItemsValidated { get; set; }
    public int MissingBaseItems { get; set; }
    public int WttItemsActivated { get; set; }
    public int WttItemsSkipped { get; set; }
    public List<string> Warnings { get; } = [];
}

public sealed class PmcRolledContext
{
    public required string ArchetypeKey { get; init; }
    public required string Faction { get; init; }
    public required PmcArchetypeProfile Profile { get; init; }
    public required PmcFactionLoadout Loadout { get; init; }
    public bool IsCqbMap { get; init; }
    public bool IsNightRaid { get; init; }
    public bool WantNvg { get; init; }
    public bool WantThermal { get; init; }
    public bool WantSuppressor { get; init; }
    public bool WantFlashlight { get; init; }
}
