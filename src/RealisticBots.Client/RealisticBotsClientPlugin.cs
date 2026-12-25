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
    public const string PluginVersion = "0.1.0";

    internal static ManualLogSource Log { get; private set; }
    internal static ConfigEntry<bool> EnablePlugin { get; private set; }
    internal static ConfigEntry<bool> DebugLogging { get; private set; }
    internal static ConfigEntry<bool> DisableKollontayAura { get; private set; }
    internal static ConfigEntry<bool> EnableSpawnEffects { get; private set; }

    internal static ConfigEntry<float> ScavPainChance { get; private set; }
    internal static ConfigEntry<float> ScavContusionChance { get; private set; }
    internal static ConfigEntry<float> ScavArmFractureChance { get; private set; }
    internal static ConfigEntry<float> ScavLightBleedChance { get; private set; }

    internal static ConfigEntry<float> PmcPainkillerChance { get; private set; }
    internal static ConfigEntry<float> BossContusionChance { get; private set; }
    internal static ConfigEntry<float> CultistContusionChance { get; private set; }
    internal static ConfigEntry<float> CultistLightBleedChance { get; private set; }

    private void Awake()
    {
        Log = Logger;

        EnablePlugin = Config.Bind("General", "EnablePlugin", true, "Master toggle for RealisticBots client patches.");
        DebugLogging = Config.Bind("General", "DebugLogging", false, "Log applied bot effects and blocked Kollontay aura calls.");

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
        ScavArmFractureChance = Config.Bind("SpawnEffects - Scavs", "ArmFractureChance", 0.10f, new ConfigDescription("Chance (0..1) for scavs to spawn with a fractured arm (never legs).", new AcceptableValueRange<float>(0f, 1f)));
        ScavLightBleedChance = Config.Bind("SpawnEffects - Scavs", "LightBleedChance", 0.0f, new ConfigDescription("Chance (0..1) for scavs to spawn with light bleeding. Default 0 to prevent off-screen bleed deaths.", new AcceptableValueRange<float>(0f, 1f)));

        PmcPainkillerChance = Config.Bind("SpawnEffects - PMC", "PainkillerChance", 0.30f, new ConfigDescription("Chance (0..1) for AI PMCs to spawn on painkillers.", new AcceptableValueRange<float>(0f, 1f)));
        BossContusionChance = Config.Bind("SpawnEffects - Bosses", "ContusionChance", 0.30f, new ConfigDescription("Chance (0..1) for Killa/Tagilla/Shturman/Raiders to spawn with mild contusion.", new AcceptableValueRange<float>(0f, 1f)));
        CultistContusionChance = Config.Bind("SpawnEffects - Cultists", "ContusionChance", 0.35f, new ConfigDescription("Chance (0..1) for cultists to spawn with mild contusion.", new AcceptableValueRange<float>(0f, 1f)));
        CultistLightBleedChance = Config.Bind("SpawnEffects - Cultists", "LightBleedChance", 0.05f, new ConfigDescription("Chance (0..1) for cultists to spawn with light bleeding.", new AcceptableValueRange<float>(0f, 1f)));

        var harmony = new Harmony(PluginGuid);
        harmony.PatchAll();

        Log.LogInfo($"{PluginName} {PluginVersion} loaded (KollontayAuraDisabled={DisableKollontayAura.Value}, SpawnEffects={EnableSpawnEffects.Value}).");
    }
}
