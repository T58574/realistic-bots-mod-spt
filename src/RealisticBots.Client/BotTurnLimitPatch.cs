using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Enforces human-like turn-speed caps and flank-snap aim settling on AI bots:
/// 1) Caps BotSteering rotation speeds (FirstTurnSpeed, FirstTurnBigSpeed, TurnSpeedSprint,
///    and Speed) scaled per role tier so bots cannot instantaneously whip 180 degrees.
/// 2) Blocks premature mid-turn shots when the bot's rifle is still >32 degrees off the target.
/// 3) Applies a brief human shoulder-settle delay (+ first-shot miss on non-bosses) right after
///    a sudden large-angle flank turn (>100 degrees within 0.85s), rewarding tactical flanking.
/// Deferred automatically to SAIN when installed.
/// </summary>
public static class BotTurnLimitHelper
{
    private sealed class TurnState
    {
        public Vector3 AnchorLookDir;
        public float AnchorTime;
        public float NextFlankPenaltyTime;
        public bool Initialized;
    }

    private static readonly BotIdStateStore<TurnState> States = new();
    internal static readonly FieldInfo SteeringOwnerField = BotReflectionHelper.FindFieldByType(typeof(BotSteering), typeof(BotOwner));
    internal static readonly FieldInfo ShootOwnerField = BotReflectionHelper.FindFieldByType(typeof(ShootData), typeof(BotOwner));

    public static float GetMaxTurnSpeedForBot(BotOwner bot)
    {
        var baseCap = Mathf.Clamp(RealisticBotsClientPlugin.MaxCombatTurnSpeedDegPerSec.Value, 90f, 300f);
        if (bot == null)
        {
            return baseCap;
        }

        var role = BotFleeController.GetLowerRole(bot);
        if (BotFleeController.IsCowardRole(role) || role == "marksman" || role == "cursedassault")
        {
            return Mathf.Max(85f, baseCap * 0.85f);
        }

        if (role.StartsWith("boss", StringComparison.Ordinal)
            || role.StartsWith("sectant", StringComparison.Ordinal)
            || role is "exusec" or "pmcbot")
        {
            return Mathf.Min(260f, baseCap * 1.12f);
        }

        return baseCap;
    }

    public static bool IsBossOrEliteRole(string lowerRole) =>
        lowerRole.StartsWith("boss", StringComparison.Ordinal)
        || lowerRole.StartsWith("sectant", StringComparison.Ordinal)
        || lowerRole is "followerbigpipe" or "followerbirdeye";

    public static bool AllowShotAfterTurnCheck(BotOwner bot, ShootData shootData)
    {
        if (bot == null || bot.IsDead || shootData == null)
        {
            return true;
        }

        var goal = bot.Memory?.GoalEnemy;
        if (goal == null)
        {
            return true;
        }

        var flatLook = bot.LookDirection;
        flatLook.y = 0f;
        if (flatLook.sqrMagnitude < 0.001f)
        {
            return true;
        }

        flatLook.Normalize();

        var toEnemy = goal.CurrPosition - bot.Position;
        toEnemy.y = 0f;
        var distSq = toEnemy.sqrMagnitude;
        if (distSq < 1.0f)
        {
            return true;
        }

        var toEnemyDir = toEnemy / Mathf.Sqrt(distSq);
        var aimErrorDeg = Vector3.Angle(flatLook, toEnemyDir);

        // Do not let bots fire sideways mid-spin before their rifle actually points near the target.
        if (aimErrorDeg > 32f)
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        if (!state.Initialized)
        {
            state.AnchorLookDir = flatLook;
            state.AnchorTime = now;
            state.Initialized = true;
            return true;
        }

        var elapsed = now - state.AnchorTime;
        var swingDeg = Vector3.Angle(state.AnchorLookDir, flatLook);

        if (elapsed <= 0.85f && swingDeg >= 100f)
        {
            state.AnchorLookDir = flatLook;
            state.AnchorTime = now;

            if (now >= state.NextFlankPenaltyTime)
            {
                state.NextFlankPenaltyTime = now + 3.5f;

                var role = BotFleeController.GetLowerRole(bot);
                var baseDelay = Mathf.Clamp(RealisticBotsClientPlugin.FlankSnapAimDelaySec.Value, 0.10f, 1.00f);
                var delay = BotFleeController.IsCowardRole(role)
                    ? baseDelay * 1.15f
                    : (IsBossOrEliteRole(role) ? baseDelay * 0.78f : baseDelay);

                try
                {
                    shootData.BlockFor(delay);
                    if (bot.AimingManager?.CurrentAiming is BotAimingData aimingData)
                    {
                        aimingData.SetNextAimingDelay(delay);
                        if (!IsBossOrEliteRole(role))
                        {
                            aimingData.NextShotMiss(1);
                        }
                    }

                    if (RealisticBotsClientPlugin.DebugLogging.Value)
                    {
                        RealisticBotsClientPlugin.Log.LogInfo(
                            $"[TurnLimit] Flank snap ({swingDeg:0}° in {elapsed:0.00}s) on '{role}' -> settle delay {delay:0.00}s.");
                    }
                }
                catch
                {
                    // Keep shooting path resilient.
                }

                return false;
            }
        }
        else if (elapsed > 0.85f)
        {
            state.AnchorLookDir = flatLook;
            state.AnchorTime = now;
        }

        return true;
    }
}

[HarmonyPatch(typeof(BotSteering), nameof(BotSteering.Activate))]
public static class BotSteeringActivatePatch
{
    private static readonly FieldInfo FirstTurnField = typeof(BotSteering).GetField("FirstTurnSpeed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly FieldInfo FirstTurnBigField = typeof(BotSteering).GetField("FirstTurnBigSpeed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly FieldInfo TurnSprintField = typeof(BotSteering).GetField("TurnSpeedSprint", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    private static void Postfix(BotSteering __instance)
    {
        if (!ModCompatibility.AllowTurnSpeedLimit || __instance == null)
        {
            return;
        }

        try
        {
            var bot = BotReflectionHelper.ReadBotOwner(__instance, BotTurnLimitHelper.SteeringOwnerField);
            var maxTurn = BotTurnLimitHelper.GetMaxTurnSpeedForBot(bot);

            if (FirstTurnField != null && (float)FirstTurnField.GetValue(__instance) > maxTurn)
            {
                FirstTurnField.SetValue(__instance, maxTurn);
            }

            if (FirstTurnBigField != null && (float)FirstTurnBigField.GetValue(__instance) > maxTurn * 1.10f)
            {
                FirstTurnBigField.SetValue(__instance, maxTurn * 1.10f);
            }

            if (TurnSprintField != null && (float)TurnSprintField.GetValue(__instance) > maxTurn * 0.85f)
            {
                TurnSprintField.SetValue(__instance, maxTurn * 0.85f);
            }
        }
        catch
        {
            // Keep steering activation safe.
        }
    }
}

[HarmonyPatch(typeof(BotSteering), nameof(BotSteering.Steering))]
public static class BotSteeringRotateSpeedPatch
{
    private static readonly PropertyInfo SpeedProp = typeof(BotSteering).GetProperty("Speed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly FieldInfo SpeedBackingField = typeof(BotSteering).GetField("<Speed>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);

    private static void Prefix(BotSteering __instance)
    {
        if (!ModCompatibility.AllowTurnSpeedLimit || __instance == null)
        {
            return;
        }

        try
        {
            var bot = BotReflectionHelper.ReadBotOwner(__instance, BotTurnLimitHelper.SteeringOwnerField);
            var maxTurn = BotTurnLimitHelper.GetMaxTurnSpeedForBot(bot);

            if (SpeedBackingField != null)
            {
                var cur = (float)SpeedBackingField.GetValue(__instance);
                if (cur > maxTurn)
                {
                    SpeedBackingField.SetValue(__instance, maxTurn);
                }
            }
            else if (SpeedProp != null && SpeedProp.CanRead && SpeedProp.CanWrite)
            {
                var cur = (float)SpeedProp.GetValue(__instance);
                if (cur > maxTurn)
                {
                    SpeedProp.SetValue(__instance, maxTurn);
                }
            }
        }
        catch
        {
            // Keep steering resilient.
        }
    }
}

[HarmonyPatch(typeof(ShootData), nameof(ShootData.Shoot))]
public static class BotFlankSnapShootPatch
{
    private static bool Prefix(ShootData __instance, ref bool __result)
    {
        if (!ModCompatibility.AllowTurnSpeedLimit || __instance == null)
        {
            return true;
        }

        var bot = BotReflectionHelper.ReadBotOwner(__instance, BotTurnLimitHelper.ShootOwnerField);
        if (!BotTurnLimitHelper.AllowShotAfterTurnCheck(bot, __instance))
        {
            __result = false;
            return false;
        }

        return true;
    }
}
