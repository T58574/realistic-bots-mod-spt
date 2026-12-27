using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Live reactive voice chatter and banter (inspired by SAIN, without arcade movement):
/// 1) Enemy voice banter: when a player (e.g. pressing F1) or opposing bot speaks nearby,
///    the closest aware enemy bot or boss talks back after a natural 0.6-1.3s pause.
/// 2) Squad callout acknowledgment: when a squadmate yells reload/cover/contact/heal,
///    a nearby teammate acknowledges with Roger/Covering/OnPosition.
/// </summary>
public sealed class BotVoiceConversationPatch : ModulePatch
{
    private static readonly System.Random Rng = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(Player),
            nameof(Player.Say),
            [
                typeof(EPhraseTrigger),
                typeof(bool),
                typeof(float),
                typeof(ETagStatus),
                typeof(int),
                typeof(bool),
                typeof(ETagFilter)
            ]);
    }

    [PatchPostfix]
    private static void Postfix(
        Player __instance,
        EPhraseTrigger phrase,
        ETagStatus mask,
        bool aggressive)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableExpandedVoices.Value
            || !RealisticBotsClientPlugin.EnableCombatChatterAndBanter.Value
            || BotVoiceMap.IsInReplyCall)
        {
            return;
        }

        if (__instance == null || !__instance.HealthController.IsAlive)
        {
            return;
        }

        if (IsNonConversationalPhrase(phrase))
        {
            return;
        }

        try
        {
            var speakerPos = __instance.Position;
            var speakerBot = __instance.AIData?.BotOwner;

            // 1. Squadmate callout acknowledgment (only for actionable squad phrases).
            if (speakerBot != null && IsSquadAckTrigger(phrase))
            {
                TrySquadAcknowledge(speakerBot, speakerPos);
            }

            // 2. Enemy voice banter (react to player F1 mumbles/taunts or nearby enemy shouting).
            var isLoudPhrase = aggressive
                || (mask & ETagStatus.Combat) != 0
                || phrase is EPhraseTrigger.Provocation
                    or EPhraseTrigger.Toxic
                    or EPhraseTrigger.OnFight
                    or EPhraseTrigger.OnFirstContact
                    or EPhraseTrigger.Gogogo
                    or EPhraseTrigger.Suppress
                    or EPhraseTrigger.OnEnemyConversation
                    or EPhraseTrigger.Rat
                    or EPhraseTrigger.Scav;

            var hearRadius = isLoudPhrase ? 26f : 15f;
            var hearRadiusSq = hearRadius * hearRadius;

            BotOwner bestResponder = null;
            var bestDistSq = hearRadiusSq;

            var bots = BotFleeController.GetCachedActiveBots();
            for (var i = 0; i < bots.Count; i++)
            {
                var bot = bots[i];
                if (bot == null || bot.IsDead || ReferenceEquals(bot, speakerBot))
                {
                    continue;
                }

                if (bot.GetPlayer != null && bot.GetPlayer.Id == __instance.Id)
                {
                    continue;
                }

                var dSq = (bot.Position - speakerPos).sqrMagnitude;
                if (dSq >= bestDistSq)
                {
                    continue;
                }

                if (!BotVoiceMap.CanReplyNow(bot))
                {
                    continue;
                }

                var role = BotFleeController.GetLowerRole(bot);
                if (BotVoiceMap.IsSilentStealthRole(role))
                {
                    continue;
                }

                if (IsSameGroupOrFriendly(bot, __instance))
                {
                    continue;
                }

                // Quiet mumbling only triggers a reply if the bot is already aware/engaged or very close (<= 11m).
                var hasEnemy = bot.Memory?.HaveEnemy == true;
                if (!isLoudPhrase && !hasEnemy && dSq > 11f * 11f)
                {
                    continue;
                }

                bestDistSq = dSq;
                bestResponder = bot;
            }

            if (bestResponder != null)
            {
                var responderRole = BotFleeController.GetLowerRole(bestResponder);
                var replyChance = BotVoiceMap.IsBossChatterRole(responderRole) ? 0.72 : 0.48;
                if (Rng.NextDouble() <= replyChance)
                {
                    var delay = 0.55f + (float)(Rng.NextDouble() * 0.75);
                    BotVoiceMap.TrySpeak(bestResponder, VoiceSituation.ReplyToEnemyVoice, 7f, delaySec: delay);
                }
            }
        }
        catch
        {
            // Never disrupt Player.Say audio playback.
        }
    }

    private static void TrySquadAcknowledge(BotOwner speakerBot, Vector3 speakerPos)
    {
        var group = speakerBot.BotsGroup;
        if (group == null || group.MembersCount <= 1)
        {
            return;
        }

        BotOwner bestAlly = null;
        var bestDistSq = 22f * 22f;

        var count = group.MembersCount;
        for (var i = 0; i < count; i++)
        {
            if (group.Member(i) is not BotOwner member || member.IsDead || ReferenceEquals(member, speakerBot))
            {
                continue;
            }

            if (!BotVoiceMap.CanReplyNow(member))
            {
                continue;
            }

            var dSq = (member.Position - speakerPos).sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestAlly = member;
            }
        }

        if (bestAlly != null && Rng.NextDouble() < 0.45)
        {
            var delay = 0.50f + (float)(Rng.NextDouble() * 0.65);
            BotVoiceMap.TrySpeak(bestAlly, VoiceSituation.ReplyToAllyVoice, 8f, delaySec: delay);
        }
    }

    private static bool IsSameGroupOrFriendly(BotOwner bot, Player speaker)
    {
        try
        {
            var group = bot.BotsGroup;
            if (group == null)
            {
                return false;
            }

            if (group.Enemies != null && group.Enemies.ContainsKey(speaker))
            {
                return false;
            }

            if (group.Allies != null && group.Allies.ContainsKey(speaker))
            {
                return true;
            }

            var speakerBot = speaker.AIData?.BotOwner;
            if (speakerBot != null && ReferenceEquals(speakerBot.BotsGroup, group))
            {
                return true;
            }

            // Two scavs speaking casually shouldn't trash-talk each other unless already enemies.
            if (bot.Profile?.Side == EPlayerSide.Savage && speaker.Profile?.Side == EPlayerSide.Savage)
            {
                return true;
            }
        }
        catch
        {
            // Fall through safely.
        }

        return false;
    }

    private static bool IsNonConversationalPhrase(EPhraseTrigger p) => p is
        EPhraseTrigger.None
        or EPhraseTrigger.PhraseNone
        or EPhraseTrigger.OnDeath
        or EPhraseTrigger.OnAgony
        or EPhraseTrigger.OnBreath
        or EPhraseTrigger.OnCough
        or EPhraseTrigger.OnTearGasCough
        or EPhraseTrigger.Roger
        or EPhraseTrigger.Covering
        or EPhraseTrigger.OnPosition
        or EPhraseTrigger.Going
        or EPhraseTrigger.Frozen;

    private static bool IsSquadAckTrigger(EPhraseTrigger p) => p is
        EPhraseTrigger.CoverMe
        or EPhraseTrigger.OnWeaponReload
        or EPhraseTrigger.NeedHelp
        or EPhraseTrigger.GoForward
        or EPhraseTrigger.Gogogo
        or EPhraseTrigger.LocateHostiles
        or EPhraseTrigger.Suppress
        or EPhraseTrigger.OnFirstContact
        or EPhraseTrigger.StartHeal
        or EPhraseTrigger.OnEnemyDown
        or EPhraseTrigger.EnemyDown;
}

/// <summary>
/// Bots celebrate or confirm kills (and nearby squadmates occasionally praise good shots).
/// </summary>
public sealed class BotKillVoicePatch : ModulePatch
{
    private static readonly System.Random Rng = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player), nameof(Player.OnBeenKilledByAggressor));
    }

    [PatchPostfix]
    private static void Postfix(Player __instance, IPlayer aggressor, EDamageType lethalDamageType)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableExpandedVoices.Value
            || !RealisticBotsClientPlugin.EnableCombatChatterAndBanter.Value)
        {
            return;
        }

        try
        {
            var killerBot = aggressor?.AIData?.BotOwner;
            if (killerBot == null || killerBot.IsDead || ReferenceEquals(aggressor, __instance))
            {
                return;
            }

            var role = BotFleeController.GetLowerRole(killerBot);
            if (BotVoiceMap.IsSilentStealthRole(role))
            {
                return;
            }

            var chance = BotVoiceMap.IsBossChatterRole(role) ? 0.90 : 0.72;
            if (Rng.NextDouble() <= chance)
            {
                var delay = 0.35f + (float)(Rng.NextDouble() * 0.55);
                var isMeleeKill = lethalDamageType == EDamageType.Melee
                    || (__instance != null && (killerBot.Position - __instance.Position).sqrMagnitude <= 3.5f * 3.5f && killerBot.WeaponManager?.IsMelee == true);

                BotVoiceMap.TrySpeak(
                    killerBot,
                    VoiceSituation.EnemyDown,
                    4f,
                    force: true,
                    delaySec: delay,
                    phraseOverride: isMeleeKill ? EPhraseTrigger.KnifeKill : null);
            }
        }
        catch
        {
            // Never interrupt kill processing.
        }
    }
}

/// <summary>
/// Bots call out live grenade throws so firefights sound grounded and readable.
/// </summary>
public sealed class BotGrenadeThrowVoicePatch : ModulePatch
{
    private static readonly System.Random Rng = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotGrenadeController), nameof(BotGrenadeController.DoThrow));
    }

    [PatchPostfix]
    private static void Postfix(BotGrenadeController __instance, bool __result)
    {
        if (!__result
            || !ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableExpandedVoices.Value
            || !RealisticBotsClientPlugin.EnableCombatChatterAndBanter.Value)
        {
            return;
        }

        try
        {
            var bot = __instance?._owner;
            if (bot == null || bot.IsDead)
            {
                return;
            }

            if (Rng.NextDouble() <= 0.80)
            {
                BotVoiceMap.TrySpeak(bot, VoiceSituation.ThrowGrenade, 5f, force: true);
            }
        }
        catch
        {
            // Keep grenade throws safe.
        }
    }
}
