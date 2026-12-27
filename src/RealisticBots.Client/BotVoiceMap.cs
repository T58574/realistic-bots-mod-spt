using System;
using EFT;
using EFT.HealthSystem;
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
    IdleAmbient,
    CombatChatter,
    CombatTauntStandoff,
    BossWarCry,
    EnemyDown,
    EnemyHit,
    ThrowGrenade,
    WeaponJammed,
    InvestigateNoise,
    ReplyToEnemyVoice,
    ReplyToAllyVoice,
    BleedOrFracture,
    FlashlightBlinded
}

public static class BotVoiceMap
{
    private sealed class VoiceState
    {
        public float NextAllowedTime;
        public float NextReplyTime;
    }

    private struct SpeechStamp
    {
        public Vector3 Position;
        public float Time;
    }

    private const int RecentSpeechCapacity = 8;
    private const float SpatialCrowdRadiusSq = 16f * 16f;
    private const float SpatialCrowdWindowSec = 1.25f;

    private static readonly System.Random Rng = new();
    private static readonly BotIdStateStore<VoiceState> States = new();
    private static readonly SpeechStamp[] RecentSpeeches = new SpeechStamp[RecentSpeechCapacity];
    private static int _recentSpeechCursor;

    [ThreadStatic]
    private static bool _inReplyCall;

    internal static bool IsInReplyCall => _inReplyCall;

    static BotVoiceMap()
    {
        BotStateRegistry.RegisterClearAction(ResetRaid);
    }

    public static void ResetRaid()
    {
        Array.Clear(RecentSpeeches, 0, RecentSpeeches.Length);
        _recentSpeechCursor = 0;
    }

    private static readonly EPhraseTrigger[] ScavFirstContact =
    [
        EPhraseTrigger.OnFirstContact,
        EPhraseTrigger.Look,
        EPhraseTrigger.Scav,
        EPhraseTrigger.NoisePhrase,
        EPhraseTrigger.Rat,
        EPhraseTrigger.Warning,
        EPhraseTrigger.LocateHostiles,
        EPhraseTrigger.OnFight,
        EPhraseTrigger.Provocation
    ];

    private static readonly EPhraseTrigger[] TacticalFirstContact =
    [
        EPhraseTrigger.OnFirstContact,
        EPhraseTrigger.LocateHostiles,
        EPhraseTrigger.InTheFront,
        EPhraseTrigger.OnRepeatedContact,
        EPhraseTrigger.OnFight,
        EPhraseTrigger.Provocation,
        EPhraseTrigger.Toxic,
        EPhraseTrigger.Warning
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

    private static readonly EPhraseTrigger[] BleedOrFracturePhrases =
    [
        EPhraseTrigger.Bleeding,
        EPhraseTrigger.LegBroken,
        EPhraseTrigger.HandBroken,
        EPhraseTrigger.HurtHeavy,
        EPhraseTrigger.NeedMedkit,
        EPhraseTrigger.OnBeingHurtDissapoinment
    ];

    private static readonly EPhraseTrigger[] FlashlightBlindedPhrases =
    [
        EPhraseTrigger.OnBeingHurtDissapoinment,
        EPhraseTrigger.HurtLight,
        EPhraseTrigger.Warning,
        EPhraseTrigger.Toxic,
        EPhraseTrigger.UnderFire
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

    private static readonly EPhraseTrigger[] WeaponJammedPhrases =
    [
        EPhraseTrigger.OnWeaponJammed,
        EPhraseTrigger.WeaponBroken,
        EPhraseTrigger.OnWeaponMisfired,
        EPhraseTrigger.OnBeingHurtDissapoinment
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
        EPhraseTrigger.GetBack,
        EPhraseTrigger.OnEnemyShot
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

    private static readonly EPhraseTrigger[] ThrowGrenadePhrases =
    [
        EPhraseTrigger.OnGrenade,
        EPhraseTrigger.OnGrenade,
        EPhraseTrigger.Fire,
        EPhraseTrigger.GetInCover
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

    private static readonly EPhraseTrigger[] ScavIdleAmbientPhrases =
    [
        EPhraseTrigger.OnMutter,
        EPhraseTrigger.OnMutter,
        EPhraseTrigger.MumblePhrase,
        EPhraseTrigger.MumblePhrase,
        EPhraseTrigger.OnBreath,
        EPhraseTrigger.OnCough,
        EPhraseTrigger.DontKnow,
        EPhraseTrigger.LootNothing,
        EPhraseTrigger.Silence,
        EPhraseTrigger.Scav
    ];

    private static readonly EPhraseTrigger[] TacticalIdleAmbientPhrases =
    [
        EPhraseTrigger.OnMutter,
        EPhraseTrigger.MumblePhrase,
        EPhraseTrigger.Clear,
        EPhraseTrigger.Silence,
        EPhraseTrigger.OnPosition,
        EPhraseTrigger.Going,
        EPhraseTrigger.DontKnow,
        EPhraseTrigger.Look,
        EPhraseTrigger.OnBreath
    ];

    private static readonly EPhraseTrigger[] ScavCombatChatterPhrases =
    [
        EPhraseTrigger.OnFight,
        EPhraseTrigger.Provocation,
        EPhraseTrigger.MumblePhrase,
        EPhraseTrigger.OnMutter,
        EPhraseTrigger.Toxic,
        EPhraseTrigger.OnRepeatedContact,
        EPhraseTrigger.Scav,
        EPhraseTrigger.Fire
    ];

    private static readonly EPhraseTrigger[] TacticalCombatChatterPhrases =
    [
        EPhraseTrigger.OnFight,
        EPhraseTrigger.Provocation,
        EPhraseTrigger.Toxic,
        EPhraseTrigger.MumblePhrase,
        EPhraseTrigger.Suppress,
        EPhraseTrigger.Fire,
        EPhraseTrigger.GoForward,
        EPhraseTrigger.OnRepeatedContact,
        EPhraseTrigger.LocateHostiles
    ];

    private static readonly EPhraseTrigger[] StandoffTauntPhrases =
    [
        EPhraseTrigger.Rat,
        EPhraseTrigger.Provocation,
        EPhraseTrigger.Toxic,
        EPhraseTrigger.CheckHim,
        EPhraseTrigger.LocateHostiles,
        EPhraseTrigger.DontKnow,
        EPhraseTrigger.MumblePhrase,
        EPhraseTrigger.OnLostVisual
    ];

    private static readonly EPhraseTrigger[] BossWarCryPhrases =
    [
        EPhraseTrigger.Provocation,
        EPhraseTrigger.Toxic,
        EPhraseTrigger.OnFight,
        EPhraseTrigger.MumblePhrase,
        EPhraseTrigger.LowKarmaAttack,
        EPhraseTrigger.Gogogo,
        EPhraseTrigger.GoForward,
        EPhraseTrigger.Suppress
    ];

    private static readonly EPhraseTrigger[] EnemyDownPhrases =
    [
        EPhraseTrigger.OnEnemyDown,
        EPhraseTrigger.EnemyDown,
        EPhraseTrigger.GoodWork,
        EPhraseTrigger.OnGoodWork,
        EPhraseTrigger.Toxic,
        EPhraseTrigger.Down
    ];

    private static readonly EPhraseTrigger[] EnemyHitPhrases =
    [
        EPhraseTrigger.EnemyHit,
        EPhraseTrigger.Hit,
        EPhraseTrigger.OnGoodWork
    ];

    private static readonly EPhraseTrigger[] InvestigateNoisePhrases =
    [
        EPhraseTrigger.NoisePhrase,
        EPhraseTrigger.Look,
        EPhraseTrigger.Warning,
        EPhraseTrigger.LocateHostiles,
        EPhraseTrigger.Silence,
        EPhraseTrigger.DontKnow
    ];

    private static readonly EPhraseTrigger[] ReplyToEnemyPhrases =
    [
        EPhraseTrigger.OnEnemyConversation,
        EPhraseTrigger.OnEnemyConversation,
        EPhraseTrigger.Provocation,
        EPhraseTrigger.Toxic,
        EPhraseTrigger.Warning,
        EPhraseTrigger.Rat,
        EPhraseTrigger.MumblePhrase,
        EPhraseTrigger.OnFight
    ];

    private static readonly EPhraseTrigger[] ReplyToAllyPhrases =
    [
        EPhraseTrigger.Roger,
        EPhraseTrigger.Roger,
        EPhraseTrigger.Covering,
        EPhraseTrigger.OnPosition,
        EPhraseTrigger.Going,
        EPhraseTrigger.GoodWork
    ];

    public static bool IsSilentStealthRole(string lowerRole) =>
        lowerRole is "sectantwarrior" or "sectantpriest" or "sectantoni" or "sectantpredvestnik" or "sectantprizrak"
            or "bosszryachiy" or "followerzryachiy";

    public static bool IsBossChatterRole(string lowerRole) =>
        lowerRole.StartsWith("boss", StringComparison.Ordinal) && !IsSilentStealthRole(lowerRole);

    public static bool CanReplyNow(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        var state = States.GetOrCreate(bot);
        return Time.time >= state.NextReplyTime;
    }

    public static bool TrySpeak(
        BotOwner bot,
        VoiceSituation situation,
        float minCooldownSec = 3.5f,
        bool force = false,
        float delaySec = 0f,
        EPhraseTrigger? phraseOverride = null)
    {
        if (!RealisticBotsClientPlugin.EnableExpandedVoices.Value || bot == null || bot.IsDead)
        {
            return false;
        }

        var role = BotFleeController.GetLowerRole(bot);
        if (IsSilentStealthRole(role))
        {
            return false;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        var isReply = situation is VoiceSituation.ReplyToEnemyVoice or VoiceSituation.ReplyToAllyVoice;

        if (!force && now < state.NextAllowedTime)
        {
            return false;
        }

        if (isReply && now < state.NextReplyTime)
        {
            return false;
        }

        // Prevent non-urgent ambient/chatter voices from overlapping within 16m so fights feel like real exchanges, not a chorus.
        if (!force && !isReply && IsCrowdedSpeechNearby(bot.Position, now))
        {
            return false;
        }

        var isSolo = bot.BotsGroup == null || bot.BotsGroup.MembersCount <= 1;
        var isScavLike = role is "assault" or "marksman" or "cursedassault" or "crazyassaultevent" or "bossbully";

        var phrase = phraseOverride ?? PickPhrase(situation, isSolo, isScavLike, bot);
        if (isSolo && phrase is EPhraseTrigger.CoverMe or EPhraseTrigger.Covering or EPhraseTrigger.HoldPosition or EPhraseTrigger.NeedHelp or EPhraseTrigger.Roger)
        {
            phrase = situation == VoiceSituation.ReplyToAllyVoice ? EPhraseTrigger.OnPosition : EPhraseTrigger.GetInCover;
        }

        var freq = Mathf.Clamp(RealisticBotsClientPlugin.VoiceChatterFrequency.Value, 0.25f, 2.5f);
        var scaledCooldown = IsScalableChatter(situation) ? minCooldownSec / freq : minCooldownSec;
        state.NextAllowedTime = now + Mathf.Max(1.5f, scaledCooldown);
        if (isReply)
        {
            state.NextReplyTime = now + Mathf.Max(6f, 10f / freq);
        }

        var mask = BuildTagMask(bot, situation, isSolo);
        var aggressive = IsAggressiveSituation(situation, role);
        var demand = force || IsHighPrioritySituation(situation);

        return ExecuteSay(bot, role, situation, phrase, demand, delaySec, mask, aggressive, isReply, now);
    }

    private static EPhraseTrigger PickPhrase(VoiceSituation situation, bool isSolo, bool isScavLike, BotOwner bot)
    {
        if (situation == VoiceSituation.BleedOrFracture)
        {
            var specific = TryPickInjurySpecificPhrase(bot);
            if (specific.HasValue)
            {
                return specific.Value;
            }
        }

        var pool = situation switch
        {
            VoiceSituation.FirstContact => isScavLike ? ScavFirstContact : TacticalFirstContact,
            VoiceSituation.LostVisual => LostVisualPhrases,
            VoiceSituation.WoundedLight => WoundedLightPhrases,
            VoiceSituation.WoundedHeavy => WoundedHeavyPhrases,
            VoiceSituation.BleedOrFracture => BleedOrFracturePhrases,
            VoiceSituation.FlashlightBlinded => FlashlightBlindedPhrases,
            VoiceSituation.Reloading => isSolo ? ReloadSoloPhrases : ReloadSquadPhrases,
            VoiceSituation.DrySwitchSidearm => DrySwitchPhrases,
            VoiceSituation.WeaponJammed => WeaponJammedPhrases,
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
            VoiceSituation.ThrowGrenade => ThrowGrenadePhrases,
            VoiceSituation.PushDryEnemy => PushDryPhrases,
            VoiceSituation.ScavengeCorpse => ScavengePhrases,
            VoiceSituation.BackInFight => BackInFightPhrases,
            VoiceSituation.MeleeRush => MeleeRushPhrases,
            VoiceSituation.Berserk => BerserkPhrases,
            VoiceSituation.IdleAmbient => isScavLike ? ScavIdleAmbientPhrases : TacticalIdleAmbientPhrases,
            VoiceSituation.CombatChatter => isScavLike ? ScavCombatChatterPhrases : TacticalCombatChatterPhrases,
            VoiceSituation.CombatTauntStandoff => StandoffTauntPhrases,
            VoiceSituation.BossWarCry => BossWarCryPhrases,
            VoiceSituation.EnemyDown => EnemyDownPhrases,
            VoiceSituation.EnemyHit => EnemyHitPhrases,
            VoiceSituation.InvestigateNoise => InvestigateNoisePhrases,
            VoiceSituation.ReplyToEnemyVoice => ReplyToEnemyPhrases,
            VoiceSituation.ReplyToAllyVoice => ReplyToAllyPhrases,
            _ => isScavLike ? ScavIdleAmbientPhrases : TacticalIdleAmbientPhrases
        };

        return pool[Rng.Next(pool.Length)];
    }

    private static EPhraseTrigger? TryPickInjurySpecificPhrase(BotOwner bot)
    {
        try
        {
            var hc = bot.HealthController;
            if (hc == null)
            {
                return null;
            }

            if (hc.IsBodyPartBroken(EBodyPart.LeftLeg) || hc.IsBodyPartBroken(EBodyPart.RightLeg))
            {
                return EPhraseTrigger.LegBroken;
            }

            if (hc.IsBodyPartBroken(EBodyPart.LeftArm) || hc.IsBodyPartBroken(EBodyPart.RightArm))
            {
                return EPhraseTrigger.HandBroken;
            }

            return EPhraseTrigger.Bleeding;
        }
        catch
        {
            return null;
        }
    }

    private static ETagStatus BuildTagMask(BotOwner bot, VoiceSituation situation, bool isSolo)
    {
        var mask = isSolo ? ETagStatus.Solo : ETagStatus.Coop;

        try
        {
            var side = bot.Profile?.Side ?? EPlayerSide.Savage;
            mask |= side switch
            {
                EPlayerSide.Bear => ETagStatus.Bear,
                EPlayerSide.Usec => ETagStatus.Usec,
                _ => ETagStatus.Scav
            };
        }
        catch
        {
            mask |= ETagStatus.Scav;
        }

        mask |= situation switch
        {
            VoiceSituation.IdleAmbient => ETagStatus.Unaware,
            VoiceSituation.InvestigateNoise or VoiceSituation.ScavengeCorpse or VoiceSituation.LostVisual or VoiceSituation.Extracting => ETagStatus.Aware,
            _ => ETagStatus.Combat
        };

        try
        {
            var hc = bot.HealthController;
            if (hc != null)
            {
                var common = hc.GetBodyPartHealth(EBodyPart.Common, false);
                var hpRatio = common.Maximum > 0f ? common.Current / common.Maximum : 1f;
                mask |= hpRatio switch
                {
                    < 0.28f => ETagStatus.Dying,
                    < 0.55f => ETagStatus.BadlyInjured,
                    < 0.85f => ETagStatus.Injured,
                    _ => ETagStatus.Healthy
                };
            }
        }
        catch
        {
            mask |= ETagStatus.Healthy;
        }

        return mask;
    }

    private static bool IsScalableChatter(VoiceSituation s) => s is
        VoiceSituation.IdleAmbient
        or VoiceSituation.CombatChatter
        or VoiceSituation.CombatTauntStandoff
        or VoiceSituation.BossWarCry
        or VoiceSituation.InvestigateNoise
        or VoiceSituation.ReplyToEnemyVoice
        or VoiceSituation.ReplyToAllyVoice;

    private static bool IsAggressiveSituation(VoiceSituation s, string lowerRole) =>
        s is VoiceSituation.BossWarCry
            or VoiceSituation.Berserk
            or VoiceSituation.MeleeRush
            or VoiceSituation.PushDryEnemy
            or VoiceSituation.CombatTauntStandoff
            or VoiceSituation.ReplyToEnemyVoice
        || (s == VoiceSituation.CombatChatter && (IsBossChatterRole(lowerRole) || Rng.NextDouble() < 0.65));

    private static bool IsHighPrioritySituation(VoiceSituation s) => s is
        VoiceSituation.FirstContact
        or VoiceSituation.WoundedHeavy
        or VoiceSituation.BleedOrFracture
        or VoiceSituation.FlashlightBlinded
        or VoiceSituation.GrenadeShock
        or VoiceSituation.ThrowGrenade
        or VoiceSituation.BossDown
        or VoiceSituation.AllyDown
        or VoiceSituation.EnemyDown
        or VoiceSituation.BossWarCry
        or VoiceSituation.MeleeRush
        or VoiceSituation.Berserk
        or VoiceSituation.PanicFlee
        or VoiceSituation.WeaponJammed
        or VoiceSituation.ReplyToEnemyVoice
        or VoiceSituation.ReplyToAllyVoice;

    private static bool IsCrowdedSpeechNearby(Vector3 pos, float now)
    {
        for (var i = 0; i < RecentSpeechCapacity; i++)
        {
            var stamp = RecentSpeeches[i];
            if (stamp.Time <= 0f || now - stamp.Time > SpatialCrowdWindowSec)
            {
                continue;
            }

            if ((stamp.Position - pos).sqrMagnitude <= SpatialCrowdRadiusSq)
            {
                return true;
            }
        }

        return false;
    }

    private static void RecordSpeech(Vector3 pos, float now)
    {
        RecentSpeeches[_recentSpeechCursor] = new SpeechStamp
        {
            Position = pos,
            Time = now
        };
        _recentSpeechCursor = (_recentSpeechCursor + 1) % RecentSpeechCapacity;
    }

    private static bool ExecuteSay(
        BotOwner bot,
        string role,
        VoiceSituation situation,
        EPhraseTrigger phrase,
        bool demand,
        float delaySec,
        ETagStatus mask,
        bool aggressive,
        bool isReply,
        float now)
    {
        var prevReply = _inReplyCall;
        if (isReply)
        {
            _inReplyCall = true;
        }

        try
        {
            var player = bot.GetPlayer;
            if (player != null)
            {
                // Call Player.Say directly (like SAIN) to bypass BotTalk.TrySay's overly strict group/queue throttles
                // while passing accurate ETagStatus context (Unaware mumbling vs Combat aggressive shouts).
                player.Say(phrase, demand, Mathf.Max(0f, delaySec), mask, 100, aggressive, ETagFilter.None);
            }
            else if (bot.BotTalk != null)
            {
                bot.BotTalk.Say(phrase, demand, mask, ETagFilter.None);
            }
            else
            {
                return false;
            }

            RecordSpeech(bot.Position, now);

            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"Voice [{situation}] -> {phrase} (aggr={aggressive}, delay={delaySec:0.00}s) on '{role}'.");
            }

            return true;
        }
        catch
        {
            try
            {
                bot.BotTalk?.TrySay(phrase);
                RecordSpeech(bot.Position, now);
                return true;
            }
            catch
            {
                return false;
            }
        }
        finally
        {
            _inReplyCall = prevReply;
        }
    }
}
