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
        public float NextDryHandleTime;
        public float SurrenderUntil;
        public float NextHealTime;
        public float LastAmmoCheckTime = -10f;
        public bool CachedHasAmmo = true;
        public bool WantsHealAfterFlee;
        public Vector3 ThreatPos;
        public bool WasHasEnemy;
        public float NextAmbientVoiceTime;
        public bool HandledEmpty;
    }

    private static readonly System.Random Rng = new();
    private static readonly ConditionalWeakTable<BotOwner, BotRuntimeState> States = new();
    private static readonly List<WeakReference<BotOwner>> ActiveBots = new();
    private static readonly object ActiveBotsLock = new();
    private static readonly float[] SearchAnglesDeg = [0f, 45f, -45f];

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
    /// Cached, pure, recursion-free ammo check over bot equipment slots.
    /// NEVER calls BotReload.CanReload or BotWeaponInfo.CheckHaveAmmoForReload.
    /// </summary>
    public static bool HasAnyAmmoLeft(BotOwner bot, bool forceRefresh = false)
    {
        if (_inAmmoCheck || bot == null)
        {
            return true;
        }

        var state = States.GetOrCreateValue(bot);
        var now = Time.time;
        if (!forceRefresh && now - state.LastAmmoCheckTime < 2.0f)
        {
            return state.CachedHasAmmo;
        }

        _inAmmoCheck = true;
        try
        {
            var result = ScanInventoryForAmmo(bot);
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

    private static bool ScanInventoryForAmmo(BotOwner bot)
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
    /// Integrates cleanly with vanilla AI panic state (SetPanicPoint + ShallRunIfNoAmmo)
    /// and issues at most one NavMesh escape path per cooldown window to avoid fighting BigBrain/LootingBots.
    /// </summary>
    public static bool TriggerFlee(BotOwner bot, Vector3 threatPos, float durationSec, string reason, bool healAfter = false)
    {
        if (!RealisticBotsClientPlugin.EnableFleeBehavior.Value || bot == null || bot.IsDead)
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreateValue(bot);
        if (now < state.NextRepathTime)
        {
            return true;
        }

        state.ThreatPos = threatPos;
        state.FleeUntil = now + durationSec;
        state.NextRepathTime = now + 4.0f;
        if (healAfter)
        {
            state.WantsHealAfterFlee = true;
        }

        if (bot.Memory != null)
        {
            bot.Memory.ShallRunIfNoAmmo = true;
            bot.Memory.SetPanicPoint(new PlaceForCheck(threatPos, PlaceForCheckType.danger), true);
        }

        var moved = TryIssueSingleEscapePath(bot, threatPos);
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
        var maxDistSq = 28f * 28f;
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
            if (ReferenceEquals(other, dryBot) || other.Profile?.Info?.Side == drySide)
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
                if (other.HealthController is ActiveHealthController ahc)
                {
                    ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 15f, 5f, 1f, null);
                }

                BotVoiceMap.TrySpeak(other, VoiceSituation.PushDryEnemy, 8f);
            }
            catch
            {
                // Keep raid stable.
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

        // Low-frequency tick (1.5s) to keep CPU overhead negligible.
        state.NextTickTime = now + 1.5f;
        RegisterBot(bot);

        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        var hasEnemy = bot.Memory?.GoalEnemy != null;

        if (hasEnemy && !state.WasHasEnemy)
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.FirstContact, 12f);
        }
        else if (!hasEnemy && state.WasHasEnemy)
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.LostVisual, 15f);
        }

        state.WasHasEnemy = hasEnemy;

        // Ambient patrol chatter when calm.
        if (!hasEnemy && now >= state.NextAmbientVoiceTime)
        {
            if (state.NextAmbientVoiceTime > 0f && RealisticBotsClientPlugin.EnableExpandedVoices.Value)
            {
                BotVoiceMap.TrySpeak(bot, VoiceSituation.IdleAmbient, 20f);
            }

            state.NextAmbientVoiceTime = now + 35f + (float)(Rng.NextDouble() * 40.0);
        }

        // Only re-scan inventory when the bot previously went dry (checks if Looting Bots rearmed it).
        if (state.HandledEmpty && now - state.LastAmmoCheckTime >= 3.0f && HasAnyAmmoLeft(bot, forceRefresh: true))
        {
            ResetEmptyHandled(bot);
            state.FleeUntil = 0f;
            state.SurrenderUntil = 0f;
            BotVoiceMap.TrySpeak(bot, VoiceSituation.BackInFight, 5f, force: true);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"Bot '{role}' rearmed from loot -> back in fight!");
            }
        }

        // Scenario 1: wounded tactical bot attempts heal after breaking contact.
        if (state.WantsHealAfterFlee && now >= state.FleeUntil && now >= state.NextHealTime)
        {
            state.WantsHealAfterFlee = false;
            TryStartHeal(bot, role, state, now);
        }

        // Scenario 3: cornered unarmed scav stops chasing for a short window.
        if (now < state.SurrenderUntil)
        {
            return;
        }

        // Optional lightweight post-combat scavenge (off by default when Looting Bots is installed).
        if (!hasEnemy && RealisticBotsClientPlugin.EnablePostCombatScavenge.Value && now >= state.FleeUntil)
        {
            if (role is not ("marksman" or "bosszryachiy" or "followerzryachiy" or "bossboarsniper") && now >= state.NextRepathTime)
            {
                state.NextRepathTime = now + 20f;
                if (TryMoveToNearestCorpse(bot, 35f))
                {
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.ScavengeCorpse, 15f);
                }
            }
        }
    }

    public static void HandleDryNonMeleeBot(BotOwner bot, string lowerRole)
    {
        if (bot == null)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreateValue(bot);
        if (now < state.NextDryHandleTime)
        {
            return;
        }

        // Hard cooldown prevents per-frame firing from TryChangeWeaponCauseNoAmmo / GetMagazineForReload.
        state.NextDryHandleTime = now + 8.0f;

        if (MarkEmptyHandled(bot))
        {
            AlertNearbyAggressiveBotsOfDryEnemy(bot);
        }

        // Scenario 7: if a corpse is nearby, head there so Looting Bots can pick up a weapon.
        if (RealisticBotsClientPlugin.EnableSeekCorpseWhenDry.Value && TryMoveToNearestCorpse(bot, 35f))
        {
            state.FleeUntil = now + 8f;
            BotVoiceMap.TrySpeak(bot, VoiceSituation.OutOfAmmoSeekCorpse, 6f, force: true);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"Dry bot '{lowerRole}' heading to nearby corpse.");
            }

            return;
        }

        var threatPos = GetThreatPosition(bot, bot.Position);
        var moved = TriggerFlee(bot, threatPos, 10f, "all weapons dry");
        if (moved)
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.OutOfAmmoFlee, 6f, force: true);
        }
        else if (RealisticBotsClientPlugin.EnableCorneredSurrender.Value && IsCowardRole(lowerRole))
        {
            state.SurrenderUntil = now + 8f;
            bot.Mover?.Stop();
            BotVoiceMap.TrySpeak(bot, VoiceSituation.SurrenderCornered, 6f, force: true);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"Dry bot '{lowerRole}' cornered -> surrender 8s.");
            }
        }
    }

    private static bool TryMoveToNearestCorpse(BotOwner bot, float maxDist)
    {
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

        var bestDistSq = maxDist * maxDist;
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
                bot.Mover?.GoToPoint(hit.position, false, 1.8f, true, false, false, false);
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

            state.NextHealTime = now + 20f;
            BotVoiceMap.TrySpeak(bot, VoiceSituation.RetreatHeal, 8f, force: true);
            firstAid.TryApplyToCurrentPart(null, null);
        }
        catch
        {
            // Keep raid stable.
        }
    }

    private static bool TryIssueSingleEscapePath(BotOwner bot, Vector3 threatPos)
    {
        var away = bot.Position - threatPos;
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
        for (var i = 0; i < SearchAnglesDeg.Length; i++)
        {
            var dir = Quaternion.Euler(0f, SearchAnglesDeg[i], 0f) * away;
            var candidate = bot.Position + dir * fleeDist;
            if (NavMesh.SamplePosition(candidate, out var hit, 6f, NavMesh.AllAreas))
            {
                if ((hit.position - bot.Position).sqrMagnitude > 25f)
                {
                    try
                    {
                        bot.Mover?.GoToPoint(hit.position, false, 2.5f, true, false, false, false);
                        bot.Mover?.Sprint(true, false);
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }
            }
        }

        return false;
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
