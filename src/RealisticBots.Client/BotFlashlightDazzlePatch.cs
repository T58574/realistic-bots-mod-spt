using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Realistic flashlight dazzling and NVG whiteout blinding for AI bots:
/// - Detects genuinely active visible weapon flashlights (Spot Lights on the target's weapon prefab,
///   excluding pure lasers) aimed into a bot's face with unobstructed line of sight.
/// - Naked-eye bots in darkness/indoors or close CQB suffer glare: slowed target acquisition,
///   brief aim disruption, and light tremor.
/// - Bots wearing active Night Vision (bot.NightVision.UsingNow) suffer severe green-screen whiteout
///   blinding up to 38m: heavily crushed vision gain, brief fire block, aim delay, missed shots,
///   contusion/tremor, and a shocked callout. Thermal optics are unaffected by visible light.
/// </summary>
public static class BotFlashlightDazzle
{
    private sealed class TargetLightCache
    {
        public float NextScanTime;
        public bool HasActiveFlashlight;
    }

    private sealed class BotDazzleState
    {
        public float NextDisruptTime;
    }

    private static readonly Dictionary<int, TargetLightCache> TargetLightCaches = new(16);
    private static readonly BotIdStateStore<BotDazzleState> DazzleStates = new();
    private static readonly FieldInfo WeaponPrefabField = BotReflectionHelper.FindFieldByType(typeof(Player.FirearmController), typeof(WeaponPrefab));
    private static readonly FieldInfo LightDarkField = typeof(BotLight).GetField("_isInDarkPlace", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    static BotFlashlightDazzle()
    {
        BotStateRegistry.RegisterClearAction(() => TargetLightCaches.Clear());
    }

    /// <summary>
    /// Evaluates whether <paramref name="target"/> is shining an active visible flashlight directly
    /// into <paramref name="bot"/>'s eyes/NVGs, applies combat disruption on cooldown, and returns
    /// the resulting vision gain speed multiplier (1.0 when not dazzled).
    /// </summary>
    public static float EvaluateAndApply(
        BotOwner bot,
        IPlayer target,
        IAIData enemyAiData,
        float clampedDistance,
        float outdoorLight,
        bool targetInside)
    {
        var enableDazzle = RealisticBotsClientPlugin.EnableFlashlightDazzle.Value;
        var enableNvgBlind = RealisticBotsClientPlugin.EnableNvgFlashlightBlind.Value;
        if (!enableDazzle && !enableNvgBlind)
        {
            return 1f;
        }

        if (bot == null || bot.IsDead || target == null || enemyAiData == null)
        {
            return 1f;
        }

        if (!enemyAiData.UsingLight)
        {
            return 1f;
        }

        if (BotGearPerception.HasThermalOptic(bot))
        {
            return 1f;
        }

        var hasActiveNvg = bot.NightVision != null && bot.NightVision.UsingNow;
        var maxRange = hasActiveNvg && enableNvgBlind ? 38f : 24f;
        if (clampedDistance > maxRange || clampedDistance < 0.5f)
        {
            return 1f;
        }

        if (!hasActiveNvg)
        {
            if (!enableDazzle)
            {
                return 1f;
            }

            var inDarkPlace = false;
            if (bot.BotLight != null && LightDarkField != null)
            {
                try
                {
                    inDarkPlace = (bool)LightDarkField.GetValue(bot.BotLight);
                }
                catch
                {
                    inDarkPlace = false;
                }
            }

            var isDimOrIndoor = outdoorLight < 0.72f
                || targetInside
                || (bot.AIData != null && bot.AIData.IsInside)
                || inDarkPlace;

            if (!isDimOrIndoor && clampedDistance > 14f)
            {
                return 1f;
            }
        }
        else if (!enableNvgBlind && !enableDazzle)
        {
            return 1f;
        }

        if (!HasActiveVisibleFlashlight(target))
        {
            return 1f;
        }

        var targetEye = target.Position + Vector3.up * 1.45f;
        var botEye = bot.Position + Vector3.up * 1.48f;
        var toBot = botEye - targetEye;
        var distSq = toBot.sqrMagnitude;
        if (distSq < 0.25f)
        {
            return 1f;
        }

        var toBotDir = toBot / Mathf.Sqrt(distSq);
        var beamDir = target.LookDirection;
        if (beamDir.sqrMagnitude < 0.01f)
        {
            return 1f;
        }

        beamDir.Normalize();

        var minBeamDot = hasActiveNvg && enableNvgBlind ? 0.80f : 0.86f;
        if (Vector3.Dot(beamDir, toBotDir) < minBeamDot)
        {
            return 1f;
        }

        var botLook = bot.LookDirection;
        if (botLook.sqrMagnitude < 0.01f)
        {
            return 1f;
        }

        botLook.Normalize();
        if (Vector3.Dot(botLook, -toBotDir) < 0.45f)
        {
            return 1f;
        }

        try
        {
            if (Physics.Linecast(targetEye, botEye, LayersMaskController.HighPolyWithTerrainMask))
            {
                return 1f;
            }
        }
        catch
        {
            return 1f;
        }

        var isNvgBlind = hasActiveNvg && enableNvgBlind;
        ApplyDisruptionOnCooldown(bot, isNvgBlind, clampedDistance);

        return isNvgBlind ? 0.12f : 0.38f;
    }

    private static bool HasActiveVisibleFlashlight(IPlayer target)
    {
        var now = Time.time;
        var id = target.Id;
        if (!TargetLightCaches.TryGetValue(id, out var cache))
        {
            if (TargetLightCaches.Count >= 64)
            {
                TargetLightCaches.Clear();
            }

            cache = new TargetLightCache();
            TargetLightCaches[id] = cache;
        }

        if (now < cache.NextScanTime)
        {
            return cache.HasActiveFlashlight;
        }

        cache.NextScanTime = now + 0.60f;
        cache.HasActiveFlashlight = false;

        try
        {
            if (target is Player player && player.HandsController is Player.FirearmController fc)
            {
                var prefab = BotReflectionHelper.ReadField<WeaponPrefab>(fc, WeaponPrefabField);
                if (prefab != null)
                {
                    var lights = prefab.GetComponentsInChildren<Light>(false);
                    if (lights != null)
                    {
                        for (var i = 0; i < lights.Length; i++)
                        {
                            var light = lights[i];
                            if (light != null
                                && light.enabled
                                && light.type == LightType.Spot
                                && light.intensity > 0.15f
                                && light.range >= 8f
                                && light.gameObject.activeInHierarchy)
                            {
                                cache.HasActiveFlashlight = true;
                                break;
                            }
                        }
                    }
                }
            }
        }
        catch
        {
            cache.HasActiveFlashlight = false;
        }

        return cache.HasActiveFlashlight;
    }

    private static void ApplyDisruptionOnCooldown(BotOwner bot, bool isNvgBlind, float distance)
    {
        var now = Time.time;
        var state = DazzleStates.GetOrCreate(bot);
        if (now < state.NextDisruptTime)
        {
            return;
        }

        state.NextDisruptTime = now + (isNvgBlind ? 5.5f : 4.0f);

        try
        {
            var ahc = bot.HealthController as ActiveHealthController;
            var aimingData = bot.AimingManager?.CurrentAiming as BotAimingData;

            if (isNvgBlind)
            {
                bot.ShootData?.BlockFor(0.85f);
                aimingData?.SetNextAimingDelay(1.10f);
                aimingData?.NextShotMiss(2);
                ahc?.DoContusion(4.5f, 0.40f);
                ahc?.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 8f, 3f, 1f, null);
                BotVoiceMap.TrySpeak(bot, VoiceSituation.FlashlightBlinded, 4f);

                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    var role = BotFleeController.GetLowerRole(bot);
                    RealisticBotsClientPlugin.Log.LogInfo(
                        $"[FlashlightDazzle] NVG whiteout blinded '{role}' at {distance:0.0}m.");
                }
            }
            else if (distance <= 22f)
            {
                aimingData?.SetNextAimingDelay(0.45f);
                aimingData?.NextShotMiss(1);
                ahc?.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 5f, 2f, 1f, null);

                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    var role = BotFleeController.GetLowerRole(bot);
                    RealisticBotsClientPlugin.Log.LogInfo(
                        $"[FlashlightDazzle] Dazzled '{role}' at {distance:0.0}m.");
                }
            }
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"Flashlight dazzle disruption failed: {ex.Message}");
            }
        }
    }
}
