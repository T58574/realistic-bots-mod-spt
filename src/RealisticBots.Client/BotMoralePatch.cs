using System;
using System.Reflection;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Adds dynamic combat morale reactions (active cover retreat, wounded retreat+heal,
/// grenade/explosion shock, helmet-hit contusion, tremor, berserk, contextual wounded voices)
/// when a bot takes damage.
/// </summary>
public sealed class BotMoralePatch : ModulePatch
{
    private sealed class MoraleState
    {
        public float NextAllowedTime;
        public float NextGrenadeShockTime;
    }

    private static readonly System.Random Rng = new();
    private static readonly BotIdStateStore<MoraleState> States = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotMemory), nameof(BotMemory.GetHit));
    }

    [PatchPostfix]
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
        BotMedSurvivalHelper.InvalidateMedicalCache(bot);
        var shooterPos = ResolveThreatOrigin(bot, damageInfo);
        var attacker = damageInfo.Player?.iPlayer;
        BotFleeController.RecordCombatMemory(bot, shooterPos, attacker);
        BotTargetPriorityTracker.OnBotHitBy(bot, attacker, damageInfo.Damage);

        // Grenade / explosion contusion and shock (bypasses normal hit cooldown, but deduplicated across limbs).
        if (RealisticBotsClientPlugin.EnableGrenadeShock.Value && IsExplosiveDamage(damageInfo.DamageType))
        {
            var shockState = States.GetOrCreate(bot);
            if (Time.time < shockState.NextGrenadeShockTime)
            {
                return;
            }

            shockState.NextGrenadeShockTime = Time.time + 4.5f;
            try
            {
                ahc?.DoContusion(18f, 0.55f);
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

        // Surviving a helmet/head armor hit or ricochet rings the bot's bell (like a real player).
        if (RealisticBotsClientPlugin.EnableHelmetContusion.Value
            && IsHeadCollider(damageInfo.BodyPartColliderType)
            && (damageInfo.DidArmorDamage > 0f || damageInfo.BlockedBy.HasValue || damageInfo.DeflectedBy.HasValue))
        {
            try
            {
                ahc?.DoContusion(8f, 0.45f);
                ahc?.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 15f, 4f, 1f, null);
                BotVoiceMap.TrySpeak(bot, VoiceSituation.WoundedHeavy, 2.5f, force: true);
                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    var hitRole = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                    RealisticBotsClientPlugin.Log.LogInfo($"Helmet-hit contusion triggered on '{hitRole}'.");
                }
            }
            catch (Exception ex)
            {
                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogWarning($"Helmet contusion failed: {ex.Message}");
                }
            }
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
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

            // If bot is already dry and extracting/scavenging, only trigger immediate flee if threat is close.
            if (BotFleeController.IsDryDisengaged(bot))
            {
                if ((bot.Position - shooterPos).sqrMagnitude < 22f * 22f)
                {
                    BotFleeController.TriggerFlee(bot, shooterPos, 6f, "dry bot under fire");
                }

                return;
            }

            // Wounded tactical bots retreat to cover and heal when below 60% HP,
            // ONLY if the attacker isn't already in CQB range (<13m) or the bot is critically wounded.
            var shooterDistSq = (bot.Position - shooterPos).sqrMagnitude;
            if (RealisticBotsClientPlugin.EnableRetreatHeal.Value
                && hpRatio < 0.60f
                && BotFleeController.IsTacticalHealRole(lower)
                && BotFleeController.CanAttemptHealNow(bot))
            {
                var med = BotMedSurvivalHelper.EvaluateMedicalState(bot);
                var allowCqbRetreat = shooterDistSq >= 13f * 13f || hpRatio < 0.30f || med.HasHeavyBleed;
                if (allowCqbRetreat && BotMedSurvivalHelper.HasUsableHealOrBleedMed(bot, med))
                {
                    BotVoiceMap.TrySpeak(bot, VoiceSituation.RetreatHeal, 3f, force: true);
                    BotFleeController.TriggerFlee(bot, shooterPos, 8f, $"retreat to heal ({hpRatio:P0})", healAfter: true);
                    return;
                }
            }

            if (BotFleeController.IsCowardRole(lower))
            {
                // Don't send scavs fleeing on a 1-HP graze/scratch at 99% HP.
                if (hpRatio >= 0.88f && damageInfo.Damage < 12f)
                {
                    return;
                }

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

    private static Vector3 ResolveThreatOrigin(BotOwner bot, DamageInfo damageInfo)
    {
        var shooter = damageInfo.Player?.iPlayer;
        if (shooter != null && shooter.Position != Vector3.zero)
        {
            return shooter.Position;
        }

        if (damageInfo.MasterOrigin != Vector3.zero && (damageInfo.MasterOrigin - bot.Position).sqrMagnitude > 4f)
        {
            return damageInfo.MasterOrigin;
        }

        // Derive approximate incoming direction instead of using HitPoint (which is on the bot's own body).
        if (damageInfo.Direction.sqrMagnitude > 0.01f)
        {
            return bot.Position - damageInfo.Direction.normalized * 18f;
        }

        return BotFleeController.GetThreatPosition(bot, bot.Position + bot.LookDirection * 12f);
    }

    private static bool IsHeadCollider(EBodyPartColliderType colliderType) =>
        colliderType is EBodyPartColliderType.HeadCommon
            or EBodyPartColliderType.ParietalHead
            or EBodyPartColliderType.BackHead
            or EBodyPartColliderType.Ears
            or EBodyPartColliderType.Eyes
            or EBodyPartColliderType.Jaw;

    private static bool IsExplosiveDamage(EDamageType type) =>
        type is EDamageType.Explosion
            or EDamageType.GrenadeFragment
            or EDamageType.Landmine
            or EDamageType.ThermobaricExplosion
            or EDamageType.Artillery;

    private static bool Roll(float chance) => chance > 0f && Rng.NextDouble() < chance;
}
