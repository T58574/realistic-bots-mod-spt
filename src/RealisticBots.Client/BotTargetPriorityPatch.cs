using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Tracks live per-attacker threat activity (hits taken & gunfire near bots) so PMCs,
/// bosses, and scavs immediately drop passive observers and engage whoever is actively
/// shooting or damaging them, with hysteresis to avoid spin-thrashing in crossfire.
/// Also records recent player/bot gunfire timestamps for darkness & bush vision giveaways.
/// </summary>
public static class BotTargetPriorityTracker
{
    private sealed class ThreatRecord
    {
        public float LastHitUsTime = -999f;
        public float LastShotNearUsTime = -999f;
        public float RecentDamage;
    }

    private sealed class BotPriorityState
    {
        public readonly Dictionary<int, ThreatRecord> Threats = new(6);
        public int ForcedTargetId = -1;
        public float ForcedUntil;
        public float NextForcedSyncTime;
        public float LastSwitchTime = -999f;
        public float NextEvalTime;
    }

    private sealed class GlobalShotRecord
    {
        public float LastAnyShotTime = -999f;
        public float LastLoudShotTime = -999f;
    }

    private static readonly BotIdStateStore<BotPriorityState> BotStates = new();
    private static readonly Dictionary<int, GlobalShotRecord> GlobalShots = new(32);
    private static readonly object GlobalShotsLock = new();
    private static volatile bool _hasAnyGlobalShots;

    static BotTargetPriorityTracker()
    {
        BotStateRegistry.RegisterClearAction(() =>
        {
            _hasAnyGlobalShots = false;
            lock (GlobalShotsLock)
            {
                GlobalShots.Clear();
            }
        });
    }

    public static void RecordGlobalShot(IPlayer shooter, bool isUnsuppressed)
    {
        if (shooter == null)
        {
            return;
        }

        var now = Time.time;
        var id = shooter.Id;
        lock (GlobalShotsLock)
        {
            if (!GlobalShots.TryGetValue(id, out var rec))
            {
                rec = new GlobalShotRecord();
                GlobalShots[id] = rec;
            }

            rec.LastAnyShotTime = now;
            if (isUnsuppressed)
            {
                rec.LastLoudShotTime = now;
            }
        }

        _hasAnyGlobalShots = true;
    }

    public static bool FiredRecently(int playerId, float windowSeconds, bool unsuppressedOnly)
    {
        if (!_hasAnyGlobalShots)
        {
            return false;
        }

        var now = Time.time;
        lock (GlobalShotsLock)
        {
            if (!GlobalShots.TryGetValue(playerId, out var rec))
            {
                return false;
            }

            var t = unsuppressedOnly ? rec.LastLoudShotTime : rec.LastAnyShotTime;
            return now - t <= windowSeconds;
        }
    }

    public static void RecordEnemyShotNearBot(BotOwner bot, IPlayer shooter, float sqrDist)
    {
        if (bot == null || bot.IsDead || shooter == null || sqrDist > 45f * 45f)
        {
            return;
        }

        var enemies = bot.EnemiesController;
        if (enemies == null || !enemies.IsEnemy(shooter))
        {
            return;
        }

        var state = BotStates.GetOrCreate(bot);
        var rec = GetOrCreateThreat(state, shooter.Id);
        rec.LastShotNearUsTime = Time.time;
    }

    /// <summary>
    /// Called from BotMemory.GetHit: immediately switches GoalEnemy to the active attacker
    /// whenever the current GoalEnemy is passive (hasn't shot/hit us recently) or not visible.
    /// </summary>
    public static void OnBotHitBy(BotOwner bot, IPlayer attacker, float damage)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableSmartTargetPriority.Value
            || bot == null
            || bot.IsDead
            || attacker == null)
        {
            return;
        }

        try
        {
            var selfPlayer = bot.GetPlayer;
            if ((selfPlayer != null && attacker.Id == selfPlayer.Id)
                || attacker.HealthController?.IsAlive != true)
            {
                return;
            }

            var now = Time.time;
            var state = BotStates.GetOrCreate(bot);
            var rec = GetOrCreateThreat(state, attacker.Id);
            if (now - rec.LastHitUsTime > 6f)
            {
                rec.RecentDamage = 0f;
            }

            rec.LastHitUsTime = now;
            rec.LastShotNearUsTime = now;
            rec.RecentDamage += Math.Max(1f, damage);

            var enemies = bot.EnemiesController;
            if (enemies?.EnemyInfos == null || !enemies.EnemyInfos.TryGetValue(attacker, out var attackerInfo) || attackerInfo == null)
            {
                return;
            }

            var memory = bot.Memory;
            if (memory == null)
            {
                return;
            }

            var current = memory.GoalEnemy;
            if (current != null && current.Person != null && current.Person.Id == attacker.Id)
            {
                state.ForcedTargetId = attacker.Id;
                state.ForcedUntil = Math.Max(state.ForcedUntil, now + 3.5f);
                return;
            }

            var shouldSwitch = current == null || current.Person == null || current.Person.HealthController?.IsAlive != true;
            if (!shouldSwitch && current != null)
            {
                var curId = current.Person.Id;
                var curHitRecently = state.Threats.TryGetValue(curId, out var curRec) && (now - curRec.LastHitUsTime <= 4.0f);
                var curFiredRecently = curRec != null && (now - curRec.LastShotNearUsTime <= 3.0f);

                // Switch immediately if current target isn't actively fighting us, OR isn't visible, OR attacker is much closer.
                if (!curHitRecently && (!curFiredRecently || !current.IsVisible))
                {
                    shouldSwitch = true;
                }
                else if (!current.IsVisible && attackerInfo.Distance + 4f < current.Distance)
                {
                    shouldSwitch = true;
                }
            }

            if (!shouldSwitch)
            {
                return;
            }

            memory.GoalEnemy = attackerInfo;
            state.ForcedTargetId = attacker.Id;
            state.ForcedUntil = now + 3.5f;
            state.LastSwitchTime = now;

            var attackerPos = attacker.Position;
            if (attackerPos != Vector3.zero)
            {
                BotFleeController.RecordCombatMemory(bot, attackerPos, attacker);
                bot.Steering?.LookToPoint(attackerPos + Vector3.up * 1.15f);
            }

            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                var role = BotFleeController.GetLowerRole(bot);
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"Target priority switch on '{role}' -> active attacker ({attackerInfo.Distance:0.0}m, dmg={damage:0}).");
            }
        }
        catch
        {
            // Keep BotMemory.GetHit safe under IL2CPP.
        }
    }

    /// <summary>
    /// Post-processes BotCalcGoal.CalcGoalForBot so bots prioritize active shooters over passive
    /// observers while preserving hysteresis to prevent target-flipping thrash.
    /// </summary>
    public static void ReevaluateGoalEnemy(BotOwner bot)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableSmartTargetPriority.Value
            || bot == null
            || bot.IsDead)
        {
            return;
        }

        try
        {
            var now = Time.time;
            var state = BotStates.GetOrCreate(bot);

            // Fast-path throttle BEFORE touching IL2CPP Memory / EnemiesController.EnemyInfos every frame!
            var hasForcedLock = state.ForcedTargetId >= 0 && now < state.ForcedUntil;
            if (hasForcedLock)
            {
                if (now < state.NextForcedSyncTime)
                {
                    return;
                }

                state.NextForcedSyncTime = now + 0.12f;
            }
            else if (now < state.NextEvalTime)
            {
                return;
            }

            var memory = bot.Memory;
            var infos = bot.EnemiesController?.EnemyInfos;
            if (memory == null || infos == null || infos.Count <= 1)
            {
                if (!hasForcedLock)
                {
                    state.NextEvalTime = now + 0.35f;
                }

                return;
            }

            var current = memory.GoalEnemy;
            var currentAlive = current != null && current.Person != null && current.Person.HealthController?.IsAlive == true;

            // 1. Honor recent hit-retaliation lock so vanilla CalcGoal doesn't snap back to a passive player on the next frame.
            if (hasForcedLock)
            {
                if (currentAlive && current.Person.Id == state.ForcedTargetId)
                {
                    return;
                }

                EnemyInfo forcedInfo = null;
                foreach (var kv in infos)
                {
                    if (kv.Key != null && kv.Key.Id == state.ForcedTargetId && kv.Key.HealthController?.IsAlive == true)
                    {
                        forcedInfo = kv.Value;
                        break;
                    }
                }

                if (forcedInfo != null)
                {
                    memory.GoalEnemy = forcedInfo;
                    return;
                }

                state.ForcedTargetId = -1;
                state.ForcedUntil = 0f;
            }

            state.NextEvalTime = now + 0.35f;

            // 2. Hysteresis cooldown between voluntary switches (unless current target died or vanished).
            if (currentAlive && now - state.LastSwitchTime < 1.8f)
            {
                return;
            }

            // Single-pass scan: detect whether any enemy is actively threatening us while scoring candidates.
            var hasAnyActiveAttacker = false;
            EnemyInfo bestInfo = null;
            var bestScore = float.PositiveInfinity;
            var currentId = currentAlive ? current.Person.Id : -1;
            var botPos = bot.Position;

            foreach (var kv in infos)
            {
                var person = kv.Key;
                var info = kv.Value;
                if (person == null || info == null || person.HealthController?.IsAlive != true)
                {
                    continue;
                }

                var pid = person.Id;
                state.Threats.TryGetValue(pid, out var rec);
                var hitAge = rec != null ? now - rec.LastHitUsTime : 999f;
                var shotAge = rec != null ? now - rec.LastShotNearUsTime : 999f;
                var globalShot = FiredRecently(pid, 3.5f, unsuppressedOnly: false);

                if (hitAge <= 5.5f
                    || ((info.IsVisible || info.HaveSeen) && (shotAge <= 3.5f || (globalShot && info.Distance <= 45f))))
                {
                    hasAnyActiveAttacker = true;
                }

                // Never lock GoalEnemy onto an unseen target behind walls unless they literally just hit us!
                if (!info.IsVisible && !info.HaveSeen && hitAge > 5.5f)
                {
                    continue;
                }

                var dist = info.Distance > 0.1f ? info.Distance : Vector3.Distance(botPos, person.Position);
                if (dist > 140f && !info.IsVisible)
                {
                    continue;
                }

                var score = dist;

                if (hitAge <= 5.5f)
                {
                    score -= 45f;
                }
                else if (shotAge <= 3.5f || (globalShot && dist <= 45f))
                {
                    score -= 24f;
                }
                else
                {
                    // Passive target while another enemy is actively attacking us!
                    score += 30f;
                }

                if (info.IsVisible && info.CanShoot)
                {
                    score -= 16f;
                }
                else if (info.IsVisible)
                {
                    score -= 8f;
                }

                if (pid == currentId)
                {
                    score -= 5f;
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    bestInfo = info;
                }
            }

            if (hasAnyActiveAttacker && bestInfo != null && bestInfo.Person != null && bestInfo.Person.Id != currentId)
            {
                memory.GoalEnemy = bestInfo;
                state.LastSwitchTime = now;
                var pos = bestInfo.CurrPosition != Vector3.zero ? bestInfo.CurrPosition : bestInfo.Person.Position;
                if (pos != Vector3.zero)
                {
                    BotFleeController.RecordCombatMemory(bot, pos, bestInfo.Person);
                }
            }
        }
        catch
        {
            // Keep BotCalcGoal safe under IL2CPP.
        }
    }

    private static bool IsActivelyThreateningUs(BotPriorityState state, int enemyId, EnemyInfo info, float now)
    {
        if (state.Threats.TryGetValue(enemyId, out var rec))
        {
            if (now - rec.LastHitUsTime <= 5.5f)
            {
                return true;
            }

            if ((info.IsVisible || info.HaveSeen) && now - rec.LastShotNearUsTime <= 3.5f)
            {
                return true;
            }
        }

        return (info.IsVisible || info.HaveSeen) && info.Distance <= 45f && FiredRecently(enemyId, 3.5f, unsuppressedOnly: false);
    }

    private static ThreatRecord GetOrCreateThreat(BotPriorityState state, int enemyId)
    {
        if (!state.Threats.TryGetValue(enemyId, out var rec))
        {
            rec = new ThreatRecord();
            state.Threats[enemyId] = rec;
        }

        return rec;
    }
}

public sealed class BotCalcGoalPriorityPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotCalcGoal), nameof(BotCalcGoal.CalcGoalForBot));
    }

    [PatchPostfix]
    private static void Postfix(BotCalcGoal __instance)
    {
        if (__instance == null)
        {
            return;
        }

        BotTargetPriorityTracker.ReevaluateGoalEnemy(__instance._owner);
    }
}
