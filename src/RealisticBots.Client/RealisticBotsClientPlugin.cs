using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using DrakiaXYZ.BigBrain.Brains;
using SPTushonka.Reflection.Patching;

namespace RealisticBots.Client;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency("com.sptushonka.core")]
[BepInDependency("xyz.drakia.bigbrain", BepInDependency.DependencyFlags.HardDependency)]
public sealed class RealisticBotsClientPlugin : BasePlugin
{
    public const string PluginGuid = "com.t58574.realistic-bots";
    public const string PluginName = "RealisticBots.Client";
    public const string PluginVersion = "2.4.1";
    public const int MoraleLayerPriority = 76;
    public const int TacticalRoamLayerPriority = 12;

    private static readonly List<string> RoamBrains =
    [
        "PMC",
        "PmcBear",
        "PmcUsec",
        "Assault",
        "ExUsec",
        "ArenaFighter"
    ];

    // Exact BaseBrain.ShortName() list verified against EFT 4.1.7.
    private static readonly List<string> SupportedBrains =
    [
        "Assault",
        "CursAssault",
        "Marksman",
        "PMC",
        "PmcBear",
        "PmcUsec",
        "ExUsec",
        "ArenaFighter",
        "BossBully",
        "FollowerBully",
        "BossKojaniy",
        "FollowerKojaniy",
        "BossGluhar",
        "FollowerGluharAssault",
        "FollowerGluharScout",
        "FollowerGluharProtect",
        "Killa",
        "KillaAgro",
        "Tagilla",
        "TagillaAgro",
        "TagillaFollower",
        "BossSanitar",
        "FollowerSanitar",
        "BossBoar",
        "BoarSniper",
        "BossKolontay",
        "FlKlnAslt",
        "KolonSec",
        "BossPartisan",
        "BossZryachiy",
        "Fl_Zraychiy",
        "Knight",
        "BigPipe",
        "BirdEye",
        "SectantWarrior",
        "SectantPriest",
        "Oni",
        "SctPredvst",
        "PrizrakSt",
        "Obdolbs"
    ];

    internal static new ManualLogSource Log { get; private set; }
    internal static ConfigEntry<bool> EnablePlugin { get; private set; }
    internal static ConfigEntry<bool> DebugLogging { get; private set; }
    internal static ConfigEntry<bool> AutoModCompatibility { get; private set; }
    internal static ConfigEntry<bool> DisableKollontayAura { get; private set; }
    internal static ConfigEntry<bool> EnableSpawnEffects { get; private set; }
    internal static ConfigEntry<bool> EnableCombatMorale { get; private set; }
    internal static ConfigEntry<bool> EnableOutOfAmmoPanic { get; private set; }
    internal static ConfigEntry<bool> EnableFleeBehavior { get; private set; }
    internal static ConfigEntry<bool> EnableExpandedVoices { get; private set; }
    internal static ConfigEntry<bool> EnableCombatChatterAndBanter { get; private set; }
    internal static ConfigEntry<float> VoiceChatterFrequency { get; private set; }
    internal static ConfigEntry<bool> EnableFairHearing { get; private set; }

    internal static ConfigEntry<bool> EnableRetreatHeal { get; private set; }
    internal static ConfigEntry<bool> EnableAllyDeathMorale { get; private set; }
    internal static ConfigEntry<bool> EnableCorneredSurrender { get; private set; }
    internal static ConfigEntry<bool> EnableGrenadeShock { get; private set; }
    internal static ConfigEntry<bool> EnableHelmetContusion { get; private set; }
    internal static ConfigEntry<bool> EnableSuppressionMorale { get; private set; }
    internal static ConfigEntry<bool> EnablePushDryEnemy { get; private set; }
    internal static ConfigEntry<bool> EnableSeekWeaponWhenDry { get; private set; }
    internal static ConfigEntry<bool> EnableExtractWhenDry { get; private set; }

    internal static ConfigEntry<bool> EnableSmartWeaponRotation { get; private set; }
    internal static ConfigEntry<bool> EnableCombatGearUpgrade { get; private set; }
    internal static ConfigEntry<bool> EnableDynamicGearPerception { get; private set; }
    internal static ConfigEntry<bool> EnableTacticalMagRepack { get; private set; }
    internal static ConfigEntry<bool> EnableCrippledSurvival { get; private set; }
    internal static ConfigEntry<bool> EnablePunishPlayerVulnerability { get; private set; }
    internal static ConfigEntry<bool> EnableSquadCoverFire { get; private set; }
    internal static ConfigEntry<bool> EnableTacticalRoam { get; private set; }
    internal static ConfigEntry<bool> EnableActiveTargetSwitching { get; private set; }
    internal static ConfigEntry<bool> EnableFriendlyFireGuard { get; private set; }
    internal static ConfigEntry<bool> EnableSmartTargetPriority { get; private set; }
    internal static ConfigEntry<bool> EnablePmcFactionHostility { get; private set; }
    internal static ConfigEntry<bool> EnableNightAndDarknessVision { get; private set; }
    internal static ConfigEntry<float> DarknessMinVisionMultiplier { get; private set; }
    internal static ConfigEntry<bool> EnableFoliageVisionPenalty { get; private set; }
    internal static ConfigEntry<float> FoliageVisionMultiplier { get; private set; }
    internal static ConfigEntry<bool> EnableFlashlightDazzle { get; private set; }
    internal static ConfigEntry<bool> EnableNvgFlashlightBlind { get; private set; }
    internal static ConfigEntry<bool> EnableAntiAdsEsp { get; private set; }
    internal static ConfigEntry<bool> EnableTurnSpeedLimit { get; private set; }
    internal static ConfigEntry<float> MaxCombatTurnSpeedDegPerSec { get; private set; }
    internal static ConfigEntry<float> FlankSnapAimDelaySec { get; private set; }
    internal static ConfigEntry<bool> EnableWearWeaponMalfunctions { get; private set; }
    internal static ConfigEntry<float> BotMalfunctionChanceMultiplier { get; private set; }
    internal static ConfigEntry<bool> EnableTacticalFlanking { get; private set; }
    internal static ConfigEntry<bool> EnableFlushGrenades { get; private set; }
    internal static ConfigEntry<bool> EnableBurstDiscipline { get; private set; }

    internal static ConfigEntry<float> FleeDistanceMeters { get; private set; }
    internal static ConfigEntry<float> ScavengeSearchRadiusMeters { get; private set; }
    internal static ConfigEntry<float> ScavPainChance { get; private set; }
    internal static ConfigEntry<float> ScavContusionChance { get; private set; }
    internal static ConfigEntry<float> ScavTremorChance { get; private set; }
    internal static ConfigEntry<float> ScavArmFractureChance { get; private set; }
    internal static ConfigEntry<float> ScavLightBleedChance { get; private set; }

    internal static ConfigEntry<float> PmcPainkillerChance { get; private set; }
    internal static ConfigEntry<float> BossContusionChance { get; private set; }
    internal static ConfigEntry<float> BossTremorChance { get; private set; }
    internal static ConfigEntry<float> CultistContusionChance { get; private set; }
    internal static ConfigEntry<float> CultistTremorChance { get; private set; }
    internal static ConfigEntry<float> CultistLightBleedChance { get; private set; }

    internal static ConfigEntry<float> ScavHitPanicChance { get; private set; }
    internal static ConfigEntry<float> ScavReloadTremorChance { get; private set; }
    internal static ConfigEntry<float> BerserkOnHitChance { get; private set; }
    internal static ConfigEntry<float> MoraleCooldownSeconds { get; private set; }

    internal static ConfigEntry<float> StepHearingMultiplier { get; private set; }
    internal static ConfigEntry<float> SilencedGunHearingMultiplier { get; private set; }
    internal static ConfigEntry<float> GunHearingMultiplier { get; private set; }
    internal static ConfigEntry<bool> EnableWallOcclusionHearing { get; private set; }
    internal static ConfigEntry<float> WallOcclusionMultiplier { get; private set; }

    internal static ConfigEntry<bool> EnableAiLimiter { get; private set; }
    internal static ConfigEntry<bool> AiLimiterWakeInScope { get; private set; }
    internal static ConfigEntry<bool> AiLimiterSleepBosses { get; private set; }
    internal static ConfigEntry<float> AiLimiterRaidStartDelaySec { get; private set; }
    internal static ConfigEntry<bool> AiLimiterProtectActiveFirefights { get; private set; }

    internal sealed class AiLimiterMapConfig
    {
        public ConfigEntry<bool> Enabled;
        public ConfigEntry<float> ScavDistance;
        public ConfigEntry<float> PmcDistance;
        public ConfigEntry<int> MinAliveBots;
        public ConfigEntry<int> MaxActiveBots;
    }

    internal static readonly Dictionary<string, AiLimiterMapConfig> AiLimiterMaps = new(StringComparer.OrdinalIgnoreCase);

    public override void Load()
    {
        Log = base.Log;

        EnablePlugin = Config.Bind("General", "EnablePlugin", true, "Master toggle for RealisticBots client patches.");
        DebugLogging = Config.Bind("General", "DebugLogging", false, "Log applied bot effects, BigBrain intents, scavenging, med survival, repacking, extraction, and voice lines.");
        AutoModCompatibility = Config.Bind("Compatibility", "AutoModCompatibility", true, "Automatically detect Fika (co-op), ORBIT, Questing Bots, and SAIN and defer overlapping features (roaming, corpse looting/repacking, extraction, hearing) to avoid feature overlap.");

        DisableKollontayAura = Config.Bind("Bosses", "DisableKollontayAura", true, "Disable Kollontay's forced weapon misfire / panic aura.");
        EnableSpawnEffects = Config.Bind("SpawnEffects", "EnableSpawnEffects", true, "Apply randomized realistic status effects to bots on activation.");

        ScavPainChance = Config.Bind("SpawnEffects - Scavs", "PainChance", 0.35f, new ConfigDescription("Chance (0..1) for scavs/marksmen to spawn with pain.", new AcceptableValueRange<float>(0f, 1f)));
        ScavContusionChance = Config.Bind("SpawnEffects - Scavs", "ContusionChance", 0.0f, new ConfigDescription("Chance (0..1) for scavs/marksmen to spawn with contusion (default 0: dynamic combat contusion instead).", new AcceptableValueRange<float>(0f, 1f)));
        ScavTremorChance = Config.Bind("SpawnEffects - Scavs", "TremorChance", 0.35f, new ConfigDescription("Chance (0..1) for scavs/marksmen/cursed scavs to spawn with hand tremor.", new AcceptableValueRange<float>(0f, 1f)));
        ScavArmFractureChance = Config.Bind("SpawnEffects - Scavs", "ArmFractureChance", 0.10f, new ConfigDescription("Chance (0..1) for scavs to spawn with a fractured arm (never legs).", new AcceptableValueRange<float>(0f, 1f)));
        ScavLightBleedChance = Config.Bind("SpawnEffects - Scavs", "LightBleedChance", 0.0f, new ConfigDescription("Chance (0..1) for scavs to spawn with light bleeding.", new AcceptableValueRange<float>(0f, 1f)));

        PmcPainkillerChance = Config.Bind("SpawnEffects - PMC", "PainkillerChance", 0.30f, new ConfigDescription("Chance (0..1) for AI PMCs to spawn on painkillers.", new AcceptableValueRange<float>(0f, 1f)));
        BossContusionChance = Config.Bind("SpawnEffects - Bosses", "ContusionChance", 0.0f, new ConfigDescription("Chance (0..1) for bosses/raiders to spawn with contusion (default 0: dynamic combat contusion instead).", new AcceptableValueRange<float>(0f, 1f)));
        BossTremorChance = Config.Bind("SpawnEffects - Bosses", "TremorChance", 0.35f, new ConfigDescription("Chance (0..1) for Tagilla/Sanitar/Partisan/Raiders to spawn with hand tremor.", new AcceptableValueRange<float>(0f, 1f)));
        CultistContusionChance = Config.Bind("SpawnEffects - Cultists", "ContusionChance", 0.0f, new ConfigDescription("Chance (0..1) for cultists to spawn with contusion (default 0).", new AcceptableValueRange<float>(0f, 1f)));
        CultistTremorChance = Config.Bind("SpawnEffects - Cultists", "TremorChance", 0.35f, new ConfigDescription("Chance (0..1) for cultists to spawn with hand tremor.", new AcceptableValueRange<float>(0f, 1f)));
        CultistLightBleedChance = Config.Bind("SpawnEffects - Cultists", "LightBleedChance", 0.05f, new ConfigDescription("Chance (0..1) for cultists to spawn with light bleeding.", new AcceptableValueRange<float>(0f, 1f)));

        EnableCombatMorale = Config.Bind("CombatMorale", "EnableCombatMorale", true, "Enable dynamic panic, tremor, suppression, and berserk triggers.");
        ScavHitPanicChance = Config.Bind("CombatMorale", "ScavHitPanicChance", 0.25f, new ConfigDescription("Chance (0..1) for wounded scavs/Reshala (<70% HP) to panic and flee when hit.", new AcceptableValueRange<float>(0f, 1f)));
        ScavReloadTremorChance = Config.Bind("CombatMorale", "ScavReloadTremorChance", 0.35f, new ConfigDescription("Chance (0..1) for scavs/Reshala/raiders to get tremor when reloading.", new AcceptableValueRange<float>(0f, 1f)));
        BerserkOnHitChance = Config.Bind("CombatMorale", "BerserkOnHitChance", 0.30f, new ConfigDescription("Chance (0..1) for Tagilla/raiders to trigger berserk when hit.", new AcceptableValueRange<float>(0f, 1f)));
        MoraleCooldownSeconds = Config.Bind("CombatMorale", "MoraleCooldownSeconds", 20f, new ConfigDescription("Per-bot cooldown between combat morale rolls.", new AcceptableValueRange<float>(2f, 60f)));

        EnableOutOfAmmoPanic = Config.Bind("FiniteAmmo", "EnableOutOfAmmoPanic", true, "Preserve sidearm switching while compatible ammo remains; when all firearms are dry, scavenge a loaded weapon, extract, flee, surrender, or melee-rush.");
        EnableFleeBehavior = Config.Bind("Flee", "EnableFleeBehavior", true, "Allow BigBrain morale layer to move bots to cover away from threats.");
        FleeDistanceMeters = Config.Bind("Flee", "FleeDistanceMeters", 20f, new ConfigDescription("Target distance (meters) bots retreat away from threat.", new AcceptableValueRange<float>(10f, 50f)));
        ScavengeSearchRadiusMeters = Config.Bind("FiniteAmmo", "ScavengeSearchRadiusMeters", 45f, new ConfigDescription("Max distance (meters) dry/wounded bots search for corpses or loose weapons/meds.", new AcceptableValueRange<float>(10f, 100f)));
        EnableExpandedVoices = Config.Bind("Voices", "EnableExpandedVoices", true, "Enable expanded contextual voice reactions (silences stealth cultists/Zryachiy and filters solo squad callouts).");
        EnableCombatChatterAndBanter = Config.Bind("Voices", "EnableCombatChatterAndBanter", true, "Enable organic patrol mumbling, ongoing combat chatter/taunts, kill/grenade callouts, and reactive replies to nearby player F1 or squad voices.");
        VoiceChatterFrequency = Config.Bind("Voices", "VoiceChatterFrequency", 1.0f, new ConfigDescription("Frequency multiplier for bot mumbling and combat chatter (higher = more frequent chatter, lower = quieter).", new AcceptableValueRange<float>(0.25f, 2.5f)));

        EnableRetreatHeal = Config.Bind("Scenarios", "EnableRetreatHeal", true, "Wounded tactical bots (<60% HP) retreat to cover via BigBrain, crouch, and heal safely (aborting if rushed).");
        EnableAllyDeathMorale = Config.Bind("Scenarios", "EnableAllyDeathMorale", true, "Squadmates react when a boss or ally is killed.");
        EnableCorneredSurrender = Config.Bind("Scenarios", "EnableCorneredSurrender", true, "Cornered unarmed coward bots crouch, drop aiming, and cower until threat leaves.");
        EnableGrenadeShock = Config.Bind("Scenarios", "EnableGrenadeShock", true, "Explosive damage applies contusion, tremor, shout, and retreat.");
        EnableHelmetContusion = Config.Bind("Scenarios", "EnableHelmetContusion", true, "Surviving a head/helmet armor hit applies brief contusion and tremor.");
        EnableSuppressionMorale = Config.Bind("Scenarios", "EnableSuppressionMorale", true, "Near-miss gunfire (SetUnderFire) triggers suppression tremor and cover shouts on scavs/Reshala/guards.");
        EnablePushDryEnemy = Config.Bind("Scenarios", "EnablePushDryEnemy", true, "Nearby aggressive enemies get Berserk and shout when an enemy runs completely dry.");
        EnableSeekWeaponWhenDry = Config.Bind("Scenarios", "EnableSeekWeaponWhenDry", true, "Dry bots search nearby corpses and loose weapons with ammo and equip them cleanly.");
        EnableExtractWhenDry = Config.Bind("Scenarios", "EnableExtractWhenDry", true, "Dry bots that cannot find a loaded weapon disengage permanently and route to an open extract.");

        EnableSmartWeaponRotation = Config.Bind("Survival", "EnableSmartWeaponRotation", true, "When scavenging a loaded weapon, PMCs stash dry primary guns in backpack if space permits (else drop them), equip the trophy into FirstPrimaryWeapon, and drop empty incompatible mags.");
        EnableCombatGearUpgrade = Config.Bind("Survival", "EnableCombatGearUpgrade", true, "When calm after combat, bots with ruined armor (<25% durability) or weak scav guns swap for intact armor or better loaded weapons on nearby corpses.");
        EnableDynamicGearPerception = Config.Bind("Survival", "EnableDynamicGearPerception", true, "Lowered face shields/narrow masks narrow vision FOV & range; deafening helmets muffle hearing; active headsets boost footstep hearing.");
        EnableTacticalMagRepack = Config.Bind("Survival", "EnableTacticalMagRepack", true, "Calm bots (>10s out of combat) crouch in cover and gradually pack loose compatible rounds into partial magazines.");
        EnableCrippledSurvival = Config.Bind("Survival", "EnableCrippledSurvival", true, "Bots with blacked legs, heavy bleeds, or <30% HP take painkillers/meds in cover, scavenge corpses for meds when empty, or extract when critically crippled without meds.");
        EnablePunishPlayerVulnerability = Config.Bind("Scenarios", "EnablePunishPlayerVulnerability", true, "Nearby aggressive bots that already know about the player push with Berserk + shout when they hear the player reload, heal, dry-click, or jam within ~18m.");
        EnableSquadCoverFire = Config.Bind("Scenarios", "EnableSquadCoverFire", true, "When a tactical squadmate retreats to heal or scavenge a weapon, the closest healthy ally holds the line and provides cover fire instead of fleeing.");
        EnableTacticalRoam = Config.Bind("Scenarios", "EnableTacticalRoam", true, "Idle PMCs and scavs leave spawn/bathrooms to patrol the map and investigate nearby gunfire instead of camping indefinitely.");
        EnableActiveTargetSwitching = Config.Bind("Scenarios", "EnableActiveTargetSwitching", true, "Bots break vanilla tunnel vision and snap to closer visible or audible flank/rear threats.");
        EnableFriendlyFireGuard = Config.Bind("Combat", "EnableFriendlyFireGuard", true, "Prevent squadmates and nearby friendly bots from shooting through each other (stops mid-burst and sidesteps to clear the firing lane).");
        EnableSmartTargetPriority = Config.Bind("Combat", "EnableSmartTargetPriority", true, "Bots immediately switch off passive observers to engage enemies actively shooting or hitting them.");
        EnablePmcFactionHostility = Config.Bind("Combat", "EnablePmcFactionHostility", true, "Guarantee opposing PMC factions (BEAR vs USEC) and PMCs vs Scavs always treat each other as hostile enemies.");

        EnableNightAndDarknessVision = Config.Bind("Perception", "EnableNightAndDarknessVision", true, "Reduce naked-eye bot vision in outdoor darkness and unlit indoor buildings (Interchange MEGA, dark rooms, bunkers) while preserving NVG, thermal optics, flashlights, and muzzle-flash/light giveaways.");
        DarknessMinVisionMultiplier = Config.Bind("Perception", "DarknessMinVisionMultiplier", 0.26f, new ConfigDescription("Minimum vision distance multiplier in pitch darkness without NVG/flashlight/thermal.", new AcceptableValueRange<float>(0.15f, 0.80f)));
        EnableFoliageVisionPenalty = Config.Bind("Perception", "EnableFoliageVisionPenalty", true, "Heavily reduce bot vision acquisition speed through dense bushes and foliage beyond CQB unless the target fires or the bot has a thermal optic.");
        FoliageVisionMultiplier = Config.Bind("Perception", "FoliageVisionMultiplier", 0.16f, new ConfigDescription("Vision gain speed multiplier when dense foliage/bushes obscure the target.", new AcceptableValueRange<float>(0.05f, 0.85f)));
        EnableFlashlightDazzle = Config.Bind("Perception", "EnableFlashlightDazzle", true, "Shining a bright visible weapon flashlight directly into a bot's face at close/mid range dazzles their vision and aim (thermal optics immune).");
        EnableNvgFlashlightBlind = Config.Bind("Perception", "EnableNvgFlashlightBlind", true, "Shining a visible flashlight directly into a bot wearing active Night Vision causes severe NVG whiteout blinding, brief fire block, contusion, and aim disruption.");
        EnableAntiAdsEsp = Config.Bind("Perception", "EnableAntiAdsEsp", true, "Disables Tarkov's ADS sixth-sense ESP so bots cannot detect a player aiming at them from behind or while unseen.");

        EnableTurnSpeedLimit = Config.Bind("Combat", "EnableTurnSpeedLimit", true, "Limits superhuman bot turn speeds, blocks mid-spin sideways shots (>32 deg), and adds brief shoulder-settle aim delay after sudden large-angle flank snaps (>100 deg). Automatically deferred to SAIN when AutoModCompatibility is enabled.");
        MaxCombatTurnSpeedDegPerSec = Config.Bind("Combat", "MaxCombatTurnSpeedDegPerSec", 255f, new ConfigDescription("Baseline maximum bot turn speed in degrees per second (scaled by role tier).", new AcceptableValueRange<float>(90f, 320f)));
        FlankSnapAimDelaySec = Config.Bind("Combat", "FlankSnapAimDelaySec", 0.18f, new ConfigDescription("Aim-settle pause (seconds) after a bot whips >100 degrees toward a sudden flanker.", new AcceptableValueRange<float>(0.05f, 1.00f)));
        EnableWearWeaponMalfunctions = Config.Bind("Combat", "EnableWearWeaponMalfunctions", true, "Makes low weapon durability (<93%) and overheating trigger realistic weapon jams on AI bots (never alters human player malfunction rates).");
        BotMalfunctionChanceMultiplier = Config.Bind("Combat", "BotMalfunctionChanceMultiplier", 1.0f, new ConfigDescription("Multiplier for AI bot wear-based weapon malfunction odds.", new AcceptableValueRange<float>(0.25f, 3.0f)));
        EnableTacticalFlanking = Config.Bind("Combat", "EnableTacticalFlanking", true, "PMCs, raiders, rogues, and guards flank around cover during standoffs and split into squad crossfire angles instead of sitting still or charging head-on.");
        EnableFlushGrenades = Config.Bind("Combat", "EnableFlushGrenades", true, "Tactical bots throw flush-out grenades at enemies hiding behind cover (8-28m, ally-safe) and push on the explosion.");
        EnableBurstDiscipline = Config.Bind("Combat", "EnableBurstDiscipline", false, "Optional long-range (>28m) burst throttling on automatic rifles (disabled by default; full-auto is enforced in CQB <=28m).");

        EnableFairHearing = Config.Bind("FairHearing", "EnableFairHearing", true, "Scale sound detection power by sound type (steps vs silenced vs gun) with optional wall occlusion and dynamic headgear modifiers.");
        StepHearingMultiplier = Config.Bind("FairHearing", "StepHearingMultiplier", 0.78f, new ConfigDescription("Multiplier applied to footstep/door/movement sounds.", new AcceptableValueRange<float>(0.1f, 1.5f)));
        SilencedGunHearingMultiplier = Config.Bind("FairHearing", "SilencedGunHearingMultiplier", 0.85f, new ConfigDescription("Multiplier applied to suppressed gunshots.", new AcceptableValueRange<float>(0.1f, 1.5f)));
        GunHearingMultiplier = Config.Bind("FairHearing", "GunHearingMultiplier", 0.95f, new ConfigDescription("Multiplier applied to unsuppressed gunshots.", new AcceptableValueRange<float>(0.1f, 1.5f)));
        EnableWallOcclusionHearing = Config.Bind("FairHearing", "EnableWallOcclusionHearing", true, "Attenuate bot hearing when solid terrain/walls block line of sight to the sound source.");
        WallOcclusionMultiplier = Config.Bind("FairHearing", "WallOcclusionMultiplier", 0.72f, new ConfigDescription("Additional multiplier applied when a wall blocks direct line of sight to the sound.", new AcceptableValueRange<float>(0.2f, 1.0f)));

        EnableAiLimiter = Config.Bind("Performance - AI Limiter", "EnableAiLimiter", true, "Master switch: put distant bots to sleep (disables GameObject + AICore agent) to reclaim native Unity CPU (~15-35+ FPS). Automatically deferred if Fika or an external AI Limiter is installed.");
        AiLimiterWakeInScope = Config.Bind("Performance - AI Limiter", "WakeInScope", true, "Immediately wake sleeping bots near your aim direction when looking through a magnified optic (up to 450m).");
        AiLimiterSleepBosses = Config.Bind("Performance - AI Limiter", "SleepBosses", false, "Allow putting distant bosses and guards to sleep at PMC distance (default false so map bosses stay active).");
        AiLimiterRaidStartDelaySec = Config.Bind("Performance - AI Limiter", "RaidStartDelaySeconds", 45f, new ConfigDescription("Seconds after raid start before sleeping any bots so the initial wave spawns and spreads out cleanly.", new AcceptableValueRange<float>(0f, 180f)));
        AiLimiterProtectActiveFirefights = Config.Bind("Performance - AI Limiter", "ProtectActiveFirefights", true, "Keep distant bots awake while they are actively fighting another bot (<55m, recent visual/gunfire within 18s) so distant firefights stay real and audible.");

        BindAiLimiterMapConfig("Customs", enabled: true, scavDist: 175f, pmcDist: 275f, minAlive: 16, maxActive: 0);
        BindAiLimiterMapConfig("Factory", enabled: false, scavDist: 120f, pmcDist: 180f, minAlive: 16, maxActive: 0);
        BindAiLimiterMapConfig("GroundZero", enabled: true, scavDist: 175f, pmcDist: 275f, minAlive: 16, maxActive: 0);
        BindAiLimiterMapConfig("Interchange", enabled: true, scavDist: 175f, pmcDist: 275f, minAlive: 16, maxActive: 0);
        BindAiLimiterMapConfig("Labs", enabled: false, scavDist: 120f, pmcDist: 180f, minAlive: 16, maxActive: 0);
        BindAiLimiterMapConfig("Labyrinth", enabled: false, scavDist: 120f, pmcDist: 180f, minAlive: 16, maxActive: 0);
        BindAiLimiterMapConfig("Lighthouse", enabled: true, scavDist: 225f, pmcDist: 340f, minAlive: 14, maxActive: 0);
        BindAiLimiterMapConfig("Reserve", enabled: true, scavDist: 175f, pmcDist: 275f, minAlive: 16, maxActive: 0);
        BindAiLimiterMapConfig("Shoreline", enabled: true, scavDist: 225f, pmcDist: 340f, minAlive: 14, maxActive: 0);
        BindAiLimiterMapConfig("Streets", enabled: true, scavDist: 160f, pmcDist: 250f, minAlive: 12, maxActive: 0);
        BindAiLimiterMapConfig("Woods", enabled: true, scavDist: 225f, pmcDist: 340f, minAlive: 14, maxActive: 0);
        BindAiLimiterMapConfig("OtherMaps", enabled: true, scavDist: 200f, pmcDist: 300f, minAlive: 16, maxActive: 0);

        BotAiLimiter.RegisterHost(this);

        BrainManager.AddCustomLayer(typeof(RealisticBotsMoraleLayer), SupportedBrains, MoraleLayerPriority);
        BrainManager.AddCustomLayer(typeof(RealisticBotsTacticalRoamLayer), RoamBrains, TacticalRoamLayerPriority);

        EnablePatch(new BotRaidResetPatch());
        EnablePatch(new BotAiLimiterBeforeDeathPatch());
        EnablePatch(new BotAiLimiterRaidEndPatch());
        EnablePatch(new DisableKollontayMisfirePatch());
        EnablePatch(new LookSensorSafetyPatch());
        EnablePatch(new BotGearVisionPatch());
        EnablePatch(new BotFoliageAndDarknessEnemyPatch());
        EnablePatch(new BotAntiAdsEspDoCheckPatch());
        EnablePatch(new BotAntiAdsEspPeriodPatch());
        EnablePatch(new BotSteeringActivatePatch());
        EnablePatch(new BotSteeringRotateSpeedPatch());
        EnablePatch(new BotFlankSnapShootPatch());
        EnablePatch(new BotBurstDisciplinePatch());
        EnablePatch(new BotWearMalfunctionChancePatch());
        EnablePatch(new BotMalfunctionValidatedPatch());
        EnablePatch(new BotFairHearingPatch());
        EnablePatch(new BotFriendlyFireShootPatch());
        EnablePatch(new BotFriendlyFireBurstGuardPatch());
        EnablePatch(new BotCalcGoalPriorityPatch());
        EnablePatch(new BotPmcFactionHostilityPatch());
        EnablePatch(new BotMoralePatch());
        EnablePatch(new BotSuppressionPatch());
        EnablePatch(new BotSquadMoralePatch());
        EnablePatch(new BotVoiceConversationPatch());
        EnablePatch(new BotKillVoicePatch());
        EnablePatch(new BotGrenadeThrowVoicePatch());
        EnablePatch(new BotNoAmmoSelectorPatch());
        EnablePatch(new BotPreventDrySlotSwitchPatch());
        EnablePatch(new BotOutOfAmmoPatch());
        EnablePatch(new BotReloadStressPatch());
        EnablePatch(new BotTickPatch());
        EnablePatch(new PlayerReloadMagPushPatch());
        EnablePatch(new PlayerQuickReloadPushPatch());
        EnablePatch(new PlayerReloadAmmoPushPatch());
        EnablePatch(new PlayerDryShotPushPatch());
        EnablePatch(new PlayerMedsPushPatch());

        ModCompatibility.RefreshDetection(isRaidStart: false);

        Log.LogInfo(
            $"{PluginName} {PluginVersion} (SPT 5.0 / IL2CPP) loaded with BigBrain layers '{RealisticBotsMoraleLayer.LayerName}' " +
            $"(priority {MoraleLayerPriority}, {SupportedBrains.Count} brains) and '{RealisticBotsTacticalRoamLayer.LayerName}' " +
            $"(priority {TacticalRoamLayerPriority}, {RoamBrains.Count} brains).");
    }

    private void BindAiLimiterMapConfig(string mapKey, bool enabled, float scavDist, float pmcDist, int minAlive, int maxActive)
    {
        const string section = "Performance - AI Limiter (Per-Map)";
        AiLimiterMaps[mapKey] = new AiLimiterMapConfig
        {
            Enabled = Config.Bind(section, $"{mapKey} - 1. Enabled", enabled,
                $"Enable AI Limiter on {mapKey}. Toggle off to keep all bots awake on this map."),
            ScavDistance = Config.Bind(section, $"{mapKey} - 2. Scav Distance (m)", scavDist,
                new ConfigDescription($"Sleep Scavs beyond this distance in meters on {mapKey} (0 = never sleep Scavs by distance).", new AcceptableValueRange<float>(0f, 600f))),
            PmcDistance = Config.Bind(section, $"{mapKey} - 3. PMC/Sniper Distance (m)", pmcDist,
                new ConfigDescription($"Sleep PMCs, Snipers, and Rogues beyond this distance in meters on {mapKey} (0 = never sleep PMCs by distance).", new AcceptableValueRange<float>(0f, 800f))),
            MinAliveBots = Config.Bind(section, $"{mapKey} - 4. Pause Below Alive Bots", minAlive,
                new ConfigDescription($"Pause AI Limiter and wake all bots on {mapKey} when total alive bots drop below this count (0 = always limit; uses 3-bot hysteresis).", new AcceptableValueRange<int>(0, 40))),
            MaxActiveBots = Config.Bind(section, $"{mapKey} - 5. Max Active Bots Cap", maxActive,
                new ConfigDescription($"Optional hard cap on simultaneously active bots beyond 100m on {mapKey} (0 = distance-only; sleeps farthest Scavs first).", new AcceptableValueRange<int>(0, 40)))
        };
    }

    private static void EnablePatch(ModulePatch patch)
    {
        try
        {
            patch.Enable();
        }
        catch (Exception ex)
        {
            Log.LogError($"Failed to enable patch {patch.GetType().Name}: {ex.Message}");
        }
    }
}
