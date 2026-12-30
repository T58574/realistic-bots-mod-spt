using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Unity.IL2CPP.Utils;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Built-in, role-aware AI Limiter for SPT 5.0 (IL2CPP).
/// Disables distant bot GameObjects + removes their AICore brain agents to reclaim native Unity CPU
/// (Animator/Physics/FixedUpdate accounts for ~90% of bot frame cost), while keeping PMCs/bosses active
/// at longer distances, waking any bot in magnified optics, protecting mid-heal/mid-reload bots, and
/// waking bleeding bots before death so corpses and loot always spawn cleanly.
/// Automatically defers to Fika co-op or external AI Limiter mods via ModCompatibility.
/// </summary>
public static class BotAiLimiter
{
    private const float ScanIntervalSec = 0.5f;
    private const float SpawnGraceSec = 25f;
    private const float HitGraceSec = 60f;
    private const float MinAsleepSec = 4f;
    private const float MinAwakeSec = 12f;
    private const float WakeDistanceFactor = 0.82f;
    private const float ScopeWakeAngleDeg = 12f;
    private const float HardCapMinSafeDist = 100f;
    private const float FirefightProtectDist = 55f;
    private const float FirefightRecentSec = 18f;
    private const int LowBotHysteresis = 3;

    private enum BotTier
    {
        Scav,
        PmcOrSniper,
        Boss
    }

    private sealed class TrackedBot
    {
        public Player Player;
        public BotOwner Owner;
        public int BotId;
        public string Name;
        public BotTier Tier;
        public bool Exempt;
        public bool Asleep;
        public bool SleptByCap;
        public bool CouldStandBy;
        public BotStandByType SavedStandBy;
        public float FirstActiveTime = -1f;
        public float LastStateChangeTime;
        public float LastDistSq;
    }

    private struct PendingOp
    {
        public TrackedBot Bot;
        public bool Sleep;
        public bool ByCap;
        public string Reason;
    }

    private static readonly Dictionary<IntPtr, TrackedBot> BotsByPtr = new(48);
    private static readonly HashSet<int> AsleepBotIds = new(32);
    private static readonly List<IntPtr> KeysScratch = new(48);
    private static readonly List<TrackedBot> CapCandidates = new(48);
    private static readonly Queue<PendingOp> PendingOps = new(32);

    private static IntPtr _activeWorldPtr;
    private static float _raidStartTime;
    private static float _nextScanTime;
    private static float _nextSummaryLogTime;
    private static int _totalSleeps;
    private static int _totalWakes;
    private static bool _wasEnabledLastTick;
    private static bool _sleepAllowedByAliveCount;

    public static bool IsBotAsleep(BotOwner bot)
    {
        return bot != null && AsleepBotIds.Count > 0 && AsleepBotIds.Contains(bot.Id);
    }

    internal static void RegisterHost(RealisticBotsClientPlugin plugin)
    {
        try
        {
            ClassInjector.RegisterTypeInIl2Cpp<BotAiLimiterTicker>();
            plugin.AddComponent<BotAiLimiterTicker>();
        }
        catch (Exception ex)
        {
            RealisticBotsClientPlugin.Log?.LogError($"[AiLimiter] Failed to register ticker: {ex.Message}");
        }
    }

    public static void ResetRaid()
    {
        BotsByPtr.Clear();
        AsleepBotIds.Clear();
        PendingOps.Clear();
        KeysScratch.Clear();
        CapCandidates.Clear();
        _activeWorldPtr = IntPtr.Zero;
        _raidStartTime = 0f;
        _nextScanTime = 0f;
        _nextSummaryLogTime = 0f;
        _totalSleeps = 0;
        _totalWakes = 0;
        _sleepAllowedByAliveCount = false;
    }

    internal static void TickFrame()
    {
        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        var me = world != null ? world.MainPlayer : null;
        if (me == null
            || me.TryCast<HideoutPlayer>() != null
            || me.TryCast<NarratePlayer>() != null)
        {
            if (_activeWorldPtr != IntPtr.Zero)
            {
                ResetRaid();
            }

            return;
        }

        var now = Time.time;
        if (_activeWorldPtr != world.Pointer)
        {
            ResetRaid();
            _activeWorldPtr = world.Pointer;
            _raidStartTime = now;
            _nextScanTime = now + 2f;
            _nextSummaryLogTime = now + 60f;
            _wasEnabledLastTick = ModCompatibility.AllowAiLimiter;

            if (_wasEnabledLastTick)
            {
                GetMapSettings(world.LocationId, out var mapKey, out var mapEnabled, out var scavDist, out var pmcDist, out var minAlive, out var maxActive);
                RealisticBotsClientPlugin.Log?.LogInfo(
                    $"[AiLimiter] Map '{world.LocationId}' ({mapKey}): Enabled={mapEnabled}, Scav={scavDist:0}m, PMC/Sniper={pmcDist:0}m, StartDelay={RealisticBotsClientPlugin.AiLimiterRaidStartDelaySec.Value:0}s, MinAlive={minAlive}, MaxActive={maxActive}, SleepBosses={RealisticBotsClientPlugin.AiLimiterSleepBosses.Value}.");
            }
        }

        var allowed = ModCompatibility.AllowAiLimiter && me.HealthController is { IsAlive: true };
        if (!allowed)
        {
            if (_wasEnabledLastTick || AsleepBotIds.Count > 0)
            {
                _wasEnabledLastTick = false;
                PendingOps.Clear();
                WakeAll("limiter disabled");
            }

            return;
        }

        _wasEnabledLastTick = true;

        // Execute at most 1 Sleep/Wake per frame to avoid micro-stutters when crossing thresholds.
        while (PendingOps.Count > 0)
        {
            var op = PendingOps.Dequeue();
            if (op.Bot.Player == null || op.Bot.Owner == null || op.Bot.Asleep == op.Sleep)
            {
                continue;
            }

            try
            {
                if (op.Sleep)
                {
                    // Re-validate immediately before sleeping in case the bot died, started fighting, or began a hand op while queued.
                    if (op.Bot.Player.HealthController is not { IsAlive: true }
                        || op.Bot.Owner.BotState != EBotState.Active
                        || !CanSleepNow(op.Bot, me, now))
                    {
                        continue;
                    }

                    SleepBot(op.Bot, op.Reason, op.ByCap);
                }
                else
                {
                    WakeBot(op.Bot, op.Reason);
                }
            }
            catch (Exception ex)
            {
                op.Bot.Exempt = true;
                RealisticBotsClientPlugin.Log?.LogWarning($"[AiLimiter] Error toggling {op.Bot.Name}: {ex.Message}");
                if (op.Sleep)
                {
                    ForceShow(op.Bot);
                }
            }

            return;
        }

        if (now < _nextScanTime)
        {
            return;
        }

        _nextScanTime = now + ScanIntervalSec;
        ScanBots(world, me, now);

        if (RealisticBotsClientPlugin.DebugLogging.Value && now >= _nextSummaryLogTime)
        {
            _nextSummaryLogTime = now + 60f;
            var awakeCount = 0;
            var asleepCount = 0;
            foreach (var b in BotsByPtr.Values)
            {
                if (b.Player == null || b.Player.HealthController is not { IsAlive: true })
                {
                    continue;
                }

                if (b.Asleep)
                {
                    asleepCount++;
                }
                else
                {
                    awakeCount++;
                }
            }

            RealisticBotsClientPlugin.Log?.LogInfo(
                $"[AiLimiter] Alive={awakeCount + asleepCount} (awake={awakeCount}, asleep={asleepCount}, sleeps={_totalSleeps}, wakes={_totalWakes}).");
        }
    }

    private static void ScanBots(GameWorld world, Player me, float now)
    {
        GetMapSettings(world.LocationId, out _, out var mapEnabled, out var scavDist, out var pmcDist, out var minAliveThreshold, out var maxActiveCap);
        var sleepBosses = RealisticBotsClientPlugin.AiLimiterSleepBosses.Value;
        var startDelay = RealisticBotsClientPlugin.AiLimiterRaidStartDelaySec.Value;
        var inStartGrace = now - _raidStartTime < startDelay;
        var mapDisabled = !mapEnabled || (scavDist <= 0f && pmcDist <= 0f && maxActiveCap <= 0);

        var players = world.AllAlivePlayersList;
        if (players != null)
        {
            var count = players.Count;
            for (var i = 0; i < count; i++)
            {
                var p = players[i];
                if (p == null || !p.IsAI || p.IsYourPlayer)
                {
                    continue;
                }

                var ptr = p.Pointer;
                if (BotsByPtr.ContainsKey(ptr))
                {
                    continue;
                }

                var owner = p.AIData?.BotOwner;
                if (owner == null)
                {
                    continue;
                }

                var role = p.Profile?.Info?.Settings?.Role ?? WildSpawnType.assault;
                var roleName = role.ToString();
                var tier = ClassifyTier(role, roleName);
                var exempt = role is WildSpawnType.shooterBTR or WildSpawnType.gifter
                    || roleName.IndexOf("Zryachiy", StringComparison.OrdinalIgnoreCase) >= 0;

                BotsByPtr[ptr] = new TrackedBot
                {
                    Player = p,
                    Owner = owner,
                    BotId = owner.Id,
                    Name = $"{p.Profile?.Nickname ?? "?"} ({roleName})",
                    Tier = tier,
                    Exempt = exempt
                };
            }
        }

        var mePos = me.Position;
        var lookDir = me.LookDirection;
        var isAiming = me.ProceduralWeaponAnimation is { IsAiming: true };
        var isScoped = isAiming
            && RealisticBotsClientPlugin.AiLimiterWakeInScope.Value
            && me.ProceduralWeaponAnimation.CurrentScope is { IsOptic: true };

        KeysScratch.Clear();
        var aliveTrackedCount = 0;
        foreach (var kv in BotsByPtr)
        {
            KeysScratch.Add(kv.Key);
            if (kv.Value.Player != null && kv.Value.Player.HealthController is { IsAlive: true })
            {
                aliveTrackedCount++;
            }
        }

        if (minAliveThreshold <= 0)
        {
            _sleepAllowedByAliveCount = true;
        }
        else if (!_sleepAllowedByAliveCount && aliveTrackedCount >= minAliveThreshold)
        {
            _sleepAllowedByAliveCount = true;
        }
        else if (_sleepAllowedByAliveCount && aliveTrackedCount <= Math.Max(1, minAliveThreshold - LowBotHysteresis))
        {
            _sleepAllowedByAliveCount = false;
        }

        var sleepingPaused = mapDisabled || inStartGrace || !_sleepAllowedByAliveCount;

        CapCandidates.Clear();
        var currentAwakeCount = 0;

        for (var i = 0; i < KeysScratch.Count; i++)
        {
            var key = KeysScratch[i];
            if (!BotsByPtr.TryGetValue(key, out var bot))
            {
                continue;
            }

            if (bot.Player == null || bot.Owner == null)
            {
                AsleepBotIds.Remove(bot.BotId);
                BotsByPtr.Remove(key);
                continue;
            }

            if (bot.Player.HealthController is not { IsAlive: true })
            {
                if (bot.Asleep)
                {
                    PendingOps.Enqueue(new PendingOp { Bot = bot, Sleep = false, Reason = "died" });
                }
                else
                {
                    AsleepBotIds.Remove(bot.BotId);
                    BotsByPtr.Remove(key);
                }

                continue;
            }

            if (bot.Owner.BotState != EBotState.Active)
            {
                continue;
            }

            if (bot.FirstActiveTime < 0f)
            {
                bot.FirstActiveTime = now;
            }

            var toBot = bot.Player.Position - mePos;
            var distSq = toBot.sqrMagnitude;
            bot.LastDistSq = distSq;

            var limit = GetBotDistanceLimit(bot, scavDist, pmcDist, sleepBosses);
            var inScope = false;
            var maxScopeWakeDist = limit > 0f ? Mathf.Min(450f, limit * 1.6f) : 450f;
            if (isScoped && distSq > 1f && distSq <= maxScopeWakeDist * maxScopeWakeDist)
            {
                inScope = Vector3.Angle(lookDir, toBot) < ScopeWakeAngleDeg;
            }
            else if (isAiming && limit > 0f && distSq <= (limit * 1.15f) * (limit * 1.15f) && distSq > 1f)
            {
                inScope = Vector3.Angle(lookDir, toBot) < 8f;
            }

            if (bot.Asleep)
            {
                string wakeReason = null;
                if (sleepingPaused || (limit <= 0f && !bot.SleptByCap))
                {
                    wakeReason = !_sleepAllowedByAliveCount ? $"low alive count ({aliveTrackedCount})" : "disabled for role/map";
                }
                else if (inScope)
                {
                    wakeReason = $"in scope ({Mathf.Sqrt(distSq):F0}m)";
                }
                else if (bot.SleptByCap)
                {
                    // Avoid infinite sleep/wake ping-pong on cap-slept bots between HardCapMinSafeDist and limit*0.82:
                    // only wake when player closes inside safe distance OR hard cap has spare headroom.
                    var capWakeDist = HardCapMinSafeDist * WakeDistanceFactor;
                    if (distSq < capWakeDist * capWakeDist)
                    {
                        wakeReason = $"approached cap-safe ({Mathf.Sqrt(distSq):F0}m)";
                    }
                    else if (maxActiveCap <= 0 || (currentAwakeCount < maxActiveCap && (limit <= 0f || distSq < (limit * WakeDistanceFactor) * (limit * WakeDistanceFactor))))
                    {
                        wakeReason = $"cap headroom ({Mathf.Sqrt(distSq):F0}m)";
                    }
                }
                else if (limit > 0f && distSq < (limit * WakeDistanceFactor) * (limit * WakeDistanceFactor))
                {
                    wakeReason = $"approached ({Mathf.Sqrt(distSq):F0}m)";
                }

                if (wakeReason != null && now - bot.LastStateChangeTime >= (inScope ? 0.35f : MinAsleepSec))
                {
                    PendingOps.Enqueue(new PendingOp { Bot = bot, Sleep = false, Reason = wakeReason });
                    currentAwakeCount++;
                }

                continue;
            }

            currentAwakeCount++;

            if (!sleepingPaused && limit > 0f && distSq > limit * limit && !inScope && CanSleepNow(bot, me, now))
            {
                PendingOps.Enqueue(new PendingOp { Bot = bot, Sleep = true, ByCap = false, Reason = $"far ({Mathf.Sqrt(distSq):F0}m > {limit:0}m)" });
                currentAwakeCount--;
                continue;
            }

            if (!sleepingPaused
                && maxActiveCap > 0
                && !inScope
                && distSq > HardCapMinSafeDist * HardCapMinSafeDist
                && (sleepBosses || bot.Tier != BotTier.Boss)
                && CanSleepNow(bot, me, now))
            {
                CapCandidates.Add(bot);
            }
        }

        // Optional hard cap on simultaneously active bots: sleep farthest Scavs first, then farthest PMCs.
        if (!sleepingPaused && maxActiveCap > 0 && currentAwakeCount > maxActiveCap && CapCandidates.Count > 0)
        {
            CapCandidates.Sort(CompareCapPriority);
            var excess = currentAwakeCount - maxActiveCap;
            for (var i = 0; i < CapCandidates.Count && excess > 0; i++)
            {
                var c = CapCandidates[i];
                PendingOps.Enqueue(new PendingOp { Bot = c, Sleep = true, ByCap = true, Reason = $"cap {maxActiveCap} ({Mathf.Sqrt(c.LastDistSq):F0}m)" });
                excess--;
            }
        }
    }

    private static int CompareCapPriority(TrackedBot a, TrackedBot b)
    {
        // Sleep Scavs before PMCs/Bosses, and within same tier sleep farthest first.
        var tierCmp = a.Tier.CompareTo(b.Tier);
        if (tierCmp != 0)
        {
            return tierCmp;
        }

        return b.LastDistSq.CompareTo(a.LastDistSq);
    }

    private static bool CanSleepNow(TrackedBot bot, Player me, float now)
    {
        if (bot.Exempt || now - bot.FirstActiveTime < SpawnGraceSec || now - bot.LastStateChangeTime < MinAwakeSec)
        {
            return false;
        }

        var owner = bot.Owner;
        var memory = owner.Memory;
        if (memory == null || owner.Brain?.Agent == null || owner.StandBy == null)
        {
            return false;
        }

        if (memory.LastTimeHit > 0f && now - memory.LastTimeHit < HitGraceSec)
        {
            return false;
        }

        var goal = memory.GoalEnemy;
        if (goal != null)
        {
            if (goal.ProfileId == me.ProfileId)
            {
                return false;
            }

            // Keep distant bots awake while they are actively fighting another bot so map-wide firefights stay real.
            if (RealisticBotsClientPlugin.AiLimiterProtectActiveFirefights.Value
                && goal.Person?.HealthController?.IsAlive == true
                && goal.Distance <= FirefightProtectDist
                && (goal.IsVisible
                    || (goal.TimeLastSeen > 0f && now - goal.TimeLastSeen < FirefightRecentSec)
                    || (goal.PersonalLastShootTime > 0f && now - goal.PersonalLastShootTime < FirefightRecentSec)))
            {
                return false;
            }
        }

        if (bot.Player.MovementContext != null && bot.Player.MovementContext.IsStationaryWeaponInHands)
        {
            return false;
        }

        // Never freeze a bot mid-reload, mid-weapon-switch, mid-grenade, mid-door, or mid-med animation
        // (SetActive(false) cancels active Unity coroutines and can permanently wedge HandsController on wake).
        var wm = owner.WeaponManager;
        if (wm != null && (wm.Reload?.Reloading == true
            || wm.Selector?.IsChanging == true
            || wm.Grenades?.ThrowindNow == true))
        {
            return false;
        }

        if (owner.Medecine?.Using == true || owner.DoorOpener?.Interacting == true)
        {
            return false;
        }

        var hands = bot.Player.HandsController;
        if (hands != null && hands.TryCast<Player.MedsController>() != null)
        {
            return false;
        }

        // Never interrupt active RealisticBots melee charge, tactical flank, healing, or inventory scavenging transactions.
        var intent = BotFleeController.GetActiveIntent(owner);
        if (intent is BotMoraleIntent.MeleeRush or BotMoraleIntent.TacticalFlank or BotMoraleIntent.RetreatHeal or BotMoraleIntent.SeekWeapon or BotMoraleIntent.SeekMeds or BotMoraleIntent.CombatUpgrade or BotMoraleIntent.RepackMags)
        {
            return false;
        }

        return true;
    }

    private static void SleepBot(TrackedBot bot, string reason, bool byCap)
    {
        var owner = bot.Owner;
        bot.Asleep = true;
        bot.SleptByCap = byCap;
        bot.LastStateChangeTime = Time.time;
        AsleepBotIds.Add(bot.BotId);

        owner.Memory.GoalEnemy = null;
        owner.DecisionQueue?.Clear();
        owner.Mover?.Stop();

        bot.SavedStandBy = owner.StandBy.standByType;
        bot.CouldStandBy = owner.StandBy.CanDoStandBy;
        owner.StandBy.CanDoStandBy = false;
        owner.StandBy.standByType = BotStandByType.paused;

        GetAiCoreController()?.RemoveNodeController(owner.Brain.Agent);
        bot.Player.gameObject.SetActive(false);

        _totalSleeps++;
        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            RealisticBotsClientPlugin.Log?.LogInfo($"[AiLimiter] Sleep: {bot.Name} ({reason})");
        }
    }

    private static void WakeBot(TrackedBot bot, string reason)
    {
        var owner = bot.Owner;
        var sleptFor = Time.time - bot.LastStateChangeTime;
        bot.Asleep = false;
        bot.SleptByCap = false;
        bot.LastStateChangeTime = Time.time;
        AsleepBotIds.Remove(bot.BotId);

        bot.Player.gameObject.SetActive(true);
        _totalWakes++;

        if (bot.Player.HealthController is { IsAlive: true })
        {
            if (owner.StandBy != null)
            {
                owner.StandBy.standByType = bot.SavedStandBy;
                owner.StandBy.CanDoStandBy = bot.CouldStandBy;
            }

            var agent = owner.Brain?.Agent;
            if (agent != null)
            {
                GetAiCoreController()?.AddNodeController(agent);
            }

            owner.MovementResume();

            // SetActive(false) cancels active coroutines; EFT only starts LateFixedUpdateRoutine on spawn.
            if (bot.Player.UpdateQueue == EUpdateQueue.FixedUpdate)
            {
                bot.Player.StartCoroutine(bot.Player.LateFixedUpdateRoutine());
            }
        }

        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            RealisticBotsClientPlugin.Log?.LogInfo($"[AiLimiter] Wake: {bot.Name} ({reason}, slept {sleptFor:F0}s)");
        }
    }

    internal static void WakeAll(string reason)
    {
        foreach (var bot in BotsByPtr.Values)
        {
            if (!bot.Asleep || bot.Player == null)
            {
                continue;
            }

            try
            {
                WakeBot(bot, reason);
            }
            catch (Exception ex)
            {
                RealisticBotsClientPlugin.Log?.LogWarning($"[AiLimiter] WakeAll error on {bot.Name}: {ex.Message}");
                ForceShow(bot);
            }
        }

        AsleepBotIds.Clear();
    }

    /// <summary>
    /// Wakes a sleeping bot right before ActiveHealthController.Kill executes so bleed deaths always spawn corpses cleanly.
    /// </summary>
    internal static void OnBeforeBotDeath(ActiveHealthController healthController)
    {
        if (AsleepBotIds.Count == 0 || healthController == null)
        {
            return;
        }

        try
        {
            var player = healthController.Player;
            if (player == null || !BotsByPtr.TryGetValue(player.Pointer, out var bot) || !bot.Asleep)
            {
                return;
            }

            WakeBot(bot, "dying");
        }
        catch (Exception ex)
        {
            RealisticBotsClientPlugin.Log?.LogWarning($"[AiLimiter] BeforeDeath wake failed: {ex.Message}");
        }
    }

    private static void ForceShow(TrackedBot bot)
    {
        try
        {
            bot.Player?.gameObject?.SetActive(true);
        }
        catch
        {
            // Ignore teardown errors.
        }

        bot.Asleep = false;
        AsleepBotIds.Remove(bot.BotId);
    }

    private static BotTier ClassifyTier(WildSpawnType role, string roleName)
    {
        if (role is WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC or WildSpawnType.pmcBot
            or WildSpawnType.exUsec or WildSpawnType.marksman or WildSpawnType.arenaFighterEvent)
        {
            return BotTier.PmcOrSniper;
        }

        if (roleName.StartsWith("boss", StringComparison.OrdinalIgnoreCase)
            || roleName.StartsWith("follower", StringComparison.OrdinalIgnoreCase)
            || roleName.IndexOf("Tagilla", StringComparison.OrdinalIgnoreCase) >= 0
            || roleName.IndexOf("Killa", StringComparison.OrdinalIgnoreCase) >= 0
            || roleName.IndexOf("Sectant", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return BotTier.Boss;
        }

        return BotTier.Scav;
    }

    private static float GetBotDistanceLimit(TrackedBot bot, float scavDist, float pmcDist, bool sleepBosses)
    {
        return bot.Tier switch
        {
            BotTier.Scav => scavDist,
            BotTier.PmcOrSniper => pmcDist,
            BotTier.Boss => sleepBosses ? pmcDist : 0f,
            _ => scavDist
        };
    }

    private static string ResolveMapConfigKey(string locationId)
    {
        var map = (locationId ?? string.Empty).ToLowerInvariant();
        return map switch
        {
            "factory4_day" or "factory4_night" or "factory_event" => "Factory",
            "laboratory" or "laboratory_dark" or "laboratory_event" => "Labs",
            "labyrinth" => "Labyrinth",
            "sandbox" or "sandbox_high" or "sandbox_start" => "GroundZero",
            "bigmap" => "Customs",
            "interchange" => "Interchange",
            "rezervbase" => "Reserve",
            "tarkovstreets" => "Streets",
            "woods" => "Woods",
            "shoreline" => "Shoreline",
            "lighthouse" or "lighthouse2" => "Lighthouse",
            _ => "OtherMaps"
        };
    }

    private static void GetMapSettings(
        string locationId,
        out string mapKey,
        out bool enabled,
        out float scavDist,
        out float pmcDist,
        out int minAlive,
        out int maxActive)
    {
        mapKey = ResolveMapConfigKey(locationId);
        if (RealisticBotsClientPlugin.AiLimiterMaps.TryGetValue(mapKey, out var cfg)
            || RealisticBotsClientPlugin.AiLimiterMaps.TryGetValue("OtherMaps", out cfg))
        {
            enabled = cfg.Enabled.Value;
            scavDist = cfg.ScavDistance.Value;
            pmcDist = cfg.PmcDistance.Value;
            minAlive = cfg.MinAliveBots.Value;
            maxActive = cfg.MaxActiveBots.Value;
            return;
        }

        enabled = true;
        scavDist = 200f;
        pmcDist = 300f;
        minAlive = 16;
        maxActive = 0;
    }

    private static AICoreController GetAiCoreController()
    {
        return Singleton<IBotGame>.Instantiated ? Singleton<IBotGame>.Instance?.BotsController?.AICoreController : null;
    }
}

public sealed class BotAiLimiterTicker : MonoBehaviour
{
    private int _errorCount;

    public BotAiLimiterTicker(IntPtr pointer) : base(pointer)
    {
    }

    private void Update()
    {
        if (_errorCount >= 5)
        {
            return;
        }

        try
        {
            BotAiLimiter.TickFrame();
        }
        catch (Exception ex)
        {
            _errorCount++;
            RealisticBotsClientPlugin.Log?.LogError(
                $"[AiLimiter] {(_errorCount >= 5 ? "Stopping limiter and waking all bots. " : string.Empty)}{ex.Message}");
            if (_errorCount >= 5)
            {
                BotAiLimiter.WakeAll("error failsafe");
            }
        }
    }

    private void OnDestroy()
    {
        BotAiLimiter.ResetRaid();
    }
}

public sealed class BotAiLimiterBeforeDeathPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(ActiveHealthController), nameof(ActiveHealthController.Kill));
    }

    [PatchPrefix]
    private static void Prefix(ActiveHealthController __instance)
    {
        BotAiLimiter.OnBeforeBotDeath(__instance);
    }
}

public sealed class BotAiLimiterRaidEndPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(GameWorld), nameof(GameWorld.Dispose));
    }

    [PatchPrefix]
    private static void Prefix()
    {
        BotAiLimiter.WakeAll("raid ended");
        BotAiLimiter.ResetRaid();
    }
}
