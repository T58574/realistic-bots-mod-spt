using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

public static class BotFleeController
{
    private sealed class BotRuntimeState
    {
        public float NextTickTime;
        public float FleeUntil;
        public float NextRepathTime;
        public float SurrenderUntil;
        public float NextScavengeTime;
        public float NextHealTime;
        public bool WantsHealAfterFlee;
        public Vector3 ThreatPos;
        public bool WasHasEnemy;
        public float NextAmbientVoiceTime;
        public bool HandledEmpty;
        public bool SeekingCorpseForWeapon;
    }

    private static readonly System.Random Rng = new();
    private static readonly ConditionalWeakTable<BotOwner, BotRuntimeState> States = new();
    private static readonly List<WeakReference<BotOwner>> ActiveBots = new();
    private static readonly object ActiveBotsLock = new();
    private static readonly float[] SearchAnglesDeg = [0f, 35f, -35f, 70f, -70f, 110f, -110f, 150f, -150f];

    private static readonly EquipmentSlot[] WeaponSlots =
    [
        EquipmentSlot.FirstPrimaryWeapon,
        EquipmentSlot.SecondPrimaryWeapon,
        EquipmentSlot.Holster
    ];

    private static readonly EquipmentSlot[] StorageSlots =
    [
        EquipmentSlot.TacticalVest,
        EquipmentSlot.Pockets,
        EquipmentSlot.Backpack
    ];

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

    public static void RegisterBot(BotOwner bot)
    {
        if (bot == null)
        {
            return;
        }

        lock (ActiveBotsLock)
        {
            for (var i = ActiveBots.Count - 1; i >= 0; i--)
            {
                if (!ActiveBots[i].TryGetTarget(out var existing) || existing == null || existing.IsDead)
                {
                    ActiveBots.RemoveAt(i);
                    continue;
                }

                if (ReferenceEquals(existing, bot))
                {
                    return;
                }
            }

            ActiveBots.Add(new WeakReference<BotOwner>(bot));
        }
    }

    /// <summary>
    /// Pure, recursion-free ammo check directly over bot equipment slots.
    /// NEVER calls BotReload.CanReload or BotWeaponInfo.CheckHaveAmmoForReload (avoids StackOverflowException).
    /// </summary>
    public static bool HasAnyAmmoLeft(BotOwner bot)
    {
        if (_inAmmoCheck || bot == null)
        {
            return true;
        }

        _inAmmoCheck = true;
        try
        {
            var equipment = bot.GetPlayer?.InventoryController?.Inventory?.Equipment;
            if (equipment == null)
            {
                return true;
            }

            for (var i = 0; i < WeaponSlots.Length; i++)
            {
                if (equipment.GetSlot(WeaponSlots[i])?.ContainedItem is Weapon weapon)
                {
                    if (weapon.ChamberAmmoCount > 0 || weapon.GetCurrentMagazineCount() > 0)
                    {
                        return true;
                    }
                }
            }

            for (var i = 0; i < StorageSlots.Length; i++)
            {
                var container = equipment.GetSlot(StorageSlots[i])?.ContainedItem;
                if (container == null)
                {
                    continue;
                }

                foreach (var item in container.GetAllItems())
                {
                    if (item is Magazine mag && mag.Count > 0)
                    {
                        return true;
                    }

                    if (item is Ammo ammo && ammo.StackObjectsCount > 0)
                    {
                        return true;
                    }
                }
            }

            return false;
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

    public static bool TriggerFlee(BotOwner bot, Vector3 threatPos, float durationSec, string reason, bool healAfter = false)
    {
        if (!RealisticBotsClientPlugin.EnableFleeBehavior.Value || bot == null || bot.IsDead)
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreateValue(bot);
        state.ThreatPos = threatPos;
        state.FleeUntil = Mathf.Max(state.FleeUntil, now + durationSec);
        state.NextRepathTime = 0f;
        if (healAfter)
        {
            state.WantsHealAfterFlee = true;
        }

        if (bot.Memory != null)
        {
            bot.Memory.ShallRunIfNoAmmo = true;
        }

        var moved = IssueFleeMove(bot, state, now);

        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
            RealisticBotsClientPlugin.Log.LogInfo($"Flee ({reason}) on '{role}' for {durationSec:0}s moved={moved}.");
        }

        return moved;
    }

    public static void AlertNearbyAggressiveBotsOfDryEnemy(BotOwner dryBot)
    {
        if (!RealisticBotsClientPlugin.EnablePushDryEnemy.Value || dryBot == null)
        {
            return;
        }

        var pos = dryBot.Position;
        var maxDistSq = 30f * 30f;
        var drySide = dryBot.Profile?.Info?.Side;

        List<BotOwner> snapshot;
        lock (ActiveBotsLock)
        {
            snapshot = new List<BotOwner>(ActiveBots.Count);
            for (var i = ActiveBots.Count - 1; i >= 0; i--)
            {
                if (!ActiveBots[i].TryGetTarget(out var candidate) || candidate == null || candidate.IsDead)
                {
                    ActiveBots.RemoveAt(i);
                    continue;
                }

                snapshot.Add(candidate);
            }
        }

        foreach (var other in snapshot)
        {
            if (ReferenceEquals(other, dryBot))
            {
                continue;
            }

            if (other.Profile?.Info?.Side == drySide)
            {
                continue;
            }

            if ((other.Position - pos).sqrMagnitude > maxDistSq)
            {
                continue;
            }

            var role = other.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
            if (!IsAggressivePushRole(role) || !HasAnyAmmoLeft(other))
            {
                continue;
            }

            try
            {
                if (other.HealthController is ActiveHealthController ahc)
                {
                    ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 15f, 5f, 1f, null);
                }

                other.Mover?.GoToPoint(pos, false, 3f, true, false, false, true);
                other.Mover?.Sprint(true, false);
                BotVoiceMap.TrySpeak(other, VoiceSituation.PushDryEnemy, 4f);
            }
            catch
            {
                // Keep raid stable even if a single bot push fails.
            }
        }
    }

    public static bool MarkEmptyHandled(BotOwner bot)
    {
        var state = States.GetOrCreateValue(bot);
        if (state.HandledEmpty)
        {
            return false;
        }

        state.HandledEmpty = true;
        return true;
    }

    public static void ResetEmptyHandled(BotOwner bot)
    {
        var state = States.GetOrCreateValue(bot);
        state.HandledEmpty = false;
        state.SeekingCorpseForWeapon = false;
    }

    public static void TickBot(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreateValue(bot);
        if (now < state.NextTickTime)
        {
            return;
        }

        state.NextTickTime = now + 0.5f;
        RegisterBot(bot);

        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        var hasEnemy = bot.Memory?.GoalEnemy != null;

        if (hasEnemy && !state.WasHasEnemy)
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.FirstContact, 5f);
        }
        else if (!hasEnemy && state.WasHasEnemy)
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.LostVisual, 6f);
        }

        state.WasHasEnemy = hasEnemy;

        // Ambient patrol chatter when calm.
        if (!hasEnemy && now >= state.NextAmbientVoiceTime)
        {
            if (state.NextAmbientVoiceTime > 0f && RealisticBotsClientPlugin.EnableExpandedVoices.Value)
            {
                BotVoiceMap.TrySpeak(bot, VoiceSituation.IdleAmbient, 10f);
            }

            state.NextAmbientVoiceTime = now + 28f + (float)(Rng.NextDouble() * 32.0);
        }

        // Scenario 7 recovery: bot that previously ran dry got ammo/weapon back (e.g. from Looting Bots) -> return to fight!
        var hasAmmo = HasAnyAmmoLeft(bot);
        if (state.HandledEmpty && hasAmmo)
        {
            ResetEmptyHandled(bot);
            state.FleeUntil = 0f;
            state.SurrenderUntil = 0f;
            BotVoiceMap.TrySpeak(bot, VoiceSituation.BackInFight, 3f, force: true);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"Bot '{role}' rearmed from loot -> back in fight!");
            }
        }

        // Scenario 1: wounded tactical bot finishes fleeing and starts self-heal.
        if (state.WantsHealAfterFlee && now >= state.FleeUntil && now >= state.NextHealTime)
        {
            state.WantsHealAfterFlee = false;
            TryStartHeal(bot, role, state, now);
        }

        // Scenario 3: cornered unarmed scav freeze/surrender.
        if (now < state.SurrenderUntil)
        {
            bot.Mover?.Stop();
            return;
        }

        // Scenario 7 & 3: handle dry firearm while facing an enemy.
        if (RealisticBotsClientPlugin.EnableOutOfAmmoPanic.Value && hasEnemy && !hasAmmo)
        {
            if (IsMeleeRushRole(role))
            {
                if (MarkEmptyHandled(bot))
                {
                    bot.WeaponManager?.Selector?.ChangeToMelee();
                    if (bot.HealthController is ActiveHealthController ahc)
                    {
                        ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 30f, 5f, 1f, null);
                    }

                    BotVoiceMap.TrySpeak(bot, VoiceSituation.MeleeRush, 3f, force: true);
                }
            }
            else if (now >= state.FleeUntil)
            {
                HandleDryNonMeleeBot(bot, role, state, now);
            }
        }

        // Scenario 4: post-combat scavenger moves to nearest fresh corpse (hands off to Looting Bots).
        if (!hasEnemy && RealisticBotsClientPlugin.EnablePostCombatScavenge.Value && now >= state.NextScavengeTime && now >= state.FleeUntil)
        {
            if (role is not ("marksman" or "bosszryachiy" or "followerzryachiy" or "bossboarsniper"))
            {
                state.NextScavengeTime = now + 18f;
                if (TryMoveToNearestCorpse(bot, 35f, out _))
                {
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.ScavengeCorpse, 8f);
                }
            }
        }

        // Actively maintain flee movement away from threat.
        if (RealisticBotsClientPlugin.EnableFleeBehavior.Value && now < state.FleeUntil && !state.SeekingCorpseForWeapon)
        {
            var distSq = (bot.Position - state.ThreatPos).sqrMagnitude;
            var fleeDist = RealisticBotsClientPlugin.FleeDistanceMeters.Value;
            if (distSq >= fleeDist * fleeDist)
            {
                state.FleeUntil = 0f;
                if (state.WantsHealAfterFlee)
                {
                    state.WantsHealAfterFlee = false;
                    TryStartHeal(bot, role, state, now);
                }

                return;
            }

            if (now >= state.NextRepathTime)
            {
                IssueFleeMove(bot, state, now);
            }
        }
    }

    public static void HandleDryNonMeleeBot(BotOwner bot, string lowerRole)
    {
        if (bot == null)
        {
            return;
        }

        HandleDryNonMeleeBot(bot, lowerRole, States.GetOrCreateValue(bot), Time.time);
    }

    private static void HandleDryNonMeleeBot(BotOwner bot, string lowerRole, BotRuntimeState state, float now)
    {

        if (MarkEmptyHandled(bot))
        {
            AlertNearbyAggressiveBotsOfDryEnemy(bot);
        }

        // Scenario 7: prefer sprinting to a nearby corpse to scavenge a weapon.
        if (RealisticBotsClientPlugin.EnableSeekCorpseWhenDry.Value && TryMoveToNearestCorpse(bot, 40f, out var corpsePos))
        {
            state.SeekingCorpseForWeapon = true;
            state.FleeUntil = now + 10f;
            state.ThreatPos = GetThreatPosition(bot, bot.Position);
            BotVoiceMap.TrySpeak(bot, VoiceSituation.OutOfAmmoSeekCorpse, 3f, force: true);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"Dry bot '{lowerRole}' sprinting to corpse at {corpsePos}.");
            }

            return;
        }

        state.SeekingCorpseForWeapon = false;
        var threatPos = GetThreatPosition(bot, bot.Position);
        var moved = TriggerFlee(bot, threatPos, 11f, "all weapons dry");
        if (moved)
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.OutOfAmmoFlee, 2.5f, force: true);
        }
        else if (RealisticBotsClientPlugin.EnableCorneredSurrender.Value && IsCowardRole(lowerRole))
        {
            // Scenario 3: cornered unarmed scav stops aiming empty gun and cowers.
            state.SurrenderUntil = now + 8f;
            bot.Mover?.Stop();
            BotVoiceMap.TrySpeak(bot, VoiceSituation.SurrenderCornered, 3f, force: true);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"Dry bot '{lowerRole}' cornered -> surrender/cower 8s.");
            }
        }
    }

    private static bool TryMoveToNearestCorpse(BotOwner bot, float maxDist, out Vector3 targetPos)
    {
        targetPos = Vector3.zero;
        var group = bot?.BotsGroup;
        var dbc = group?.DeadBodiesController;
        if (dbc == null)
        {
            return false;
        }

        List<DeadBody> bodies;
        try
        {
            bodies = dbc.BodiesByGroup(group);
        }
        catch
        {
            return false;
        }

        if (bodies == null || bodies.Count == 0)
        {
            return false;
        }

        var maxDistSq = maxDist * maxDist;
        var bestDistSq = maxDistSq;
        DeadBody best = null;

        for (var i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            if (body == null || body.Player == null)
            {
                continue;
            }

            var dSq = (body.Position - bot.Position).sqrMagnitude;
            if (dSq > 4f && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = body;
            }
        }

        if (best == null)
        {
            return false;
        }

        try
        {
            if (NavMesh.SamplePosition(best.Position, out var hit, 4f, NavMesh.AllAreas))
            {
                targetPos = hit.position;
                bot.Mover?.GoToPoint(hit.position, false, 1.8f, true, false, false, true);
                bot.Mover?.Sprint(true, false);
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static void TryStartHeal(BotOwner bot, string lowerRole, BotRuntimeState state, float now)
    {
        if (!RealisticBotsClientPlugin.EnableRetreatHeal.Value || !IsTacticalHealRole(lowerRole))
        {
            return;
        }

        try
        {
            var firstAid = bot.Medecine?.FirstAid;
            if (firstAid == null || !firstAid.Damaged || !firstAid.Have2Do || !firstAid.CanUseByTime())
            {
                return;
            }

            state.NextHealTime = now + 15f;
            BotVoiceMap.TrySpeak(bot, VoiceSituation.RetreatHeal, 4f, force: true);
            firstAid.TryApplyToCurrentPart(null, null);
        }
        catch
        {
            // Never crash raid on heal attempt.
        }
    }

    private static bool IssueFleeMove(BotOwner bot, BotRuntimeState state, float now)
    {
        state.NextRepathTime = now + 2.0f;
        var away = bot.Position - state.ThreatPos;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
        {
            var rndAngle = (float)(Rng.NextDouble() * Math.PI * 2.0);
            away = new Vector3(Mathf.Cos(rndAngle), 0f, Mathf.Sin(rndAngle));
        }
        else
        {
            away.Normalize();
        }

        var fleeDist = RealisticBotsClientPlugin.FleeDistanceMeters.Value;
        var destination = bot.Position;
        var found = false;

        foreach (var deg in SearchAnglesDeg)
        {
            var dir = Quaternion.Euler(0f, deg, 0f) * away;
            var candidate = bot.Position + dir * fleeDist;
            if (NavMesh.SamplePosition(candidate, out var hit, 8f, NavMesh.AllAreas))
            {
                if ((hit.position - bot.Position).sqrMagnitude > 25f)
                {
                    destination = hit.position;
                    found = true;
                    break;
                }
            }
        }

        if (!found)
        {
            return false;
        }

        try
        {
            bot.Memory?.SetPanicPoint(new PlaceForCheck(state.ThreatPos, PlaceForCheckType.danger), true);
            bot.Mover?.GoToPoint(destination, false, 2.5f, true, false, false, true);
            bot.Mover?.Sprint(true, false);
            return true;
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"Flee move failed: {ex.Message}");
            }

            return false;
        }
    }
}

[HarmonyPatch(typeof(BotOwner), nameof(BotOwner.UpdateManual))]
public static class BotTickPatch
{
    private static void Postfix(BotOwner __instance)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value)
        {
            return;
        }

        BotFleeController.TickBot(__instance);
    }
}
