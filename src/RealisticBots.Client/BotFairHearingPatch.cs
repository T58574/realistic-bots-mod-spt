using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Scales incoming sound power in BotHearingSensor.OnSoundPlayed by sound type
/// (footsteps/doors vs silenced vs loud gunshots), applies cached solid-wall occlusion
/// attenuation (skipping point-blank CQB &lt; 7.5m so railings/crates never deafen bots),
/// tracks global gunfire hotspots for tactical roaming, and pivots tunnel-visioned bots
/// when an enemy sprints or shoots right behind them without forcing unseen GoalEnemy locks.
/// </summary>
public sealed class BotFairHearingPatch : ModulePatch
{
    private sealed class SoundAlertState
    {
        public float NextAlertTime;
        public readonly Dictionary<int, OcclusionEntry> OcclusionCache = new(8);
    }

    private struct OcclusionEntry
    {
        public float ExpiresAt;
        public bool Occluded;
    }

    private static readonly BotIdStateStore<SoundAlertState> AlertStates = new();
    private static int _lastGlobalShotFrame = -1;
    private static int _lastGlobalShooterId = -1;

    static BotFairHearingPatch()
    {
        BotStateRegistry.RegisterClearAction(() =>
        {
            _lastGlobalShotFrame = -1;
            _lastGlobalShooterId = -1;
        });
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotHearingSensor), nameof(BotHearingSensor.OnSoundPlayed));
    }

    [PatchPrefix]
    private static void Prefix(BotHearingSensor __instance, IPlayer player, Vector3 position, ref float power, AISoundType type)
    {
        if (!ModCompatibility.ShouldRunBotAi)
        {
            return;
        }

        if (type is AISoundType.gun or AISoundType.silencedGun)
        {
            var frame = Time.frameCount;
            var shooterId = player != null ? player.Id : -1;
            if (frame != _lastGlobalShotFrame || shooterId != _lastGlobalShooterId)
            {
                _lastGlobalShotFrame = frame;
                _lastGlobalShooterId = shooterId;
                BotCombatSoundTracker.RecordGunshot(position, type == AISoundType.gun);
                BotTargetPriorityTracker.RecordGlobalShot(player, type == AISoundType.gun);
            }
        }

        if (!ModCompatibility.AllowFairHearing)
        {
            return;
        }

        var typeMult = type switch
        {
            AISoundType.step => RealisticBotsClientPlugin.StepHearingMultiplier.Value,
            AISoundType.silencedGun => RealisticBotsClientPlugin.SilencedGunHearingMultiplier.Value,
            AISoundType.gun => RealisticBotsClientPlugin.GunHearingMultiplier.Value,
            _ => RealisticBotsClientPlugin.StepHearingMultiplier.Value
        };

        power *= typeMult;

        if (__instance == null)
        {
            return;
        }

        var bot = __instance._botOwner;
        if (bot == null || bot.IsDead || bot.BotState != EBotState.Active)
        {
            return;
        }

        try
        {
            // Dynamic headgear hearing modifier (active headset bonus vs deafening helmet penalty).
            var gearMult = BotGearPerception.GetHearingModifier(bot, type);
            power *= gearMult;

            var headPos = bot.Position + Vector3.up * 1.45f;
            var soundPos = type == AISoundType.step ? position + Vector3.up * 0.6f : position;
            var sqrDist = (soundPos - headPos).sqrMagnitude;
            var selfPlayerId = bot.GetPlayer != null ? bot.GetPlayer.Id : -1;
            var isOtherPlayer = player != null && (selfPlayerId < 0 || player.Id != selfPlayerId);

            if (type is AISoundType.gun or AISoundType.silencedGun && isOtherPlayer)
            {
                BotTargetPriorityTracker.RecordEnemyShotNearBot(bot, player, sqrDist);
            }

            var occluded = false;
            var maxRaycastDistSq = type == AISoundType.gun ? 4624f : 2500f; // 68m guns, 50m steps/silenced
            // Skip CQB (<7.5m) and very distant sounds so fences/railings never deafen close bots and distant sounds skip raycasts.
            if (RealisticBotsClientPlugin.EnableWallOcclusionHearing.Value && sqrDist >= 56.25f && sqrDist <= maxRaycastDistSq)
            {
                var state = AlertStates.GetOrCreate(bot);
                var now = Time.time;
                var srcId = player != null ? player.Id : -1;

                if (srcId >= 0 && state.OcclusionCache.TryGetValue(srcId, out var occ) && now < occ.ExpiresAt)
                {
                    occluded = occ.Occluded;
                }
                else
                {
                    occluded = Physics.Linecast(headPos, soundPos, LayersMaskController.HighPolyWithTerrainMask);
                    if (srcId >= 0)
                    {
                        if (state.OcclusionCache.Count >= 16)
                        {
                            state.OcclusionCache.Clear();
                        }

                        state.OcclusionCache[srcId] = new OcclusionEntry
                        {
                            ExpiresAt = now + 0.45f,
                            Occluded = occluded
                        };
                    }
                }

                if (occluded)
                {
                    power *= RealisticBotsClientPlugin.WallOcclusionMultiplier.Value;
                }
            }

            // Active rear/flank awareness: pivot toward closer hostile sounds without corrupting GoalEnemy with unseen targets.
            if (RealisticBotsClientPlugin.EnableActiveTargetSwitching.Value
                && isOtherPlayer
                && player.HealthController?.IsAlive == true)
            {
                TryReactToCloseHostileSound(bot, player, position, sqrDist, type, gearMult, occluded);
            }
        }
        catch
        {
            // Never abort EFT's BotHearingSensor broadcast loop across remaining bots.
        }
    }

    private static void TryReactToCloseHostileSound(
        BotOwner bot,
        IPlayer sourcePlayer,
        Vector3 soundPos,
        float sqrDist,
        AISoundType type,
        float gearMult,
        bool occluded)
    {
        var baseRange = type switch
        {
            AISoundType.gun => 24f,
            AISoundType.silencedGun => 16f,
            _ => 10.5f
        };

        var effectiveRange = baseRange * Mathf.Clamp(gearMult, 0.55f, 1.25f);
        if (occluded)
        {
            effectiveRange *= 0.65f;
        }

        if (sqrDist > effectiveRange * effectiveRange)
        {
            return;
        }

        var now = Time.time;
        var state = AlertStates.GetOrCreate(bot);
        if (now < state.NextAlertTime)
        {
            return;
        }

        try
        {
            var enemies = bot.EnemiesController;
            if (enemies == null || !enemies.IsEnemy(sourcePlayer))
            {
                return;
            }

            state.NextAlertTime = now + 1.25f;
            var newDist = Mathf.Sqrt(sqrDist);
            var goal = bot.Memory?.GoalEnemy;

            // Already focused on this exact enemy.
            if (goal != null && goal.Person != null && goal.Person.Id == sourcePlayer.Id)
            {
                BotFleeController.RecordCombatMemory(bot, soundPos, sourcePlayer);
                return;
            }

            var shouldTurn = goal == null;
            if (!shouldTurn && goal != null)
            {
                var goalPos = goal.CurrPosition != Vector3.zero
                    ? goal.CurrPosition
                    : (goal.Person != null ? goal.Person.Position : Vector3.zero);
                var goalDist = goalPos != Vector3.zero ? Vector3.Distance(bot.Position, goalPos) : 999f;

                if (!goal.IsVisible && newDist + 3.5f < goalDist)
                {
                    shouldTurn = true;
                }
                else if (newDist < 8.5f && goalDist > newDist + 4.0f)
                {
                    shouldTurn = true;
                }
            }

            if (!shouldTurn)
            {
                return;
            }

            BotFleeController.RecordCombatMemory(bot, soundPos, sourcePlayer);

            // Only switch GoalEnemy if the bot has ACTUALLY seen/sensed this enemy before;
            // otherwise just turn head/body to look at the sound so vanilla combat layers never stall on an unseen GoalEnemy!
            if (enemies.EnemyInfos != null
                && enemies.EnemyInfos.TryGetValue(sourcePlayer, out var newInfo)
                && newInfo != null
                && (newInfo.IsVisible || newInfo.HaveSeen))
            {
                if (bot.Memory != null)
                {
                    bot.Memory.GoalEnemy = newInfo;
                }
            }
            else if (goal == null && bot.Memory != null)
            {
                bot.Memory.SetPanicPoint(new PlaceForCheck(soundPos, PlaceForCheckType.danger), false);
            }

            bot.Steering?.LookToPoint(soundPos + Vector3.up * 1.15f);
        }
        catch
        {
            // Keep raid stable on any audio edge case.
        }
    }
}
