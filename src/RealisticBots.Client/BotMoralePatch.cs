using System;
using System.Runtime.CompilerServices;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using HarmonyLib;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Adds dynamic combat morale reactions (panic/retreat, tremor, berserk) when a bot takes damage.
/// </summary>
[HarmonyPatch(typeof(BotMemory), nameof(BotMemory.GetHit))]
public static class BotMoralePatch
{
    private sealed class MoraleState
    {
        public float NextAllowedTime;
    }

    private static readonly System.Random Rng = new();
    private static readonly ConditionalWeakTable<BotOwner, MoraleState> States = new();

    private static void Postfix(BotMemory __instance, DamageInfo damageInfo)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.EnableCombatMorale.Value)
        {
            return;
        }

        var bot = __instance?._owner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreateValue(bot);
        if (now < state.NextAllowedTime)
        {
            return;
        }

        state.NextAllowedTime = now + RealisticBotsClientPlugin.MoraleCooldownSeconds.Value;

        var role = bot.Profile?.Info?.Settings?.Role.ToString();
        if (string.IsNullOrEmpty(role))
        {
            return;
        }

        var ahc = bot.HealthController as ActiveHealthController;
        var lower = role.ToLowerInvariant();
        var hitPoint = damageInfo.HitPoint != Vector3.zero ? damageInfo.HitPoint : bot.Position;

        try
        {
            switch (lower)
            {
                case "assault":
                case "marksman":
                case "cursedassault":
                case "bossbully":
                    if (Roll(RealisticBotsClientPlugin.ScavHitPanicChance.Value))
                    {
                        __instance.SetPanicPoint(new PlaceForCheck(hitPoint, PlaceForCheckType.danger), true);
                        bot.BotTalk?.TrySay(EPhraseTrigger.OnBeingHurt);
                        ahc?.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 30f, 5f, 1f, null);
                        LogMorale(role, "Panic + Tremor");
                    }
                    else if (ahc != null && lower != "bossbully" && Roll(RealisticBotsClientPlugin.BerserkOnHitChance.Value * 0.25f))
                    {
                        ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 20f, 5f, 1f, null);
                        bot.BotTalk?.TrySay(EPhraseTrigger.OnFight);
                        LogMorale(role, "Berserk");
                    }

                    break;

                case "bosstagilla":
                case "bosstagillaagro":
                case "pmcbot":
                    if (ahc != null && Roll(RealisticBotsClientPlugin.BerserkOnHitChance.Value))
                    {
                        ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 25f, 5f, 1f, null);
                        bot.BotTalk?.TrySay(EPhraseTrigger.OnFight);
                        LogMorale(role, "Berserk");
                    }

                    break;

                case "pmcbear":
                case "pmcusec":
                    if (ahc != null && Roll(RealisticBotsClientPlugin.BerserkOnHitChance.Value * 0.25f))
                    {
                        ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 20f, 5f, 1f, null);
                        bot.BotTalk?.TrySay(EPhraseTrigger.OnFight);
                        LogMorale(role, "Berserk");
                    }

                    break;
            }
        }
        catch (Exception ex)
        {
            RealisticBotsClientPlugin.Log.LogWarning($"Failed combat morale reaction for '{role}': {ex.Message}");
        }
    }

    private static bool Roll(float chance) => chance > 0f && Rng.NextDouble() < chance;

    private static void LogMorale(string role, string reaction)
    {
        if (RealisticBotsClientPlugin.DebugLogging.Value)
        {
            RealisticBotsClientPlugin.Log.LogInfo($"Combat morale [{reaction}] triggered on '{role}'.");
        }
    }
}
