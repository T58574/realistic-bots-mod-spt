using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Eliminates Tarkov's infamous "ADS sixth-sense ESP" where bots instantly detect a player
/// aiming at them from behind or while completely unseen and snap 180 degrees.
/// Enforces BotEnemyLookData._onlyIfVisible = true and blocks look-at-me alerts whenever the
/// bot does not currently have visual line of sight inside its front field of view.
/// </summary>
public sealed class BotAntiAdsEspDoCheckPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotEnemyLookData), nameof(BotEnemyLookData.DoCheck));
    }

    [PatchPrefix]
    private static bool Prefix(BotEnemyLookData __instance)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableAntiAdsEsp.Value
            || __instance == null)
        {
            return true;
        }

        try
        {
            __instance._onlyIfVisible = true;

            var bot = __instance._owner;
            var goal = bot?.Memory?.GoalEnemy;
            if (goal == null || !goal.IsVisible)
            {
                __instance._prevResult = 0f;
                return false;
            }
        }
        catch
        {
            // Keep vanilla check safe on interop edge cases.
        }

        return true;
    }
}

public sealed class BotAntiAdsEspPeriodPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotEnemyLookData), nameof(BotEnemyLookData.IsEnemyLookAtMeForPeriod));
    }

    [PatchPostfix]
    private static void Postfix(BotEnemyLookData __instance, ref bool __result)
    {
        if (!__result
            || !ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableAntiAdsEsp.Value
            || __instance == null)
        {
            return;
        }

        try
        {
            var bot = __instance._owner;
            var goal = bot?.Memory?.GoalEnemy;
            if (bot == null || goal == null || !goal.IsVisible)
            {
                __result = false;
                return;
            }

            // Bot cannot sense an ADS stare from behind its own visual hemisphere.
            var lookDir = bot.LookDirection;
            var toEnemy = goal.CurrPosition - bot.Position;
            lookDir.y = 0f;
            toEnemy.y = 0f;

            if (lookDir.sqrMagnitude < 0.001f || toEnemy.sqrMagnitude < 0.25f)
            {
                return;
            }

            var dot = Vector3.Dot(lookDir.normalized, toEnemy.normalized);
            if (dot < 0.20f)
            {
                __result = false;
            }
        }
        catch
        {
            // Keep evaluation resilient.
        }
    }
}
