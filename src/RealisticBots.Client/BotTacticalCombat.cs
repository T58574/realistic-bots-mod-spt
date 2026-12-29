using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

/// <summary>
/// Lightweight SBEU combat tactics layered over native EFT structures (zero per-frame raycasts):
/// 1. Flush-out grenades when an enemy hides behind cover (8-28m, squad-throttled, ally-safe).
/// 2. Coordinated squad flanking via native BotCoversData (picks left/right 65-85 deg cover away from allies).
/// 3. Distance-based burst discipline (full-auto CQB, controlled bursts mid-range, taps at 45m+).
/// </summary>
public static class BotTacticalCombat
{
    private sealed class CombatState
    {
        public float NextGrenadeFlushTime;
        public float NextFlankTime;
        public float PostGrenadePushAt;
        public Vector3 PostGrenadeTarget;
        public int BurstShots;
        public float LastShotTime;
        public int BurstLimit;
    }

    private static readonly System.Random Rng = new();
    private static readonly BotIdStateStore<CombatState> States = new();
    private static float _nextGlobalGrenadeFlushTime;

    public static void ResetRaid()
    {
        _nextGlobalGrenadeFlushTime = 0f;
    }

    public static bool IsTacticalCombatRole(string lowerRole) =>
        lowerRole is "pmcbear" or "pmcusec" or "pmcbot" or "exusec" or "arenafighterevent"
            or "bossgluhar" or "bosskilla" or "bosskillaagro" or "bossknight"
            or "bosskolontay" or "bossboar" or "bosssanitar"
            or "followergluharassault" or "followergluharscout" or "followergluharsecurity"
            or "followerbigpipe" or "followerbirdeye" or "followerbully"
            or "followerkolontayassault" or "followerkolontaysecurity" or "followersanitar";

    /// <summary>
    /// Called from BotFleeController.TickBot (~every 1.5s) for active tactical bots in combat.
    /// </summary>
    public static void TickCombatTactics(BotOwner bot, string lowerRole, float standoffSec, float now)
    {
        if (!ModCompatibility.AllowSbeuCombat
            || bot == null
            || bot.IsDead
            || !IsTacticalCombatRole(lowerRole))
        {
            return;
        }

        if (BotFleeController.HasActiveIntent(bot)
            || BotFleeController.IsDryDisengaged(bot)
            || BotFleeController.IsCrippledDisengaged(bot))
        {
            return;
        }

        var goal = bot.Memory?.GoalEnemy;
        if (goal == null || goal.Person?.HealthController?.IsAlive != true)
        {
            return;
        }

        var state = States.GetOrCreate(bot);

        // Execute scheduled post-grenade flank push once the frag has had time to detonate.
        if (state.PostGrenadePushAt > 0f && now >= state.PostGrenadePushAt)
        {
            state.PostGrenadePushAt = 0f;
            if (RealisticBotsClientPlugin.EnableTacticalFlanking.Value
                && TryTriggerTacticalFlank(bot, lowerRole, state.PostGrenadeTarget, state, now, "post-grenade push"))
            {
                return;
            }
        }

        var enemyPos = goal.CurrPosition != Vector3.zero ? goal.CurrPosition : goal.Person.Position;
        if (enemyPos == Vector3.zero)
        {
            return;
        }

        var distSq = (enemyPos - bot.Position).sqrMagnitude;

        // 1. Flush out hidden enemies behind cover with a frag grenade (8m - 28m, hidden for 2.5s - 9s).
        if (RealisticBotsClientPlugin.EnableFlushGrenades.Value
            && !goal.IsVisible
            && standoffSec >= 2.5f
            && standoffSec <= 10f
            && distSq >= 8f * 8f
            && distSq <= 28f * 28f
            && now >= state.NextGrenadeFlushTime
            && now >= _nextGlobalGrenadeFlushTime)
        {
            if (TryFlushWithGrenade(bot, lowerRole, enemyPos, state, now))
            {
                return;
            }
        }

        // 2. Coordinated flanking during standoffs (>3.8s) or when an ally already has visual lock on the same target.
        if (RealisticBotsClientPlugin.EnableTacticalFlanking.Value
            && now >= state.NextFlankTime
            && distSq >= 10f * 10f
            && distSq <= 48f * 48f)
        {
            var allySuppressing = HasSquadmateEngagingSameTarget(bot, goal.ProfileId);
            var shouldFlank = (!goal.IsVisible && standoffSec >= 3.8f)
                || (allySuppressing && (!goal.IsVisible || standoffSec >= 1.5f));

            if (shouldFlank)
            {
                var med = BotMedSurvivalHelper.EvaluateMedicalState(bot);
                if (med.HpRatio >= 0.45f && !med.NeedsPainkiller)
                {
                    TryTriggerTacticalFlank(
                        bot,
                        lowerRole,
                        enemyPos,
                        state,
                        now,
                        allySuppressing ? "squad crossfire flank" : "standoff flank");
                }
            }
        }
    }

    private static bool TryFlushWithGrenade(BotOwner bot, string lowerRole, Vector3 enemyPos, CombatState state, float now)
    {
        try
        {
            var grenades = bot.WeaponManager?.Grenades;
            if (grenades == null || !grenades.HaveGrenade || !grenades.ReadyToThrow || grenades.ThrowindNow)
            {
                return false;
            }

            // Never throw a frag near friendly bots!
            if (IsAnyAllyNear(bot, enemyPos, 9.5f))
            {
                state.NextGrenadeFlushTime = now + 8f;
                return false;
            }

            var targetPoint = enemyPos + Vector3.up * 0.4f;
            if (!grenades.CanThrowGrenade(targetPoint))
            {
                state.NextGrenadeFlushTime = now + 7f;
                return false;
            }

            grenades.DoThrow();
            state.NextGrenadeFlushTime = now + 26f + (float)(Rng.NextDouble() * 10.0);
            _nextGlobalGrenadeFlushTime = now + 9f;

            // Schedule a flank push ~2.6s later to capitalize on the player scrambling out of cover.
            state.PostGrenadePushAt = now + 2.6f;
            state.PostGrenadeTarget = enemyPos;

            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"[SBEU] Flush grenade thrown by '{lowerRole}' at {Vector3.Distance(bot.Position, enemyPos):0.0}m.");
            }

            return true;
        }
        catch
        {
            state.NextGrenadeFlushTime = now + 10f;
            return false;
        }
    }

    private static bool TryTriggerTacticalFlank(
        BotOwner bot,
        string lowerRole,
        Vector3 enemyPos,
        CombatState state,
        float now,
        string reason)
    {
        if (!TryPickTacticalFlankPoint(bot, enemyPos, out var flankPos))
        {
            state.NextFlankTime = now + 7f;
            return false;
        }

        state.NextFlankTime = now + 14f + (float)(Rng.NextDouble() * 8.0);
        return BotFleeController.TriggerTacticalFlank(bot, flankPos, enemyPos, durationSec: 8.5f, reason: reason);
    }

    private static bool TryPickTacticalFlankPoint(BotOwner bot, Vector3 enemyPos, out Vector3 bestPos)
    {
        bestPos = Vector3.zero;
        var botPos = bot.Position;
        var toEnemy = enemyPos - botPos;
        toEnemy.y = 0f;
        var curDist = toEnemy.magnitude;
        if (curDist < 8f)
        {
            return false;
        }

        var forward = toEnemy / curDist;
        var right = new Vector3(forward.z, 0f, -forward.x);

        // Prefer the flank side farther away from squadmates so squads split into crossfire angles instead of clumping.
        var sideSign = PickBestFlankSide(bot, botPos, right);
        float[] angles = [sideSign * 72f, -sideSign * 72f, sideSign * 50f, -sideSign * 50f];
        var stepDist = Mathf.Clamp(curDist * 0.45f, 9f, 18f);

        for (var a = 0; a < angles.Length; a++)
        {
            var dir = Quaternion.Euler(0f, angles[a], 0f) * forward;
            var probe = botPos + dir * stepDist;

            try
            {
                var pts = bot.Covers?.GetClosePoints(probe, 9f);
                if (pts != null && pts.Count > 0)
                {
                    var limit = Math.Min(pts.Count, 12);
                    for (var i = 0; i < limit; i++)
                    {
                        var pt = pts[i];
                        if (pt == null || !pt.IsFreeById(bot.Id))
                        {
                            continue;
                        }

                        var p = pt.Position;
                        if (IsValidFlankCandidate(botPos, enemyPos, p))
                        {
                            bestPos = p;
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to NavMesh probe.
            }

            if (NavMesh.SamplePosition(probe, out var hit, 5f, NavMesh.AllAreas)
                && IsValidFlankCandidate(botPos, enemyPos, hit.position))
            {
                bestPos = hit.position;
                return true;
            }
        }

        return false;
    }

    private static bool IsValidFlankCandidate(Vector3 botPos, Vector3 enemyPos, Vector3 candidate)
    {
        if (Mathf.Abs(candidate.y - botPos.y) > 4.5f)
        {
            return false;
        }

        var moveDistSq = (candidate - botPos).sqrMagnitude;
        if (moveDistSq < 6.5f * 6.5f || moveDistSq > 26f * 26f)
        {
            return false;
        }

        var enemyDistSq = (candidate - enemyPos).sqrMagnitude;
        if (enemyDistSq < 8.5f * 8.5f || enemyDistSq > 45f * 45f)
        {
            return false;
        }

        return true;
    }

    private static float PickBestFlankSide(BotOwner bot, Vector3 botPos, Vector3 right)
    {
        var group = bot.BotsGroup;
        if (group == null || group.MembersCount <= 1)
        {
            return Rng.Next(2) == 0 ? 1f : -1f;
        }

        var rightBias = 0f;
        var count = group.MembersCount;
        for (var i = 0; i < count; i++)
        {
            if (group.Member(i) is not BotOwner member || member.IsDead || ReferenceEquals(member, bot))
            {
                continue;
            }

            var delta = member.Position - botPos;
            if (delta.sqrMagnitude > 35f * 35f)
            {
                continue;
            }

            rightBias += Vector3.Dot(delta, right);
        }

        if (Mathf.Abs(rightBias) < 1.5f)
        {
            return Rng.Next(2) == 0 ? 1f : -1f;
        }

        // Go opposite to where allies are clustered.
        return rightBias > 0f ? -1f : 1f;
    }

    private static bool HasSquadmateEngagingSameTarget(BotOwner bot, string enemyProfileId)
    {
        if (string.IsNullOrEmpty(enemyProfileId))
        {
            return false;
        }

        var group = bot.BotsGroup;
        if (group == null || group.MembersCount <= 1)
        {
            return false;
        }

        var count = group.MembersCount;
        for (var i = 0; i < count; i++)
        {
            if (group.Member(i) is not BotOwner member || member.IsDead || ReferenceEquals(member, bot))
            {
                continue;
            }

            var mGoal = member.Memory?.GoalEnemy;
            if (mGoal != null && mGoal.ProfileId == enemyProfileId && mGoal.IsVisible)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAnyAllyNear(BotOwner bot, Vector3 pos, float radius)
    {
        var radSq = radius * radius;
        var group = bot.BotsGroup;
        if (group != null)
        {
            var count = group.MembersCount;
            for (var i = 0; i < count; i++)
            {
                if (group.Member(i) is not BotOwner member || member.IsDead)
                {
                    continue;
                }

                if ((member.Position - pos).sqrMagnitude <= radSq)
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static void OnBotShot(ShootData shootData)
    {
        if (!ModCompatibility.AllowSbeuCombat
            || !RealisticBotsClientPlugin.EnableBurstDiscipline.Value
            || shootData == null)
        {
            return;
        }

        var bot = shootData._owner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var wm = bot.WeaponManager;
        if (wm == null || wm.IsMelee || !wm.IsNowAutomatic)
        {
            return;
        }

        var goal = bot.Memory?.GoalEnemy;
        if (goal == null)
        {
            return;
        }

        var enemyPos = goal.CurrPosition != Vector3.zero ? goal.CurrPosition : (goal.Person != null ? goal.Person.Position : Vector3.zero);
        if (enemyPos == Vector3.zero)
        {
            return;
        }

        var distSq = (enemyPos - bot.Position).sqrMagnitude;

        // Full auto stays unrestricted in CQB (<16m).
        if (distSq < 16f * 16f)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        if (now - state.LastShotTime > 0.65f)
        {
            state.BurstShots = 0;
            state.BurstLimit = 0;
        }

        state.LastShotTime = now;
        state.BurstShots++;

        var role = BotFleeController.GetLowerRole(bot);
        var isTactical = IsTacticalCombatRole(role);
        var isFar = distSq >= 45f * 45f;

        if (state.BurstLimit <= 0)
        {
            if (isFar)
            {
                state.BurstLimit = isTactical ? Rng.Next(2, 4) : Rng.Next(1, 3);
            }
            else
            {
                state.BurstLimit = isTactical ? Rng.Next(4, 8) : Rng.Next(3, 6);
            }
        }

        if (state.BurstShots >= state.BurstLimit)
        {
            state.BurstShots = 0;
            state.BurstLimit = 0;

            float pause;
            if (isFar)
            {
                pause = isTactical
                    ? 0.26f + (float)(Rng.NextDouble() * 0.16)
                    : 0.38f + (float)(Rng.NextDouble() * 0.24);
            }
            else
            {
                pause = isTactical
                    ? 0.16f + (float)(Rng.NextDouble() * 0.12)
                    : 0.24f + (float)(Rng.NextDouble() * 0.18);
            }

            try
            {
                shootData.EndShoot();
                shootData.BlockFor(pause);
            }
            catch
            {
                // Keep shooting safe.
            }
        }
    }
}

public sealed class BotBurstDisciplinePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(ShootData), nameof(ShootData.Shoot));
    }

    [PatchPostfix]
    private static void Postfix(ShootData __instance, bool __result)
    {
        if (__result)
        {
            BotTacticalCombat.OnBotShot(__instance);
        }
    }
}
