using System;
using System.Runtime.CompilerServices;
using EFT;
using EFT.HealthSystem;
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
        public Vector3 ThreatPos;
        public bool WasHasEnemy;
        public float NextAmbientVoiceTime;
        public bool HandledEmpty;
    }

    private static readonly System.Random Rng = new();
    private static readonly ConditionalWeakTable<BotOwner, BotRuntimeState> States = new();
    private static readonly float[] SearchAnglesDeg = [0f, 35f, -35f, 70f, -70f, 110f, -110f, 150f, -150f];

    public static bool IsMeleeRushRole(string lowerRole) =>
        lowerRole is "bosstagilla" or "bosstagillaagro" or "bosskilla" or "bosskillaagro" or "bosskolontay";

    public static bool IsCowardRole(string lowerRole) =>
        lowerRole is "assault" or "marksman" or "cursedassault" or "crazyassaultevent" or "bossbully" or "followerboar" or "bossboarsniper";

    public static bool HasAnyAmmoLeft(BotOwner bot)
    {
        var wm = bot?.WeaponManager;
        if (wm == null)
        {
            return true;
        }

        if (wm.HaveBullets)
        {
            return true;
        }

        return InfoHasAmmo(wm.MainWeaponInfo)
            || InfoHasAmmo(wm.SecondWeaponInfo)
            || InfoHasAmmo(wm.PistolWeaponInfo);
    }

    private static bool InfoHasAmmo(BotWeaponInfo info)
    {
        if (info == null)
        {
            return false;
        }

        if (info.BulletCount > 0)
        {
            return true;
        }

        try
        {
            return info.CheckHaveAmmoForReload();
        }
        catch
        {
            return false;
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

    public static void TriggerFlee(BotOwner bot, Vector3 threatPos, float durationSec, string reason)
    {
        if (!RealisticBotsClientPlugin.EnableFleeBehavior.Value || bot == null || bot.IsDead)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreateValue(bot);
        state.ThreatPos = threatPos;
        state.FleeUntil = Mathf.Max(state.FleeUntil, now + durationSec);
        state.NextRepathTime = 0f;

        if (bot.Memory != null)
        {
            bot.Memory.ShallRunIfNoAmmo = true;
        }

        IssueFleeMove(bot, state, now);

        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
            RealisticBotsClientPlugin.Log.LogInfo($"Flee triggered on '{role}' for {durationSec:0}s ({reason}).");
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

        state.NextTickTime = now + 0.5f;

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

        // If all firearms are empty while facing an enemy, stop kneeling/staring and flee (or melee rush for berserk bosses).
        if (RealisticBotsClientPlugin.EnableOutOfAmmoPanic.Value && hasEnemy && !HasAnyAmmoLeft(bot))
        {
            var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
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
                if (MarkEmptyHandled(bot))
                {
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.OutOfAmmoFlee, 2.5f, force: true);
                }

                TriggerFlee(bot, GetThreatPosition(bot, bot.Position), 10f, "no ammo left");
            }
        }

        // Actively maintain fleeing movement away from threat.
        if (RealisticBotsClientPlugin.EnableFleeBehavior.Value && now < state.FleeUntil)
        {
            var distSq = (bot.Position - state.ThreatPos).sqrMagnitude;
            var fleeDist = RealisticBotsClientPlugin.FleeDistanceMeters.Value;
            if (distSq >= fleeDist * fleeDist)
            {
                state.FleeUntil = 0f;
                return;
            }

            if (now >= state.NextRepathTime)
            {
                IssueFleeMove(bot, state, now);
            }
        }
    }

    private static void IssueFleeMove(BotOwner bot, BotRuntimeState state, float now)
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
            return;
        }

        try
        {
            bot.Memory?.SetPanicPoint(new PlaceForCheck(state.ThreatPos, PlaceForCheckType.danger), true);
            bot.Mover?.GoToPoint(destination, false, 2.5f, true, false, false, true);
            bot.Mover?.Sprint(true, false);
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"Flee move failed: {ex.Message}");
            }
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
