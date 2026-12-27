using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Scales incoming sound power in BotHearingSensor.OnSoundPlayed by sound type
/// (footsteps/doors vs silenced vs loud gunshots), applies solid-wall occlusion
/// attenuation (skipping point-blank CQB < 7.5m so railings/crates never deafen bots),
/// tracks global gunfire hotspots for tactical roaming, and pivots tunnel-visioned bots
/// when an enemy sprints or shoots right behind them.
/// </summary>
[HarmonyPatch(typeof(BotHearingSensor), nameof(BotHearingSensor.OnSoundPlayed))]
public static class BotFairHearingPatch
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

    private static readonly ConditionalWeakTable<BotOwner, SoundAlertState> AlertStates = new();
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
        if (bot == null || bot.IsDead)
        {
            return;
        }

        // Dynamic headgear hearing modifier (active headset bonus vs deafening helmet penalty).
        var gearMult = BotGearPerception.GetHearingModifier(bot, type);
        power *= gearMult;

        var headPos = bot.Position + Vector3.up * 1.45f;
        var soundPos = position + Vector3.up * 0.6f;
        var sqrDist = (soundPos - headPos).sqrMagnitude;

        if (type is AISoundType.gun or AISoundType.silencedGun && player != null && !ReferenceEquals(player, bot.GetPlayer))
        {
            BotTargetPriorityTracker.RecordEnemyShotNearBot(bot, player, sqrDist);
        }

        var occluded = false;
        var maxRaycastDistSq = type == AISoundType.gun ? 4624f : 2500f; // 68m guns, 50m steps/silenced
        // Skip CQB (<7.5m) and very distant sounds so fences/railings never deafen close bots and distant sounds skip raycasts.
        if (RealisticBotsClientPlugin.EnableWallOcclusionHearing.Value && sqrDist >= 56.25f && sqrDist <= maxRaycastDistSq)
        {
            var state = AlertStates.GetOrCreateValue(bot);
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
                        ExpiresAt = now + (type == AISoundType.step ? 0.55f : 0.35f),
                        Occluded = occluded
                    };
                }
            }

            if (occluded)
            {
                power *= RealisticBotsClientPlugin.WallOcclusionMultiplier.Value;
            }
        }

        // Active rear/flank awareness: break vanilla tunnel vision when a closer hostile shoots or steps right behind us!
        if (RealisticBotsClientPlugin.EnableActiveTargetSwitching.Value
            && player != null
            && !ReferenceEquals(player, bot.GetPlayer)
            && player.HealthController?.IsAlive == true)
        {
            TryReactToCloseHostileSound(bot, player, position, sqrDist, type, gearMult, occluded);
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
            AISoundType.gun => 26f,
            AISoundType.silencedGun => 18f,
            _ => 11.5f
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
        var state = AlertStates.GetOrCreateValue(bot);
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

            state.NextAlertTime = now + 0.85f;
            var newDist = Mathf.Sqrt(sqrDist);
            var goal = bot.Memory?.GoalEnemy;

            // Already focused on this exact enemy.
            if (goal != null && goal.Person != null && goal.Person.Id == sourcePlayer.Id)
            {
                BotFleeController.RecordCombatMemory(bot, soundPos, sourcePlayer);
                return;
            }

            var shouldSwitch = goal == null;
            if (!shouldSwitch && goal != null)
            {
                var goalPos = goal.CurrPosition != Vector3.zero
                    ? goal.CurrPosition
                    : (goal.Person != null ? goal.Person.Position : Vector3.zero);
                var goalDist = goalPos != Vector3.zero ? Vector3.Distance(bot.Position, goalPos) : 999f;

                // Switch if current target isn't visible and new sound is closer, OR if someone is right behind us (<9m) while current target is farther.
                if (!goal.IsVisible && newDist + 3.0f < goalDist)
                {
                    shouldSwitch = true;
                }
                else if (newDist < 9.0f && goalDist > newDist + 3.5f)
                {
                    shouldSwitch = true;
                }
            }

            if (!shouldSwitch)
            {
                return;
            }

            BotFleeController.RecordCombatMemory(bot, soundPos, sourcePlayer);
            bot.BotsGroup?.SetEnemyPos(sourcePlayer, soundPos, soundPos + Vector3.up * 1.15f, EEnemyPartVisibleType.Sence);

            if (enemies.EnemyInfos != null
                && enemies.EnemyInfos.TryGetValue(sourcePlayer, out var newInfo)
                && newInfo != null)
            {
                if (bot.Memory != null)
                {
                    bot.Memory.GoalEnemy = newInfo;
                }
            }

            bot.Steering?.LookToPoint(soundPos + Vector3.up * 1.15f);
        }
        catch
        {
            // Keep raid stable on any audio edge case.
        }
    }
}
