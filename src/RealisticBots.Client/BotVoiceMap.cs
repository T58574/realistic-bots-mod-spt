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
    OutOfAmmoSeekCorpse,
    Extracting,
    Suppressed,
    CoveringAlly,
    MeleeRush,
    Berserk,
    PanicFlee,
    SurrenderCornered,
    AllyDown,
    BossDown,
    RetreatHeal,
    GrenadeShock,
    PushDryEnemy,
    ScavengeCorpse,
    BackInFight,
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

    private static readonly EPhraseTrigger[] ReloadSquadPhrases =
    [
        EPhraseTrigger.OnWeaponReload,
        EPhraseTrigger.CoverMe,
        EPhraseTrigger.Covering,
        EPhraseTrigger.GetInCover,
        EPhraseTrigger.HoldPosition
    ];

    private static readonly EPhraseTrigger[] ReloadSoloPhrases =
    [
        EPhraseTrigger.OnWeaponReload,
        EPhraseTrigger.GetInCover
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

    private static readonly EPhraseTrigger[] OutOfAmmoSeekCorpsePhrases =
    [
        EPhraseTrigger.NeedWeapon,
        EPhraseTrigger.LootWeapon,
        EPhraseTrigger.LootBody,
        EPhraseTrigger.NeedAmmo
    ];

    private static readonly EPhraseTrigger[] ExtractingPhrases =
    [
        EPhraseTrigger.GetBack,
        EPhraseTrigger.OnOutOfAmmo,
        EPhraseTrigger.OnBeingHurtDissapoinment,
        EPhraseTrigger.GoForward
    ];

    private static readonly EPhraseTrigger[] SuppressedPhrases =
    [
        EPhraseTrigger.UnderFire,
        EPhraseTrigger.GetInCover,
        EPhraseTrigger.Suppress,
        EPhraseTrigger.GetBack
    ];

    private static readonly EPhraseTrigger[] CoveringAllyPhrases =
    [
        EPhraseTrigger.Covering,
        EPhraseTrigger.Suppress,
        EPhraseTrigger.HoldPosition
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

    private static readonly EPhraseTrigger[] SurrenderPhrases =
    [
        EPhraseTrigger.HoldFire,
        EPhraseTrigger.DontKnow,
        EPhraseTrigger.OnAgony,
        EPhraseTrigger.OnBeingHurtDissapoinment,
        EPhraseTrigger.NeedHelp
    ];

    private static readonly EPhraseTrigger[] AllyDownPhrases =
    [
        EPhraseTrigger.OnFriendlyDown,
        EPhraseTrigger.ScavDown,
        EPhraseTrigger.Down,
        EPhraseTrigger.GetInCover
    ];

    private static readonly EPhraseTrigger[] BossDownPhrases =
    [
        EPhraseTrigger.OnFriendlyDown,
        EPhraseTrigger.ScavDown,
        EPhraseTrigger.NeedHelp,
        EPhraseTrigger.GetBack,
        EPhraseTrigger.OnBeingHurtDissapoinment
    ];

    private static readonly EPhraseTrigger[] HealSquadPhrases =
    [
        EPhraseTrigger.StartHeal,
        EPhraseTrigger.NeedMedkit,
        EPhraseTrigger.CoverMe,
        EPhraseTrigger.GetInCover
    ];

    private static readonly EPhraseTrigger[] HealSoloPhrases =
    [
        EPhraseTrigger.StartHeal,
        EPhraseTrigger.NeedMedkit,
        EPhraseTrigger.GetInCover
    ];

    private static readonly EPhraseTrigger[] GrenadeShockPhrases =
    [
        EPhraseTrigger.OnEnemyGrenade,
        EPhraseTrigger.OnGrenade,
        EPhraseTrigger.GetBack,
        EPhraseTrigger.HurtHeavy
    ];

    private static readonly EPhraseTrigger[] PushDryPhrases =
    [
        EPhraseTrigger.Gogogo,
        EPhraseTrigger.GoForward,
        EPhraseTrigger.Suppress,
        EPhraseTrigger.OnFight,
        EPhraseTrigger.Provocation
    ];

    private static readonly EPhraseTrigger[] ScavengePhrases =
    [
        EPhraseTrigger.LootBody,
        EPhraseTrigger.OnLoot,
        EPhraseTrigger.CheckHim,
        EPhraseTrigger.GoLoot
    ];

    private static readonly EPhraseTrigger[] BackInFightPhrases =
    [
        EPhraseTrigger.Ready,
        EPhraseTrigger.OnPosition,
        EPhraseTrigger.OnFight,
        EPhraseTrigger.LootWeapon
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

    public static bool IsSilentStealthRole(string lowerRole) =>
        lowerRole is "sectantwarrior" or "sectantpriest" or "sectantoni" or "sectantpredvestnik" or "sectantprizrak"
            or "bosszryachiy" or "followerzryachiy";

    public static bool TrySpeak(BotOwner bot, VoiceSituation situation, float minCooldownSec = 3.5f, bool force = false)
    {
        if (!RealisticBotsClientPlugin.EnableExpandedVoices.Value || bot == null || bot.IsDead || bot.BotTalk == null)
        {
            return false;
        }

        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        if (IsSilentStealthRole(role))
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreateValue(bot);
        if (!force && now < state.NextAllowedTime)
        {
            return false;
        }

        var isSolo = bot.BotsGroup == null || bot.BotsGroup.MembersCount <= 1;
        var isScavLike = role is "assault" or "marksman" or "cursedassault" or "crazyassaultevent" or "bossbully";

        var pool = situation switch
        {
            VoiceSituation.FirstContact => isScavLike ? ScavFirstContact : TacticalFirstContact,
            VoiceSituation.LostVisual => LostVisualPhrases,
            VoiceSituation.WoundedLight => WoundedLightPhrases,
            VoiceSituation.WoundedHeavy => WoundedHeavyPhrases,
            VoiceSituation.Reloading => isSolo ? ReloadSoloPhrases : ReloadSquadPhrases,
            VoiceSituation.DrySwitchSidearm => DrySwitchPhrases,
            VoiceSituation.OutOfAmmoFlee => OutOfAmmoFleePhrases,
            VoiceSituation.OutOfAmmoSeekCorpse => OutOfAmmoSeekCorpsePhrases,
            VoiceSituation.Extracting => ExtractingPhrases,
            VoiceSituation.Suppressed => SuppressedPhrases,
            VoiceSituation.CoveringAlly => CoveringAllyPhrases,
            VoiceSituation.PanicFlee => PanicFleePhrases,
            VoiceSituation.SurrenderCornered => SurrenderPhrases,
            VoiceSituation.AllyDown => AllyDownPhrases,
            VoiceSituation.BossDown => BossDownPhrases,
            VoiceSituation.RetreatHeal => isSolo ? HealSoloPhrases : HealSquadPhrases,
            VoiceSituation.GrenadeShock => GrenadeShockPhrases,
            VoiceSituation.PushDryEnemy => PushDryPhrases,
            VoiceSituation.ScavengeCorpse => ScavengePhrases,
            VoiceSituation.BackInFight => BackInFightPhrases,
            VoiceSituation.MeleeRush => MeleeRushPhrases,
            VoiceSituation.Berserk => BerserkPhrases,
            VoiceSituation.IdleAmbient => IdlePhrases,
            _ => IdlePhrases
        };

        var phrase = pool[Rng.Next(pool.Length)];
        if (isSolo && phrase is EPhraseTrigger.CoverMe or EPhraseTrigger.Covering or EPhraseTrigger.HoldPosition or EPhraseTrigger.NeedHelp)
        {
            phrase = EPhraseTrigger.GetInCover;
        }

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
