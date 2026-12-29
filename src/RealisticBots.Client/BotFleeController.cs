using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

public static class BotFleeController
{
    private sealed class BotRuntimeState
    {
        public BotMoraleIntent Intent;
        public string CachedLowerRole;
        public float IntentUntil;
        public Vector3 TargetPos;
        public float NextTickTime;
        public float NextDryHandleTime;
        public float NextDryContinueTime;
        public float NextCrippledContinueTime;
        public float NextHealTime;
        public float HandsStuckSince;
        public float MedUsingStuckSince;
        public float LastAmmoCheckTime = -10f;
        public bool CachedHasAmmo = true;
        public bool WasHasEnemy;
        public float LastCombatTime;
        public float NextAmbientVoiceTime;
        public float NextCombatVoiceTime;
        public float StandoffSince;
        public bool HandledEmpty;
        public bool IsDryDisengaged;
        public bool IsCrippledDisengaged;

        // Weapon / gear scavenge state
        public ScavengeTarget ScavengeTarget;
        public HashSet<string> FailedScavengeIds;
        public float NextScavengeRescanTime;
        public float NextUpgradeCheckTime;
        public float NextRepackCheckTime;

        // Med scavenge state
        public MedScavengeTarget MedTarget;
        public HashSet<string> FailedMedIds;
        public float NextMedCheckTime;

        // Extract state
        public string ExfilName;
        public Vector3? LastFailedExfilPos;

        // Squad cover-fire & player-vulnerability push cooldowns
        public float HoldLineUntil;
        public float NextCoverFireTime;
        public float NextPlayerPushTime;

        // Desperate close-range melee rush & active Berserk AI state
        public float DesperateMeleeUntil;
        public float NextDesperateMeleeTime;
        public float BerserkUntil;
        public float MeleeMaxChaseDist;

        // Short-term combat memory (prevents amnesia after fleeing/healing/scavenging)
        public Vector3 LastKnownThreatPos;
        public float LastKnownThreatTime = -999f;
        public IPlayer LastKnownThreatPlayer;
    }

    private static float _nextGlobalPlayerPushTime;

    private static readonly System.Random Rng = new();
    private static readonly BotIdStateStore<BotRuntimeState> States = new();
    private static readonly List<WeakReference<BotOwner>> ActiveBots = new();
    private static readonly List<BotOwner> CachedActiveBots = new(40);
    private static readonly object ActiveBotsLock = new();
    private static float _nextActiveBotsCacheTime;

    public static void ResetRaid()
    {
        _nextGlobalPlayerPushTime = 0f;
        _nextActiveBotsCacheTime = 0f;
        CachedActiveBots.Clear();
        lock (ActiveBotsLock)
        {
            ActiveBots.Clear();
        }
    }

    /// <summary>
    /// Ensures a bot that went prone during combat (BotLay.IsLay) stands up cleanly
    /// before moving or handing control back to vanilla BigBrain layers.
    /// </summary>
    public static void EnsureStandingUp(BotOwner bot)
    {
        try
        {
            if (bot?.BotLay != null && bot.BotLay.IsLay)
            {
                bot.BotLay.GetUp(false);
            }
        }
        catch
        {
            // Keep locomotion resilient.
        }
    }

    [ThreadStatic]
    private static bool _inAmmoCheck;

    public static bool IsMeleeRushRole(string lowerRole) =>
        lowerRole is "bosstagilla" or "bosstagillaagro" or "bosskilla" or "bosskillaagro" or "bosskolontay";

    public static bool IsCowardRole(string lowerRole) =>
        lowerRole is "assault" or "marksman" or "cursedassault" or "crazyassaultevent" or "bossbully" or "followerboar" or "bossboarsniper";

    public static bool IsAggressivePushRole(string lowerRole) =>
        lowerRole is "bosstagilla" or "bosstagillaagro" or "bosskilla" or "bosskillaagro" or "pmcbot" or "exusec" or "pmcbear" or "pmcusec" or "bossgluhar" or "bossknight";

    public static bool IsTacticalHealRole(string lowerRole) =>
        lowerRole is "pmcbear" or "pmcusec" or "pmcbot" or "exusec" or "arenafighterevent"
            or "bossgluhar" or "bosskilla" or "bosskillaagro" or "bosskojaniy" or "bosskolontay"
            or "bosssanitar" or "followersanitar" or "bossknight" or "followerbigpipe" or "followerbirdeye"
            or "followergluharassault" or "followergluharscout" or "followergluharsecurity"
            or "followerbully" or "followerkojaniy" or "followerkolontayassault" or "followerkolontaysecurity";

    public static string GetLowerRole(BotOwner bot)
    {
        if (bot == null)
        {
            return string.Empty;
        }

        var state = States.GetOrCreate(bot);
        if (state.CachedLowerRole != null)
        {
            return state.CachedLowerRole;
        }

        state.CachedLowerRole = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        return state.CachedLowerRole;
    }

    public static float GetCalmDuration(BotOwner bot)
    {
        if (bot == null || !States.TryGet(bot, out var state))
        {
            return 999f;
        }

        return Mathf.Max(0f, Time.time - state.LastCombatTime);
    }

    public static bool IsDryDisengaged(BotOwner bot)
    {
        return bot != null && States.TryGet(bot, out var state) && state.IsDryDisengaged;
    }

    public static bool IsBerserk(BotOwner bot)
    {
        return bot != null && States.TryGet(bot, out var state) && Time.time < state.BerserkUntil;
    }

    public static float GetMeleeMaxChaseDist(BotOwner bot)
    {
        if (bot != null && States.TryGet(bot, out var state) && state.MeleeMaxChaseDist > 1f)
        {
            return state.MeleeMaxChaseDist;
        }

        return 22f;
    }

    public static bool HasScabbardMelee(BotOwner bot)
    {
        if (bot == null)
        {
            return false;
        }

        try
        {
            if (bot.WeaponManager?.IsMelee == true || bot.WeaponManager?.Melee?.HaveMelee == true)
            {
                return true;
            }

            var equipment = bot.GetPlayer?.InventoryController?.Inventory?.Equipment;
            return equipment?.GetSlot(EFT.InventoryLogic.EquipmentSlot.Scabbard)?.ContainedItem != null;
        }
        catch
        {
            return false;
        }
    }

    public static bool HasLoadedBulletsInCurrentWeapon(BotOwner bot)
    {
        try
        {
            var wm = bot?.WeaponManager;
            if (wm == null || wm.IsMelee)
            {
                return false;
            }

            var cur = wm.CurrentWeapon.AsIl2Cpp<EFT.InventoryLogic.Weapon>();
            return cur != null && (cur.ChamberAmmoCount > 0 || cur.GetCurrentMagazineCount() > 0);
        }
        catch
        {
            return false;
        }
    }

    public static bool HasAnyFirearmEquipped(BotOwner bot)
    {
        if (bot == null)
        {
            return false;
        }

        try
        {
            var wm = bot.WeaponManager;
            if (wm != null && (wm.CurrentWeapon != null || wm.MainWeaponInfo != null || wm.SecondWeaponInfo != null || wm.PistolWeaponInfo != null))
            {
                return true;
            }

            var equipment = bot.GetPlayer?.InventoryController?.Inventory?.Equipment;
            if (equipment == null)
            {
                return false;
            }

            return equipment.GetSlot(EFT.InventoryLogic.EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem.AsIl2Cpp<EFT.InventoryLogic.Weapon>() != null
                || equipment.GetSlot(EFT.InventoryLogic.EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem.AsIl2Cpp<EFT.InventoryLogic.Weapon>() != null
                || equipment.GetSlot(EFT.InventoryLogic.EquipmentSlot.Holster)?.ContainedItem.AsIl2Cpp<EFT.InventoryLogic.Weapon>() != null;
        }
        catch
        {
            return bot.WeaponManager?.CurrentWeapon != null;
        }
    }

    public static bool TryGetLiveThreat(BotOwner bot, out IPlayer threatPlayer, out Vector3 threatPos)
    {
        threatPlayer = null;
        threatPos = Vector3.zero;
        if (bot == null || !States.TryGet(bot, out var state))
        {
            return false;
        }

        var player = state.LastKnownThreatPlayer;
        if (player == null || Time.time - state.LastKnownThreatTime > 18f)
        {
            return false;
        }

        try
        {
            if (player.HealthController?.IsAlive != true)
            {
                return false;
            }

            threatPlayer = player;
            threatPos = player.Position != Vector3.zero ? player.Position : state.LastKnownThreatPos;
            return threatPos != Vector3.zero;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsCrippledDisengaged(BotOwner bot)
    {
        return bot != null && States.TryGet(bot, out var state) && state.IsCrippledDisengaged;
    }

    public static bool HasActiveIntentReadOnly(BotOwner bot)
    {
        return bot != null
            && States.TryGet(bot, out var state)
            && state.Intent != BotMoraleIntent.None
            && Time.time < state.IntentUntil;
    }

    public static bool HasActiveIntent(BotOwner bot)
    {
        if (bot == null || !States.TryGet(bot, out var state))
        {
            return false;
        }

        var now = Time.time;
        if (state.Intent != BotMoraleIntent.None && now < state.IntentUntil)
        {
            return true;
        }

        if (state.Intent != BotMoraleIntent.None)
        {
            state.Intent = BotMoraleIntent.None;
        }

        // Never release a dry bot back to vanilla combat layers (throttled when fallback releases so IsActive never thrashes 60-120 Hz).
        if (state.IsDryDisengaged)
        {
            if (now < state.NextDryContinueTime)
            {
                return false;
            }

            if (ContinueDryBehaviorInternal(bot, state, null))
            {
                return true;
            }

            state.NextDryContinueTime = now + 3.0f;
            return false;
        }

        // Never release a critically crippled bot with no meds back into suicidal combat (throttled on fallback).
        if (state.IsCrippledDisengaged)
        {
            if (now < state.NextCrippledContinueTime)
            {
                return false;
            }

            if (ContinueCrippledBehaviorInternal(bot, state))
            {
                return true;
            }

            state.NextCrippledContinueTime = now + 3.0f;
            return false;
        }

        return false;
    }

    public static BotMoraleIntent GetActiveIntent(BotOwner bot)
    {
        if (bot == null || !States.TryGet(bot, out var state))
        {
            return BotMoraleIntent.None;
        }

        if (Time.time >= state.IntentUntil)
        {
            return BotMoraleIntent.None;
        }

        return state.Intent;
    }

    public static Vector3 GetTargetPosition(BotOwner bot)
    {
        if (bot != null && States.TryGet(bot, out var state))
        {
            return state.TargetPos;
        }

        return bot != null ? bot.Position : Vector3.zero;
    }

    public static ScavengeTarget GetScavengeTarget(BotOwner bot)
    {
        return bot != null && States.TryGet(bot, out var state) ? state.ScavengeTarget : null;
    }

    public static MedScavengeTarget GetMedTarget(BotOwner bot)
    {
        return bot != null && States.TryGet(bot, out var state) ? state.MedTarget : null;
    }

    public static string GetExfilName(BotOwner bot)
    {
        return bot != null && States.TryGet(bot, out var state) ? (state.ExfilName ?? string.Empty) : string.Empty;
    }

    public static void MarkScavengeFailed(BotOwner bot, string targetId)
    {
        if (bot == null || !States.TryGet(bot, out var state))
        {
            return;
        }

        if (!string.IsNullOrEmpty(targetId))
        {
            state.FailedScavengeIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            state.FailedScavengeIds.Add(targetId);
        }

        state.ScavengeTarget = null;
        state.Intent = BotMoraleIntent.None;
        state.IntentUntil = 0f;
    }

    public static void MarkMedFailed(BotOwner bot, string targetId)
    {
        if (bot == null || !States.TryGet(bot, out var state))
        {
            return;
        }

        if (!string.IsNullOrEmpty(targetId))
        {
            state.FailedMedIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            state.FailedMedIds.Add(targetId);
        }

        state.MedTarget = null;
        state.Intent = BotMoraleIntent.None;
        state.IntentUntil = 0f;
    }

    public static void MarkExfilFailed(BotOwner bot, Vector3 exfilPos)
    {
        if (bot == null || !States.TryGet(bot, out var state))
        {
            return;
        }

        state.LastFailedExfilPos = exfilPos;
        state.ExfilName = null;
        state.Intent = BotMoraleIntent.None;
        state.IntentUntil = 0f;
    }

    public static void ExtendIntent(BotOwner bot, float extraSeconds)
    {
        if (bot != null && States.TryGet(bot, out var state))
        {
            state.IntentUntil = Mathf.Max(state.IntentUntil, Time.time + extraSeconds);
        }
    }

    public static void ClearIntent(BotOwner bot, bool clearDryState = false, bool clearCrippledState = false)
    {
        if (bot != null && States.TryGet(bot, out var state))
        {
            state.Intent = BotMoraleIntent.None;
            state.IntentUntil = 0f;
            state.ScavengeTarget = null;
            state.MedTarget = null;
            if (clearDryState)
            {
                state.IsDryDisengaged = false;
                state.HandledEmpty = false;
                state.ExfilName = null;
                state.LastFailedExfilPos = null;
            }

            if (clearCrippledState)
            {
                state.IsCrippledDisengaged = false;
            }
        }
    }

    public static void RegisterBot(BotOwner bot)
    {
        if (bot == null)
        {
            return;
        }

        var botId = bot.Id;
        lock (ActiveBotsLock)
        {
            for (var i = ActiveBots.Count - 1; i >= 0; i--)
            {
                if (!ActiveBots[i].TryGetTarget(out var existing) || existing == null || existing.IsDead)
                {
                    ActiveBots.RemoveAt(i);
                    continue;
                }

                if (existing.Id == botId)
                {
                    return;
                }
            }

            ActiveBots.Add(new WeakReference<BotOwner>(bot));
        }
    }

    public static List<BotOwner> GetActiveBotsSnapshot()
    {
        lock (ActiveBotsLock)
        {
            var snapshot = new List<BotOwner>(ActiveBots.Count);
            for (var i = ActiveBots.Count - 1; i >= 0; i--)
            {
                if (!ActiveBots[i].TryGetTarget(out var existing) || existing == null || existing.IsDead)
                {
                    ActiveBots.RemoveAt(i);
                    continue;
                }

                if (existing.IsDead || BotAiLimiter.IsBotAsleep(existing))
                {
                    continue;
                }

                snapshot.Add(existing);
            }

            return snapshot;
        }
    }

    /// <summary>
    /// Zero-allocation cached list of alive bots refreshed at most every 0.25s on the Unity main thread.
    /// Used by hot paths like ShootData friendly-fire checks to avoid per-shot GC allocations.
    /// </summary>
    public static IReadOnlyList<BotOwner> GetCachedActiveBots()
    {
        var now = Time.time;
        if (now < _nextActiveBotsCacheTime)
        {
            return CachedActiveBots;
        }

        _nextActiveBotsCacheTime = now + 0.25f;
        CachedActiveBots.Clear();
        lock (ActiveBotsLock)
        {
            for (var i = ActiveBots.Count - 1; i >= 0; i--)
            {
                if (!ActiveBots[i].TryGetTarget(out var existing) || existing == null || existing.IsDead)
                {
                    ActiveBots.RemoveAt(i);
                    continue;
                }

                if (existing.IsDead || BotAiLimiter.IsBotAsleep(existing))
                {
                    continue;
                }

                CachedActiveBots.Add(existing);
            }
        }

        return CachedActiveBots;
    }

    /// <summary>
    /// Cached, pure, recursion-free compatible-ammo check over bot equipment slots.
    /// NEVER calls BotReload.CanReload or BotWeaponInfo.CheckHaveAmmoForReload.
    /// </summary>
    public static bool HasAnyAmmoLeft(BotOwner bot, bool forceRefresh = false)
    {
        if (_inAmmoCheck || bot == null)
        {
            return true;
        }

        var state = States.GetOrCreate(bot);
        var now = Time.time;
        if (!forceRefresh && now - state.LastAmmoCheckTime < 2.0f)
        {
            return state.CachedHasAmmo;
        }

        _inAmmoCheck = true;
        try
        {
            var result = BotWeaponScavenger.HasCompatibleAmmo(bot);
            state.LastAmmoCheckTime = now;
            state.CachedHasAmmo = result;
            return result;
        }
        catch
        {
            return true;
        }
        finally
        {
            _inAmmoCheck = false;
        }
    }

    public static Vector3 GetThreatPosition(BotOwner bot, Vector3 fallback)
    {
        var goal = bot?.Memory?.GoalEnemy;
        if (goal != null && goal.CurrPosition != Vector3.zero)
        {
            return goal.CurrPosition;
        }

        if (bot?.Memory != null && bot.Memory.LastHitPos != Vector3.zero)
        {
            return bot.Memory.LastHitPos;
        }

        return fallback;
    }

    /// <summary>
    /// Picks a real EFT cover point away from the threat with squadmate spacing so
    /// fleeing squads fan out instead of clumping on one NavMesh point.
    /// </summary>
    public static bool TryPickCoverFleePoint(BotOwner bot, Vector3 threatPos, float desiredDist, out Vector3 destination)
    {
        destination = Vector3.zero;
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        var botPos = bot.Position;
        var away = botPos - threatPos;
        away.y = 0f;
        if (away.sqrMagnitude < 0.04f)
        {
            away = -bot.LookDirection;
            away.y = 0f;
            if (away.sqrMagnitude < 0.04f)
            {
                away = Quaternion.Euler(0f, (float)(Rng.NextDouble() * 360.0), 0f) * Vector3.forward;
            }
        }

        away.Normalize();

        try
        {
            var covers = bot.Covers;
            if (covers != null)
            {
                var fanAngle = (float)((Rng.NextDouble() - 0.5) * 70.0);
                var searchAnchor = botPos + (Quaternion.Euler(0f, fanAngle, 0f) * away) * Mathf.Min(desiredDist, 22f);
                var closePoints = covers.GetClosePoints(searchAnchor, 16f);
                if (closePoints != null && closePoints.Count > 0)
                {
                    var curThreatDistSq = (botPos - threatPos).sqrMagnitude;
                    var bestScore = float.NegativeInfinity;
                    CustomNavigationPoint bestPoint = null;

                    var sampleLimit = Math.Min(closePoints.Count, 24);
                    for (var i = 0; i < sampleLimit; i++)
                    {
                        var pt = closePoints[i];
                        if (pt == null || !pt.IsFreeById(bot.Id))
                        {
                            continue;
                        }

                        var p = pt.Position;
                        var moveSq = (p - botPos).sqrMagnitude;
                        if (moveSq < 25f)
                        {
                            continue;
                        }

                        var threatDistSq = (p - threatPos).sqrMagnitude;
                        if (threatDistSq <= curThreatDistSq + 16f)
                        {
                            continue;
                        }

                        var score = Mathf.Sqrt(threatDistSq) - Mathf.Abs(Mathf.Sqrt(moveSq) - desiredDist) * 0.4f;
                        if (pt.CoverLevel == CoverLevel.Stay)
                        {
                            score += 6f;
                        }

                        if (IsTooCloseToSquadmate(bot, p, 4.0f))
                        {
                            score -= 18f;
                        }

                        score += (float)(Rng.NextDouble() * 5.0);

                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestPoint = pt;
                        }
                    }

                    if (bestPoint != null)
                    {
                        destination = bestPoint.Position;
                        return true;
                    }
                }
            }
        }
        catch
        {
            // Fall back to NavMesh probes cleanly.
        }

        var baseJitter = (float)((Rng.NextDouble() - 0.5) * 40.0);
        float[] angleOffsets = [baseJitter, baseJitter + 45f, baseJitter - 45f, baseJitter + 95f, baseJitter - 95f];
        float[] distScales = [1.0f, 0.65f, 0.42f];

        for (var d = 0; d < distScales.Length; d++)
        {
            var dist = Mathf.Max(8f, desiredDist * distScales[d]);
            for (var a = 0; a < angleOffsets.Length; a++)
            {
                var dir = Quaternion.Euler(0f, angleOffsets[a], 0f) * away;
                var candidate = botPos + dir * dist;
                if (NavMesh.SamplePosition(candidate, out var hit, 5f, NavMesh.AllAreas))
                {
                    if ((hit.position - botPos).sqrMagnitude > 25f && !IsTooCloseToSquadmate(bot, hit.position, 3.0f))
                    {
                        destination = hit.position;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool IsTooCloseToSquadmate(BotOwner bot, Vector3 point, float minDist)
    {
        var group = bot?.BotsGroup;
        if (group == null || group.MembersCount <= 1)
        {
            return false;
        }

        var minDistSq = minDist * minDist;
        var count = group.MembersCount;
        for (var i = 0; i < count; i++)
        {
            var member = group.Member(i).AsIl2Cpp<BotOwner>();
            if (member == null || member.IsDead || member.Id == bot.Id)
            {
                continue;
            }

            if ((member.Position - point).sqrMagnitude < minDistSq)
            {
                return true;
            }

            // Only compare TargetPos when the squadmate's intent actually stores a movement destination (not threatPos!).
            if (States.TryGet(member, out var mState)
                && mState.Intent is BotMoraleIntent.SeekWeapon or BotMoraleIntent.SeekMeds or BotMoraleIntent.CombatUpgrade or BotMoraleIntent.TacticalFlank or BotMoraleIntent.Extract
                && Time.time < mState.IntentUntil
                && (mState.TargetPos - point).sqrMagnitude < minDistSq)
            {
                return true;
            }
        }

        return false;
    }

    public static bool CanAttemptHealNow(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        return !States.TryGet(bot, out var state) || Time.time >= state.NextHealTime;
    }

    public static void SetHealCooldown(BotOwner bot, float seconds)
    {
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var state = States.GetOrCreate(bot);
        state.NextHealTime = Mathf.Max(state.NextHealTime, Time.time + seconds);
    }

    public static void RecordCombatMemory(BotOwner bot, Vector3 threatPos, IPlayer threatPlayer = null)
    {
        if (bot == null || bot.IsDead || threatPos == Vector3.zero)
        {
            return;
        }

        var state = States.GetOrCreate(bot);
        state.LastKnownThreatPos = threatPos;
        state.LastKnownThreatTime = Time.time;
        if (threatPlayer != null)
        {
            state.LastKnownThreatPlayer = threatPlayer;
        }
    }

    public static bool TryGetRecentThreatPosition(BotOwner bot, float maxAgeSec, out Vector3 threatPos)
    {
        threatPos = Vector3.zero;
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        var goal = bot.Memory?.GoalEnemy;
        if (goal != null && goal.Person != null && goal.Person.HealthController?.IsAlive == true && goal.CurrPosition != Vector3.zero)
        {
            threatPos = goal.CurrPosition;
            RecordCombatMemory(bot, threatPos, goal.Person);
            return true;
        }

        if (States.TryGet(bot, out var state)
            && state.LastKnownThreatPos != Vector3.zero
            && Time.time - state.LastKnownThreatTime <= maxAgeSec)
        {
            // Never keep staring at or setting danger points on an enemy we already killed!
            if (state.LastKnownThreatPlayer != null && state.LastKnownThreatPlayer.HealthController?.IsAlive != true)
            {
                state.LastKnownThreatPos = Vector3.zero;
                state.LastKnownThreatPlayer = null;
                state.LastKnownThreatTime = -999f;
                return false;
            }

            threatPos = state.LastKnownThreatPos;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Scans BOTH GoalEnemy and live EnemiesController.EnemyInfos for any hostile player/bot
    /// within maxDist with unobstructed line-of-sight. Checks distance before IL2CPP HealthController
    /// queries to minimize interop overhead.
    /// </summary>
    public static bool HasCloseVisibleEnemy(BotOwner bot, float maxDist, out Vector3 enemyPos, out IPlayer enemyPlayer)
    {
        enemyPos = Vector3.zero;
        enemyPlayer = null;
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        var maxDistSq = maxDist * maxDist;
        var botPos = bot.Position;
        var headPos = botPos + Vector3.up * 1.25f;

        var goal = bot.Memory?.GoalEnemy;
        if (goal != null && goal.Person != null)
        {
            var gp = goal.CurrPosition != Vector3.zero ? goal.CurrPosition : goal.Person.Position;
            if ((gp - botPos).sqrMagnitude <= maxDistSq
                && goal.Person.HealthController?.IsAlive == true
                && !Physics.Linecast(headPos, gp + Vector3.up * 1.2f, LayersMaskController.HighPolyWithTerrainMask))
            {
                enemyPos = gp;
                enemyPlayer = goal.Person;
                RecordCombatMemory(bot, gp, goal.Person);
                return true;
            }
        }

        var infos = bot.EnemiesController?.EnemyInfos;
        if (infos == null || infos.Count == 0)
        {
            return false;
        }

        var bestDistSq = maxDistSq;
        foreach (var kv in infos)
        {
            var person = kv.Key;
            if (person == null)
            {
                continue;
            }

            var p = person.Position;
            var dSq = (p - botPos).sqrMagnitude;
            if (dSq > bestDistSq)
            {
                continue;
            }

            if (person.HealthController?.IsAlive != true)
            {
                continue;
            }

            if (!Physics.Linecast(headPos, p + Vector3.up * 1.2f, LayersMaskController.HighPolyWithTerrainMask))
            {
                bestDistSq = dSq;
                enemyPos = p;
                enemyPlayer = person;
            }
        }

        if (enemyPlayer != null)
        {
            RecordCombatMemory(bot, enemyPos, enemyPlayer);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Restores short-term combat orientation after exiting cover/heal/scavenge so the bot
    /// remembers where the firefight was instead of staring blankly at walls.
    /// </summary>
    public static void ReengageRememberedThreat(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return;
        }

        if (!TryGetRecentThreatPosition(bot, 35f, out var threatPos))
        {
            return;
        }

        try
        {
            bot.Steering?.LookToPoint(threatPos + Vector3.up * 1.15f);
            if (bot.Memory != null && bot.Memory.GoalEnemy == null)
            {
                bot.Memory.SetPanicPoint(new PlaceForCheck(threatPos, PlaceForCheckType.danger), false);
            }
        }
        catch
        {
            // Keep raid stable.
        }
    }

    public static bool IsHoldingLineForAlly(BotOwner bot)
    {
        return bot != null && States.TryGet(bot, out var state) && Time.time < state.HoldLineUntil;
    }

    public static bool TriggerFlee(BotOwner bot, Vector3 threatPos, float durationSec, string reason, bool healAfter = false)
    {
        if (!RealisticBotsClientPlugin.EnableFleeBehavior.Value || bot == null || bot.IsDead)
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);

        // Berserk bots push through suppression/fear instead of panic-fleeing.
        if (!healAfter && now < state.BerserkUntil)
        {
            return false;
        }

        // If this bot is actively covering a retreating squadmate, don't panic-flee unless forced to heal.
        if (!healAfter && !state.IsDryDisengaged && now < state.HoldLineUntil)
        {
            return false;
        }

        state.Intent = healAfter ? BotMoraleIntent.RetreatHeal : BotMoraleIntent.Flee;
        state.IntentUntil = now + durationSec;
        state.TargetPos = threatPos;

        if (bot.Memory != null)
        {
            bot.Memory.ShallRunIfNoAmmo = true;
            bot.Memory.SetPanicPoint(new PlaceForCheck(threatPos, PlaceForCheckType.danger), true);
        }

        if (healAfter)
        {
            TriggerSquadCoverFire(bot, threatPos, "retreat to heal");
        }

        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
            RealisticBotsClientPlugin.Log.LogInfo($"BigBrain intent [{state.Intent}] ({reason}) on '{role}' for {durationSec:0}s.");
        }

        return true;
    }

    public static bool TriggerTacticalFlank(BotOwner bot, Vector3 flankPos, Vector3 enemyPos, float durationSec, string reason)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        if (state.IsDryDisengaged || state.IsCrippledDisengaged || state.Intent != BotMoraleIntent.None)
        {
            return false;
        }

        state.Intent = BotMoraleIntent.TacticalFlank;
        state.IntentUntil = now + durationSec;
        state.TargetPos = flankPos;
        RecordCombatMemory(bot, enemyPos, bot.Memory?.GoalEnemy?.Person);

        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            RealisticBotsClientPlugin.Log.LogInfo(
                $"BigBrain intent [TacticalFlank] ({reason}) -> {Vector3.Distance(bot.Position, flankPos):0.0}m on '{GetLowerRole(bot)}'.");
        }

        return true;
    }

    /// <summary>
    /// Tactical squad pairing ("Прикрой!"): when a squadmate retreats to heal or scavenge a weapon,
    /// the closest healthy armed ally holds the line with a brief Berserk/suppression boost instead of fleeing.
    /// </summary>
    public static void TriggerSquadCoverFire(BotOwner retreatingBot, Vector3 threatPos, string reason)
    {
        if (!RealisticBotsClientPlugin.EnableSquadCoverFire.Value || retreatingBot == null)
        {
            return;
        }

        var group = retreatingBot.BotsGroup;
        if (group == null || group.MembersCount <= 1)
        {
            return;
        }

        var now = Time.time;
        var botPos = retreatingBot.Position;
        var bestDistSq = 18f * 18f;
        BotOwner bestAlly = null;

        var count = group.MembersCount;
        for (var i = 0; i < count; i++)
        {
            var member = group.Member(i).AsIl2Cpp<BotOwner>();
            if (member == null || member.IsDead || member.Id == retreatingBot.Id)
            {
                continue;
            }

            var dSq = (member.Position - botPos).sqrMagnitude;
            if (dSq >= bestDistSq)
            {
                continue;
            }

            var mState = States.GetOrCreate(member);
            if (mState.IsDryDisengaged || mState.IsCrippledDisengaged || now < mState.NextCoverFireTime)
            {
                continue;
            }

            if (mState.Intent is BotMoraleIntent.RetreatHeal or BotMoraleIntent.SeekWeapon or BotMoraleIntent.SeekMeds or BotMoraleIntent.Extract or BotMoraleIntent.Surrender
                && now < mState.IntentUntil)
            {
                continue;
            }

            var mRole = member.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
            if (!IsTacticalHealRole(mRole))
            {
                continue;
            }

            var med = BotMedSurvivalHelper.EvaluateMedicalState(member);
            if (med.HpRatio < 0.45f || med.IsCriticallyCrippled)
            {
                continue;
            }

            bestDistSq = dSq;
            bestAlly = member;
        }

        if (bestAlly == null)
        {
            return;
        }

        try
        {
            var allyState = States.GetOrCreate(bestAlly);
            allyState.HoldLineUntil = now + 7.5f;
            allyState.NextCoverFireTime = now + 15f;

            // Cancel any passive calm action so the ally actively covers.
            if (allyState.Intent is BotMoraleIntent.RepackMags or BotMoraleIntent.CombatUpgrade or BotMoraleIntent.Flee)
            {
                ClearIntent(bestAlly);
            }

            var allyAhc = bestAlly.HealthController.AsIl2Cpp<ActiveHealthController>();
            if (allyAhc != null)
            {
                allyAhc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 8f, 3f, 1f, null);
            }

            BotVoiceMap.TrySpeak(bestAlly, VoiceSituation.CoveringAlly, 6f, force: true);

            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                var allyRole = bestAlly.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                var retRole = retreatingBot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                RealisticBotsClientPlugin.Log.LogInfo($"Squad cover-fire: '{allyRole}' covering '{retRole}' ({reason}).");
            }
        }
        catch
        {
            // Keep raid stable.
        }
    }

    /// <summary>
    /// Alerts up to 2 nearby aggressive bots that already know about the player when they hear
    /// the player reload, heal, dry-click, or jam within baseRadiusMeters (attenuated by walls and helmets).
    /// </summary>
    public static void AlertAggressiveBotsOfPlayerVulnerability(Player player, string reason, float baseRadiusMeters)
    {
        if (player == null)
        {
            return;
        }

        var now = Time.time;
        if (now < _nextGlobalPlayerPushTime)
        {
            return;
        }

        var playerPos = player.Position;
        var playerHead = playerPos + Vector3.up * 1.2f;

        var snapshot = GetCachedActiveBots();

        var pushed = 0;
        for (var i = 0; i < snapshot.Count && pushed < 2; i++)
        {
            var bot = snapshot[i];
            if (bot == null || bot.IsDead || BotAiLimiter.IsBotAsleep(bot))
            {
                continue;
            }

            var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
            if (!IsAggressivePushRole(role))
            {
                continue;
            }

            var bState = States.GetOrCreate(bot);
            if (bState.IsDryDisengaged || bState.IsCrippledDisengaged || now < bState.NextPlayerPushTime)
            {
                continue;
            }

            if (bState.Intent is BotMoraleIntent.RetreatHeal or BotMoraleIntent.SeekWeapon or BotMoraleIntent.SeekMeds or BotMoraleIntent.Extract or BotMoraleIntent.Surrender
                && now < bState.IntentUntil)
            {
                continue;
            }

            // Must already be aware of the player (no ESP on stealth players!).
            var goal = bot.Memory?.GoalEnemy;
            if (goal == null || goal.Person == null || goal.Person.Id != player.Id)
            {
                continue;
            }

            // Effective hearing range scales with headgear (active headset vs deafening helmet) and solid walls.
            var gearHearMult = BotGearPerception.GetHearingModifier(bot, AISoundType.step);
            var effectiveRange = baseRadiusMeters * gearHearMult;
            var botHead = bot.Position + Vector3.up * 1.45f;
            var distSq = (botHead - playerHead).sqrMagnitude;
            if (distSq > effectiveRange * effectiveRange)
            {
                continue;
            }

            if (RealisticBotsClientPlugin.EnableWallOcclusionHearing.Value
                && Physics.Linecast(botHead, playerHead, LayersMaskController.HighPolyWithTerrainMask))
            {
                var wallRange = effectiveRange * RealisticBotsClientPlugin.WallOcclusionMultiplier.Value;
                if (distSq > wallRange * wallRange)
                {
                    continue;
                }
            }

            var med = BotMedSurvivalHelper.EvaluateMedicalState(bot);
            if (med.HpRatio < 0.45f || med.IsCriticallyCrippled)
            {
                continue;
            }

            try
            {
                bState.NextPlayerPushTime = now + 18f;
                bState.HoldLineUntil = now + 6f;

                if (bState.Intent is BotMoraleIntent.Flee or BotMoraleIntent.RepackMags or BotMoraleIntent.CombatUpgrade)
                {
                    ClearIntent(bot);
                }

                var botAhc = bot.HealthController.AsIl2Cpp<ActiveHealthController>();
                if (botAhc != null)
                {
                    botAhc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 12f, 4f, 1f, null);
                }

                BotVoiceMap.TrySpeak(bot, VoiceSituation.PushDryEnemy, 6f, force: true);
                pushed++;

                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogInfo(
                        $"Player vulnerability push ({reason}, {Mathf.Sqrt(distSq):0.0}m) -> '{role}' rushing with Berserk!");
                }
            }
            catch
            {
                // Keep raid stable.
            }
        }

        if (pushed > 0)
        {
            _nextGlobalPlayerPushTime = now + 3.0f;
        }
    }

    public static void AlertNearbyAggressiveBotsOfDryEnemy(BotOwner dryBot)
    {
        if (!RealisticBotsClientPlugin.EnablePushDryEnemy.Value || dryBot == null)
        {
            return;
        }

        var pos = dryBot.Position;
        var maxDistSq = 28f * 28f;
        var drySide = dryBot.Profile?.Info?.Side;

        var snapshot = GetCachedActiveBots();

        for (var i = 0; i < snapshot.Count; i++)
        {
            var other = snapshot[i];
            if (other == null || other.IsDead || other.Id == dryBot.Id || BotAiLimiter.IsBotAsleep(other) || other.Profile?.Info?.Side == drySide)
            {
                continue;
            }

            if ((other.Position - pos).sqrMagnitude > maxDistSq)
            {
                continue;
            }

            var role = other.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
            if (!IsAggressivePushRole(role))
            {
                continue;
            }

            try
            {
                ActivateBerserk(other, 15f, "push dry enemy", allowMeleeIfUnarmed: true, voiceOverride: VoiceSituation.PushDryEnemy);
            }
            catch
            {
                // Keep raid stable.
            }
        }
    }

    public static bool MarkEmptyHandled(BotOwner bot)
    {
        var state = States.GetOrCreate(bot);
        if (state.HandledEmpty)
        {
            return false;
        }

        state.HandledEmpty = true;
        return true;
    }

    public static void ResetEmptyHandled(BotOwner bot)
    {
        var state = States.GetOrCreate(bot);
        state.HandledEmpty = false;
        state.IsDryDisengaged = false;
        state.ScavengeTarget = null;
        state.ExfilName = null;
    }

    /// <summary>
    /// Lightweight 1.5s monitor for voices, rearming, crippled/blacked-leg survival,
    /// calm tactical mag repacking, and ruined-armor combat upgrades.
    /// </summary>
    public static void TickBot(BotOwner bot)
    {
        if (bot == null || bot.IsDead || BotAiLimiter.IsBotAsleep(bot))
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        if (now < state.NextTickTime)
        {
            return;
        }

        state.NextTickTime = now + 1.45f + (bot.Id % 11) * 0.05f;
        RegisterBot(bot);
        if (ModCompatibility.NeedsLootIndex)
        {
            BotLootIndex.TickIncremental();
        }
        BotSpawnEffectsHelper.TryApplyOnce(bot);

        var role = GetLowerRole(bot);
        var hasEnemy = bot.Memory?.GoalEnemy != null;
        var botActive = bot.BotState == EBotState.Active;
        var weaponReady = botActive && bot.WeaponManager?.IsReady == true;

        // Safety net 0: Stuck-Hands & Wedged-MedUsing Watchdog!
        // Gate on botActive (NOT WeaponManager.IsReady) because EmptyHandsController / MedsController
        // itself sets WeaponManager.IsReady = false!
        if (botActive && bot.WeaponManager?.Selector?.IsChanging != true)
        {
            var hands = bot.GetPlayer?.HandsController;
            var inMeds = hands != null && hands.AsIl2Cpp<Player.MedsController>() != null;
            var inEmpty = hands != null && hands.AsIl2Cpp<Player.EmptyHandsController>() != null;
            if (inMeds || inEmpty)
            {
                state.MedUsingStuckSince = 0f;
                if (state.HandsStuckSince <= 0f)
                {
                    state.HandsStuckSince = now;
                }

                var stuckDur = now - state.HandsStuckSince;
                var shouldRecover = (inEmpty && stuckDur >= 2.5f)
                    || (inMeds && ((bot.Medecine?.Using != true && stuckDur >= 4.0f) || stuckDur >= 10.5f));
                if (shouldRecover)
                {
                    state.HandsStuckSince = 0f;
                    try
                    {
                        bot.Medecine?.FirstAid?.StopUse();
                        if (!BotWeaponScavenger.TrySwitchToBestLoadedSlot(bot, out _))
                        {
                            bot.WeaponManager?.Selector?.TakePrevWeapon();
                        }

                        if (RealisticBotsClientPlugin.DebugLogging.Value)
                        {
                            RealisticBotsClientPlugin.Log.LogInfo(
                                $"Stuck-hands recovery ({(inMeds ? "MedsController" : "EmptyHands")} {stuckDur:0.0}s) on '{role}'.");
                        }
                    }
                    catch
                    {
                        // Keep tick resilient.
                    }
                }
            }
            else
            {
                state.HandsStuckSince = 0f;

                // If a bot is back to holding a weapon/item (NOT MedsController) yet BotMedecine.Using is still true
                // for >= 3s (e.g. an interrupted heal bypassed AidCallback), clear it so future heals are not blocked.
                if (bot.Medecine?.Using == true)
                {
                    if (state.MedUsingStuckSince <= 0f)
                    {
                        state.MedUsingStuckSince = now;
                    }
                    else if (now - state.MedUsingStuckSince >= 3.0f)
                    {
                        state.MedUsingStuckSince = 0f;
                        try
                        {
                            bot.Medecine?.FirstAid?.StopUse();
                            if (RealisticBotsClientPlugin.DebugLogging.Value)
                            {
                                RealisticBotsClientPlugin.Log.LogInfo(
                                    $"Cleared wedged Medecine.Using flag on '{role}' while holding weapon.");
                            }
                        }
                        catch
                        {
                            // Keep tick resilient.
                        }
                    }
                }
                else
                {
                    state.MedUsingStuckSince = 0f;
                }
            }
        }

        // Safety net 1: bots with NO firearms at all (spawned melee-only / hatchet bots) or melee bosses already holding melee
        // (and with no loaded bullets) must actively run and swing via our BigBrain MeleeRush layer.
        if (weaponReady && HasScabbardMelee(bot) && state.Intent != BotMoraleIntent.MeleeRush && !HasLoadedBulletsInCurrentWeapon(bot))
        {
            var hasFirearm = HasAnyFirearmEquipped(bot);
            var isBossMelee = IsMeleeRushRole(role);
            if (!hasFirearm || (isBossMelee && bot.WeaponManager?.IsMelee == true))
            {
                var goal = bot.Memory?.GoalEnemy;
                var threatAlive = goal != null && goal.Person?.HealthController?.IsAlive == true;
                if (threatAlive)
                {
                    var enemyPos = goal.Person.Position != Vector3.zero ? goal.Person.Position : goal.CurrPosition;
                    if ((enemyPos - bot.Position).sqrMagnitude <= 34f * 34f)
                    {
                        TriggerMeleeRush(
                            bot,
                            durationSec: 20f,
                            reason: !hasFirearm ? "unarmed melee bot" : "boss melee rush",
                            maxChaseDist: 36f,
                            forceBerserk: true);
                        return;
                    }
                }
            }
        }

        // Safety net 2: catch any bot holding a completely dry firearm (0 in gun & 0 compatible mags in rig/pockets).
        // - If another equipped slot HAS ammo (e.g. loaded sidearm in Holster), force an immediate weapon switch
        //   instead of letting vanilla AI sit crouched aiming an empty 0/20 rifle!
        // - If ALL equipped firearms are dry, trigger dry-bot survival / scavenging / melee rush.
        // Gate on botActive (not WeaponManager.IsReady) so a bot recovering from SeekWeapon / EmptyHands still switches!
        if (botActive
            && RealisticBotsClientPlugin.EnableOutOfAmmoPanic.Value
            && !state.IsDryDisengaged
            && state.Intent != BotMoraleIntent.MeleeRush
            && bot.Medecine?.Using != true
            && bot.WeaponManager?.Selector?.IsChanging != true)
        {
            var hasFirearm = HasAnyFirearmEquipped(bot);
            if (hasFirearm && !HasLoadedBulletsInCurrentWeapon(bot))
            {
                var curWeapon = bot.WeaponManager?.CurrentWeapon.AsIl2Cpp<EFT.InventoryLogic.Weapon>();
                var curWeaponDry = curWeapon == null || !BotWeaponScavenger.HasAmmoForWeapon(bot, curWeapon);
                if (curWeaponDry)
                {
                    if (HasAnyAmmoLeft(bot, forceRefresh: true))
                    {
                        if (now >= state.NextDryHandleTime && BotWeaponScavenger.TrySwitchToBestLoadedSlot(bot, out var switchedSlot))
                        {
                            state.NextDryHandleTime = now + 2.5f;
                            BotVoiceMap.TrySpeak(bot, VoiceSituation.DrySwitchSidearm, 8f);
                            if (RealisticBotsClientPlugin.DebugLogging.Value)
                            {
                                RealisticBotsClientPlugin.Log.LogInfo(
                                    $"Dry held-weapon recovery on '{role}' -> switched to loaded {switchedSlot}.");
                            }
                        }
                    }
                    else
                    {
                        BotNoAmmoSelectorPatch.HandleCompletelyDryBot(bot, bot.WeaponManager?.Selector);
                        return;
                    }
                }
            }
        }

        if (hasEnemy)
        {
            state.LastCombatTime = now;
            var goal = bot.Memory.GoalEnemy;
            if (goal != null && goal.CurrPosition != Vector3.zero)
            {
                RecordCombatMemory(bot, goal.CurrPosition, goal.Person);
            }

            if (goal != null && !goal.IsVisible)
            {
                if (state.StandoffSince <= 0f)
                {
                    state.StandoffSince = now;
                }
            }
            else
            {
                state.StandoffSince = 0f;
            }

            if (RealisticBotsClientPlugin.EnableActiveTargetSwitching.Value)
            {
                TrySwitchToCloserVisibleThreat(bot, goal);
            }

            var standoffDuration = state.StandoffSince > 0f ? now - state.StandoffSince : 0f;
            BotTacticalCombat.TickCombatTactics(bot, role, standoffDuration, now);
        }
        else
        {
            state.StandoffSince = 0f;
        }

        if (hasEnemy && !state.WasHasEnemy)
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.FirstContact, 8f);
            state.NextCombatVoiceTime = now + 7f + (float)(Rng.NextDouble() * 6.0);
        }
        else if (!hasEnemy && state.WasHasEnemy)
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.LostVisual, 12f);
        }

        state.WasHasEnemy = hasEnemy;

        // Ongoing live combat chatter, boss war cries, and standoff taunts when enemy hides in cover.
        if (hasEnemy
            && !state.IsDryDisengaged
            && !state.IsCrippledDisengaged
            && ModCompatibility.AllowVoiceChatterAndBanter
            && now >= state.NextCombatVoiceTime)
        {
            var freq = Mathf.Clamp(RealisticBotsClientPlugin.VoiceChatterFrequency.Value, 0.25f, 2.5f);
            var isBoss = BotVoiceMap.IsBossChatterRole(role);
            var standoffDur = state.StandoffSince > 0f ? now - state.StandoffSince : 0f;

            if (state.NextCombatVoiceTime > 0f)
            {
                VoiceSituation combatSituation;
                if (standoffDur >= 5.5f && Rng.NextDouble() < 0.60)
                {
                    combatSituation = VoiceSituation.CombatTauntStandoff;
                }
                else if (isBoss)
                {
                    combatSituation = VoiceSituation.BossWarCry;
                }
                else
                {
                    combatSituation = VoiceSituation.CombatChatter;
                }

                BotVoiceMap.TrySpeak(bot, combatSituation, isBoss ? 6.5f : 8.5f);
            }

            var baseMin = isBoss ? 7f : 9.5f;
            var baseSpan = isBoss ? 6.5 : 8.5;
            state.NextCombatVoiceTime = now + (baseMin + (float)(Rng.NextDouble() * baseSpan)) / freq;
        }

        // Organic patrol mumbling, muttering, coughing, and quiet tactical check-ins when out of combat.
        if (!hasEnemy && !state.IsDryDisengaged && !state.IsCrippledDisengaged && now >= state.NextAmbientVoiceTime)
        {
            var freq = Mathf.Clamp(RealisticBotsClientPlugin.VoiceChatterFrequency.Value, 0.25f, 2.5f);
            var chatterEnabled = ModCompatibility.AllowVoiceChatterAndBanter;

            if (state.NextAmbientVoiceTime > 0f && RealisticBotsClientPlugin.EnableExpandedVoices.Value)
            {
                BotVoiceMap.TrySpeak(bot, VoiceSituation.IdleAmbient, chatterEnabled ? 12f : 20f);
            }

            var minDelay = chatterEnabled ? 15f : 35f;
            var spanDelay = chatterEnabled ? 17.0 : 40.0;
            state.NextAmbientVoiceTime = now + (minDelay + (float)(Rng.NextDouble() * spanDelay)) / freq;
        }

        // Check if dry bot rearmed (via our scavenge or Looting Bots); don't abort an active cover-repack after just 1-4 rounds!
        if ((state.HandledEmpty || state.IsDryDisengaged)
            && state.Intent != BotMoraleIntent.RepackMags
            && now - state.LastAmmoCheckTime >= 2.5f
            && HasAnyAmmoLeft(bot, forceRefresh: true))
        {
            ClearIntent(bot, clearDryState: true);
            BotVoiceMap.TrySpeak(bot, VoiceSituation.BackInFight, 5f, force: true);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"Bot '{role}' rearmed with usable ammo -> back in fight!");
            }

            return;
        }

        // Skip secondary checks while already executing an active BigBrain survival intent.
        if (state.Intent != BotMoraleIntent.None && now < state.IntentUntil)
        {
            return;
        }

        // Crippled / limping / heavy-bleed / combat-stim survival monitor.
        if (RealisticBotsClientPlugin.EnableCrippledSurvival.Value && now >= state.NextMedCheckTime)
        {
            state.NextMedCheckTime = now + 4.5f;
            var med = BotMedSurvivalHelper.EvaluateMedicalState(bot);

            if (state.IsCrippledDisengaged && !med.IsCriticallyCrippled)
            {
                state.IsCrippledDisengaged = false;
            }

            if (IsMeleeRushRole(role))
            {
                // Melee bosses (Tagilla/Killa/Kolontay) pop combat stimulators (Propital/Zagustin/eTG-c) right in combat
                // when wounded/bleeding instead of dying with unused stims, and heal/cure bleeds once calm out of combat.
                var needsBossStim = med.HpRatio < 0.72f || med.HasHeavyBleed || med.HasLightBleed || med.NeedsPainkiller;
                if (needsBossStim && now >= state.NextHealTime)
                {
                    var stims = bot.Medecine?.Stimulators;
                    if (stims != null && stims.CanUseNow() && bot.WeaponManager?.Reload?.Reloading != true)
                    {
                        try
                        {
                            stims.TryApply(true, null, null);
                            state.NextHealTime = now + 12f;
                            BotMedSurvivalHelper.InvalidateMedicalCache(bot);
                            if (RealisticBotsClientPlugin.DebugLogging.Value)
                            {
                                RealisticBotsClientPlugin.Log.LogInfo(
                                    $"Boss '{role}' popped combat stim (hp={med.HpRatio:P0}, hb={med.HasHeavyBleed}, bl={med.HasBlackedLeg}).");
                            }
                        }
                        catch
                        {
                            // Keep boss tick safe.
                        }
                    }
                    else if (!hasEnemy && now - state.LastCombatTime >= 6f && med.NeedsMedicalAttention)
                    {
                        if (TryHandleMedicalNeed(bot, state, med, role))
                        {
                            return;
                        }
                    }
                }
            }
            else if (med.NeedsMedicalAttention)
            {
                if (TryHandleMedicalNeed(bot, state, med, role))
                {
                    return;
                }
            }
        }

        // Calm post-combat behaviors (only when genuinely out of combat, healthy, and armed).
        var calmDuration = now - state.LastCombatTime;
        // Bots reduced to a sidearm (primary rifle missing/dry) search nearby corpses for a loaded rifle much sooner (5s calm, 26m radius)!
        var onSidearmOnly = !hasEnemy && calmDuration >= 5f && !state.IsDryDisengaged && !state.IsCrippledDisengaged
            && bot.WeaponManager?.Selector?.LastEquipmentSlot == EFT.InventoryLogic.EquipmentSlot.Holster;
        if (onSidearmOnly
            && ModCompatibility.AllowCombatGearUpgrade
            && now >= state.NextUpgradeCheckTime
            && BotWeaponScavenger.TryFindCombatUpgradeTarget(bot, 26f, state.FailedScavengeIds, out var sidearmUpgrade))
        {
            state.NextUpgradeCheckTime = now + 14f;
            state.ScavengeTarget = sidearmUpgrade;
            state.Intent = BotMoraleIntent.CombatUpgrade;
            state.IntentUntil = now + 18f;
            state.TargetPos = sidearmUpgrade.NavPos;
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"BigBrain intent [CombatUpgrade] (sidearm -> rifle, {Vector3.Distance(bot.Position, sidearmUpgrade.NavPos):0.0}m) on '{role}'.");
            }

            return;
        }

        if (!hasEnemy && calmDuration >= 15f && !state.IsDryDisengaged && !state.IsCrippledDisengaged)
        {
            // 1. Tactical magazine repacking (only when truly calm >=18s and no enemies nearby; short 6s cap).
            if (ModCompatibility.AllowTacticalMagRepack
                && calmDuration >= 18f
                && now >= state.NextRepackCheckTime
                && BotWeaponScavenger.CanRepackAnyMag(bot)
                && !HasCloseVisibleEnemy(bot, 22f, out _, out _))
            {
                state.NextRepackCheckTime = now + 35f;
                state.Intent = BotMoraleIntent.RepackMags;
                state.IntentUntil = now + 6.0f;
                state.TargetPos = bot.Position;
                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogInfo($"BigBrain intent [RepackMags] on '{role}'.");
                }

                return;
            }

            // 2. Post-combat ruined armor / weak scav weapon upgrade from nearby corpse.
            if (ModCompatibility.AllowCombatGearUpgrade
                && now >= state.NextUpgradeCheckTime
                && BotWeaponScavenger.TryFindCombatUpgradeTarget(bot, 18f, state.FailedScavengeIds, out var upgradeTarget))
            {
                state.NextUpgradeCheckTime = now + 45f;
                state.ScavengeTarget = upgradeTarget;
                state.Intent = BotMoraleIntent.CombatUpgrade;
                state.IntentUntil = now + 16f;
                state.TargetPos = upgradeTarget.NavPos;
                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogInfo(
                        $"BigBrain intent [CombatUpgrade] ({upgradeTarget.Kind}, {Vector3.Distance(bot.Position, upgradeTarget.NavPos):0.0}m) on '{role}'.");
                }
            }
        }
    }

    private static void TrySwitchToCloserVisibleThreat(BotOwner bot, EnemyInfo currentGoal)
    {
        if (bot == null || bot.IsDead || currentGoal == null)
        {
            return;
        }

        var infos = bot.EnemiesController?.EnemyInfos;
        if (infos == null || infos.Count <= 1)
        {
            return;
        }

        try
        {
            var botPos = bot.Position;
            var headPos = botPos + Vector3.up * 1.35f;
            var curPos = currentGoal.CurrPosition != Vector3.zero
                ? currentGoal.CurrPosition
                : (currentGoal.Person != null ? currentGoal.Person.Position : Vector3.zero);
            var curDist = curPos != Vector3.zero ? Vector3.Distance(botPos, curPos) : 999f;

            // Only override if current target isn't visible, OR is >11m away while someone else is right in our face.
            if (currentGoal.IsVisible && curDist <= 11f)
            {
                return;
            }

            EnemyInfo bestInfo = null;
            var bestDist = Mathf.Min(16f, curDist - 4.0f);
            if (bestDist < 3f)
            {
                return;
            }

            var bestDistSq = bestDist * bestDist;
            var currentGoalPtr = currentGoal.Pointer;
            foreach (var kv in infos)
            {
                var person = kv.Key;
                var info = kv.Value;
                if (person == null || info == null || info.Pointer == currentGoalPtr)
                {
                    continue;
                }

                if (person.HealthController?.IsAlive != true)
                {
                    continue;
                }

                var dSq = (person.Position - botPos).sqrMagnitude;
                if (dSq >= bestDistSq)
                {
                    continue;
                }

                if (!Physics.Linecast(headPos, person.Position + Vector3.up * 1.2f, LayersMaskController.HighPolyWithTerrainMask))
                {
                    bestDistSq = dSq;
                    bestInfo = info;
                }
            }

            if (bestInfo != null && bot.Memory != null)
            {
                var targetPos = bestInfo.Person != null ? bestInfo.Person.Position : bestInfo.CurrPosition;
                if (bestInfo.IsVisible || bestInfo.HaveSeen)
                {
                    bot.Memory.GoalEnemy = bestInfo;
                }

                if (targetPos != Vector3.zero)
                {
                    RecordCombatMemory(bot, targetPos, bestInfo.Person);
                    bot.Steering?.LookToPoint(targetPos + Vector3.up * 1.15f);
                }
            }
        }
        catch
        {
            // Keep raid stable.
        }
    }

    private static bool TryHandleMedicalNeed(BotOwner bot, BotRuntimeState state, BotMedicalStatus med, string role)
    {
        var now = Time.time;
        var threatPos = GetThreatPosition(bot, bot.Position + bot.LookDirection * 12f);

        // If bot is dry, prioritize finding a weapon unless critically low (<30% HP) or heavy bleeding.
        if (state.IsDryDisengaged && med.HpRatio >= 0.30f && !med.HasHeavyBleed)
        {
            return false;
        }

        var calmDuration = Mathf.Max(0f, now - state.LastCombatTime);
        var hasPainkiller = med.NeedsPainkiller && BotMedSurvivalHelper.HasUsablePainkiller(bot, out _);
        var needsLightBleedNow = med.HasLightBleed && (calmDuration >= 6f || med.HpRatio < 0.72f);
        var needsFractureNow = med.HasFracture && calmDuration >= 8f;
        var hasHealMed = (med.HpRatio < 0.45f || med.HasHeavyBleed || needsLightBleedNow || needsFractureNow)
            && BotMedSurvivalHelper.HasUsableHealOrBleedMed(bot, med);

        // 1. Bot HAS the right painkiller or medkit/hemostatic -> retreat & heal ONLY when safe enough and off cooldown!
        if (hasPainkiller || hasHealMed)
        {
            if (now < state.NextHealTime)
            {
                return false;
            }

            // Never turn your back to heal when an enemy is within 18m with LOS, unless critically dying or heavy bleed.
            var criticalUrgency = med.HpRatio < 0.25f || med.HasHeavyBleed;
            if (!criticalUrgency && HasCloseVisibleEnemy(bot, 18f, out _, out _))
            {
                return false;
            }

            var reason = hasPainkiller ? "blacked leg painkiller retreat" : $"wounded heal ({med.HpRatio:P0})";
            TriggerFlee(bot, threatPos, 6.5f, reason, healAfter: true);
            return true;
        }

        // 2. Bot genuinely LACKS the needed med/painkiller!
        //    Only search nearby corpses when allowed (disabled on Fika hosts to prevent corpse desync),
        //    critically wounded/bleeding, OR calm with a blacked leg within 16m.
        var shouldSearchMeds = ModCompatibility.AllowCorpseMedScavenge
            && (med.IsCriticallyCrippled || (med.NeedsPainkiller && calmDuration >= 8f));
        if (shouldSearchMeds)
        {
            var searchRadius = med.IsCriticallyCrippled
                ? Mathf.Min(30f, RealisticBotsClientPlugin.ScavengeSearchRadiusMeters.Value)
                : 16f;
            if (BotMedSurvivalHelper.TryFindCorpseOrLooseMeds(
                bot,
                threatPos,
                searchRadius,
                med.NeedsPainkiller,
                med.HpRatio < 0.50f || med.HasHeavyBleed || med.HasLightBleed,
                state.FailedMedIds,
                out var medTarget))
            {
                state.MedTarget = medTarget;
                state.Intent = BotMoraleIntent.SeekMeds;
                state.IntentUntil = now + 20f;
                state.TargetPos = medTarget.NavPos;
                BotVoiceMap.TrySpeak(bot, VoiceSituation.WoundedHeavy, 8f);
                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogInfo(
                        $"BigBrain intent [SeekMeds] (pk={medTarget.IsPainkiller}, {Vector3.Distance(bot.Position, medTarget.NavPos):0.0}m) on '{role}'.");
                }

                return true;
            }
        }

        // 3. Critically crippled (<25% HP or heavy bleed) AND zero usable meds nearby -> Extract!
        //    Only disengage permanently if we actually own extraction (otherwise release cleanly to ORBIT/vanilla).
        if (med.IsCriticallyCrippled && ModCompatibility.AllowExtractWhenDry)
        {
            state.IsCrippledDisengaged = true;
            return ContinueCrippledBehaviorInternal(bot, state);
        }

        return false;
    }

    public static bool ContinueCrippledBehavior(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        return ContinueCrippledBehaviorInternal(bot, States.GetOrCreate(bot));
    }

    private static bool ContinueCrippledBehaviorInternal(BotOwner bot, BotRuntimeState state)
    {
        var med = BotMedSurvivalHelper.EvaluateMedicalState(bot);
        if (!med.IsCriticallyCrippled)
        {
            state.IsCrippledDisengaged = false;
            return false;
        }

        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        var threatPos = GetThreatPosition(bot, bot.Position + bot.LookDirection * 12f);

        // If the bot picked up meds or painkillers and heal cooldown is ready, heal right away instead of extracting.
        if (Time.time >= state.NextHealTime
            && ((med.NeedsPainkiller && BotMedSurvivalHelper.HasUsablePainkiller(bot, out _))
                || BotMedSurvivalHelper.HasUsableHealOrBleedMed(bot, med)))
        {
            TriggerFlee(bot, threatPos, 8f, "crippled bot found meds -> heal", healAfter: true);
            return true;
        }

        if (!ModCompatibility.AllowExtractWhenDry)
        {
            state.IsCrippledDisengaged = false;
            ClearIntent(bot);
            return false;
        }

        if (BotExfilHelper.TryPickExfilPoint(bot, threatPos, state.LastFailedExfilPos, out var exfilPos, out var exfilName))
        {
            state.Intent = BotMoraleIntent.Extract;
            state.IntentUntil = Time.time + 110f;
            state.TargetPos = exfilPos;
            state.ExfilName = exfilName;
            BotVoiceMap.TrySpeak(bot, VoiceSituation.Extracting, 10f);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"BigBrain intent [Extract] (crippled, hp={med.HpRatio:P0}, blackLeg={med.HasBlackedLeg}, bleed={med.HasHeavyBleed}) -> '{exfilName}' on '{role}'.");
            }

            return true;
        }

        var fleeDist = RealisticBotsClientPlugin.FleeDistanceMeters.Value;
        if ((bot.Position - threatPos).sqrMagnitude < fleeDist * fleeDist)
        {
            TriggerFlee(bot, threatPos, 10f, "crippled fallback flee");
            return true;
        }

        state.IsCrippledDisengaged = false;
        ClearIntent(bot);
        return false;
    }

    /// <summary>
    /// Activates genuine AI Berserk mode: applies EFT's Berserk health effect, suppresses panic-fleeing,
    /// switches tactic to Attack, shouts a war cry, and if the bot has no loaded firearm (or is melee-only)
    /// immediately launches the active BigBrain MeleeRush layer.
    /// </summary>
    public static void ActivateBerserk(
        BotOwner bot,
        float durationSec,
        string reason,
        bool allowMeleeIfUnarmed = true,
        VoiceSituation? voiceOverride = null)
    {
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        state.BerserkUntil = Mathf.Max(state.BerserkUntil, now + durationSec);

        try
        {
            var ahc = bot.HealthController.AsIl2Cpp<ActiveHealthController>();
            if (ahc != null)
            {
                ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, durationSec, 5f, 1f, null);
            }

            if (state.Intent is BotMoraleIntent.Flee or BotMoraleIntent.Surrender)
            {
                ClearIntent(bot, clearDryState: false);
            }

            bot.Tactic?.SetTactic(BotsGroup.BotCurrentTactic.Attack);
        }
        catch
        {
            // Keep raid stable.
        }

        var isUnarmedOrMelee = !HasLoadedBulletsInCurrentWeapon(bot)
            && (!HasAnyFirearmEquipped(bot)
                || bot.WeaponManager?.IsMelee == true
                || !HasAnyAmmoLeft(bot, forceRefresh: false));

        BotVoiceMap.TrySpeak(bot, voiceOverride ?? (isUnarmedOrMelee ? VoiceSituation.MeleeRush : VoiceSituation.Berserk), 3f, force: true);

        if (allowMeleeIfUnarmed && isUnarmedOrMelee && HasScabbardMelee(bot))
        {
            TriggerMeleeRush(bot, durationSec, $"berserk ({reason})", maxChaseDist: 32f, forceBerserk: false);
        }
        else if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            RealisticBotsClientPlugin.Log.LogInfo($"AI Berserk activated on '{GetLowerRole(bot)}' for {durationSec:0}s ({reason}).");
        }
    }

    /// <summary>
    /// Enters the active BigBrain MeleeRush layer so ANY bot role (Tagilla, PMC, Scav, unarmed hatchet bot)
    /// actually sprints at its enemy and swings its melee weapon instead of idling on a non-melee vanilla brain.
    /// </summary>
    public static bool TriggerMeleeRush(
        BotOwner bot,
        float durationSec,
        string reason,
        float maxChaseDist = 24f,
        bool forceBerserk = true)
    {
        if (bot == null || bot.IsDead || !HasScabbardMelee(bot))
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);

        state.Intent = BotMoraleIntent.MeleeRush;
        state.IntentUntil = Mathf.Max(state.IntentUntil, now + durationSec);
        state.DesperateMeleeUntil = now + durationSec;
        state.MeleeMaxChaseDist = maxChaseDist;
        state.IsDryDisengaged = false;
        state.ScavengeTarget = null;
        state.MedTarget = null;

        if (forceBerserk)
        {
            state.BerserkUntil = Mathf.Max(state.BerserkUntil, now + durationSec);
            try
            {
                var ahc = bot.HealthController.AsIl2Cpp<ActiveHealthController>();
                if (ahc != null)
                {
                    ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, durationSec, 5f, 1f, null);
                }
            }
            catch
            {
                // Ignore health effect failures.
            }
        }

        try
        {
            bot.Tactic?.SetTactic(BotsGroup.BotCurrentTactic.Attack);
            if (bot.WeaponManager?.IsMelee != true)
            {
                bot.WeaponManager?.Selector?.ChangeToMelee();
            }
        }
        catch
        {
            // MeleeRush update loop will retry switching if hands were busy.
        }

        BotVoiceMap.TrySpeak(bot, VoiceSituation.MeleeRush, 3f, force: true);
        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            RealisticBotsClientPlugin.Log.LogInfo(
                $"BigBrain intent [MeleeRush] ({reason}) on '{GetLowerRole(bot)}' for {durationSec:0}s (maxDist={maxChaseDist:0}m).");
        }

        return true;
    }

    public static void FinishMeleeRush(BotOwner bot, bool enemyStillClose)
    {
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var state = States.GetOrCreate(bot);
        var now = Time.time;
        state.DesperateMeleeUntil = 0f;
        state.NextDesperateMeleeTime = now + (enemyStillClose ? 14f : 8f);
        if (state.Intent == BotMoraleIntent.MeleeRush)
        {
            state.Intent = BotMoraleIntent.None;
            state.IntentUntil = 0f;
        }

        var role = GetLowerRole(bot);
        if (HasAnyFirearmEquipped(bot) && !HasAnyAmmoLeft(bot, forceRefresh: true) && !IsMeleeRushRole(role))
        {
            HandleDryNonMeleeBot(bot, role);
        }
    }

    /// <summary>
    /// Allows a bot that runs completely dry (or has no firearm at all) near an alive enemy to enter our
    /// active BigBrain MeleeRush + Berserk charge instead of turning its back point-blank or freezing with a knife.
    /// </summary>
    public static bool TryTriggerDesperateMeleeRush(BotOwner bot, BotWeaponSelector selector, string lowerRole, bool corneredAtExtract = false)
    {
        if (bot == null || bot.IsDead || !HasScabbardMelee(bot))
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);

        // Already mid-rush -> keep active MeleeRush layer running.
        if (state.Intent == BotMoraleIntent.MeleeRush && now < state.IntentUntil)
        {
            return true;
        }

        var hasFirearm = HasAnyFirearmEquipped(bot);
        var isBerserk = now < state.BerserkUntil;
        var isBossMelee = IsMeleeRushRole(lowerRole);

        if (!isBossMelee && hasFirearm && !isBerserk && now < state.NextDesperateMeleeTime)
        {
            return false;
        }

        var goal = bot.Memory?.GoalEnemy;
        IPlayer targetPlayer = goal != null && goal.Person?.HealthController?.IsAlive == true ? goal.Person : null;
        var enemyPos = Vector3.zero;
        if (targetPlayer != null)
        {
            enemyPos = targetPlayer.Position != Vector3.zero ? targetPlayer.Position : goal.CurrPosition;
        }
        else if (TryGetLiveThreat(bot, out var remembered, out var rememberedPos))
        {
            targetPlayer = remembered;
            enemyPos = rememberedPos;
        }

        if (targetPlayer == null || enemyPos == Vector3.zero)
        {
            return false;
        }

        // Cowards still melee-rush if they have no firearm at all, are in Berserk, or are cornered point-blank.
        if (IsCowardRole(lowerRole) && hasFirearm && !isBerserk && !corneredAtExtract)
        {
            var sqrDist = (enemyPos - bot.Position).sqrMagnitude;
            if (sqrDist > 6.5f * 6.5f)
            {
                return false;
            }
        }

        var med = BotMedSurvivalHelper.EvaluateMedicalState(bot);
        var minHp = (!hasFirearm || isBossMelee || isBerserk) ? 0.10f : (corneredAtExtract ? 0.25f : 0.45f);
        if (med.HpRatio < minHp || (hasFirearm && !isBerserk && !isBossMelee && med.NeedsPainkiller))
        {
            return false;
        }

        var maxTriggerDist = (!hasFirearm || isBossMelee) ? 32f : (isBerserk ? 24f : (corneredAtExtract ? 10f : 12f));
        if ((enemyPos - bot.Position).sqrMagnitude > maxTriggerDist * maxTriggerDist)
        {
            return false;
        }

        var chaseDist = (!hasFirearm || isBossMelee || isBerserk) ? 34f : 18f;
        var duration = (!hasFirearm || isBossMelee || isBerserk) ? 20f : 12f;
        return TriggerMeleeRush(bot, duration, !hasFirearm ? "unarmed melee rush" : "desperate CQB melee rush", chaseDist, forceBerserk: true);
    }

    public static void HandleDryNonMeleeBot(BotOwner bot, string lowerRole)
    {
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        state.IsDryDisengaged = true;

        if (state.Intent is BotMoraleIntent.SeekWeapon or BotMoraleIntent.Extract or BotMoraleIntent.Surrender
            && now < state.IntentUntil)
        {
            return;
        }

        if (now < state.NextDryHandleTime)
        {
            return;
        }

        state.NextDryHandleTime = now + 5.0f;

        if (MarkEmptyHandled(bot))
        {
            AlertNearbyAggressiveBotsOfDryEnemy(bot);
        }

        ContinueDryBehaviorInternal(bot, state, lowerRole);
    }

    public static bool ContinueDryBehavior(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        return ContinueDryBehaviorInternal(bot, States.GetOrCreate(bot), null);
    }

    private static bool ContinueDryBehaviorInternal(BotOwner bot, BotRuntimeState state, string lowerRole)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        if (HasAnyAmmoLeft(bot, forceRefresh: true))
        {
            ClearIntent(bot, clearDryState: true);
            return false;
        }

        var now = Time.time;
        var role = lowerRole ?? bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        var threatPos = GetThreatPosition(bot, bot.Position + bot.LookDirection * 12f);

        // 1. Cornered unarmed coward -> Surrender.
        if (RealisticBotsClientPlugin.EnableCorneredSurrender.Value
            && IsCowardRole(role)
            && (bot.Position - threatPos).sqrMagnitude < 16f * 16f
            && !HasEscapeSpace(bot, threatPos))
        {
            state.Intent = BotMoraleIntent.Surrender;
            state.IntentUntil = now + 12f;
            state.TargetPos = threatPos;
            BotVoiceMap.TrySpeak(bot, VoiceSituation.SurrenderCornered, 6f, force: true);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"BigBrain intent [Surrender] (cornered & dry) on '{role}'.");
            }

            return true;
        }

        // 2. Search nearby corpses / ground for a loaded weapon or compatible ammo.
        if (ModCompatibility.AllowCorpseWeaponScavenge
            && now >= state.NextScavengeRescanTime
            && BotWeaponScavenger.TryFindWeaponOrAmmoTarget(
                bot,
                threatPos,
                RealisticBotsClientPlugin.ScavengeSearchRadiusMeters.Value,
                state.FailedScavengeIds,
                out var scavengeTarget))
        {
            state.ScavengeTarget = scavengeTarget;
            state.Intent = BotMoraleIntent.SeekWeapon;
            state.IntentUntil = now + 22f;
            state.TargetPos = scavengeTarget.NavPos;
            state.NextScavengeRescanTime = now + 4f;
            BotVoiceMap.TrySpeak(bot, VoiceSituation.OutOfAmmoSeekCorpse, 6f, force: true);
            TriggerSquadCoverFire(bot, threatPos, "dry weapon scavenge");

            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"BigBrain intent [SeekWeapon] ({scavengeTarget.Kind}, {Vector3.Distance(bot.Position, scavengeTarget.NavPos):0.0}m) on '{role}'.");
            }

            return true;
        }

        // 2b. If safely behind cover (>=20m from unseen threat) and carrying loose compatible rounds + an empty rig/pocket mag,
        //     pack rounds into the magazine in cover so the bot can reload and re-enter the fight!
        var goalEnemy = bot.Memory?.GoalEnemy;
        var safeToRepack = goalEnemy == null
            || (!goalEnemy.IsVisible && (bot.Position - threatPos).sqrMagnitude >= 20f * 20f);
        if (ModCompatibility.AllowTacticalMagRepack
            && now >= state.NextRepackCheckTime
            && safeToRepack
            && BotWeaponScavenger.CanRepackAnyMag(bot))
        {
            state.Intent = BotMoraleIntent.RepackMags;
            state.IntentUntil = now + 8f;
            state.NextRepackCheckTime = now + 18f;
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"BigBrain intent [RepackMags] (dry bot packing loose ammo in cover) on '{role}'.");
            }

            return true;
        }

        // 3. No usable weapon nearby -> route to an open extract (deferred to ORBIT when installed).
        if (ModCompatibility.AllowExtractWhenDry
            && BotExfilHelper.TryPickExfilPoint(bot, threatPos, state.LastFailedExfilPos, out var exfilPos, out var exfilName))
        {
            state.Intent = BotMoraleIntent.Extract;
            state.IntentUntil = now + 90f;
            state.TargetPos = exfilPos;
            state.ExfilName = exfilName;
            state.NextScavengeRescanTime = now + 12f;

            if (bot.Memory != null)
            {
                bot.Memory.ShallRunIfNoAmmo = true;
            }

            BotVoiceMap.TrySpeak(bot, VoiceSituation.Extracting, 8f, force: true);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"BigBrain intent [Extract] -> '{exfilName}' ({Vector3.Distance(bot.Position, exfilPos):0.0}m) on '{role}'.");
            }

            return true;
        }

        // 4. Fallback: flee only if the threat is still within flee range; otherwise release BigBrain
        //    priority 76 cleanly so ORBIT / vanilla can route the bot instead of tight-looping Flee every frame.
        var fleeDist = RealisticBotsClientPlugin.FleeDistanceMeters.Value;
        if ((bot.Position - threatPos).sqrMagnitude < fleeDist * fleeDist)
        {
            TriggerFlee(bot, threatPos, 8f, "all weapons dry (fallback)");
            BotVoiceMap.TrySpeak(bot, VoiceSituation.OutOfAmmoFlee, 6f, force: true);
            return true;
        }

        state.NextDryHandleTime = now + 15f;
        ClearIntent(bot, clearDryState: false);
        return false;
    }

    private static bool HasEscapeSpace(BotOwner bot, Vector3 threatPos)
    {
        var away = bot.Position - threatPos;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
        {
            return false;
        }

        away.Normalize();
        var candidate = bot.Position + away * 10f;
        return NavMesh.SamplePosition(candidate, out var hit, 5f, NavMesh.AllAreas)
            && (hit.position - bot.Position).sqrMagnitude > 25f;
    }

    public static bool TryExecuteHealOrPainkiller(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        if (now < state.NextHealTime)
        {
            return false;
        }

        try
        {
            var med = BotMedSurvivalHelper.EvaluateMedicalState(bot);

            // Priority 1: Heavy bleed -> dedicated hemostatic (CALOK-B / CAT / Esmarch) first so AFAK/IFAK isn't burned for 175 HP!
            if (med.HasHeavyBleed && BotMedSurvivalHelper.TryUseDedicatedBleedCure(bot, heavyBleed: true))
            {
                state.NextHealTime = now + 8f;
                BotVoiceMap.TrySpeak(bot, VoiceSituation.BleedOrFracture, 8f, force: true);
                return true;
            }

            // Priority 2: Blacked leg without painkiller -> pop painkiller / stimulator so the bot can move!
            if (med.NeedsPainkiller && BotMedSurvivalHelper.TryUsePainkiller(bot))
            {
                state.NextHealTime = now + 10f;
                BotVoiceMap.TrySpeak(bot, VoiceSituation.BleedOrFracture, 8f);
                return true;
            }

            // Priority 3: Light bleed -> dedicated bandage first!
            if (med.HasLightBleed && BotMedSurvivalHelper.TryUseDedicatedBleedCure(bot, heavyBleed: false))
            {
                state.NextHealTime = now + 8f;
                BotVoiceMap.TrySpeak(bot, VoiceSituation.RetreatHeal, 8f);
                return true;
            }

            // Priority 4: FirstAid medkit for HP / fallback bleed cure (refresh first so depleted 12/400 AFAK switches to IFAK!).
            var firstAid = bot.Medecine?.FirstAid;
            if (firstAid != null && firstAid.CanUseByTime())
            {
                firstAid.RefreshMeds();
                if (firstAid.Damaged && firstAid.Have2Do)
                {
                    state.NextHealTime = now + 16f;
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.RetreatHeal, 8f, force: true);
                    firstAid.TryApplyToCurrentPart(null, null);
                    return true;
                }
            }

            // Priority 5: Splint fracture when calm.
            if (med.HasFracture && GetCalmDuration(bot) >= 6f && BotMedSurvivalHelper.TryUseDedicatedSplint(bot))
            {
                state.NextHealTime = now + 10f;
                BotVoiceMap.TrySpeak(bot, VoiceSituation.BleedOrFracture, 8f);
                return true;
            }
        }
        catch
        {
            // Keep raid stable.
        }

        return false;
    }
}

public sealed class BotTickPatch : ModulePatch
{
    private static float _nextErrorLogTime;

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotOwner), nameof(BotOwner.UpdateManual));
    }

    [PatchPostfix]
    private static void Postfix(BotOwner __instance)
    {
        if (!ModCompatibility.ShouldRunBotAi)
        {
            return;
        }

        try
        {
            BotFleeController.TickBot(__instance);
        }
        catch (Exception ex)
        {
            var now = Time.time;
            if (now >= _nextErrorLogTime)
            {
                _nextErrorLogTime = now + 10f;
                RealisticBotsClientPlugin.Log?.LogWarning($"BotTickPatch error: {ex.Message}");
            }
        }
    }
}
