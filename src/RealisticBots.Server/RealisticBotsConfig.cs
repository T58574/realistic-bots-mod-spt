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
    /// Caps elite 5000-5100 bot RPG skills (RecoilControl, CovertMovement, BotSound, MagDrills,
    /// FirstAid, Endurance, Strength, etc.) so bosses, rogues, and cultists do not have zero recoil,
    /// silent sprinting, or radar hearing.
    /// </summary>
    public bool EnableSkillNormalization { get; set; } = true;
    public Dictionary<string, double> SkillCaps { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Patches global database/bots/core.json realism parameters (e.g., VERTICAL_DIST_TO_IGNORE_SOUND
    /// 116m -> 14m so bots stop hearing footsteps across 30 floors of concrete).
    /// </summary>
    public bool EnableCoreBotTweaks { get; set; } = true;
    public CoreBotTweaksConfig CoreTweaks { get; set; } = new();

    /// <summary>
    /// Fixes vanilla SPT 5.0 bot.json equipment/durability quirks: prevents bots from wearing lowered
    /// NVGs during daytime (vanilla defaults to 82-100%), enables night lights &amp; tactical lasers, and
    /// gives pristine 100%-durability SPT 5.0 event/faction bots realistic wear ranges.
    /// </summary>
    public bool EnableBotEquipmentFixes { get; set; } = true;
    public BotEquipmentFixesConfig EquipmentFixes { get; set; } = new();

    /// <summary>
    /// Differentiates SPT 5.0's identical easy/normal/hard/impossible PMC difficulty tiers so PMCs
    /// exhibit natural skill variance from stranded novices to seasoned operators.
    /// </summary>
    public bool EnablePmcDifficultyTierSpread { get; set; } = true;

    /// <summary>
    /// Disables SPT's 5% random magical weapon enhancement buff on spawned AI PMCs.
    /// </summary>
    public bool DisablePmcWeaponEnhancements { get; set; } = true;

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

public record CoreBotTweaksConfig
{
    public double? MaxVerticalDistToIgnoreSound { get; set; } = 14.0;
    public double? MinMovingAimCoef { get; set; } = 0.45;
}

public record BotEquipmentFixesConfig
{
    public double? MaxNvgDayActiveChancePercent { get; set; } = 0.0;
    public double? TacticalLaserActiveChancePercent { get; set; } = 35.0;
    public double? NightLightActiveChancePercent { get; set; } = 75.0;
    public bool NormalizePristineDurability { get; set; } = true;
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
    public double? MaxGainSightCoef { get; set; }
    public float? MinScatteringPerMeter { get; set; }
    public float? MinAccuracySpeed { get; set; }
    public float? MinWaitInCoverBetweenShotsSec { get; set; }
    public float? MinFirstContactAddSec { get; set; }
    public float? MinCoefIfMove { get; set; }
    public float? MinTimeCoefIfMove { get; set; }
    public float? MinMaxAimingUpgradeByTime { get; set; }
    public float? MaxDamageToDiscardAim { get; set; }
    public float? MinTimeDiscardAimSec { get; set; }
    public float? MinBaseHitAffectionDelaySec { get; set; }
    public float? MinBaseHitAffectionMinAng { get; set; }
    public float? MinBaseHitAffectionMaxAng { get; set; }
    public float? MinNextShotMissChance100 { get; set; }
    public float? MaxHearingCloseDist { get; set; }
    public float? MaxHearingFarDist { get; set; }
    public float? MinDeltaGrenadeStartTime { get; set; }
    public float? MaxAttackLayChance { get; set; }
    public float? MaxLayChanceDanger { get; set; }
    public float? MaxBaseRotateSpeed { get; set; }
    public bool? DisableEternityStamina { get; set; }
    public bool? EnableMissOnMoveAndSprint { get; set; }
    public float? MaxFarDistance { get; set; }
    public float? MaxMiddleDistance { get; set; }
    public float? MaxVisibleDistanceWithLight { get; set; }
    public bool? DisableLookThroughGrass { get; set; }
}
