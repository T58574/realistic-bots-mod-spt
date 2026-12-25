using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace RealisticBots.Client;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class RealisticBotsClientPlugin : BaseUnityPlugin
{
    public const string PluginGuid = "com.t58574.realisticbots.client";
    public const string PluginName = "RealisticBots.Client";
    public const string PluginVersion = "0.4.1";

    internal static ManualLogSource Log { get; private set; }
    internal static ConfigEntry<bool> EnablePlugin { get; private set; }
    internal static ConfigEntry<bool> DebugLogging { get; private set; }
    internal static ConfigEntry<bool> DisableKollontayAura { get; private set; }
    internal static ConfigEntry<bool> EnableSpawnEffects { get; private set; }
    internal static ConfigEntry<bool> EnableCombatMorale { get; private set; }
    internal static ConfigEntry<bool> EnableOutOfAmmoPanic { get; private set; }
    internal static ConfigEntry<bool> EnableFleeBehavior { get; private set; }
    internal static ConfigEntry<bool> EnableExpandedVoices { get; private set; }
    internal static ConfigEntry<bool> EnableFairHearing { get; private set; }

    internal static ConfigEntry<bool> EnableRetreatHeal { get; private set; }
    internal static ConfigEntry<bool> EnableAllyDeathMorale { get; private set; }
    internal static ConfigEntry<bool> EnableCorneredSurrender { get; private set; }
    internal static ConfigEntry<bool> EnablePostCombatScavenge { get; private set; }
    internal static ConfigEntry<bool> EnableGrenadeShock { get; private set; }
    internal static ConfigEntry<bool> EnablePushDryEnemy { get; private set; }
    internal static ConfigEntry<bool> EnableSeekCorpseWhenDry { get; private set; }

    internal static ConfigEntry<float> FleeDistanceMeters { get; private set; }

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
    internal static ConfigEntry<float> HearingPowerMultiplier { get; private set; }

    private void Awake()
    {
        Log = Logger;

        EnablePlugin = Config.Bind("General", "EnablePlugin", true, "Master toggle for RealisticBots client patches.");
        DebugLogging = Config.Bind("General", "DebugLogging", false, "Log applied bot effects, morale triggers, out-of-ammo panics, and blocked Kollontay aura calls.");

        DisableKollontayAura = Config.Bind(
            "Bosses",
            "DisableKollontayAura",
            true,
            "Disable Kollontay's forced weapon misfire / panic aura (ActiveHealthController.AddMisfireEffect).");

        EnableSpawnEffects = Config.Bind(
            "SpawnEffects",
            "EnableSpawnEffects",
            true,
            "Apply randomized realistic status effects to bots on activation.");

        ScavPainChance = Config.Bind("SpawnEffects - Scavs", "PainChance", 0.35f, new ConfigDescription("Chance (0..1) for scavs/marksmen to spawn with pain.", new AcceptableValueRange<float>(0f, 1f)));
        ScavContusionChance = Config.Bind("SpawnEffects - Scavs", "ContusionChance", 0.25f, new ConfigDescription("Chance (0..1) for scavs/marksmen to spawn with mild contusion.", new AcceptableValueRange<float>(0f, 1f)));
        ScavTremorChance = Config.Bind("SpawnEffects - Scavs", "TremorChance", 0.35f, new ConfigDescription("Chance (0..1) for scavs/marksmen/cursed scavs to spawn with hand tremor.", new AcceptableValueRange<float>(0f, 1f)));
        ScavArmFractureChance = Config.Bind("SpawnEffects - Scavs", "ArmFractureChance", 0.10f, new ConfigDescription("Chance (0..1) for scavs to spawn with a fractured arm (never legs).", new AcceptableValueRange<float>(0f, 1f)));
        ScavLightBleedChance = Config.Bind("SpawnEffects - Scavs", "LightBleedChance", 0.0f, new ConfigDescription("Chance (0..1) for scavs to spawn with light bleeding. Default 0 to prevent off-screen bleed deaths.", new AcceptableValueRange<float>(0f, 1f)));

        PmcPainkillerChance = Config.Bind("SpawnEffects - PMC", "PainkillerChance", 0.30f, new ConfigDescription("Chance (0..1) for AI PMCs to spawn on painkillers.", new AcceptableValueRange<float>(0f, 1f)));
        BossContusionChance = Config.Bind("SpawnEffects - Bosses", "ContusionChance", 0.30f, new ConfigDescription("Chance (0..1) for Killa/Tagilla/Shturman/Raiders/Rogues to spawn with mild contusion.", new AcceptableValueRange<float>(0f, 1f)));
        BossTremorChance = Config.Bind("SpawnEffects - Bosses", "TremorChance", 0.40f, new ConfigDescription("Chance (0..1) for Tagilla/Sanitar/Partisan/Raiders to spawn with hand tremor.", new AcceptableValueRange<float>(0f, 1f)));
        CultistContusionChance = Config.Bind("SpawnEffects - Cultists", "ContusionChance", 0.35f, new ConfigDescription("Chance (0..1) for cultists to spawn with mild contusion.", new AcceptableValueRange<float>(0f, 1f)));
        CultistTremorChance = Config.Bind("SpawnEffects - Cultists", "TremorChance", 0.40f, new ConfigDescription("Chance (0..1) for cultists to spawn with hand tremor.", new AcceptableValueRange<float>(0f, 1f)));
        CultistLightBleedChance = Config.Bind("SpawnEffects - Cultists", "LightBleedChance", 0.05f, new ConfigDescription("Chance (0..1) for cultists to spawn with light bleeding.", new AcceptableValueRange<float>(0f, 1f)));

        EnableCombatMorale = Config.Bind(
            "CombatMorale",
            "EnableCombatMorale",
            true,
            "Enable dynamic panic, tremor, and berserk triggers when bots take damage or reload under fire.");
        ScavHitPanicChance = Config.Bind("CombatMorale", "ScavHitPanicChance", 0.45f, new ConfigDescription("Chance (0..1) for scavs/Reshala to panic and flee/cover when hit.", new AcceptableValueRange<float>(0f, 1f)));
        ScavReloadTremorChance = Config.Bind("CombatMorale", "ScavReloadTremorChance", 0.35f, new ConfigDescription("Chance (0..1) for scavs/Reshala/raiders to get tremor when reloading.", new AcceptableValueRange<float>(0f, 1f)));
        BerserkOnHitChance = Config.Bind("CombatMorale", "BerserkOnHitChance", 0.30f, new ConfigDescription("Chance (0..1) for Tagilla/raiders (and 1/4 rate for scavs/PMCs) to trigger berserk when hit.", new AcceptableValueRange<float>(0f, 1f)));
        MoraleCooldownSeconds = Config.Bind("CombatMorale", "MoraleCooldownSeconds", 12f, new ConfigDescription("Per-bot cooldown between combat morale rolls.", new AcceptableValueRange<float>(2f, 60f)));

        EnableOutOfAmmoPanic = Config.Bind(
            "FiniteAmmo",
            "EnableOutOfAmmoPanic",
            true,
            "Preserve sidearm switching while ammo remains; when all firearms are empty, stop weapon cycling and flee (or melee-rush for Tagilla/Killa/Kolontay).");

        EnableFleeBehavior = Config.Bind(
            "Flee",
            "EnableFleeBehavior",
            true,
            "Actively sprint away on NavMesh when a bot panics from low HP, hits, or running completely out of ammo.");
        FleeDistanceMeters = Config.Bind("Flee", "FleeDistanceMeters", 24f, new ConfigDescription("Target distance (meters) bots try to flee away from threat.", new AcceptableValueRange<float>(10f, 50f)));

        EnableExpandedVoices = Config.Bind(
            "Voices",
            "EnableExpandedVoices",
            true,
            "Enable expanded contextual voice reactions (first contact, lost visual, wounded severity, reload, dry switch, flee, heal, loot, berserk, ambient mumble).");

        EnableRetreatHeal = Config.Bind("Scenarios", "EnableRetreatHeal", true, "Wounded tactical bots (<60% HP) retreat to cover and trigger FirstAid.");
        EnableAllyDeathMorale = Config.Bind("Scenarios", "EnableAllyDeathMorale", true, "Squadmates react to ally/boss deaths with panic/tremor or berserk.");
        EnableCorneredSurrender = Config.Bind("Scenarios", "EnableCorneredSurrender", true, "Cornered unarmed scavs stop aiming empty guns and cower.");
        EnablePostCombatScavenge = Config.Bind("Scenarios", "EnablePostCombatScavenge", false, "After combat ends, nudge bots toward nearby fresh corpses (default false to avoid fighting Looting Bots BigBrain layers).");
        EnableGrenadeShock = Config.Bind("Scenarios", "EnableGrenadeShock", true, "Explosive damage applies contusion, tremor, shout, and retreat.");
        EnablePushDryEnemy = Config.Bind("Scenarios", "EnablePushDryEnemy", true, "Nearby aggressive enemies rush when an enemy runs completely dry.");
        EnableSeekCorpseWhenDry = Config.Bind("Scenarios", "EnableSeekCorpseWhenDry", true, "Dry bots sprint to the nearest corpse to scavenge a weapon, then return to combat.");

        EnableFairHearing = Config.Bind(
            "FairHearing",
            "EnableFairHearing",
            true,
            "Scale incoming sound power in BotHearingSensor.IsSoundHeard so bots hear doors/footsteps through walls less aggressively.");
        HearingPowerMultiplier = Config.Bind("FairHearing", "HearingPowerMultiplier", 0.65f, new ConfigDescription("Multiplier (0.1..1.5) applied to bot sound detection power.", new AcceptableValueRange<float>(0.1f, 1.5f)));

        var harmony = new Harmony(PluginGuid);
        harmony.PatchAll();

        Log.LogInfo(
            $"{PluginName} {PluginVersion} loaded " +
            $"(KollontayAuraDisabled={DisableKollontayAura.Value}, SpawnEffects={EnableSpawnEffects.Value}, " +
            $"CombatMorale={EnableCombatMorale.Value}, OutOfAmmoPanic={EnableOutOfAmmoPanic.Value}, " +
            $"Flee={EnableFleeBehavior.Value}@{FleeDistanceMeters.Value:0}m, Voices={EnableExpandedVoices.Value}, " +
            $"FairHearing={EnableFairHearing.Value}x{HearingPowerMultiplier.Value:0.00}).");
    }
}
