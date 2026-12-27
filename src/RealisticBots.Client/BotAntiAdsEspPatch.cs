using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Eliminates Tarkov's infamous "ADS sixth-sense ESP" where bots instantly detect a player
/// aiming at them from behind or while completely unseen and snap 180 degrees.
/// Enforces BotEnemyLookData._onlyIfVisible = true and blocks look-at-me alerts whenever the
/// bot does not currently have visual line of sight inside its front field of view.
/// </summary>
internal static class BotEnemyLookDataFields
{
    public static readonly FieldInfo OwnerField = BotReflectionHelper.FindFieldByType(typeof(BotEnemyLookData), typeof(BotOwner));
    public static readonly FieldInfo OnlyIfVisibleField = typeof(BotEnemyLookData).GetField("_onlyIfVisible", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    public static readonly FieldInfo PrevResultField = typeof(BotEnemyLookData).GetField("_prevResult", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
}

[HarmonyPatch(typeof(BotEnemyLookData), nameof(BotEnemyLookData.DoCheck))]
public static class BotAntiAdsEspDoCheckPatch
{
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
            BotEnemyLookDataFields.OnlyIfVisibleField?.SetValue(__instance, true);

            var bot = BotReflectionHelper.ReadBotOwner(__instance, BotEnemyLookDataFields.OwnerField);
            var goal = bot?.Memory?.GoalEnemy;
            if (goal == null || !goal.IsVisible)
            {
                BotEnemyLookDataFields.PrevResultField?.SetValue(__instance, 0f);
                return false;
            }
        }
        catch
        {
            // Keep vanilla check safe on reflection edge cases.
        }

        return true;
    }
}

[HarmonyPatch(typeof(BotEnemyLookData), nameof(BotEnemyLookData.IsEnemyLookAtMeForPeriod))]
public static class BotAntiAdsEspPeriodPatch
{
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
            var bot = BotReflectionHelper.ReadBotOwner(__instance, BotEnemyLookDataFields.OwnerField);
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
