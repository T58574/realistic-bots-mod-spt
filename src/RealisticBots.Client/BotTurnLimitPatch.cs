using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Enforces human-like turn-speed caps and flank-snap aim settling on AI bots:
/// 1) Caps BotSteering rotation speeds (FirstTurnSpeed, FirstTurnBigSpeed, TurnSpeedSprint,
///    and SetCurRotateSpeed) scaled per role tier so bots cannot instantaneously whip 180 degrees.
/// 2) Blocks premature mid-turn shots when the bot's rifle is still >32 degrees off the target.
/// 3) Applies a brief human shoulder-settle delay (+ first-shot miss on non-bosses) right after
///    a sudden large-angle flank turn (>70 degrees within 0.85s), rewarding tactical flanking.
/// </summary>
public static class BotTurnLimitHelper
{
    private sealed class TurnState
    {
        public Vector3 AnchorLookDir;
        public float AnchorTime;
        public Vector3 PrevSampleLookDir;
        public float PrevSampleTime;
        public float NextSampleTime;
        public float NextFlankPenaltyTime;
        public float CachedMaxTurnSpeed;
        public float CachedBaseCap;
        public bool Initialized;
    }

    private static readonly BotIdStateStore<TurnState> States = new();

    public static float GetMaxTurnSpeedForBot(BotOwner bot)
    {
        var baseCap = Mathf.Clamp(RealisticBotsClientPlugin.MaxCombatTurnSpeedDegPerSec.Value, 90f, 300f);
        if (bot == null)
        {
            return baseCap;
        }

        var state = States.GetOrCreate(bot);
        if (state.CachedMaxTurnSpeed > 0f && Mathf.Approximately(state.CachedBaseCap, baseCap))
        {
            return state.CachedMaxTurnSpeed;
        }

        var role = BotFleeController.GetLowerRole(bot);
        float maxTurn;
        if (BotFleeController.IsCowardRole(role) || role == "marksman" || role == "cursedassault")
        {
            maxTurn = Mathf.Max(85f, baseCap * 0.85f);
        }
        else if (role.StartsWith("boss", StringComparison.Ordinal)
            || role.StartsWith("sectant", StringComparison.Ordinal)
            || role is "exusec" or "exusecfree" or "pmcbot" or "blackdivision" or "pmcbotblackdiv")
        {
            maxTurn = Mathf.Min(330f, baseCap * 1.12f);
        }
        else
        {
            maxTurn = baseCap;
        }

        state.CachedBaseCap = baseCap;
        state.CachedMaxTurnSpeed = maxTurn;
        return maxTurn;
    }

    /// <summary>
    /// Samples the bot's facing direction periodically during steering so flank-snap detection
    /// has a live ~1.2s rolling anchor even when the bot was patrolling or holding an angle before turning.
    /// </summary>
    public static void SampleFacingForFlank(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        if (now < state.NextSampleTime)
        {
            return;
        }

        state.NextSampleTime = now + 0.25f;

        var flatLook = bot.LookDirection;
        flatLook.y = 0f;
        if (flatLook.sqrMagnitude < 0.001f)
        {
            return;
        }

        flatLook.Normalize();
        if (!state.Initialized)
        {
            state.AnchorLookDir = flatLook;
            state.AnchorTime = now;
            state.PrevSampleLookDir = flatLook;
            state.PrevSampleTime = now;
            state.Initialized = true;
            return;
        }

        // Advance anchor smoothly every ~0.65s so we always compare against facing 0.65-1.30s ago.
        if (now - state.AnchorTime >= 1.25f)
        {
            state.AnchorLookDir = state.PrevSampleLookDir;
            state.AnchorTime = state.PrevSampleTime;
            state.PrevSampleLookDir = flatLook;
            state.PrevSampleTime = now;
        }
        else if (now - state.PrevSampleTime >= 0.60f)
        {
            state.PrevSampleLookDir = flatLook;
            state.PrevSampleTime = now;
        }
    }

    public static bool IsBossOrEliteRole(string lowerRole) =>
        lowerRole.StartsWith("boss", StringComparison.Ordinal)
        || lowerRole.StartsWith("sectant", StringComparison.Ordinal)
        || lowerRole is "followerbigpipe" or "followerbirdeye";

    /// <summary>
    /// Returns false when a shot should be cancelled because the bot has not finished physically
    /// turning onto the target or just performed a rapid large-angle flank snap.
    /// </summary>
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

        if (elapsed <= 1.35f && swingDeg >= 95f)
        {
            state.AnchorLookDir = flatLook;
            state.AnchorTime = now;
            state.PrevSampleLookDir = flatLook;
            state.PrevSampleTime = now;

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
                    var aimingData = bot.AimingManager?.CurrentAiming.AsIl2Cpp<BotAimingData>();
                    if (aimingData != null)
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
        else if (elapsed > 1.35f)
        {
            state.AnchorLookDir = flatLook;
            state.AnchorTime = now;
            state.PrevSampleLookDir = flatLook;
            state.PrevSampleTime = now;
        }

        return true;
    }
}

public sealed class BotSteeringActivatePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotSteering), nameof(BotSteering.Activate));
    }

    [PatchPostfix]
    private static void Postfix(BotSteering __instance)
    {
        if (!ModCompatibility.AllowTurnSpeedLimit || __instance == null)
        {
            return;
        }

        try
        {
            var maxTurn = BotTurnLimitHelper.GetMaxTurnSpeedForBot(__instance._owner);
            if (__instance.FirstTurnSpeed > maxTurn)
            {
                __instance.FirstTurnSpeed = maxTurn;
            }

            if (__instance.FirstTurnBigSpeed > maxTurn * 1.10f)
            {
                __instance.FirstTurnBigSpeed = maxTurn * 1.10f;
            }

            if (__instance.TurnSpeedSprint > maxTurn * 0.85f)
            {
                __instance.TurnSpeedSprint = maxTurn * 0.85f;
            }
        }
        catch
        {
            // Keep steering activation safe.
        }
    }
}

public sealed class BotSteeringRotateSpeedPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotSteering), nameof(BotSteering.Steering));
    }

    [PatchPrefix]
    private static void Prefix(BotSteering __instance)
    {
        if (!ModCompatibility.AllowTurnSpeedLimit || __instance == null)
        {
            return;
        }

        try
        {
            var bot = __instance._owner;
            if (bot == null || bot.IsDead)
            {
                return;
            }

            var maxTurn = BotTurnLimitHelper.GetMaxTurnSpeedForBot(bot);
            if (__instance.Speed > maxTurn)
            {
                __instance.Speed = maxTurn;
            }

            BotTurnLimitHelper.SampleFacingForFlank(bot);
        }
        catch
        {
            // Keep BotSteering.Steering safe on every frame.
        }
    }
}

public sealed class BotFlankSnapShootPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(ShootData), nameof(ShootData.Shoot));
    }

    [PatchPrefix]
    private static bool Prefix(ShootData __instance, ref bool __result)
    {
        if (!ModCompatibility.AllowTurnSpeedLimit || __instance == null)
        {
            return true;
        }

        if (!BotTurnLimitHelper.AllowShotAfterTurnCheck(__instance._owner, __instance))
        {
            __result = false;
            return false;
        }

        return true;
    }
}
