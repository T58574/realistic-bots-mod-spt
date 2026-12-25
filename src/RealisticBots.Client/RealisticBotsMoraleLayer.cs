using System;
using System.Text;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

public enum BotMoraleIntent
{
    None,
    Flee,
    RetreatHeal,
    SeekCorpse,
    Surrender
}

/// <summary>
/// BigBrain custom layer that owns bot movement cleanly when a bot is fleeing,
/// retreating to heal, seeking a corpse for a weapon, or surrendering cornered.
/// Inactive (returns false) for calm/normal bots with zero locomotion overhead.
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
        stringBuilder.AppendLine($"RealisticBots: {BotFleeController.GetActiveIntent(BotOwner)}");
    }
}

public sealed class RealisticBotsMoraleLogic : CustomLogic
{
    private float _nextMoveTime;
    private bool _healStarted;
    private static readonly float[] SearchAnglesDeg = [0f, 45f, -45f];

    public RealisticBotsMoraleLogic(BotOwner botOwner) : base(botOwner)
    {
    }

    public override void Start()
    {
        _nextMoveTime = 0f;
        _healStarted = false;
    }

    public override void Stop()
    {
        try
        {
            if (BotOwner != null && !BotOwner.IsDead)
            {
                BotOwner.Mover?.Sprint(false, false);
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

        switch (intent)
        {
            case BotMoraleIntent.Surrender:
                BotOwner.Mover?.Sprint(false, false);
                BotOwner.Mover?.Stop();
                return;

            case BotMoraleIntent.SeekCorpse:
                if (now >= _nextMoveTime)
                {
                    _nextMoveTime = now + 2.5f;
                    var corpsePos = BotFleeController.GetTargetPosition(BotOwner);
                    if ((BotOwner.Position - corpsePos).sqrMagnitude <= 4.0f)
                    {
                        // Arrived at corpse: hand back to vanilla / Looting Bots cleanly.
                        BotFleeController.ClearIntent(BotOwner);
                        return;
                    }

                    BotOwner.Mover?.GoToPoint(corpsePos, false, 1.5f, true, false, false, false);
                    BotOwner.Mover?.Sprint(true, false);
                }

                return;

            case BotMoraleIntent.Flee:
            case BotMoraleIntent.RetreatHeal:
                var threatPos = BotFleeController.GetTargetPosition(BotOwner);
                var fleeDist = RealisticBotsClientPlugin.FleeDistanceMeters.Value;
                var farEnough = (BotOwner.Position - threatPos).sqrMagnitude >= fleeDist * fleeDist;

                if (farEnough && intent == BotMoraleIntent.RetreatHeal && !_healStarted)
                {
                    _healStarted = true;
                    BotOwner.Mover?.Sprint(false, false);
                    BotOwner.Mover?.Stop();
                    BotFleeController.TryExecuteHeal(BotOwner);
                    BotFleeController.ClearIntent(BotOwner);
                    return;
                }

                if (farEnough)
                {
                    BotFleeController.ClearIntent(BotOwner);
                    return;
                }

                if (now >= _nextMoveTime)
                {
                    _nextMoveTime = now + 3.0f;
                    if (!TrySprintAway(threatPos, fleeDist))
                    {
                        if (intent == BotMoraleIntent.RetreatHeal && !_healStarted)
                        {
                            _healStarted = true;
                            BotFleeController.TryExecuteHeal(BotOwner);
                        }

                        BotFleeController.ClearIntent(BotOwner);
                    }
                }

                return;
        }
    }

    private bool TrySprintAway(Vector3 threatPos, float fleeDist)
    {
        var away = BotOwner.Position - threatPos;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
        {
            away = BotOwner.LookDirection;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
            {
                away = Vector3.forward;
            }
        }

        away.Normalize();

        for (var i = 0; i < SearchAnglesDeg.Length; i++)
        {
            var dir = Quaternion.Euler(0f, SearchAnglesDeg[i], 0f) * away;
            var candidate = BotOwner.Position + dir * fleeDist;
            if (NavMesh.SamplePosition(candidate, out var hit, 6f, NavMesh.AllAreas))
            {
                if ((hit.position - BotOwner.Position).sqrMagnitude > 25f)
                {
                    try
                    {
                        BotOwner.Mover?.GoToPoint(hit.position, false, 2.5f, true, false, false, false);
                        BotOwner.Mover?.Sprint(true, false);
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }
            }
        }

        return false;
    }
}
