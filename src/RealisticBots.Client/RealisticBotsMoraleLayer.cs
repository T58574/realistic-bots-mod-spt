using System;
using System.Text;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using UnityEngine;

namespace RealisticBots.Client;

public enum BotMoraleIntent
{
    None,
    MeleeRush,
    TacticalFlank,
    Flee,
    RetreatHeal,
    SeekWeapon,
    SeekMeds,
    CombatUpgrade,
    RepackMags,
    Extract,
    Surrender
}

/// <summary>
/// BigBrain custom layer (priority 76: safely below AvoidDanger=80, Exfiltration=79,
/// Malfunction=78, and above FightRequest=70 / PmcUsec=60 / AssaultHaveEnemy=50).
/// Owns bot locomotion cleanly for Flee, RetreatHeal, SeekWeapon, SeekMeds,
/// CombatUpgrade, RepackMags, Extract, and Surrender.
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
        if (!ModCompatibility.ShouldRunBotAi || BotOwner == null || BotOwner.IsDead)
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
        var suffix = BotFleeController.IsDryDisengaged(BotOwner)
            ? " [DRY]"
            : (BotFleeController.IsCrippledDisengaged(BotOwner) ? " [CRIPPLED]" : string.Empty);
        if (BotFleeController.IsBerserk(BotOwner))
        {
            suffix += " [BERSERK]";
        }

        stringBuilder.AppendLine($"RealisticBots: {intent}{suffix}");
    }
}

public sealed class RealisticBotsMoraleLogic : CustomLogic
{
    private float _nextMoveTime;
    private float _nextThreatScanTime;
    private bool _healStarted;
    private float _healStartTime;
    private bool _surrenderInitialized;
    private float _scavengeArriveTime;
    private float _exfilArriveTime;
    private bool _exfilHoldActive;
    private float _nextExfilExtendTime;
    private float _lastProgressTime;
    private Vector3 _lastProgressPos;
    private float _nextOpportunisticScavengeTime;
    private float _nextRepackRoundTime;
    private bool _meleeInitialized;
    private float _meleeStartTime;
    private float _nextMeleeSwitchTime;
    private float _nextDirectMeleeHitTime;
    private bool _meleeSwingToggle;
    private float _flankStartTime;
    private BotMoraleIntent _lastIntent;

    // Guards against overlapping inventory network transactions (prevents stuck hands!).
    private bool _txInFlight;
    private float _txStartTime;
    private int _txGeneration;

    public RealisticBotsMoraleLogic(BotOwner botOwner) : base(botOwner)
    {
    }

    public override void Start()
    {
        _nextMoveTime = 0f;
        _nextThreatScanTime = 0f;
        _healStarted = false;
        _healStartTime = 0f;
        _surrenderInitialized = false;
        _scavengeArriveTime = -1f;
        _exfilArriveTime = -1f;
        _exfilHoldActive = false;
        _nextExfilExtendTime = 0f;
        _lastProgressTime = Time.time;
        _lastProgressPos = BotOwner != null ? BotOwner.Position : Vector3.zero;
        _nextOpportunisticScavengeTime = Time.time + 6f;
        _nextRepackRoundTime = 0f;
        _meleeInitialized = false;
        _meleeStartTime = 0f;
        _nextMeleeSwitchTime = 0f;
        _nextDirectMeleeHitTime = 0f;
        _meleeSwingToggle = false;
        _flankStartTime = 0f;
        _lastIntent = BotMoraleIntent.None;
        _txInFlight = false;
        _txStartTime = 0f;
        _txGeneration++;
    }

    public override void Stop()
    {
        try
        {
            if (BotOwner != null && !BotOwner.IsDead)
            {
                BotFleeController.EnsureStandingUp(BotOwner);
                BotOwner.Mover?.Sprint(false, false);
                BotOwner.Mover?.SetPose(1f);
                BotOwner.MovementResume();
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

        // Safety timeout for any in-flight async inventory transaction (allows sequential gun + mag cleanup + corpse mag pickup).
        if (_txInFlight && now - _txStartTime > 8.5f)
        {
            _txInFlight = false;
        }

        var intent = BotFleeController.GetActiveIntent(BotOwner);
        if (intent != _lastIntent)
        {
            _lastIntent = intent;
            _nextMoveTime = 0f;
            _scavengeArriveTime = -1f;
            _exfilArriveTime = -1f;
            _exfilHoldActive = false;
            _nextExfilExtendTime = 0f;
            _lastProgressTime = now;
            _lastProgressPos = BotOwner.Position;
            _healStarted = false;
            // Invalidate any stale async callbacks from the old intent WITHOUT clearing _txInFlight
            // so a new inventory transaction cannot overlap an in-flight one.
            _txGeneration++;
            _meleeInitialized = false;
            _meleeStartTime = now;
            _nextMeleeSwitchTime = 0f;
            _nextDirectMeleeHitTime = 0f;
            _flankStartTime = now;
            BotFleeController.EnsureStandingUp(BotOwner);
            BotOwner.Mover?.SetPose(1f);
            if (intent != BotMoraleIntent.Surrender)
            {
                _surrenderInitialized = false;
            }
        }

        switch (intent)
        {
            case BotMoraleIntent.MeleeRush:
                UpdateMeleeRush(now);
                return;

            case BotMoraleIntent.TacticalFlank:
                UpdateTacticalFlank(now);
                return;

            case BotMoraleIntent.Surrender:
                UpdateSurrender(now);
                return;

            case BotMoraleIntent.SeekWeapon:
            case BotMoraleIntent.CombatUpgrade:
                UpdateScavenge(now, intent == BotMoraleIntent.CombatUpgrade);
                return;

            case BotMoraleIntent.SeekMeds:
                UpdateSeekMeds(now);
                return;

            case BotMoraleIntent.RepackMags:
                UpdateRepackMags(now);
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
                BotOwner.WeaponManager?.Selector?.ChangeToMelee();
            }
            catch
            {
                // Ignore if melee switch not available.
            }
        }

        var threatPos = BotFleeController.GetThreatPosition(BotOwner, BotFleeController.GetTargetPosition(BotOwner));
        var away = BotOwner.Position - threatPos;
        away.y = -0.6f;
        if (away.sqrMagnitude > 0.01f)
        {
            BotOwner.Steering?.LookToDirection(away.normalized);
        }

        if ((BotOwner.Position - threatPos).sqrMagnitude > 18f * 18f)
        {
            _surrenderInitialized = false;
            BotOwner.Mover?.SetPose(1f);
            BotFleeController.ContinueDryBehavior(BotOwner);
        }
    }

    private void UpdateScavenge(float now, bool isCalmUpgrade)
    {
        // Calm post-combat upgrades cancel immediately if a fresh enemy appears!
        if (isCalmUpgrade && BotOwner.Memory?.GoalEnemy != null)
        {
            BotOwner.Mover?.SetPose(1f);
            BotFleeController.ClearIntent(BotOwner);
            return;
        }

        if (_txInFlight)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Mover?.SetPose(0f);
            return;
        }

        var target = BotFleeController.GetScavengeTarget(BotOwner);
        if (!BotWeaponScavenger.IsTargetStillValid(target))
        {
            _scavengeArriveTime = -1f;
            BotFleeController.MarkScavengeFailed(BotOwner, target?.Id);
            if (!isCalmUpgrade)
            {
                BotFleeController.ContinueDryBehavior(BotOwner);
            }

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

            if (now - _scavengeArriveTime < 1.3f)
            {
                return;
            }

            _scavengeArriveTime = -1f;
            _txInFlight = true;
            _txStartTime = now;
            var txGen = ++_txGeneration;
            BotFleeController.ExtendIntent(BotOwner, 12f);

            var botRef = BotOwner;
            var targetId = target.Id;

            BotWeaponScavenger.TryExecuteScavengeAsync(botRef, target, success =>
            {
                _txInFlight = false;
                if (txGen != _txGeneration || botRef == null || botRef.IsDead)
                {
                    return;
                }

                botRef.Mover?.SetPose(1f);

                if (isCalmUpgrade)
                {
                    if (!success)
                    {
                        BotFleeController.MarkScavengeFailed(botRef, targetId);
                    }
                    else
                    {
                        BotFleeController.ClearIntent(botRef);
                    }

                    return;
                }

                if (success && BotFleeController.HasAnyAmmoLeft(botRef, forceRefresh: true))
                {
                    BotFleeController.ClearIntent(botRef, clearDryState: true);
                    BotFleeController.ReengageRememberedThreat(botRef);
                    BotVoiceMap.TrySpeak(botRef, VoiceSituation.BackInFight, 4f, force: true);
                    return;
                }

                BotFleeController.MarkScavengeFailed(botRef, targetId);
                BotFleeController.ContinueDryBehavior(botRef);
            });

            return;
        }

        _scavengeArriveTime = -1f;
        BotOwner.Steering?.LookToMovingDirection();

        if (now >= _nextMoveTime)
        {
            _nextMoveTime = now + 2.0f;
            BotFleeController.EnsureStandingUp(BotOwner);
            BotOwner.Mover?.SetPose(1f);
            BotOwner.Mover?.GoToPoint(target.NavPos, false, 1.5f, true, false, false, false);
            BotOwner.Mover?.Sprint(!isCalmUpgrade, false);
        }

        if ((BotOwner.Position - _lastProgressPos).sqrMagnitude > 2.25f)
        {
            _lastProgressPos = BotOwner.Position;
            _lastProgressTime = now;
        }
        else if (now - _lastProgressTime > 8.0f)
        {
            BotFleeController.MarkScavengeFailed(BotOwner, target.Id);
            if (!isCalmUpgrade)
            {
                BotFleeController.ContinueDryBehavior(BotOwner);
            }
        }
    }

    private void UpdateSeekMeds(float now)
    {
        if (_txInFlight)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Mover?.SetPose(0f);
            return;
        }

        // If enemy pushes right into our face while we're armed and looking for meds, abort and fight (4 Hz raycast).
        if (!BotFleeController.IsDryDisengaged(BotOwner) && now >= _nextThreatScanTime)
        {
            _nextThreatScanTime = now + 0.25f;
            if (BotFleeController.HasCloseVisibleEnemy(BotOwner, 10f, out _, out _))
            {
                BotOwner.Mover?.SetPose(1f);
                BotFleeController.ClearIntent(BotOwner);
                BotFleeController.ReengageRememberedThreat(BotOwner);
                return;
            }
        }

        var target = BotFleeController.GetMedTarget(BotOwner);
        if (!BotMedSurvivalHelper.IsTargetStillValid(target))
        {
            _scavengeArriveTime = -1f;
            BotFleeController.MarkMedFailed(BotOwner, target?.Id);
            BotFleeController.ContinueCrippledBehavior(BotOwner);
            return;
        }

        var distSq = (BotOwner.Position - target.NavPos).sqrMagnitude;
        if (distSq <= 5.0f)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Mover?.SetPose(0f);
            BotOwner.Steering?.LookToPoint(target.SourceLoot.transform.position);

            if (_scavengeArriveTime < 0f)
            {
                _scavengeArriveTime = now;
                return;
            }

            if (now - _scavengeArriveTime < 1.2f)
            {
                return;
            }

            _scavengeArriveTime = -1f;
            _txInFlight = true;
            _txStartTime = now;
            var txGen = ++_txGeneration;
            BotFleeController.ExtendIntent(BotOwner, 10f);

            var botRef = BotOwner;
            var targetId = target.Id;

            BotMedSurvivalHelper.TryPickupMedsAsync(botRef, target, ok =>
            {
                _txInFlight = false;
                if (txGen != _txGeneration || botRef == null || botRef.IsDead)
                {
                    return;
                }

                if (ok)
                {
                    // Immediately use the scavenged painkiller / medkit right here in crouch!
                    var threatPos = BotFleeController.GetThreatPosition(botRef, botRef.Position);
                    if (!BotFleeController.TriggerFlee(botRef, threatPos, 8f, "use scavenged meds", healAfter: true))
                    {
                        BotFleeController.TryExecuteHealOrPainkiller(botRef);
                        botRef.Mover?.SetPose(1f);
                        BotFleeController.ClearIntent(botRef, clearCrippledState: true);
                    }
                }
                else
                {
                    BotFleeController.MarkMedFailed(botRef, targetId);
                    BotFleeController.ContinueCrippledBehavior(botRef);
                }
            });

            return;
        }

        _scavengeArriveTime = -1f;
        BotOwner.Steering?.LookToMovingDirection();

        if (now >= _nextMoveTime)
        {
            _nextMoveTime = now + 2.0f;
            BotFleeController.EnsureStandingUp(BotOwner);
            BotOwner.Mover?.SetPose(1f);
            BotOwner.Mover?.GoToPoint(target.NavPos, false, 1.5f, true, false, false, false);
            // Don't sprint on blacked legs unless on painkillers.
            var med = BotMedSurvivalHelper.EvaluateMedicalState(BotOwner);
            BotOwner.Mover?.Sprint(!med.NeedsPainkiller, false);
        }

        if ((BotOwner.Position - _lastProgressPos).sqrMagnitude > 2.25f)
        {
            _lastProgressPos = BotOwner.Position;
            _lastProgressTime = now;
        }
        else if (now - _lastProgressTime > 10.0f)
        {
            BotFleeController.MarkMedFailed(BotOwner, target.Id);
            BotFleeController.ContinueCrippledBehavior(BotOwner);
        }
    }

    private void UpdateRepackMags(float now)
    {
        // Cancel immediately on enemy contact (dry cover-repack only aborts if enemy is visible or closes <16m).
        var isDry = BotFleeController.IsDryDisengaged(BotOwner);
        var goal = BotOwner.Memory?.GoalEnemy;
        if (goal != null && (!isDry || goal.IsVisible || goal.Distance < 16f))
        {
            FinishOrAbortRepack(interrupted: true);
            return;
        }

        if (now >= _nextThreatScanTime)
        {
            _nextThreatScanTime = now + 0.50f;
            if (BotFleeController.HasCloseVisibleEnemy(BotOwner, isDry ? 18f : 22f, out _, out _))
            {
                FinishOrAbortRepack(interrupted: true);
                return;
            }
        }

        BotFleeController.EnsureStandingUp(BotOwner);
        BotOwner.Mover?.Sprint(false, false);
        BotOwner.Mover?.Stop();
        BotOwner.Mover?.SetPose(0f);

        if (BotFleeController.TryGetRecentThreatPosition(BotOwner, 30f, out var watchPos))
        {
            BotOwner.Steering?.LookToPoint(watchPos + Vector3.up * 1.15f);
        }

        if (!_txInFlight && now >= _nextRepackRoundTime)
        {
            _nextRepackRoundTime = now + 0.45f;
            _txInFlight = true;
            _txStartTime = now;
            var txGen = ++_txGeneration;
            var botRef = BotOwner;

            if (!BotWeaponScavenger.TryRepackOneRoundAsync(botRef, ok =>
            {
                _txInFlight = false;
                if (txGen != _txGeneration || botRef == null || botRef.IsDead)
                {
                    return;
                }

                if (!ok)
                {
                    FinishOrAbortRepack(interrupted: false);
                }
            }))
            {
                _txInFlight = false;
                FinishOrAbortRepack(interrupted: false);
            }
        }
    }

    private void FinishOrAbortRepack(bool interrupted)
    {
        BotFleeController.EnsureStandingUp(BotOwner);
        BotOwner.Mover?.SetPose(1f);
        BotOwner.MovementResume();

        if (BotFleeController.IsDryDisengaged(BotOwner))
        {
            if (BotFleeController.HasAnyAmmoLeft(BotOwner, forceRefresh: true))
            {
                BotFleeController.ClearIntent(BotOwner, clearDryState: true);
                BotVoiceMap.TrySpeak(BotOwner, VoiceSituation.BackInFight, 5f, force: true);
                BotFleeController.ReengageRememberedThreat(BotOwner);
                return;
            }

            if (interrupted)
            {
                BotNoAmmoSelectorPatch.HandleCompletelyDryBot(BotOwner, BotOwner.WeaponManager?.Selector);
            }
            else
            {
                BotFleeController.ContinueDryBehavior(BotOwner);
            }

            return;
        }

        BotFleeController.ClearIntent(BotOwner);
        if (interrupted)
        {
            BotFleeController.ReengageRememberedThreat(BotOwner);
        }
    }

    private void UpdateExtract(float now)
    {
        var exfilPos = BotFleeController.GetTargetPosition(BotOwner);
        var distSq = (BotOwner.Position - exfilPos).sqrMagnitude;

        if (distSq <= 20.25f)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Mover?.SetPose(0f);

            if (_exfilHoldActive)
            {
                // If an enemy approaches while holding at an extract/unspawn point, break hold instead of sitting like a statue!
                if (now >= _nextThreatScanTime)
                {
                    _nextThreatScanTime = now + 0.65f;
                    if (BotFleeController.HasCloseVisibleEnemy(BotOwner, 22f, out var closePos, out _))
                    {
                        _exfilHoldActive = false;
                        BotFleeController.EnsureStandingUp(BotOwner);
                        BotOwner.Mover?.SetPose(1f);
                        BotOwner.MovementResume();
                        BotFleeController.MarkExfilFailed(BotOwner, exfilPos);

                        // If cornered point-blank at an extract with a melee weapon, fight back instead of running into a dead-end wall.
                        if (BotFleeController.IsDryDisengaged(BotOwner)
                            && (closePos - BotOwner.Position).sqrMagnitude <= 7.5f * 7.5f
                            && BotFleeController.TryTriggerDesperateMeleeRush(
                                BotOwner,
                                BotOwner.WeaponManager?.Selector,
                                BotFleeController.GetLowerRole(BotOwner),
                                corneredAtExtract: true))
                        {
                            return;
                        }

                        BotFleeController.TriggerFlee(BotOwner, closePos, 8f, "threat approached extract hold");
                        return;
                    }
                }

                // Ensure dry bots actually switched to melee instead of holding an empty rifle.
                if (BotFleeController.IsDryDisengaged(BotOwner)
                    && BotOwner.WeaponManager?.CurrentWeapon != null)
                {
                    try
                    {
                        BotOwner.WeaponManager?.Selector?.ChangeToMelee();
                    }
                    catch
                    {
                        // Ignore melee switch failure.
                    }
                }

                if (now >= _nextExfilExtendTime)
                {
                    _nextExfilExtendTime = now + 15f;
                    // Release non-dry crippled bots if they stopped bleeding / recovered above critical HP.
                    if (!BotFleeController.IsDryDisengaged(BotOwner)
                        && !BotMedSurvivalHelper.EvaluateMedicalState(BotOwner).IsCriticallyCrippled)
                    {
                        _exfilHoldActive = false;
                        BotFleeController.EnsureStandingUp(BotOwner);
                        BotOwner.Mover?.SetPose(1f);
                        BotOwner.MovementResume();
                        BotFleeController.ClearIntent(BotOwner, clearCrippledState: true);
                        return;
                    }

                    BotFleeController.ExtendIntent(BotOwner, 30f);
                }

                // If dry and someone drops a loaded gun nearby, still allow rearming.
                if (BotFleeController.IsDryDisengaged(BotOwner)
                    && ModCompatibility.AllowCorpseWeaponScavenge
                    && now >= _nextOpportunisticScavengeTime)
                {
                    _nextOpportunisticScavengeTime = now + 8.0f;
                    var threatPos = BotFleeController.GetThreatPosition(BotOwner, BotOwner.Position);
                    if (BotWeaponScavenger.TryFindWeaponOrAmmoTarget(BotOwner, threatPos, 22f, null, out _))
                    {
                        _exfilHoldActive = false;
                        BotFleeController.ContinueDryBehavior(BotOwner);
                    }
                }

                return;
            }

            if (_exfilArriveTime < 0f)
            {
                _exfilArriveTime = now;
                return;
            }

            if (now - _exfilArriveTime >= 2.0f)
            {
                var exfilName = BotFleeController.GetExfilName(BotOwner);
                if (BotExfilHelper.TryCompleteExtraction(BotOwner, exfilName))
                {
                    _exfilHoldActive = true;
                    _nextExfilExtendTime = now + 15f;
                    BotFleeController.ExtendIntent(BotOwner, 30f);
                }
                else
                {
                    BotFleeController.MarkExfilFailed(BotOwner, exfilPos);
                    if (BotFleeController.IsDryDisengaged(BotOwner))
                    {
                        BotFleeController.ContinueDryBehavior(BotOwner);
                    }
                    else
                    {
                        BotFleeController.ContinueCrippledBehavior(BotOwner);
                    }
                }
            }

            return;
        }

        _exfilArriveTime = -1f;
        _exfilHoldActive = false;
        BotOwner.Steering?.LookToMovingDirection();

        // While dry and heading to extract, opportunistically grab a loaded weapon passed en route!
        if (BotFleeController.IsDryDisengaged(BotOwner)
            && ModCompatibility.AllowCorpseWeaponScavenge
            && now >= _nextOpportunisticScavengeTime)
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
            BotFleeController.EnsureStandingUp(BotOwner);
            BotOwner.Mover?.SetPose(1f);
            BotOwner.Mover?.GoToPoint(exfilPos, false, 2.5f, true, false, false, false);
            var med = BotMedSurvivalHelper.EvaluateMedicalState(BotOwner);
            BotOwner.Mover?.Sprint(!med.NeedsPainkiller, false);
        }

        if ((BotOwner.Position - _lastProgressPos).sqrMagnitude > 4.0f)
        {
            _lastProgressPos = BotOwner.Position;
            _lastProgressTime = now;
        }
        else if (now - _lastProgressTime > 12.0f)
        {
            _lastProgressTime = now;
            BotFleeController.MarkExfilFailed(BotOwner, exfilPos);
            if (BotFleeController.IsDryDisengaged(BotOwner))
            {
                BotFleeController.ContinueDryBehavior(BotOwner);
            }
            else
            {
                BotFleeController.ContinueCrippledBehavior(BotOwner);
            }
        }
    }

    private void UpdateRetreatHeal(float now)
    {
        // FIX: Never sit crouching in front of a close enemy (4 Hz raycast across GoalEnemy + EnemyInfos)!
        if (now >= _nextThreatScanTime)
        {
            _nextThreatScanTime = now + 0.25f;
            if (BotFleeController.HasCloseVisibleEnemy(BotOwner, 12f, out var closePos, out _))
            {
                if (_healStarted)
                {
                    try { BotOwner.Medecine?.FirstAid?.StopUse(); } catch { }
                }
                _healStarted = false;
                BotOwner.Mover?.SetPose(1f);
                BotFleeController.SetHealCooldown(BotOwner, 14f);
                BotOwner.Steering?.LookToPoint(closePos + Vector3.up * 1.15f);
                if (BotFleeController.IsDryDisengaged(BotOwner))
                {
                    BotFleeController.ContinueDryBehavior(BotOwner);
                }
                else
                {
                    BotFleeController.ClearIntent(BotOwner);
                    BotFleeController.ReengageRememberedThreat(BotOwner);
                }

                return;
            }
        }

        if (_healStarted)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Mover?.SetPose(0f);

            // Watch the last known threat angle while healing instead of staring into a wall.
            if (BotFleeController.TryGetRecentThreatPosition(BotOwner, 35f, out var watchPos))
            {
                BotOwner.Steering?.LookToPoint(watchPos + Vector3.up * 1.15f);
            }

            var hands = BotOwner.GetPlayer?.HandsController;
            var stillUsing = BotOwner.Medecine?.Using == true
                || (hands != null && hands.AsIl2Cpp<Player.MedsController>() != null);
            var elapsed = now - _healStartTime;

            // Abort promptly if heal never actually started (prevents post-kill AFK crouch freeze!)
            // or after 8.5s max (enough for heavy-bleed / AFAK / CALOK animations to finish natively and fire AidCallback).
            if ((!stillUsing && elapsed >= 0.95f) || elapsed >= 8.5f)
            {
                if (stillUsing)
                {
                    try { BotOwner.Medecine?.FirstAid?.StopUse(); } catch { }
                }
                _healStarted = false;
                BotFleeController.EnsureStandingUp(BotOwner);
                BotOwner.Mover?.SetPose(1f);
                BotOwner.MovementResume();
                BotFleeController.SetHealCooldown(BotOwner, 18f);
                BotFleeController.ClearIntent(BotOwner, clearCrippledState: true);
                BotFleeController.ReengageRememberedThreat(BotOwner);
            }

            return;
        }

        var threatPos = BotFleeController.GetTargetPosition(BotOwner);
        var fleeDist = RealisticBotsClientPlugin.FleeDistanceMeters.Value;
        var isAlreadyCalm = BotFleeController.GetCalmDuration(BotOwner) >= 4.0f;
        var medStatus = BotMedSurvivalHelper.EvaluateMedicalState(BotOwner);
        // Never crouch to pop painkillers in the open if enemy is close; duck behind nearby cover first.
        var desiredHealDist = medStatus.NeedsPainkiller ? Mathf.Min(8f, fleeDist * 0.35f) : fleeDist * 0.59f;
        var farEnough = isAlreadyCalm
            || (BotOwner.Position - threatPos).sqrMagnitude >= desiredHealDist * desiredHealDist;

        if (farEnough)
        {
            BeginHealInCover(now);
            return;
        }

        BotOwner.Steering?.LookToMovingDirection();

        if (now >= _nextMoveTime)
        {
            _nextMoveTime = now + 2.2f;
            if (BotFleeController.TryPickCoverFleePoint(BotOwner, threatPos, Mathf.Max(10f, fleeDist * 0.50f), out var coverPos))
            {
                BotFleeController.EnsureStandingUp(BotOwner);
                BotOwner.Mover?.SetPose(1f);
                BotOwner.Mover?.GoToPoint(coverPos, false, 2.0f, true, false, false, false);
                BotOwner.Mover?.Sprint(!medStatus.NeedsPainkiller, false);
            }
            else
            {
                BeginHealInCover(now);
            }
        }
    }

    private void BeginHealInCover(float now)
    {
        BotFleeController.EnsureStandingUp(BotOwner);
        BotOwner.Mover?.Sprint(false, false);
        BotOwner.Mover?.Stop();
        BotOwner.Mover?.SetPose(0f);

        if (BotFleeController.TryGetRecentThreatPosition(BotOwner, 30f, out var watchPos))
        {
            BotOwner.Steering?.LookToPoint(watchPos + Vector3.up * 1.15f);
        }

        if (BotFleeController.TryExecuteHealOrPainkiller(BotOwner))
        {
            _healStarted = true;
            _healStartTime = now;
            BotFleeController.ExtendIntent(BotOwner, 5.5f);
        }
        else
        {
            BotOwner.Mover?.SetPose(1f);
            BotOwner.MovementResume();
            BotFleeController.SetHealCooldown(BotOwner, 16f);
            BotFleeController.ClearIntent(BotOwner);
            BotFleeController.ReengageRememberedThreat(BotOwner);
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
            else if (BotFleeController.IsCrippledDisengaged(BotOwner))
            {
                BotFleeController.ContinueCrippledBehavior(BotOwner);
            }
            else
            {
                BotFleeController.ClearIntent(BotOwner);
                BotFleeController.ReengageRememberedThreat(BotOwner);
            }

            return;
        }

        BotOwner.Steering?.LookToMovingDirection();

        if (now >= _nextMoveTime)
        {
            _nextMoveTime = now + 2.2f;
            if (BotFleeController.TryPickCoverFleePoint(BotOwner, threatPos, fleeDist, out var coverPos))
            {
                BotFleeController.EnsureStandingUp(BotOwner);
                BotOwner.Mover?.SetPose(1f);
                BotOwner.Mover?.GoToPoint(coverPos, false, 2.5f, true, false, false, false);
                var med = BotMedSurvivalHelper.EvaluateMedicalState(BotOwner);
                BotOwner.Mover?.Sprint(!med.NeedsPainkiller, false);
            }
            else if (BotFleeController.IsDryDisengaged(BotOwner))
            {
                BotFleeController.ContinueDryBehavior(BotOwner);
            }
            else if (BotFleeController.IsCrippledDisengaged(BotOwner))
            {
                BotFleeController.ContinueCrippledBehavior(BotOwner);
            }
            else
            {
                BotFleeController.ClearIntent(BotOwner);
                BotFleeController.ReengageRememberedThreat(BotOwner);
            }
        }

        // Stuck detection so fleeing bots never wedge against containers/boxes forever.
        if ((BotOwner.Position - _lastProgressPos).sqrMagnitude > 2.25f)
        {
            _lastProgressPos = BotOwner.Position;
            _lastProgressTime = now;
        }
        else if (now - _lastProgressTime > 4.5f)
        {
            _lastProgressTime = now;
            if (BotFleeController.IsDryDisengaged(BotOwner))
            {
                BotFleeController.ContinueDryBehavior(BotOwner);
            }
            else if (BotFleeController.IsCrippledDisengaged(BotOwner))
            {
                BotFleeController.ContinueCrippledBehavior(BotOwner);
            }
            else
            {
                BotFleeController.ClearIntent(BotOwner);
                BotFleeController.ReengageRememberedThreat(BotOwner);
            }
        }
    }

    private void UpdateMeleeRush(float now)
    {
        var wm = BotOwner.WeaponManager;
        var melee = wm?.Melee;
        if (wm == null || !BotFleeController.HasScabbardMelee(BotOwner))
        {
            BotFleeController.FinishMeleeRush(BotOwner, enemyStillClose: false);
            return;
        }

        // If the bot somehow gained loaded firearm ammo (and isn't a melee boss actively charging with sledgehammer/melee), return to shooting.
        var role = BotFleeController.GetLowerRole(BotOwner);
        var bossMeleeCharge = BotFleeController.IsMeleeRushRole(role) && wm.IsMelee;
        if (BotFleeController.HasLoadedBulletsInCurrentWeapon(BotOwner)
            || (!bossMeleeCharge
                && BotFleeController.HasAnyFirearmEquipped(BotOwner)
                && BotFleeController.HasAnyAmmoLeft(BotOwner, forceRefresh: false)))
        {
            BotFleeController.ClearIntent(BotOwner, clearDryState: true);
            return;
        }

        var goal = BotOwner.Memory?.GoalEnemy;
        IPlayer targetPlayer = null;
        Vector3 enemyPos = Vector3.zero;
        if (goal != null && goal.Person?.HealthController?.IsAlive == true)
        {
            targetPlayer = goal.Person;
            enemyPos = goal.Person.Position != Vector3.zero ? goal.Person.Position : goal.CurrPosition;
        }
        else if (BotFleeController.TryGetLiveThreat(BotOwner, out var rememberedPlayer, out var rememberedPos))
        {
            targetPlayer = rememberedPlayer;
            enemyPos = rememberedPos;
        }

        if (targetPlayer == null || enemyPos == Vector3.zero)
        {
            BotFleeController.FinishMeleeRush(BotOwner, enemyStillClose: false);
            return;
        }

        var maxChaseDist = BotFleeController.GetMeleeMaxChaseDist(BotOwner);
        var toEnemy = enemyPos - BotOwner.Position;
        var distSq = toEnemy.sqrMagnitude;
        if (distSq > maxChaseDist * maxChaseDist)
        {
            BotFleeController.FinishMeleeRush(BotOwner, enemyStillClose: false);
            return;
        }

        // Stand up and initialize melee controller cleanly on entry.
        if (!_meleeInitialized)
        {
            _meleeInitialized = true;
            BotFleeController.EnsureStandingUp(BotOwner);
            BotOwner.Mover?.SetPose(1f);
            BotOwner.Mover?.SetTargetMoveSpeed(1f);
            BotOwner.MovementResume();
            try
            {
                if (melee != null)
                {
                    if (melee.KnifeController == null)
                    {
                        melee.Activate();
                    }

                    melee.ResetHitTime(0f);
                }
            }
            catch
            {
                // Keep melee rush resilient across bot roles.
            }
        }

        // Ensure melee weapon is actually drawn in hands.
        if (!wm.IsMelee)
        {
            if (now >= _nextMeleeSwitchTime && wm.Selector != null && !wm.Selector.IsChanging)
            {
                _nextMeleeSwitchTime = now + 0.8f;
                try
                {
                    wm.Selector.ChangeToMelee();
                }
                catch
                {
                    // Ignore transient hands busy state.
                }
            }
        }

        // Bind KnifeController to BotMeleeWeaponData if vanilla never hooked it on non-Tagilla roles.
        IKnifeController knifeCtrl = melee?.KnifeController;
        if (knifeCtrl == null)
        {
            try
            {
                var hands = BotOwner.GetPlayer?.HandsController;
                if (hands != null)
                {
                    knifeCtrl = hands.TryCast<IKnifeController>()
                        ?? hands.TryCast<Player.KnifeController>()?.TryCast<IKnifeController>()
                        ?? hands.TryCast<ClientKnifeController>()?.TryCast<IKnifeController>();
                    if (knifeCtrl != null && melee != null)
                    {
                        melee.UpdateKnifeController(knifeCtrl);
                    }
                }
            }
            catch
            {
                // Keep hands inspection safe under IL2CPP.
            }
        }

        // Run native Tagilla/Cultist melee pursuit & strike logic whenever possible.
        var nativeRunning = false;
        if (melee != null && goal != null && knifeCtrl != null && wm.IsMelee)
        {
            try
            {
                melee.RunToEnemyUpdate();
                nativeRunning = melee.Running;
            }
            catch
            {
                nativeRunning = false;
            }
        }

        var dist = Mathf.Sqrt(distSq);
        var aimPos = enemyPos + Vector3.up * 1.25f;

        if (dist > 2.30f)
        {
            // Drive movement directly if native RunToEnemyUpdate did not pick up pathing (common on non-Tagilla brains).
            if (!nativeRunning && (now >= _nextMoveTime || BotOwner.Mover?.HasPathAndNoComplete != true))
            {
                _nextMoveTime = now + (dist < 6f ? 0.25f : 0.45f);
                BotFleeController.EnsureStandingUp(BotOwner);
                BotOwner.Mover?.SetPose(1f);
                BotOwner.Mover?.SetTargetMoveSpeed(1f);
                BotOwner.Mover?.GoToPoint(enemyPos, false, 0.8f, false, false, false, false);
                BotOwner.Mover?.Sprint(dist > 3.0f, false);
            }

            if (dist < 5.5f || !nativeRunning)
            {
                BotOwner.Steering?.LookToPoint(aimPos);
            }
        }
        else
        {
            // Point-blank strike zone: face target and swing!
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.SetPose(1f);
            BotOwner.Steering?.LookToPoint(aimPos);

            var lastNativeHit = melee != null ? melee.LastTimeEnemyHit : -999f;
            if (wm.IsMelee && now >= _nextDirectMeleeHitTime && now - lastNativeHit > 0.65f)
            {
                _nextDirectMeleeHitTime = now + 0.78f;
                var swung = false;

                if (melee != null && goal != null)
                {
                    try
                    {
                        melee.TryHit(goal);
                        swung = melee.LastTimeEnemyHit >= now - 0.15f;
                    }
                    catch
                    {
                        swung = false;
                    }
                }

                if (!swung && knifeCtrl != null)
                {
                    try
                    {
                        _meleeSwingToggle = !_meleeSwingToggle;
                        if (_meleeSwingToggle)
                        {
                            knifeCtrl.MakeKnifeKick();
                        }
                        else
                        {
                            knifeCtrl.MakeAlternativeKick();
                        }
                    }
                    catch
                    {
                        // Ignore animation-busy rejection.
                    }
                }
            }
        }

        // Extend intent while actively closing in or landing hits, with stuck & total-duration caps so bots never wedge behind fences forever.
        var lastHitTime = melee != null ? melee.LastTimeEnemyHit : -999f;
        var activelyStriking = dist <= 2.6f && wm.IsMelee && now - lastHitTime < 3.5f;
        if (now - _meleeStartTime > 26f)
        {
            BotFleeController.FinishMeleeRush(BotOwner, enemyStillClose: dist <= 10f);
            return;
        }

        if ((BotOwner.Position - _lastProgressPos).sqrMagnitude > 1.44f || activelyStriking)
        {
            _lastProgressPos = BotOwner.Position;
            _lastProgressTime = now;
            BotFleeController.ExtendIntent(BotOwner, 4.0f);
        }
        else if (now - _lastProgressTime > 5.0f)
        {
            _lastProgressTime = now;
            BotFleeController.FinishMeleeRush(BotOwner, enemyStillClose: dist <= 10f);
        }
    }

    private void UpdateTacticalFlank(float now)
    {
        var goal = BotOwner.Memory?.GoalEnemy;
        if (goal == null || goal.Person?.HealthController?.IsAlive != true)
        {
            BotFleeController.ClearIntent(BotOwner);
            return;
        }

        var enemyPos = goal.CurrPosition != Vector3.zero ? goal.CurrPosition : goal.Person.Position;

        // Abort flank immediately and shoot back whenever the enemy becomes visible at any range or hits us!
        if (goal.IsVisible || (BotOwner.Memory != null && BotOwner.Memory.LastTimeHit >= _flankStartTime + 0.1f))
        {
            BotOwner.Mover?.Sprint(false, false);
            BotFleeController.ClearIntent(BotOwner);
            return;
        }

        var dest = BotFleeController.GetTargetPosition(BotOwner);
        var distToDestSq = (BotOwner.Position - dest).sqrMagnitude;
        if (distToDestSq <= 4.0f)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotOwner.Mover?.Stop();
            BotOwner.Steering?.LookToPoint(enemyPos + Vector3.up * 1.25f);
            try
            {
                BotOwner.Tactic?.SetTactic(BotsGroup.BotCurrentTactic.Attack);
            }
            catch
            {
                // Ignore tactic update errors.
            }

            BotFleeController.ClearIntent(BotOwner);
            return;
        }

        BotOwner.Steering?.LookToPoint(enemyPos + Vector3.up * 1.25f);

        if (now >= _nextMoveTime || BotOwner.Mover?.HasPathAndNoComplete != true)
        {
            _nextMoveTime = now + 1.1f;
            BotFleeController.EnsureStandingUp(BotOwner);
            BotOwner.Mover?.SetPose(1f);
            BotOwner.Mover?.SetTargetMoveSpeed(1f);
            BotOwner.Mover?.GoToPoint(dest, false, 1.5f, true, false, false, false);
            BotOwner.Mover?.Sprint(!goal.IsVisible && distToDestSq > 36f, false);
        }

        // Stuck guard so flanking bots never hang on geometry.
        if ((BotOwner.Position - _lastProgressPos).sqrMagnitude > 1.96f)
        {
            _lastProgressPos = BotOwner.Position;
            _lastProgressTime = now;
        }
        else if (now - _lastProgressTime > 3.2f)
        {
            BotOwner.Mover?.Sprint(false, false);
            BotFleeController.ClearIntent(BotOwner);
        }
    }
}
