using System;
using System.Collections.Generic;
using System.Text;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

/// <summary>
/// Tracks recent live gunshots on the map so idle PMCs and scavs can tactically move toward
/// active firefights instead of camping in bathrooms or spawn rooms for minutes.
/// </summary>
public static class BotCombatSoundTracker
{
    private struct SoundEvent
    {
        public Vector3 Position;
        public float Time;
        public bool IsLoud;
    }

    private const int MaxEvents = 16;
    private const float EventLifetimeSec = 24f;
    private static readonly List<SoundEvent> Events = new(MaxEvents);
    private static readonly object LockObj = new();

    public static void Clear()
    {
        lock (LockObj)
        {
            Events.Clear();
        }
    }

    public static void RecordGunshot(Vector3 position, bool isLoud)
    {
        if (position == Vector3.zero)
        {
            return;
        }

        var now = Time.time;
        lock (LockObj)
        {
            for (var i = Events.Count - 1; i >= 0; i--)
            {
                if (now - Events[i].Time > EventLifetimeSec)
                {
                    Events.RemoveAt(i);
                    continue;
                }

                // Deduplicate rapid automatic bursts from the same firefight spot.
                if ((Events[i].Position - position).sqrMagnitude < 36f && now - Events[i].Time < 1.5f)
                {
                    var existing = Events[i];
                    existing.Time = now;
                    existing.IsLoud = existing.IsLoud || isLoud;
                    Events[i] = existing;
                    return;
                }
            }

            if (Events.Count >= MaxEvents)
            {
                Events.RemoveAt(0);
            }

            Events.Add(new SoundEvent
            {
                Position = position,
                Time = now,
                IsLoud = isLoud
            });
        }
    }

    public static bool TryGetNearestRecentGunshot(Vector3 fromPos, float maxDist, float minDist, out Vector3 gunshotPos)
    {
        gunshotPos = Vector3.zero;
        var now = Time.time;
        var maxDistSq = maxDist * maxDist;
        var minDistSq = minDist * minDist;
        var bestScore = float.PositiveInfinity;
        var found = false;

        lock (LockObj)
        {
            for (var i = Events.Count - 1; i >= 0; i--)
            {
                var age = now - Events[i].Time;
                if (age > EventLifetimeSec)
                {
                    Events.RemoveAt(i);
                    continue;
                }

                var dSq = (Events[i].Position - fromPos).sqrMagnitude;
                if (dSq < minDistSq || dSq > maxDistSq)
                {
                    continue;
                }

                // Prefer fresher, closer, and unsuppressed gunshots.
                var dist = Mathf.Sqrt(dSq);
                var score = dist + age * 2.5f - (Events[i].IsLoud ? 10f : 0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    gunshotPos = Events[i].Position;
                    found = true;
                }
            }
        }

        return found;
    }
}

public static class BotRoamController
{
    private sealed class RoamState
    {
        public Vector3 AnchorPos;
        public float StationarySince;
        public bool Initialized;
        public bool IsPmcOrElite;
        public float NextEvalTime;

        public bool IsRoaming;
        public float RoamUntil;
        public float CooldownUntil;
        public Vector3 Destination;
        public Vector3 FocusPos;
        public Vector3 LastDestination;
        public bool IsInvestigatingGunfire;
        public float NextGunfireInvestigateTime;
    }

    private static readonly System.Random Rng = new();
    private static readonly BotIdStateStore<RoamState> States = new();

    private static bool IsPmcOrEliteRole(string lowerRole) =>
        lowerRole is "pmcbear" or "pmcusec" or "exusec" or "pmcbot" or "arenafighterevent";

    public static bool ShouldRoam(BotOwner bot)
    {
        if (!ModCompatibility.AllowTacticalRoam
            || bot == null
            || bot.IsDead)
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);

        // Fast-path throttle BEFORE touching IL2CPP bot.Memory.GoalEnemy every frame when not roaming!
        if (!state.IsRoaming && state.Initialized && now < state.NextEvalTime)
        {
            return false;
        }

        if (bot.Memory?.GoalEnemy != null || BotFleeController.HasActiveIntent(bot))
        {
            StopRoam(bot, 4f);
            state.NextEvalTime = now + 0.8f;
            return false;
        }

        if (!state.Initialized)
        {
            state.Initialized = true;
            state.AnchorPos = bot.Position;
            state.StationarySince = now;
            state.CooldownUntil = now + 6.0f + (float)(Rng.NextDouble() * 6.0);
            state.IsPmcOrElite = IsPmcOrEliteRole(BotFleeController.GetLowerRole(bot));
        }

        if (state.IsRoaming)
        {
            if (now < state.RoamUntil)
            {
                return true;
            }

            StopRoam(bot, 18f + (float)(Rng.NextDouble() * 10.0));
            return false;
        }

        state.NextEvalTime = now + 0.8f;

        // Only roam when genuinely out of combat (never pull bots away from an active or recent fight!).
        var calmDuration = BotFleeController.GetCalmDuration(bot);
        if (calmDuration < 12.0f || (bot.Memory != null && !bot.Memory.IsPeace))
        {
            state.AnchorPos = bot.Position;
            state.StationarySince = now;
            return false;
        }

        if (now < state.CooldownUntil)
        {
            return false;
        }

        // Track how long this bot has been sitting in the same small room/spot.
        if ((bot.Position - state.AnchorPos).sqrMagnitude > 16f) // > 4.0m moved
        {
            state.AnchorPos = bot.Position;
            state.StationarySince = now;
        }

        var isPmc = state.IsPmcOrElite;

        // Squad followers mirror their leader's roam destination with a tactical spread so squads move together.
        if (TryFollowSquadLeader(bot, state, now))
        {
            return true;
        }

        // Priority 1: Calm PMCs (and nearby scavs) occasionally investigate nearby gunfire instead of camping.
        if (now >= state.NextGunfireInvestigateTime)
        {
            var hearMaxDist = isPmc ? 65f : 26f;
            if (BotCombatSoundTracker.TryGetNearestRecentGunshot(bot.Position, hearMaxDist, 16f, out var gunshotPos))
            {
                if (TryPickApproachPoint(bot, gunshotPos, 14f, 22f, out var approachPos))
                {
                    StartRoam(bot, state, approachPos, gunshotPos, isGunfire: true, now);
                    return true;
                }

                // Back off if approach NavMesh probe failed so we don't retry immediately.
                state.NextGunfireInvestigateTime = now + 8f;
            }
        }

        // Priority 2: Anti-camping roam ONLY when stationary too long (PMCs: 22s, Scavs: 32s).
        var campThreshold = isPmc ? 22.0f : 32.0f;
        if (now - state.StationarySince < campThreshold)
        {
            return false;
        }

        var minDist = isPmc ? 16f : 14f;
        var maxDist = isPmc ? 45f : 30f;
        if (TryPickRoamWaypoint(bot, state.LastDestination, minDist, maxDist, out var waypoint))
        {
            StartRoam(bot, state, waypoint, waypoint, isGunfire: false, now);
            return true;
        }

        state.CooldownUntil = now + 10f;
        return false;
    }

    public static bool TryGetActiveRoam(BotOwner bot, out Vector3 destination, out Vector3 focusPos, out bool isGunfire)
    {
        destination = Vector3.zero;
        focusPos = Vector3.zero;
        isGunfire = false;

        if (bot != null && States.TryGet(bot, out var state) && state.IsRoaming)
        {
            destination = state.Destination;
            focusPos = state.FocusPos;
            isGunfire = state.IsInvestigatingGunfire;
            return true;
        }

        return false;
    }

    public static void StopRoam(BotOwner bot, float cooldownSec)
    {
        if (bot == null || !States.TryGet(bot, out var state))
        {
            return;
        }

        if (state.IsRoaming)
        {
            state.LastDestination = state.Destination;
            state.IsRoaming = false;
            state.IsInvestigatingGunfire = false;
            state.AnchorPos = bot.Position;
            state.StationarySince = Time.time;
        }

        state.CooldownUntil = Mathf.Max(state.CooldownUntil, Time.time + cooldownSec);
    }

    private static void StartRoam(BotOwner bot, RoamState state, Vector3 destination, Vector3 focusPos, bool isGunfire, float now)
    {
        state.IsRoaming = true;
        state.Destination = destination;
        state.FocusPos = focusPos;
        state.IsInvestigatingGunfire = isGunfire;
        state.RoamUntil = now + (isGunfire ? 20f : 18f);
        if (isGunfire)
        {
            state.NextGunfireInvestigateTime = now + 35f;
            if (RealisticBotsClientPlugin.EnableCombatChatterAndBanter.Value && Rng.NextDouble() < 0.65)
            {
                BotVoiceMap.TrySpeak(bot, VoiceSituation.InvestigateNoise, 12f);
            }
        }

        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
            var kind = isGunfire ? "GunfireHunt" : "TacticalRoam";
            RealisticBotsClientPlugin.Log.LogInfo(
                $"BigBrain [{kind}] -> {Vector3.Distance(bot.Position, destination):0.0}m on '{role}'.");
        }
    }

    private static bool TryFollowSquadLeader(BotOwner bot, RoamState state, float now)
    {
        var group = bot.BotsGroup;
        if (group == null || group.MembersCount <= 1)
        {
            return false;
        }

        if (group.Member(0) is not BotOwner leader || leader.IsDead || ReferenceEquals(leader, bot))
        {
            return false;
        }

        if (!States.TryGet(leader, out var leaderState) || !leaderState.IsRoaming)
        {
            return false;
        }

        // Offset follower destination by 3.5-5.5m so squadmates fan out instead of clumping in a doorway.
        var angle = (float)(Rng.NextDouble() * 360.0);
        var radius = 3.5f + (float)(Rng.NextDouble() * 2.0);
        var candidate = leaderState.Destination + (Quaternion.Euler(0f, angle, 0f) * Vector3.forward) * radius;

        if (!NavMesh.SamplePosition(candidate, out var hit, 4.5f, NavMesh.AllAreas))
        {
            hit.position = leaderState.Destination;
        }

        if ((hit.position - bot.Position).sqrMagnitude < 25f)
        {
            return false;
        }

        StartRoam(bot, state, hit.position, leaderState.FocusPos, leaderState.IsInvestigatingGunfire, now);
        return true;
    }

    private static bool TryPickApproachPoint(BotOwner bot, Vector3 targetPos, float minOffset, float maxOffset, out Vector3 result)
    {
        result = Vector3.zero;
        var botPos = bot.Position;
        var dirToBot = botPos - targetPos;
        dirToBot.y = 0f;
        if (dirToBot.sqrMagnitude < 0.04f)
        {
            dirToBot = Vector3.forward;
        }
        dirToBot.Normalize();

        var offsetDist = minOffset + (float)(Rng.NextDouble() * (maxOffset - minOffset));
        float[] fanAngles = [0f, 35f, -35f, 70f, -70f];

        try
        {
            var covers = bot.Covers;
            if (covers != null)
            {
                var anchor = targetPos + dirToBot * offsetDist;
                var pts = covers.GetClosePoints(anchor, 12f);
                if (pts != null && pts.Count > 0)
                {
                    var limit = Math.Min(pts.Count, 18);
                    for (var i = 0; i < limit; i++)
                    {
                        var pt = pts[i];
                        if (pt == null || !pt.IsFreeById(bot.Id)) continue;
                        var dToTargetSq = (pt.Position - targetPos).sqrMagnitude;
                        if (dToTargetSq >= minOffset * minOffset * 0.7f && (pt.Position - botPos).sqrMagnitude >= 36f)
                        {
                            result = pt.Position;
                            return true;
                        }
                    }
                }
            }
        }
        catch
        {
            // Fallback to NavMesh probes.
        }

        for (var i = 0; i < fanAngles.Length; i++)
        {
            var probe = targetPos + (Quaternion.Euler(0f, fanAngles[i], 0f) * dirToBot) * offsetDist;
            if (NavMesh.SamplePosition(probe, out var hit, 6f, NavMesh.AllAreas)
                && (hit.position - botPos).sqrMagnitude >= 36f)
            {
                result = hit.position;
                return true;
            }
        }

        return false;
    }

    private static bool TryPickRoamWaypoint(BotOwner bot, Vector3 avoidPos, float minDist, float maxDist, out Vector3 result)
    {
        result = Vector3.zero;
        var botPos = bot.Position;
        var minDistSq = minDist * minDist;

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var angle = (float)(Rng.NextDouble() * 360.0);
            var dist = minDist + (float)(Rng.NextDouble() * (maxDist - minDist));
            var candidate = botPos + (Quaternion.Euler(0f, angle, 0f) * Vector3.forward) * dist;

            // Prefer real EFT cover points when available so bots roam between meaningful rooms/corridors.
            try
            {
                var pts = bot.Covers?.GetClosePoints(candidate, 14f);
                if (pts != null && pts.Count > 0)
                {
                    var pick = pts[Rng.Next(Math.Min(pts.Count, 12))];
                    if (pick != null && pick.IsFreeById(bot.Id))
                    {
                        var p = pick.Position;
                        if ((p - botPos).sqrMagnitude >= minDistSq
                            && (avoidPos == Vector3.zero || (p - avoidPos).sqrMagnitude >= 100f))
                        {
                            result = p;
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to NavMesh probe.
            }

            if (NavMesh.SamplePosition(candidate, out var hit, 8f, NavMesh.AllAreas))
            {
                if ((hit.position - botPos).sqrMagnitude >= minDistSq
                    && (avoidPos == Vector3.zero || (hit.position - avoidPos).sqrMagnitude >= 100f))
                {
                    result = hit.position;
                    return true;
                }
            }
        }

        return false;
    }
}

/// <summary>
/// Low-priority BigBrain layer (priority 12: strictly below Pursuit=25, PeacefulRequest=30,
/// and all combat/morale layers 50-80, right above vanilla camp-in-spawn Patrol=0..5).
/// Eliminates bathroom/spawn camping by driving dynamic patrolling and gunfire investigation.
/// </summary>
public sealed class RealisticBotsTacticalRoamLayer : CustomLayer
{
    public const string LayerName = "RealisticBotsTacticalRoam";

    public RealisticBotsTacticalRoamLayer(BotOwner botOwner, int priority) : base(botOwner, priority)
    {
    }

    public override string GetName() => LayerName;

    public override bool IsActive()
    {
        return BotRoamController.ShouldRoam(BotOwner);
    }

    public override Action GetNextAction()
    {
        return new Action(typeof(RealisticBotsTacticalRoamLogic), "TacticalRoam");
    }

    public override bool IsCurrentActionEnding()
    {
        return !IsActive();
    }

    public override void BuildDebugText(StringBuilder stringBuilder)
    {
        if (BotRoamController.TryGetActiveRoam(BotOwner, out var dest, out _, out var isGunfire))
        {
            var tag = isGunfire ? "GunfireHunt" : "Roam";
            stringBuilder.AppendLine($"RealisticBots: {tag} ({Vector3.Distance(BotOwner.Position, dest):0.0}m)");
        }
    }
}

public sealed class RealisticBotsTacticalRoamLogic : CustomLogic
{
    private float _nextMoveTime;
    private float _nextThreatScanTime;
    private float _arriveTime;
    private float _lastProgressTime;
    private Vector3 _lastProgressPos;

    public RealisticBotsTacticalRoamLogic(BotOwner botOwner) : base(botOwner)
    {
    }

    public override void Start()
    {
        _nextMoveTime = 0f;
        _nextThreatScanTime = 0f;
        _arriveTime = -1f;
        _lastProgressTime = Time.time;
        _lastProgressPos = BotOwner != null ? BotOwner.Position : Vector3.zero;
        BotFleeController.EnsureStandingUp(BotOwner);
    }

    public override void Stop()
    {
        try
        {
            if (BotOwner != null && !BotOwner.IsDead)
            {
                BotFleeController.EnsureStandingUp(BotOwner);
                BotOwner.Mover?.Sprint(false, false);
                BotOwner.Mover?.SetPose(1f);
                BotOwner.MovementResume();
            }
        }
        catch
        {
            // Ignore shutdown errors.
        }
    }

    public override void Update(CustomLayer.ActionData data)
    {
        if (BotOwner == null || BotOwner.IsDead)
        {
            return;
        }

        var now = Time.time;

        // Instant yield to combat on any sighted enemy or visible hostile within 32m (~1.8 Hz raycast).
        if (BotOwner.Memory?.GoalEnemy != null)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotRoamController.StopRoam(BotOwner, 12f);
            return;
        }

        if (now >= _nextThreatScanTime)
        {
            _nextThreatScanTime = now + 0.55f;
            if (BotFleeController.HasCloseVisibleEnemy(BotOwner, 32f, out var closePos, out _))
            {
                if (closePos != Vector3.zero)
                {
                    BotOwner.Steering?.LookToPoint(closePos + Vector3.up * 1.15f);
                }

                BotOwner.Mover?.Sprint(false, false);
                BotRoamController.StopRoam(BotOwner, 12f);
                return;
            }
        }

        if (!BotRoamController.TryGetActiveRoam(BotOwner, out var dest, out var focusPos, out var isGunfire))
        {
            return;
        }

        var distSq = (BotOwner.Position - dest).sqrMagnitude;

        if (distSq <= 6.25f) // Within 2.5m of waypoint -> hold position and scan the angle.
        {
            BotFleeController.EnsureStandingUp(BotOwner);
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Mover?.SetPose(isGunfire ? 0.5f : 1f);

            if (focusPos != Vector3.zero && (focusPos - BotOwner.Position).sqrMagnitude > 4f)
            {
                BotOwner.Steering?.LookToPoint(focusPos + Vector3.up * 1.15f);
            }

            if (_arriveTime < 0f)
            {
                _arriveTime = now;
                return;
            }

            if (now - _arriveTime >= (isGunfire ? 5.0f : 4.0f))
            {
                BotOwner.Mover?.SetPose(1f);
                BotOwner.MovementResume();
                BotRoamController.StopRoam(BotOwner, isGunfire ? 18f : 20f);
            }

            return;
        }

        _arriveTime = -1f;
        BotOwner.Steering?.LookToMovingDirection();

        if (now >= _nextMoveTime)
        {
            _nextMoveTime = now + 2.4f;
            BotFleeController.EnsureStandingUp(BotOwner);
            BotOwner.Mover?.SetPose(1f);
            BotOwner.Mover?.GoToPoint(dest, false, 1.8f, true, false, false, false);

            // Tactical pacing: jog across long stretches (>28m), alert combat walk approaching cover/gunfire.
            var shouldSprint = distSq > 28f * 28f;
            if (shouldSprint)
            {
                var med = BotMedSurvivalHelper.EvaluateMedicalState(BotOwner);
                shouldSprint = !med.NeedsPainkiller;
            }

            BotOwner.Mover?.Sprint(shouldSprint, false);
        }

        if ((BotOwner.Position - _lastProgressPos).sqrMagnitude > 2.25f)
        {
            _lastProgressPos = BotOwner.Position;
            _lastProgressTime = now;
        }
        else if (now - _lastProgressTime > 5.5f)
        {
            // Stuck on a closed door or blocked nav link -> drop waypoint cleanly and pick another later.
            BotOwner.Mover?.Sprint(false, false);
            BotRoamController.StopRoam(BotOwner, 10f);
        }
    }
}
