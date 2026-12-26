using System.Reflection;
using EFT.HealthSystem;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace RealisticBots.Client;

/// <summary>
/// Blocks ActiveHealthController.AddMisfireEffect (Kollontay melee panic/jam aura).
/// </summary>
public sealed class DisableKollontayMisfirePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(ActiveHealthController), nameof(ActiveHealthController.AddMisfireEffect));
    }

    [PatchPrefix]
    private static bool Prefix()
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.DisableKollontayAura.Value)
        {
            return true;
        }

        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            RealisticBotsClientPlugin.Log.LogInfo("Blocked Kollontay AddMisfireEffect (panic/jam aura).");
        }

        return false;
    }
}
