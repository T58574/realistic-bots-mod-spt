namespace RealisticBots.Server;

/// <summary>
/// Data-driven boss loadout overhaul configuration (boss_archetypes.json).
/// Supports multiple weighted archetypes per boss role (e.g., bosstagilla / bosstagillaagro)
/// with custom weapons, armor/rigs, head/face pools, forced equipment mods (e.g., helmet visors),
/// weighted ammo pools, magazine counts, and guaranteed tactical meds/stims/grenades.
/// </summary>
public sealed class BossArchetypesConfig
{
    public bool Enabled { get; set; } = true;
    public bool AutoDisableWithApbs { get; set; } = true;
    public bool AutoDisableWithGravity { get; set; } = true;
    public BossSpawnChanceOverrideConfig BossSpawnChanceOverride { get; set; } = new();
    public Dictionary<string, BossRoleConfig> Bosses { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Optional map boss spawn chance override (e.g. force 100% boss spawns across maps).
/// Only touches genuine map bosses (never PMCs, raiders, rogues, regular scavs, or event zombies).
/// </summary>
public sealed class BossSpawnChanceOverrideConfig
{
    public bool Enabled { get; set; } = false;
    public double DefaultChancePercent { get; set; } = 100;
    public bool IncludeGoonsAndPartisan { get; set; } = true;
    public bool IncludeCultists { get; set; } = false;
    public bool IncludeZeroChanceSpawns { get; set; } = false;
    public Dictionary<string, double> PerBossChancePercent { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class BossRoleConfig
{
    public bool Enabled { get; set; } = true;
    public List<string> AliasRoles { get; set; } = [];
    public string? Scabbard { get; set; }
    public Dictionary<string, Dictionary<string, int>> AmmoWeights { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<string, List<string>>> ForcedEquipmentMods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, BossArchetypeSpec> Archetypes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class BossArchetypeSpec
{
    public string DisplayName { get; set; } = string.Empty;
    public int Weight { get; set; } = 10;
    public bool IsCqb { get; set; } = true;
    public int SuppressorChancePercent { get; set; } = 15;
    public int OpticChancePercent { get; set; } = 75;
    public int FlashlightChancePercent { get; set; } = 85;
    public int SidearmChancePercent { get; set; } = 50;

    public List<string> Headwear { get; set; } = [];
    public int HeadwearChancePercent { get; set; } = 100;
    public List<string> FaceCover { get; set; } = [];
    public int FaceCoverChancePercent { get; set; } = 100;
    public List<string> Earpiece { get; set; } = [];
    public int EarpieceChancePercent { get; set; } = 0;

    /// <summary>
    /// Full body armor vests paired with TacticalVest chest rigs.
    /// Leave empty when using ArmoredRigs exclusively.
    /// </summary>
    public List<string> ArmorVests { get; set; } = [];
    public List<string> TacticalVests { get; set; } = [];

    /// <summary>
    /// Armored plate-carrier rigs (used when ArmorVests is empty, so ArmorVestChance is set to 0).
    /// </summary>
    public List<string> ArmoredRigs { get; set; } = [];

    public List<string> PrimaryWeapons { get; set; } = [];
    public List<string> Sidearms { get; set; } = [];
    public List<string> Grenades { get; set; } = [];
    public List<string> Medkits { get; set; } = [];
    public List<string> Tourniquets { get; set; } = [];
    public List<string> Stims { get; set; } = [];

    public CountRange PrimaryMagazines { get; set; } = new() { Min = 5, Max = 7 };
    public CountRange GrenadeCount { get; set; } = new() { Min = 2, Max = 4 };
    public CountRange StimCount { get; set; } = new() { Min = 2, Max = 3 };
}
