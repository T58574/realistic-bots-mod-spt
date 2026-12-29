using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

/// <summary>
/// Prevents squadmates and nearby friendly bots from shooting through each other in
/// ShootData.Shoot() and mid-burst in ShootData.ManualUpdate(). Uses a fast geometric
/// safety cylinder over squad/friendly positions (zero extra Unity Physics raycasts) and
/// issues a short lateral sidestep when an ally persistently blocks the firing lane.
/// </summary>
public static class BotFriendlyFireHelper
{
    private sealed class FriendlyFireState
    {
        public float BlockedSince = -1f;
        public float NextSidestepTime;
        public float NextBurstCheckTime;
    }

    private const float AllyCylinderRadius = 0.62f;
    private const float AllyCylinderRadiusSq = AllyCylinderRadius * AllyCylinderRadius;
    private const float MinForwardClearance = 0.30f;
    private const float MinTargetMargin = 0.45f;

    private static readonly BotIdStateStore<FriendlyFireState> States = new();

    public static bool IsBlockedByAlly(BotOwner bot, out Vector3 sidestepDir)
    {
        sidestepDir = Vector3.zero;
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        try
        {
            var muzzlePos = bot.WeaponRoot != null
                ? bot.WeaponRoot.position
                : bot.Position + Vector3.up * 1.4f;

            Vector3 targetPos;
            var goal = bot.Memory?.GoalEnemy;
            if (goal != null)
            {
                targetPos = goal.CurrPosition != Vector3.zero
                    ? goal.CurrPosition + Vector3.up * 1.0f
                    : (goal.Person != null ? goal.Person.Position + Vector3.up * 1.0f : Vector3.zero);
            }
            else
            {
                targetPos = muzzlePos + bot.LookDirection * 18f;
            }

            if (targetPos == Vector3.zero)
            {
                return false;
            }

            var toTarget = targetPos - muzzlePos;
            var targetDist = toTarget.magnitude;
            if (targetDist < 1.2f)
            {
                return false;
            }

            var aimDir = toTarget / targetDist;
            var maxProj = targetDist - MinTargetMargin;

            // 1. Check own squadmates first (covers PMC squads and boss + guard packs with O(squad) cost).
            var group = bot.BotsGroup;
            if (group != null && group.MembersCount > 1)
            {
                var count = group.MembersCount;
                for (var i = 0; i < count; i++)
                {
                    var member = group.Member(i).AsIl2Cpp<BotOwner>();
                    if (member == null || member.IsDead || member.Id == bot.Id || member.BotState != EBotState.Active)
                    {
                        continue;
                    }

                    if (CheckAllyBlocksRay(muzzlePos, aimDir, maxProj, member.Position, out sidestepDir))
                    {
                        return true;
                    }
                }
            }

            // 2. Check other nearby non-enemy bots using a zero-allocation cached snapshot (within 28m max).
            var enemies = bot.EnemiesController;
            var selfPlayer = bot.GetPlayer;
            var selfPlayerId = selfPlayer != null ? selfPlayer.Id : -1;
            var maxCheckDist = Mathf.Min(targetDist, 28f);
            var maxCheckDistSq = maxCheckDist * maxCheckDist;
            var activeBots = BotFleeController.GetCachedActiveBots();
            for (var i = 0; i < activeBots.Count; i++)
            {
                var other = activeBots[i];
                if (other == null || other.IsDead || other.Id == bot.Id || other.BotState != EBotState.Active)
                {
                    continue;
                }

                var otherPos = other.Position;
                if ((otherPos - muzzlePos).sqrMagnitude > maxCheckDistSq)
                {
                    continue;
                }

                if (group != null && other.BotsGroup != null && other.BotsGroup.Pointer == group.Pointer)
                {
                    continue;
                }

                var otherPlayer = other.GetPlayer;
                if (otherPlayer == null || (selfPlayerId >= 0 && otherPlayer.Id == selfPlayerId))
                {
                    continue;
                }

                // Only treat as friendly if not registered as an enemy.
                if (enemies != null && enemies.IsEnemy(otherPlayer))
                {
                    continue;
                }

                if (CheckAllyBlocksRay(muzzlePos, aimDir, maxProj, otherPos, out sidestepDir))
                {
                    return true;
                }
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static bool CheckAllyBlocksRay(
        Vector3 muzzlePos,
        Vector3 aimDir,
        float maxProj,
        Vector3 allyFootPos,
        out Vector3 sidestepDir)
    {
        sidestepDir = Vector3.zero;
        var allyCenter = allyFootPos + Vector3.up * 1.0f;
        var toAlly = allyCenter - muzzlePos;
        var proj = Vector3.Dot(toAlly, aimDir);

        if (proj <= MinForwardClearance || proj >= maxProj)
        {
            return false;
        }

        var closestOnRay = muzzlePos + aimDir * proj;
        if (closestOnRay.y < allyFootPos.y - 0.15f || closestOnRay.y > allyFootPos.y + 1.85f)
        {
            return false;
        }

        var dx = allyFootPos.x - closestOnRay.x;
        var dz = allyFootPos.z - closestOnRay.z;
        if (dx * dx + dz * dz > AllyCylinderRadiusSq)
        {
            return false;
        }

        // Pick a lateral sidestep direction perpendicular to the firing line, moving away from the ally.
        var flatAim = new Vector3(aimDir.x, 0f, aimDir.z);
        if (flatAim.sqrMagnitude > 0.001f)
        {
            flatAim.Normalize();
            var right = new Vector3(flatAim.z, 0f, -flatAim.x);
            var allySide = Vector3.Dot(new Vector3(toAlly.x, 0f, toAlly.z), right);
            sidestepDir = allySide >= 0f ? -right : right;
        }

        return true;
    }

    public static void OnShotBlocked(BotOwner bot, ShootData shootData, Vector3 sidestepDir)
    {
        if (bot == null || shootData == null)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        if (state.BlockedSince < 0f || now - state.BlockedSince > 2.0f)
        {
            state.BlockedSince = now;
        }

        shootData.EndShoot();
        shootData.BlockFor(0.32f);

        // If blocked persistently for >0.55s, sidestep laterally to clear the firing lane instead of staring into a teammate's back.
        if (now - state.BlockedSince >= 0.55f
            && now >= state.NextSidestepTime
            && sidestepDir.sqrMagnitude > 0.01f
            && !BotFleeController.HasActiveIntent(bot))
        {
            state.NextSidestepTime = now + 1.6f;
            TrySidestepForClearLane(bot, sidestepDir);
        }
    }

    public static void OnShotAllowed(BotOwner bot)
    {
        if (bot != null && States.TryGet(bot, out var state))
        {
            state.BlockedSince = -1f;
        }
    }

    public static bool ShouldCheckMidBurst(BotOwner bot)
    {
        if (bot == null)
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        if (now < state.NextBurstCheckTime)
        {
            return false;
        }

        state.NextBurstCheckTime = now + 0.18f;
        return true;
    }

    private static void TrySidestepForClearLane(BotOwner bot, Vector3 preferredDir)
    {
        try
        {
            var origin = bot.Position;
            Vector3[] dirs = [preferredDir, -preferredDir];
            for (var i = 0; i < dirs.Length; i++)
            {
                var candidate = origin + dirs[i] * 1.9f;
                if (NavMesh.SamplePosition(candidate, out var hit, 1.2f, NavMesh.AllAreas)
                    && (hit.position - origin).sqrMagnitude >= 0.8f)
                {
                    bot.Mover?.GoToPoint(hit.position, false, 0.5f, false, false, false, false);
                    if (RealisticBotsClientPlugin.DebugLogging.Value)
                    {
                        var role = BotFleeController.GetLowerRole(bot);
                        RealisticBotsClientPlugin.Log.LogInfo($"Friendly-fire guard: '{role}' sidestepping to clear firing lane.");
                    }

                    return;
                }
            }
        }
        catch
        {
            // Keep combat loop stable.
        }
    }
}

public sealed class BotFriendlyFireShootPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(ShootData), nameof(ShootData.Shoot));
    }

    [PatchPrefix]
    private static bool Prefix(ShootData __instance, ref bool __result)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableFriendlyFireGuard.Value
            || __instance == null)
        {
            return true;
        }

        var bot = __instance._owner;
        if (bot == null || bot.IsDead)
        {
            return true;
        }

        if (BotFriendlyFireHelper.IsBlockedByAlly(bot, out var sidestepDir))
        {
            BotFriendlyFireHelper.OnShotBlocked(bot, __instance, sidestepDir);
            __result = false;
            return false;
        }

        BotFriendlyFireHelper.OnShotAllowed(bot);
        return true;
    }
}

public sealed class BotFriendlyFireBurstGuardPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(ShootData), nameof(ShootData.ManualUpdate));
    }

    [PatchPostfix]
    private static void Postfix(ShootData __instance)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableFriendlyFireGuard.Value
            || __instance == null
            || !__instance.Shooting)
        {
            return;
        }

        var bot = __instance._owner;
        if (bot == null || bot.IsDead || !BotFriendlyFireHelper.ShouldCheckMidBurst(bot))
        {
            return;
        }

        if (BotFriendlyFireHelper.IsBlockedByAlly(bot, out var sidestepDir))
        {
            BotFriendlyFireHelper.OnShotBlocked(bot, __instance, sidestepDir);
        }
    }
}
