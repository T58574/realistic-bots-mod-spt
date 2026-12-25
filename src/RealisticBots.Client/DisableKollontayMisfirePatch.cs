using EFT.HealthSystem;
using HarmonyLib;

namespace RealisticBots.Client;

/// <summary>
/// Blocks ActiveHealthController.AddMisfireEffect, which in EFT 4.1.x is invoked only by
/// BossKolontay.OnEnemyHitted and BossKolontayBaseFightLayer.EndOneMeleeAttack.
/// </summary>
[HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.AddMisfireEffect))]
public static class DisableKollontayMisfirePatch
{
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
