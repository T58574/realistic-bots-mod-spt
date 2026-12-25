using System;
using System.Runtime.CompilerServices;
using EFT;
using UnityEngine;

namespace RealisticBots.Client;

public enum VoiceSituation
{
    FirstContact,
    LostVisual,
    WoundedLight,
    WoundedHeavy,
    Reloading,
    DrySwitchSidearm,
    OutOfAmmoFlee,
    MeleeRush,
    Berserk,
    PanicFlee,
    IdleAmbient
}

public static class BotVoiceMap
{
    private sealed class VoiceState
    {
        public float NextAllowedTime;
    }

    private static readonly System.Random Rng = new();
    private static readonly ConditionalWeakTable<BotOwner, VoiceState> States = new();

    private static readonly EPhraseTrigger[] ScavFirstContact =
    [
        EPhraseTrigger.OnFirstContact,
        EPhraseTrigger.Look,
        EPhraseTrigger.Scav,
        EPhraseTrigger.NoisePhrase,
        EPhraseTrigger.Rat,
        EPhraseTrigger.Warning,
        EPhraseTrigger.LocateHostiles,
        EPhraseTrigger.OnMutter
    ];

    private static readonly EPhraseTrigger[] TacticalFirstContact =
    [
        EPhraseTrigger.OnFirstContact,
        EPhraseTrigger.LocateHostiles,
        EPhraseTrigger.InTheFront,
        EPhraseTrigger.OnRepeatedContact,
        EPhraseTrigger.OnFight,
        EPhraseTrigger.Provocation,
        EPhraseTrigger.Toxic
    ];

    private static readonly EPhraseTrigger[] LostVisualPhrases =
    [
        EPhraseTrigger.OnLostVisual,
        EPhraseTrigger.LostVisual,
        EPhraseTrigger.CheckHim,
        EPhraseTrigger.DontKnow,
        EPhraseTrigger.Clear,
        EPhraseTrigger.Silence
    ];

    private static readonly EPhraseTrigger[] WoundedLightPhrases =
    [
        EPhraseTrigger.OnBeingHurt,
        EPhraseTrigger.HurtLight,
        EPhraseTrigger.HurtMedium,
        EPhraseTrigger.UnderFire
    ];

    private static readonly EPhraseTrigger[] WoundedHeavyPhrases =
    [
        EPhraseTrigger.HurtHeavy,
        EPhraseTrigger.HurtNearDeath,
        EPhraseTrigger.OnBeingHurtDissapoinment,
        EPhraseTrigger.NeedMedkit,
        EPhraseTrigger.NeedHelp,
        EPhraseTrigger.Bleeding
    ];

    private static readonly EPhraseTrigger[] ReloadPhrases =
    [
        EPhraseTrigger.OnWeaponReload,
        EPhraseTrigger.CoverMe,
        EPhraseTrigger.Covering,
        EPhraseTrigger.GetInCover,
        EPhraseTrigger.HoldPosition
    ];

    private static readonly EPhraseTrigger[] DrySwitchPhrases =
    [
        EPhraseTrigger.OnOutOfAmmo,
        EPhraseTrigger.NeedAmmo,
        EPhraseTrigger.OnWeaponMisfired
    ];

    private static readonly EPhraseTrigger[] OutOfAmmoFleePhrases =
    [
        EPhraseTrigger.OnOutOfAmmo,
        EPhraseTrigger.NeedAmmo,
        EPhraseTrigger.NeedHelp,
        EPhraseTrigger.NeedWeapon,
        EPhraseTrigger.GetBack,
        EPhraseTrigger.GetInCover,
        EPhraseTrigger.OnBeingHurtDissapoinment
    ];

    private static readonly EPhraseTrigger[] PanicFleePhrases =
    [
        EPhraseTrigger.GetBack,
        EPhraseTrigger.GetInCover,
        EPhraseTrigger.NeedHelp,
        EPhraseTrigger.CoverMe,
        EPhraseTrigger.OnBeingHurt,
        EPhraseTrigger.OnBeingHurtDissapoinment
    ];

    private static readonly EPhraseTrigger[] MeleeRushPhrases =
    [
        EPhraseTrigger.OnSwitchToMeleeWeapon,
        EPhraseTrigger.KnifesOnly,
        EPhraseTrigger.OnFight,
        EPhraseTrigger.Provocation
    ];

    private static readonly EPhraseTrigger[] BerserkPhrases =
    [
        EPhraseTrigger.OnFight,
        EPhraseTrigger.Suppress,
        EPhraseTrigger.GoForward,
        EPhraseTrigger.Gogogo,
        EPhraseTrigger.Provocation,
        EPhraseTrigger.Toxic,
        EPhraseTrigger.LowKarmaAttack
    ];

    private static readonly EPhraseTrigger[] IdlePhrases =
    [
        EPhraseTrigger.OnMutter,
        EPhraseTrigger.MumblePhrase,
        EPhraseTrigger.Silence,
        EPhraseTrigger.OnBreath
    ];

    public static bool TrySpeak(BotOwner bot, VoiceSituation situation, float minCooldownSec = 3.5f, bool force = false)
    {
        if (!RealisticBotsClientPlugin.EnableExpandedVoices.Value || bot == null || bot.IsDead || bot.BotTalk == null)
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreateValue(bot);
        if (!force && now < state.NextAllowedTime)
        {
            return false;
        }

        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        var isScavLike = role is "assault" or "marksman" or "cursedassault" or "crazyassaultevent" or "bossbully";

        var pool = situation switch
        {
            VoiceSituation.FirstContact => isScavLike ? ScavFirstContact : TacticalFirstContact,
            VoiceSituation.LostVisual => LostVisualPhrases,
            VoiceSituation.WoundedLight => WoundedLightPhrases,
            VoiceSituation.WoundedHeavy => WoundedHeavyPhrases,
            VoiceSituation.Reloading => ReloadPhrases,
            VoiceSituation.DrySwitchSidearm => DrySwitchPhrases,
            VoiceSituation.OutOfAmmoFlee => OutOfAmmoFleePhrases,
            VoiceSituation.PanicFlee => PanicFleePhrases,
            VoiceSituation.MeleeRush => MeleeRushPhrases,
            VoiceSituation.Berserk => BerserkPhrases,
            VoiceSituation.IdleAmbient => IdlePhrases,
            _ => IdlePhrases
        };

        var phrase = pool[Rng.Next(pool.Length)];
        state.NextAllowedTime = now + minCooldownSec;

        try
        {
            bot.BotTalk.TrySay(phrase);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"Voice [{situation}] -> {phrase} on '{role}'.");
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
