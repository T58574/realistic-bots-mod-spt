using HarmonyLib;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Scales incoming sound power in BotHearingSensor.IsSoundHeard so bots react less aggressively
/// to doors and footsteps through walls.
/// </summary>
[HarmonyPatch(typeof(BotHearingSensor), nameof(BotHearingSensor.IsSoundHeard))]
public static class BotFairHearingPatch
{
    private static void Prefix(ref float power)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.EnableFairHearing.Value)
        {
            return;
        }

        power *= RealisticBotsClientPlugin.HearingPowerMultiplier.Value;
    }
}
