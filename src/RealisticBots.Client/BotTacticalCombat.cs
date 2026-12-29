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
        public float BurstStartTime;
        public float LastShootTickTime;
        public float BurstMaxDuration;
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

        if (BotFleeController.HasActiveIntentReadOnly(bot)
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

        // Actively ensure full-auto fire mode in CQB (<= 28m) so automatic rifles/SMGs never tap semi-auto in close fights!
        if (distSq <= 28f * 28f)
        {
            EnsureCqbFullAuto(bot);
        }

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
            var wm = bot.WeaponManager;
            var grenades = wm?.Grenades;
            if (grenades == null
                || !grenades.HaveGrenade
                || grenades.ThrowindNow
                || wm.Selector?.IsChanging == true
                || wm.Reload?.Reloading == true)
            {
                return false;
            }

            // Never throw a frag near friendly bots!
            if (IsAnyAllyNear(bot, enemyPos, 10.0f))
            {
                state.NextGrenadeFlushTime = now + 8f;
                return false;
            }

            var targetPoint = enemyPos + Vector3.up * 0.35f;
            // In EFT BotGrenadeController, CanThrowGrenade() computes AIGreanageThrowData and sets ReadyToThrow = true.
            if (!grenades.CanThrowGrenade(targetPoint) || !grenades.ReadyToThrow)
            {
                state.NextGrenadeFlushTime = now + 7f;
                return false;
            }

            if (!grenades.DoThrow())
            {
                state.NextGrenadeFlushTime = now + 7f;
                return false;
            }

            state.NextGrenadeFlushTime = now + 26f + (float)(Rng.NextDouble() * 10.0);
            _nextGlobalGrenadeFlushTime = now + 9f;

            // Schedule a flank push AFTER throw animation (~1.7s) + fuse (~3.5s) so the bot never runs into its own frag!
            state.PostGrenadePushAt = now + 5.2f;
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

        var bestScore = float.NegativeInfinity;
        var found = false;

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
                        if (!IsValidFlankCandidate(botPos, enemyPos, p))
                        {
                            continue;
                        }

                        var score = (pt.CoverLevel == CoverLevel.Stay ? 10f : 3f) - a * 2f;
                        if (IsAnyAllyNear(bot, p, 4.5f))
                        {
                            score -= 14f;
                        }

                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestPos = p;
                            found = true;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to NavMesh probe.
            }

            if (found)
            {
                return true;
            }

            if (NavMesh.SamplePosition(probe, out var hit, 5f, NavMesh.AllAreas)
                && IsValidFlankCandidate(botPos, enemyPos, hit.position))
            {
                bestPos = hit.position;
                return true;
            }
        }

        return found;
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
            var member = group.Member(i).AsIl2Cpp<BotOwner>();
            if (member == null || member.IsDead || member.Id == bot.Id)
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

        if (Math.Abs(rightBias) < 1.5f)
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
            var member = group.Member(i).AsIl2Cpp<BotOwner>();
            if (member == null || member.IsDead || member.Id == bot.Id)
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
                var member = group.Member(i).AsIl2Cpp<BotOwner>();
                if (member == null || member.IsDead || member.Id == bot.Id)
                {
                    continue;
                }

                if ((member.Position - pos).sqrMagnitude <= radSq)
                {
                    return true;
                }
            }
        }

        // Also protect nearby non-squad friendly bots (e.g. same-faction PMCs or fellow scavs).
        var enemies = bot.EnemiesController;
        var activeBots = BotFleeController.GetCachedActiveBots();
        for (var i = 0; i < activeBots.Count; i++)
        {
            var other = activeBots[i];
            if (other == null || other.IsDead || other.Id == bot.Id)
            {
                continue;
            }

            if ((other.Position - pos).sqrMagnitude > radSq)
            {
                continue;
            }

            var otherPlayer = other.GetPlayer;
            if (otherPlayer != null && (enemies == null || !enemies.IsEnemy(otherPlayer)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Ensures automatic-capable firearms are switched to full-auto in CQB (<= 28m) instead of firing semi-auto.
    /// </summary>
    internal static void EnsureCqbFullAuto(BotOwner bot)
    {
        try
        {
            var wm = bot?.WeaponManager;
            if (wm == null || wm.IsMelee || !wm.IsReady || wm.IsNowAutomatic)
            {
                return;
            }

            var curWeapon = wm.CurrentWeapon.AsIl2Cpp<EFT.InventoryLogic.Weapon>();
            if (curWeapon?.WeapFireType == null)
            {
                return;
            }

            var supportsFullAuto = false;
            var modes = curWeapon.WeapFireType;
            for (var i = 0; i < modes.Length; i++)
            {
                if (modes[i] == EFT.InventoryLogic.Weapon.EFireMode.fullauto)
                {
                    supportsFullAuto = true;
                    break;
                }
            }

            if (!supportsFullAuto)
            {
                return;
            }

            wm._blockAutoFireUntil = 0f;
            wm._currentWeaponInfo?.ChangeFireMode(EFT.InventoryLogic.Weapon.EFireMode.fullauto);
        }
        catch
        {
            // Keep fire-mode check safe under IL2CPP.
        }
    }

    internal static void OnBotShot(ShootData shootData)
    {
        if (!ModCompatibility.AllowSbeuCombat || shootData == null)
        {
            return;
        }

        var bot = shootData._owner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var wm = bot.WeaponManager;
        if (wm == null || wm.IsMelee)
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

        // Force full-auto in CQB (<= 28m) and never throttle close-range automatic fire!
        if (distSq <= 28f * 28f)
        {
            if (!wm.IsNowAutomatic)
            {
                EnsureCqbFullAuto(bot);
            }

            return;
        }

        if (!RealisticBotsClientPlugin.EnableBurstDiscipline.Value || !wm.IsNowAutomatic)
        {
            return;
        }

        // ShootData.Shoot() runs per-frame (60-120 Hz), NOT once per bullet; measure burst duration in real seconds
        // so automatic fire stays frame-rate independent (e.g. ~4-7 rounds mid-range, ~2-4 rounds far-range at ~650 RPM).
        var now = Time.time;
        var state = States.GetOrCreate(bot);
        var role = BotFleeController.GetLowerRole(bot);
        var isTactical = IsTacticalCombatRole(role);
        var isFar = distSq >= 45f * 45f;

        if (state.BurstStartTime <= 0f || now - state.LastShootTickTime > 0.30f)
        {
            state.BurstStartTime = now;
            state.BurstMaxDuration = isFar
                ? (isTactical ? 0.22f + (float)(Rng.NextDouble() * 0.14) : 0.16f + (float)(Rng.NextDouble() * 0.12))
                : (isTactical ? 0.42f + (float)(Rng.NextDouble() * 0.26) : 0.32f + (float)(Rng.NextDouble() * 0.20));
        }

        state.LastShootTickTime = now;

        if (now - state.BurstStartTime >= state.BurstMaxDuration)
        {
            state.BurstStartTime = 0f;

            float pause;
            if (isFar)
            {
                pause = isTactical
                    ? 0.24f + (float)(Rng.NextDouble() * 0.14)
                    : 0.34f + (float)(Rng.NextDouble() * 0.20);
            }
            else
            {
                pause = isTactical
                    ? 0.15f + (float)(Rng.NextDouble() * 0.10)
                    : 0.22f + (float)(Rng.NextDouble() * 0.16);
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
