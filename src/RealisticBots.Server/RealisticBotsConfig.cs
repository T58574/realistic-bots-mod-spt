namespace RealisticBots.Server;

public record RealisticBotsConfig
{
    public bool Enabled { get; set; } = true;
    public bool DebugLogging { get; set; } = false;

    /// <summary>
    /// When true, computes changes and logs summaries without mutating the bot database.
    /// </summary>
    public bool DryRun { get; set; } = false;

    /// <summary>
    /// When true, HP and Energy/Hydration are only capped downward (Math.Min),
    /// so bots weakened by other mods are never buffed back up.
    /// </summary>
    public bool CapOnly { get; set; } = true;

    public bool EnableHealthTweaks { get; set; } = true;

    /// <summary>
    /// When true and APBS (Acid's Progressive Bot System) is installed with normalizedHealthPool.enable = true,
    /// RealisticBots automatically defers bot HP pools to APBS instead of overwriting them.
    /// When APBS leaves normalizedHealthPool.enable = false (its default), RealisticBots HP scaling stays active.
    /// </summary>
    public bool AutoDeferHealthToApbs { get; set; } = true;

    public bool EnableEnergyHydrationTweaks { get; set; } = true;
    public bool EnableDifficultyTweaks { get; set; } = true;
    public bool EnableReloadSkillNormalization { get; set; } = true;

    /// <summary>
    /// Replaces SPT's hidden reserve ammo stacks inside bots' SecuredContainer (default vanilla is 20 stacks).
    /// Setting SecureContainerAmmoStackCount = 0 makes bots use only the real magazines and pocket ammo they spawned with.
    /// </summary>
    public bool EnableFiniteAmmo { get; set; } = true;
    public int SecureContainerAmmoStackCount { get; set; } = 0;

    /// <summary>
    /// When true, sets Patrol.DO_RANDOM_DROP_ITEM = false across managed roles so vanilla
    /// BotRandomPlanItemDropper stops randomly throwing items on the floor during peaceful patrols.
    /// </summary>
    public bool DisableRandomItemDrop { get; set; } = true;

    /// <summary>
    /// When true, sets Look.LookThroughGrass = false across all managed bot roles (Scavs, PMCs,
    /// Raiders, Rogues, Bosses) unless explicitly overridden with DisableLookThroughGrass = false.
    /// </summary>
    public bool DisableLookThroughGrassGlobally { get; set; } = true;

    public List<string> ExcludedRoles { get; set; } = [];
    public Dictionary<string, GroupConfig> Groups { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, RoleOverrideConfig> RoleOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public record GroupConfig
{
    public bool Enabled { get; set; } = true;
    public List<string> Roles { get; set; } = [];
    public BodyPartsConfig? BodyParts { get; set; }
    public RangeConfig? Energy { get; set; }
    public RangeConfig? Hydration { get; set; }
    public bool NormalizeReloadSkill { get; set; }
    public DifficultyLimitsConfig? Difficulty { get; set; }
}

public record RoleOverrideConfig
{
    public bool? Enabled { get; set; }
    public BodyPartsConfig? BodyParts { get; set; }
    public RangeConfig? Energy { get; set; }
    public RangeConfig? Hydration { get; set; }
    public bool? NormalizeReloadSkill { get; set; }
    public DifficultyLimitsConfig? Difficulty { get; set; }
}

public record BodyPartsConfig
{
    public double? Head { get; set; }
    public double? Chest { get; set; }
    public double? Stomach { get; set; }
    public double? LeftArm { get; set; }
    public double? RightArm { get; set; }
    public double? LeftLeg { get; set; }
    public double? RightLeg { get; set; }
}

public record RangeConfig
{
    public double Min { get; set; }
    public double Max { get; set; }
}

/// <summary>
/// Server-side baseline difficulty bounds applied to every difficulty tier of a bot role.
/// Note: client AI mods such as SAIN may override vision/reaction/hearing inside a raid.
/// </summary>
public record DifficultyLimitsConfig
{
    public float? MaxVisibleDistance { get; set; }
    public float? MaxVisibleAngle { get; set; }
    public float? MaxHearingSense { get; set; }
    public float? MinScatteringPerMeter { get; set; }
    public float? MinAccuracySpeed { get; set; }
    public float? MinFirstContactAddSec { get; set; }
    public float? MaxFarDistance { get; set; }
    public float? MaxMiddleDistance { get; set; }
    public float? MaxVisibleDistanceWithLight { get; set; }
    public bool? DisableLookThroughGrass { get; set; }
}
