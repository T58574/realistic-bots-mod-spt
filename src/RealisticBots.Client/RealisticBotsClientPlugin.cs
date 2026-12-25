using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using DrakiaXYZ.BigBrain.Brains;
using HarmonyLib;

namespace RealisticBots.Client;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency("xyz.drakia.bigbrain", BepInDependency.DependencyFlags.HardDependency)]
public sealed class RealisticBotsClientPlugin : BaseUnityPlugin
{
    public const string PluginGuid = "com.t58574.realisticbots.client";
    public const string PluginName = "RealisticBots.Client";
    public const string PluginVersion = "0.5.0";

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
        "FollowerGluharSecurity",
        "Killa",
        "KillaAgro",
        "Tagilla",
        "TagillaAgro",
        "BossSanitar",
        "FollowerSanitar",
        "BossBoar",
        "BoarSniper",
        "BossKolontay",
        "FlKlnAslt",
        "KolonSec",
        "BossPartisan",
        "Knight",
        "BigPipe",
        "BirdEye",
        "SectantWarrior",
        "SectantPriest",
        "Oni"
    ];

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
        DebugLogging = Config.Bind("General", "DebugLogging", false, "Log applied bot effects, BigBrain intents, voice lines, and blocked Kollontay aura calls.");

        DisableKollontayAura = Config.Bind("Bosses", "DisableKollontayAura", true, "Disable Kollontay's forced weapon misfire / panic aura.");
        EnableSpawnEffects = Config.Bind("SpawnEffects", "EnableSpawnEffects", true, "Apply randomized realistic status effects to bots on activation.");

        ScavPainChance = Config.Bind("SpawnEffects - Scavs", "PainChance", 0.35f, new ConfigDescription("Chance (0..1) for scavs/marksmen to spawn with pain.", new AcceptableValueRange<float>(0f, 1f)));
        ScavContusionChance = Config.Bind("SpawnEffects - Scavs", "ContusionChance", 0.25f, new ConfigDescription("Chance (0..1) for scavs/marksmen to spawn with mild contusion.", new AcceptableValueRange<float>(0f, 1f)));
        ScavTremorChance = Config.Bind("SpawnEffects - Scavs", "TremorChance", 0.35f, new ConfigDescription("Chance (0..1) for scavs/marksmen/cursed scavs to spawn with hand tremor.", new AcceptableValueRange<float>(0f, 1f)));
        ScavArmFractureChance = Config.Bind("SpawnEffects - Scavs", "ArmFractureChance", 0.10f, new ConfigDescription("Chance (0..1) for scavs to spawn with a fractured arm (never legs).", new AcceptableValueRange<float>(0f, 1f)));
        ScavLightBleedChance = Config.Bind("SpawnEffects - Scavs", "LightBleedChance", 0.0f, new ConfigDescription("Chance (0..1) for scavs to spawn with light bleeding.", new AcceptableValueRange<float>(0f, 1f)));

        PmcPainkillerChance = Config.Bind("SpawnEffects - PMC", "PainkillerChance", 0.30f, new ConfigDescription("Chance (0..1) for AI PMCs to spawn on painkillers.", new AcceptableValueRange<float>(0f, 1f)));
        BossContusionChance = Config.Bind("SpawnEffects - Bosses", "ContusionChance", 0.30f, new ConfigDescription("Chance (0..1) for Killa/Tagilla/Shturman/Raiders/Rogues to spawn with mild contusion.", new AcceptableValueRange<float>(0f, 1f)));
        BossTremorChance = Config.Bind("SpawnEffects - Bosses", "TremorChance", 0.40f, new ConfigDescription("Chance (0..1) for Tagilla/Sanitar/Partisan/Raiders to spawn with hand tremor.", new AcceptableValueRange<float>(0f, 1f)));
        CultistContusionChance = Config.Bind("SpawnEffects - Cultists", "ContusionChance", 0.35f, new ConfigDescription("Chance (0..1) for cultists to spawn with mild contusion.", new AcceptableValueRange<float>(0f, 1f)));
        CultistTremorChance = Config.Bind("SpawnEffects - Cultists", "TremorChance", 0.40f, new ConfigDescription("Chance (0..1) for cultists to spawn with hand tremor.", new AcceptableValueRange<float>(0f, 1f)));
        CultistLightBleedChance = Config.Bind("SpawnEffects - Cultists", "LightBleedChance", 0.05f, new ConfigDescription("Chance (0..1) for cultists to spawn with light bleeding.", new AcceptableValueRange<float>(0f, 1f)));

        EnableCombatMorale = Config.Bind("CombatMorale", "EnableCombatMorale", true, "Enable dynamic panic, tremor, and berserk triggers.");
        ScavHitPanicChance = Config.Bind("CombatMorale", "ScavHitPanicChance", 0.45f, new ConfigDescription("Chance (0..1) for scavs/Reshala to panic and flee when hit.", new AcceptableValueRange<float>(0f, 1f)));
        ScavReloadTremorChance = Config.Bind("CombatMorale", "ScavReloadTremorChance", 0.35f, new ConfigDescription("Chance (0..1) for scavs/Reshala/raiders to get tremor when reloading.", new AcceptableValueRange<float>(0f, 1f)));
        BerserkOnHitChance = Config.Bind("CombatMorale", "BerserkOnHitChance", 0.30f, new ConfigDescription("Chance (0..1) for Tagilla/raiders to trigger berserk when hit.", new AcceptableValueRange<float>(0f, 1f)));
        MoraleCooldownSeconds = Config.Bind("CombatMorale", "MoraleCooldownSeconds", 12f, new ConfigDescription("Per-bot cooldown between combat morale rolls.", new AcceptableValueRange<float>(2f, 60f)));

        EnableOutOfAmmoPanic = Config.Bind("FiniteAmmo", "EnableOutOfAmmoPanic", true, "Preserve sidearm switching while ammo remains; when all firearms are empty, run BigBrain morale intent (seek corpse/flee/surrender/melee-rush).");
        EnableFleeBehavior = Config.Bind("Flee", "EnableFleeBehavior", true, "Allow BigBrain morale layer to sprint bots away from threats.");
        FleeDistanceMeters = Config.Bind("Flee", "FleeDistanceMeters", 24f, new ConfigDescription("Target distance (meters) bots flee away from threat.", new AcceptableValueRange<float>(10f, 50f)));
        EnableExpandedVoices = Config.Bind("Voices", "EnableExpandedVoices", true, "Enable expanded contextual voice reactions.");

        EnableRetreatHeal = Config.Bind("Scenarios", "EnableRetreatHeal", true, "Wounded tactical bots (<60% HP) retreat via BigBrain and use FirstAid.");
        EnableAllyDeathMorale = Config.Bind("Scenarios", "EnableAllyDeathMorale", true, "Squadmates react to ally/boss deaths with panic/tremor or berserk.");
        EnableCorneredSurrender = Config.Bind("Scenarios", "EnableCorneredSurrender", true, "Cornered unarmed scavs stop aiming empty guns and cower.");
        EnableGrenadeShock = Config.Bind("Scenarios", "EnableGrenadeShock", true, "Explosive damage applies contusion, tremor, shout, and retreat.");
        EnablePushDryEnemy = Config.Bind("Scenarios", "EnablePushDryEnemy", true, "Nearby aggressive enemies get Berserk and shout when an enemy runs completely dry.");
        EnableSeekCorpseWhenDry = Config.Bind("Scenarios", "EnableSeekCorpseWhenDry", true, "Dry bots sprint to the nearest corpse via BigBrain to let Looting Bots rearm them.");

        EnableFairHearing = Config.Bind("FairHearing", "EnableFairHearing", true, "Scale incoming sound power in BotHearingSensor.IsSoundHeard.");
        HearingPowerMultiplier = Config.Bind("FairHearing", "HearingPowerMultiplier", 0.65f, new ConfigDescription("Multiplier (0.1..1.5) applied to bot sound detection power.", new AcceptableValueRange<float>(0.1f, 1.5f)));

        BrainManager.AddCustomLayer(typeof(RealisticBotsMoraleLayer), SupportedBrains, 88);

        var harmony = new Harmony(PluginGuid);
        harmony.PatchAll();

        Log.LogInfo(
            $"{PluginName} {PluginVersion} loaded with BigBrain layer '{RealisticBotsMoraleLayer.LayerName}' " +
            $"(priority 88, {SupportedBrains.Count} brains).");
    }
}
