using System;
using System.Text;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using UnityEngine;

namespace RealisticBots.Client;

public enum BotMoraleIntent
{
    None,
    Flee,
    RetreatHeal,
    SeekWeapon,
    Extract,
    Surrender
}

/// <summary>
/// BigBrain custom layer (priority 76: safely below AvoidDanger=80, Exfiltration=79,
/// Malfunction=78, and above FightRequest=70 / PmcUsec=60 / AssaultHaveEnemy=50).
/// Owns bot locomotion cleanly for Flee, RetreatHeal, SeekWeapon, Extract, and Surrender.
/// </summary>
public sealed class RealisticBotsMoraleLayer : CustomLayer
{
    public const string LayerName = "RealisticBotsMorale";

    public RealisticBotsMoraleLayer(BotOwner botOwner, int priority) : base(botOwner, priority)
    {
    }

    public override string GetName() => LayerName;

    public override bool IsActive()
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || BotOwner == null || BotOwner.IsDead)
        {
            return false;
        }

        return BotFleeController.HasActiveIntent(BotOwner);
    }

    public override Action GetNextAction()
    {
        var intent = BotFleeController.GetActiveIntent(BotOwner);
        return new Action(typeof(RealisticBotsMoraleLogic), intent.ToString());
    }

    public override bool IsCurrentActionEnding()
    {
        return !IsActive();
    }

    public override void BuildDebugText(StringBuilder stringBuilder)
    {
        var intent = BotFleeController.GetActiveIntent(BotOwner);
        var suffix = BotFleeController.IsDryDisengaged(BotOwner) ? " [DRY]" : string.Empty;
        stringBuilder.AppendLine($"RealisticBots: {intent}{suffix}");
    }
}

public sealed class RealisticBotsMoraleLogic : CustomLogic
{
    private float _nextMoveTime;
    private bool _healStarted;
    private float _healStartTime;
    private bool _surrenderInitialized;
    private float _scavengeArriveTime;
    private float _exfilArriveTime;
    private float _lastProgressTime;
    private Vector3 _lastProgressPos;
    private float _nextOpportunisticScavengeTime;
    private BotMoraleIntent _lastIntent;

    public RealisticBotsMoraleLogic(BotOwner botOwner) : base(botOwner)
    {
    }

    public override void Start()
    {
        _nextMoveTime = 0f;
        _healStarted = false;
        _healStartTime = 0f;
        _surrenderInitialized = false;
        _scavengeArriveTime = -1f;
        _exfilArriveTime = -1f;
        _lastProgressTime = Time.time;
        _lastProgressPos = BotOwner != null ? BotOwner.Position : Vector3.zero;
        _nextOpportunisticScavengeTime = Time.time + 6f;
        _lastIntent = BotMoraleIntent.None;
    }

    public override void Stop()
    {
        try
        {
            if (BotOwner != null && !BotOwner.IsDead)
            {
                BotOwner.Mover?.Sprint(false, false);
                BotOwner.Mover?.SetPose(1f);
            }
        }
        catch
        {
            // Ignore shutdown errors.
        }
    }

    public override void Update(CustomLayer.ActionData data)
    {
        if (BotOwner == null || BotOwner.IsDead)
        {
            return;
        }

        var now = Time.time;
        var intent = BotFleeController.GetActiveIntent(BotOwner);
        if (intent != _lastIntent)
        {
            _lastIntent = intent;
            _nextMoveTime = 0f;
            _scavengeArriveTime = -1f;
            _exfilArriveTime = -1f;
            _lastProgressTime = now;
            _lastProgressPos = BotOwner.Position;
            if (intent != BotMoraleIntent.Surrender)
            {
                _surrenderInitialized = false;
            }
        }

        switch (intent)
        {
            case BotMoraleIntent.Surrender:
                UpdateSurrender(now);
                return;

            case BotMoraleIntent.SeekWeapon:
                UpdateSeekWeapon(now);
                return;

            case BotMoraleIntent.Extract:
                UpdateExtract(now);
                return;

            case BotMoraleIntent.RetreatHeal:
                UpdateRetreatHeal(now);
                return;

            case BotMoraleIntent.Flee:
                UpdateFlee(now);
                return;
        }
    }

    private void UpdateSurrender(float now)
    {
        BotOwner.Mover?.Sprint(false, false);
        BotOwner.Mover?.Stop();
        BotOwner.Mover?.SetPose(0f);

        if (!_surrenderInitialized)
        {
            _surrenderInitialized = true;
            try
            {
                // Drop aiming empty firearm by switching to melee / lowering gaze.
                BotOwner.WeaponManager?.Selector?.ChangeToMelee();
            }
            catch
            {
                // Ignore if melee switch not available.
            }
        }

        // Look downward/away rather than tracking the player with an empty gun.
        var threatPos = BotFleeController.GetThreatPosition(BotOwner, BotFleeController.GetTargetPosition(BotOwner));
        var away = BotOwner.Position - threatPos;
        away.y = -0.6f;
        if (away.sqrMagnitude > 0.01f)
        {
            BotOwner.Steering?.LookToDirection(away.normalized);
        }

        // If threat backed off far enough, try to scavenge or extract instead of crouching forever.
        if ((BotOwner.Position - threatPos).sqrMagnitude > 18f * 18f)
        {
            _surrenderInitialized = false;
            BotOwner.Mover?.SetPose(1f);
            BotFleeController.ContinueDryBehavior(BotOwner);
        }
    }

    private void UpdateSeekWeapon(float now)
    {
        var target = BotFleeController.GetScavengeTarget(BotOwner);
        if (!BotWeaponScavenger.IsTargetStillValid(target))
        {
            _scavengeArriveTime = -1f;
            BotFleeController.MarkScavengeFailed(BotOwner, target?.Id);
            BotFleeController.ContinueDryBehavior(BotOwner);
            return;
        }

        var distSq = (BotOwner.Position - target.NavPos).sqrMagnitude;
        if (distSq <= 5.0f)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Mover?.SetPose(0f);
            BotOwner.Steering?.LookToPoint(target.LooseLoot.transform.position);

            if (_scavengeArriveTime < 0f)
            {
                _scavengeArriveTime = now;
                BotVoiceMap.TrySpeak(BotOwner, VoiceSituation.ScavengeCorpse, 6f);
                return;
            }

            // Realistic ~1.5s crouch/pickup pause so weapons don't teleport instantly.
            if (now - _scavengeArriveTime < 1.5f)
            {
                return;
            }

            _scavengeArriveTime = -1f;
            var equipped = BotWeaponScavenger.TryExecuteScavenge(BotOwner, target);
            BotOwner.Mover?.SetPose(1f);

            if (equipped && BotFleeController.HasAnyAmmoLeft(BotOwner, forceRefresh: true))
            {
                BotFleeController.ClearIntent(BotOwner, clearDryState: true);
                BotVoiceMap.TrySpeak(BotOwner, VoiceSituation.BackInFight, 4f, force: true);
                return;
            }

            BotFleeController.MarkScavengeFailed(BotOwner, target.Id);
            BotFleeController.ContinueDryBehavior(BotOwner);
            return;
        }

        _scavengeArriveTime = -1f;
        BotOwner.Steering?.LookToMovingDirection();

        if (now >= _nextMoveTime)
        {
            _nextMoveTime = now + 2.0f;
            BotOwner.Mover?.SetPose(1f);
            BotOwner.Mover?.GoToPoint(target.NavPos, false, 1.5f, true, false, false, false);
            BotOwner.Mover?.Sprint(true, false);
        }

        // Anti-stuck check while running to weapon.
        if ((BotOwner.Position - _lastProgressPos).sqrMagnitude > 2.25f)
        {
            _lastProgressPos = BotOwner.Position;
            _lastProgressTime = now;
        }
        else if (now - _lastProgressTime > 8.0f)
        {
            BotFleeController.MarkScavengeFailed(BotOwner, target.Id);
            BotFleeController.ContinueDryBehavior(BotOwner);
        }
    }

    private void UpdateExtract(float now)
    {
        var exfilPos = BotFleeController.GetTargetPosition(BotOwner);
        var distSq = (BotOwner.Position - exfilPos).sqrMagnitude;

        if (distSq <= 20.25f) // Within 4.5m of extract point.
        {
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Mover?.SetPose(0f);

            if (_exfilArriveTime < 0f)
            {
                _exfilArriveTime = now;
                return;
            }

            if (now - _exfilArriveTime >= 2.0f)
            {
                var exfilName = BotFleeController.GetExfilName(BotOwner);
                if (!BotExfilHelper.TryCompleteExtraction(BotOwner, exfilName))
                {
                    BotFleeController.MarkExfilFailed(BotOwner, exfilPos);
                    BotFleeController.ContinueDryBehavior(BotOwner);
                }
            }

            return;
        }

        _exfilArriveTime = -1f;
        BotOwner.Steering?.LookToMovingDirection();

        // While heading to extract, opportunistically grab a loaded weapon if the bot passes a fresh corpse/gun!
        if (RealisticBotsClientPlugin.EnableSeekWeaponWhenDry.Value && now >= _nextOpportunisticScavengeTime)
        {
            _nextOpportunisticScavengeTime = now + 6.0f;
            var threatPos = BotFleeController.GetThreatPosition(BotOwner, BotOwner.Position);
            if (BotWeaponScavenger.TryFindWeaponOrAmmoTarget(BotOwner, threatPos, 22f, null, out _))
            {
                BotFleeController.ContinueDryBehavior(BotOwner);
                return;
            }
        }

        if (now >= _nextMoveTime)
        {
            _nextMoveTime = now + 2.5f;
            BotOwner.Mover?.SetPose(1f);
            BotOwner.Mover?.GoToPoint(exfilPos, false, 2.5f, true, false, false, false);
            BotOwner.Mover?.Sprint(true, false);
        }

        // Anti-stuck detection during long map traversal to extract.
        if ((BotOwner.Position - _lastProgressPos).sqrMagnitude > 4.0f)
        {
            _lastProgressPos = BotOwner.Position;
            _lastProgressTime = now;
        }
        else if (now - _lastProgressTime > 12.0f)
        {
            _lastProgressTime = now;
            BotFleeController.MarkExfilFailed(BotOwner, exfilPos);
            BotFleeController.ContinueDryBehavior(BotOwner);
        }
    }

    private void UpdateRetreatHeal(float now)
    {
        // Once heal has started, STAY in cover crouching until FirstAid finishes (up to 9s cap).
        if (_healStarted)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Mover?.SetPose(0f);

            var stillUsing = BotOwner.Medecine?.Using == true;
            var elapsed = now - _healStartTime;
            if ((!stillUsing && elapsed >= 1.2f) || elapsed >= 9.0f)
            {
                _healStarted = false;
                BotOwner.Mover?.SetPose(1f);
                BotFleeController.ClearIntent(BotOwner);
            }

            return;
        }

        var threatPos = BotFleeController.GetTargetPosition(BotOwner);
        var fleeDist = RealisticBotsClientPlugin.FleeDistanceMeters.Value;
        var farEnough = (BotOwner.Position - threatPos).sqrMagnitude >= fleeDist * fleeDist * 0.7f;

        if (farEnough)
        {
            BeginHealInCover(now);
            return;
        }

        BotOwner.Steering?.LookToMovingDirection();

        if (now >= _nextMoveTime)
        {
            _nextMoveTime = now + 2.5f;
            if (BotFleeController.TryPickCoverFleePoint(BotOwner, threatPos, fleeDist * 0.85f, out var coverPos))
            {
                BotOwner.Mover?.SetPose(1f);
                BotOwner.Mover?.GoToPoint(coverPos, false, 2.0f, true, false, false, false);
                BotOwner.Mover?.Sprint(true, false);
            }
            else
            {
                BeginHealInCover(now);
            }
        }
    }

    private void BeginHealInCover(float now)
    {
        BotOwner.Mover?.Sprint(false, false);
        BotOwner.Mover?.Stop();
        BotOwner.Mover?.SetPose(0f);

        if (BotFleeController.TryExecuteHeal(BotOwner))
        {
            _healStarted = true;
            _healStartTime = now;
            // Guarantee BigBrain keeps ownership for the full heal duration.
            BotFleeController.ExtendIntent(BotOwner, 9.5f);
        }
        else
        {
            BotOwner.Mover?.SetPose(1f);
            BotFleeController.ClearIntent(BotOwner);
        }
    }

    private void UpdateFlee(float now)
    {
        var threatPos = BotFleeController.GetTargetPosition(BotOwner);
        var fleeDist = RealisticBotsClientPlugin.FleeDistanceMeters.Value;
        var farEnough = (BotOwner.Position - threatPos).sqrMagnitude >= fleeDist * fleeDist;

        if (farEnough)
        {
            BotOwner.Mover?.Sprint(false, false);
            if (BotFleeController.IsDryDisengaged(BotOwner))
            {
                BotFleeController.ContinueDryBehavior(BotOwner);
            }
            else
            {
                BotFleeController.ClearIntent(BotOwner);
            }

            return;
        }

        BotOwner.Steering?.LookToMovingDirection();

        if (now >= _nextMoveTime)
        {
            _nextMoveTime = now + 2.5f;
            if (BotFleeController.TryPickCoverFleePoint(BotOwner, threatPos, fleeDist, out var coverPos))
            {
                BotOwner.Mover?.SetPose(1f);
                BotOwner.Mover?.GoToPoint(coverPos, false, 2.5f, true, false, false, false);
                BotOwner.Mover?.Sprint(true, false);
            }
            else if (BotFleeController.IsDryDisengaged(BotOwner))
            {
                BotFleeController.ContinueDryBehavior(BotOwner);
            }
            else
            {
                BotFleeController.ClearIntent(BotOwner);
            }
        }
    }
}
