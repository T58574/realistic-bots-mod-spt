using System;
using System.Runtime.CompilerServices;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using HarmonyLib;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Adds dynamic combat morale reactions (active flee/retreat, wounded retreat+heal,
/// grenade/explosion shock, tremor, berserk, contextual wounded voices) when a bot takes damage.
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

        var ahc = bot.HealthController as ActiveHealthController;
        var shooterPos = damageInfo.Player?.iPlayer?.Position ?? (damageInfo.HitPoint != Vector3.zero ? damageInfo.HitPoint : bot.Position);

        // Scenario 5: grenade / explosion contusion and shock (bypasses normal hit cooldown).
        if (RealisticBotsClientPlugin.EnableGrenadeShock.Value && IsExplosiveDamage(damageInfo.DamageType))
        {
            try
            {
                ahc?.DoContusion(20f, 0.55f);
                ahc?.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 25f, 5f, 1f, null);
                BotVoiceMap.TrySpeak(bot, VoiceSituation.GrenadeShock, 3f, force: true);
                BotFleeController.TriggerFlee(bot, shooterPos, 7f, "explosion shock");
            }
            catch (Exception ex)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"Grenade shock reaction failed: {ex.Message}");
            }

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

        var lower = role.ToLowerInvariant();
        var hpRatio = 1f;
        if (ahc != null)
        {
            var common = ahc.GetBodyPartHealth(EBodyPart.Common, false);
            if (common.Maximum > 0f)
            {
                hpRatio = common.Current / common.Maximum;
            }
        }

        try
        {
            BotVoiceMap.TrySpeak(bot, hpRatio < 0.5f ? VoiceSituation.WoundedHeavy : VoiceSituation.WoundedLight, 2.5f);

            // Scenario 1: wounded tactical bots retreat and heal when below 60% HP.
            if (RealisticBotsClientPlugin.EnableRetreatHeal.Value && hpRatio < 0.60f && BotFleeController.IsTacticalHealRole(lower))
            {
                var firstAid = bot.Medecine?.FirstAid;
                if (firstAid != null && firstAid.Damaged && firstAid.Have2Do && firstAid.CanUseByTime())
                {
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.RetreatHeal, 3f, force: true);
                    BotFleeController.TriggerFlee(bot, shooterPos, 6f, $"retreat to heal ({hpRatio:P0})", healAfter: true);
                    return;
                }
            }

            if (BotFleeController.IsCowardRole(lower))
            {
                var panicChance = RealisticBotsClientPlugin.ScavHitPanicChance.Value;
                if (hpRatio < 0.5f)
                {
                    panicChance = Mathf.Min(0.95f, panicChance + 0.30f);
                }

                if (Roll(panicChance))
                {
                    ahc?.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 35f, 5f, 1f, null);
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.PanicFlee, 2.5f, force: true);
                    BotFleeController.TriggerFlee(bot, shooterPos, 9f, $"hit panic (hp {hpRatio:P0})");
                }
                else if (ahc != null && lower != "bossbully" && Roll(RealisticBotsClientPlugin.BerserkOnHitChance.Value * 0.25f))
                {
                    ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 20f, 5f, 1f, null);
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.Berserk, 3f, force: true);
                }

                return;
            }

            if (lower is "bosstagilla" or "bosstagillaagro" or "pmcbot")
            {
                if (ahc != null && Roll(RealisticBotsClientPlugin.BerserkOnHitChance.Value))
                {
                    ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 25f, 5f, 1f, null);
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.Berserk, 3f, force: true);
                }

                return;
            }

            if (lower is "pmcbear" or "pmcusec")
            {
                if (ahc != null && Roll(RealisticBotsClientPlugin.BerserkOnHitChance.Value * 0.25f))
                {
                    ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 20f, 5f, 1f, null);
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.Berserk, 3f, force: true);
                }
                else if (hpRatio < 0.4f && Roll(0.45f))
                {
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.PanicFlee, 3f, force: true);
                    BotFleeController.TriggerFlee(bot, shooterPos, 7f, "pmc wounded retreat");
                }
            }
        }
        catch (Exception ex)
        {
            RealisticBotsClientPlugin.Log.LogWarning($"Failed combat morale reaction for '{role}': {ex.Message}");
        }
    }

    private static bool IsExplosiveDamage(EDamageType type) =>
        type is EDamageType.Explosion
            or EDamageType.GrenadeFragment
            or EDamageType.Landmine
            or EDamageType.ThermobaricExplosion
            or EDamageType.Artillery;

    private static bool Roll(float chance) => chance > 0f && Rng.NextDouble() < chance;
}
