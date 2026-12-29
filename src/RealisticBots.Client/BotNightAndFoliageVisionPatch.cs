using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticBots.Client;

/// <summary>
/// Realistic night/indoor darkness and bush/foliage vision penalties for AI bots:
/// 1) Darkness (outdoor night via TOD_Sky/HourServer + indoor dark zones via BotLight.IsInDarkPlace,
///    AIData.IsInside, and Unity LightProbes.GetInterpolatedProbe) reduces vision distance and spotting
///    speed for naked-eye bots while preserving NVG, thermal optics, flashlights, cultist/Zryachiy
///    night vision, CQB silhouettes (&lt;6m), and target giveaways (flashlight/flare/muzzle flash).
/// 2) Bushes &amp; foliage (AIData.FoliageIntersectionPercent + 4 Hz LayersMaskController.Foliage linecast)
///    heavily attenuate spotting speed through dense bushes beyond point-blank range unless the target
///    just fired or the bot uses a thermal optic.
/// </summary>
public static class BotNightAndFoliageVision
{
    private sealed class EnemyVisionCache
    {
        public float NextEvalTime;
        public float CachedMult = 1f;
        public float NextFoliageScanTime;
        public bool FoliageBlocked;
        public float TargetProbeLum = -1f;
    }

    private sealed class BotDarknessCache
    {
        public float NextEvalTime;
        public float DistMult = 1f;
        public float AngleMult = 1f;
        public float MaxDistCap = float.PositiveInfinity;
    }

    private static readonly BotPtrStateStore<EnemyVisionCache> EnemyVisionCaches = new();
    private static readonly BotIdStateStore<BotDarknessCache> DarknessCaches = new();

    private static float _cachedOutdoorLight = 1f;
    private static float _nextOutdoorLightTime;

    static BotNightAndFoliageVision()
    {
        BotStateRegistry.RegisterClearAction(() =>
        {
            _cachedOutdoorLight = 1f;
            _nextOutdoorLightTime = 0f;
        });
    }

    private static bool IsNightSpecialistRole(string lowerRole) =>
        lowerRole is "sectantwarrior" or "sectantpriest" or "sectantoni" or "sectantpredvestnik"
            or "sectantprizrak" or "bosszryachiy" or "followerzryachiy";

    /// <summary>
    /// Computes overall darkness modifiers applied inside LookSensor.CalcVisibleDistance.
    /// </summary>
    public static void GetDarknessVisionModifiers(
        LookSensor lookSensor,
        BotOwner bot,
        out float distMult,
        out float angleMult,
        out float maxDistCap)
    {
        distMult = 1f;
        angleMult = 1f;
        maxDistCap = float.PositiveInfinity;

        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableNightAndDarknessVision.Value
            || bot == null
            || bot.IsDead)
        {
            return;
        }

        var now = Time.time;
        var darkCache = DarknessCaches.GetOrCreate(bot);
        if (now < darkCache.NextEvalTime)
        {
            distMult = darkCache.DistMult;
            angleMult = darkCache.AngleMult;
            maxDistCap = darkCache.MaxDistCap;
            return;
        }

        darkCache.NextEvalTime = now + 1.2f;
        darkCache.DistMult = 1f;
        darkCache.AngleMult = 1f;
        darkCache.MaxDistCap = float.PositiveInfinity;

        // Thermal optics see heat signatures regardless of darkness.
        if (BotGearPerception.HasThermalOptic(bot))
        {
            return;
        }

        var hasActiveNvg = bot.NightVision != null && bot.NightVision.UsingNow;
        var hasFlashlight = bot.BotLight != null && bot.BotLight.IsEnable;
        var isInDarkPlace = bot.BotLight != null && bot.BotLight._isInDarkPlace;
        var isInside = bot.AIData != null && bot.AIData.IsInside;

        var outdoorLight = GetOutdoorLightLevel(lookSensor);
        var lightLevel = outdoorLight;

        if (isInDarkPlace)
        {
            // EFT's built-in dark building/mall/basement trigger (e.g. Interchange MEGA, dark garages/bunkers).
            lightLevel = Mathf.Min(lightLevel, 0.22f);
        }
        else if (isInside)
        {
            // Indoors receives limited ambient sky light; pitch dark indoors at night without lamps.
            lightLevel = Mathf.Min(lightLevel, outdoorLight < 0.35f ? 0.18f : 0.70f);
        }

        // Only sample LightProbes indoors or in EFT dark-zone triggers.
        // Baked outdoor LightProbes under trees/awnings/overcast frequently return near-zero L0 ambient
        // in broad daylight and would falsely blind outdoor bots to ~14-15m.
        if (isInside || isInDarkPlace)
        {
            var botProbeLum = SampleLightProbeLuminance(bot.Position + Vector3.up * 1.35f);
            if (botProbeLum >= 0f)
            {
                var probeNorm = Mathf.Clamp01(botProbeLum / 0.35f);
                lightLevel = isInDarkPlace
                    ? Mathf.Lerp(lightLevel, probeNorm, 0.55f)
                    : Mathf.Lerp(lightLevel, probeNorm, 0.65f);
            }
        }

        if (hasActiveNvg)
        {
            lightLevel = Mathf.Max(lightLevel, 0.88f);
        }
        else if (hasFlashlight)
        {
            lightLevel = Mathf.Max(lightLevel, 0.56f);
            if (outdoorLight < 0.35f || isInDarkPlace)
            {
                maxDistCap = 44f;
            }
        }
        else
        {
            var role = BotFleeController.GetLowerRole(bot);
            if (IsNightSpecialistRole(role))
            {
                lightLevel = Mathf.Max(lightLevel, 0.58f);
            }
        }

        lightLevel = Mathf.Clamp01(lightLevel);
        if (lightLevel < 0.96f)
        {
            var minMult = Mathf.Clamp(RealisticBotsClientPlugin.DarknessMinVisionMultiplier.Value, 0.15f, 0.80f);
            distMult = Mathf.Lerp(minMult, 1.0f, lightLevel);
            angleMult = Mathf.Lerp(0.80f, 1.0f, lightLevel);
        }

        darkCache.DistMult = distMult;
        darkCache.AngleMult = angleMult;
        darkCache.MaxDistCap = maxDistCap;
    }

    /// <summary>
    /// Adjusts per-enemy vision gain speed for target-side darkness (target hiding in a dark room/corner)
    /// and bush/foliage occlusion (target inside or behind dense bushes).
    /// Caches the final multiplier per EnemyInfo pointer for 0.50s so 95%+ of vision ticks do ZERO IL2CPP calls.
    /// </summary>
    public static float ComputeEnemyVisionSpeedMultiplier(
        EnemyInfo enemyInfo,
        IAIData enemyAiData,
        float clampedDistance)
    {
        if (enemyInfo == null)
        {
            return 1f;
        }

        var now = Time.time;
        var cache = EnemyVisionCaches.GetOrCreate(enemyInfo.Pointer);
        if (now < cache.NextEvalTime)
        {
            return cache.CachedMult;
        }

        cache.NextEvalTime = now + 0.50f;

        var bot = enemyInfo.Owner;
        var target = enemyInfo.Person;
        if (bot == null || bot.IsDead || target == null)
        {
            cache.CachedMult = 1f;
            return 1f;
        }

        // Thermal optics ignore both darkness and foliage concealment.
        if (BotGearPerception.HasThermalOptic(bot))
        {
            cache.CachedMult = 1f;
            return 1f;
        }

        var mult = 1f;
        var targetId = target.Id;

        // Target giveaways: active flashlight/laser/flare or recent gunfire immediately reveal them.
        var targetHasLight = enemyAiData != null && (enemyAiData.UsingLight || enemyAiData.GetFlare);
        var targetJustFiredLoud = BotTargetPriorityTracker.FiredRecently(targetId, 2.5f, unsuppressedOnly: true);
        var targetJustFiredAny = targetJustFiredLoud || BotTargetPriorityTracker.FiredRecently(targetId, 1.8f, unsuppressedOnly: false);

        var outdoorLight = GetOutdoorLightLevel(bot.LookSensor);
        var targetInside = enemyAiData != null && enemyAiData.IsInside;

        // Check EFT's built-in foliage depth first before scheduling an extra Physics.Linecast.
        var foliageDepth = 0f;
        if (RealisticBotsClientPlugin.EnableFoliageVisionPenalty.Value && clampedDistance > 4.5f && clampedDistance <= 60f)
        {
            try
            {
                var concreteAi = enemyAiData.AsIl2Cpp<AIData>();
                if (concreteAi != null)
                {
                    foliageDepth = concreteAi.FoliageIntersectionPercent;
                }
            }
            catch
            {
                // Ignore if IAIData concrete cast is unavailable.
            }
        }

        // Refresh expensive Foliage linecast / indoor LightProbe at most every 1.2s per (bot, target) pair.
        // Only sample target LightProbes when the target is actually indoors so outdoor overcast/shade never blinds bots.
        var needTargetProbe = RealisticBotsClientPlugin.EnableNightAndDarknessVision.Value
            && clampedDistance > 6.0f
            && targetInside;
        var needFoliageRay = RealisticBotsClientPlugin.EnableFoliageVisionPenalty.Value
            && foliageDepth <= 0.15f
            && clampedDistance > 4.5f
            && clampedDistance <= 60f;

        if (!needFoliageRay)
        {
            cache.FoliageBlocked = false;
        }

        if ((needFoliageRay || needTargetProbe) && now >= cache.NextFoliageScanTime)
        {
            cache.NextFoliageScanTime = now + 1.20f;
            cache.FoliageBlocked = false;
            cache.TargetProbeLum = -1f;

            try
            {
                var targetPos = target.Position;
                if (needFoliageRay)
                {
                    var botEye = bot.Position + Vector3.up * 1.45f;
                    var targetChest = targetPos + Vector3.up * 1.05f;
                    cache.FoliageBlocked = Physics.Linecast(botEye, targetChest, LayersMaskController.Foliage);
                }

                if (needTargetProbe)
                {
                    cache.TargetProbeLum = SampleLightProbeLuminance(targetPos + Vector3.up * 1.15f);
                }
            }
            catch
            {
                // Keep vision tick safe.
            }
        }

        // 1. Target-side darkness (covers bot looking from a lit hallway/outdoors INTO a pitch-black room/corner).
        if (RealisticBotsClientPlugin.EnableNightAndDarknessVision.Value
            && !targetHasLight
            && !targetJustFiredLoud
            && clampedDistance > 6.0f
            && (targetInside || outdoorLight < 0.55f))
        {
            var hasActiveNvg = bot.NightVision != null && bot.NightVision.UsingNow;
            var hasFlashlight = bot.BotLight != null && bot.BotLight.IsEnable;

            if (!hasActiveNvg && !(hasFlashlight && clampedDistance <= 32f))
            {
                var targetLight = outdoorLight;

                if (targetInside)
                {
                    targetLight = Mathf.Min(targetLight, outdoorLight < 0.35f ? 0.16f : 0.65f);
                }

                if (targetInside && cache.TargetProbeLum >= 0f)
                {
                    var probeNorm = Mathf.Clamp01(cache.TargetProbeLum / 0.35f);
                    targetLight = Mathf.Lerp(targetLight, probeNorm, 0.70f);
                }

                var role = BotFleeController.GetLowerRole(bot);
                if (IsNightSpecialistRole(role))
                {
                    targetLight = Mathf.Max(targetLight, 0.58f);
                }

                if (targetLight < 0.45f)
                {
                    // Smooth penalty from dim (0.45) down to pitch black (0.08).
                    var t = Mathf.Clamp01((targetLight - 0.08f) / 0.37f);
                    var darkPenalty = Mathf.Lerp(0.18f, 1.0f, t);

                    // Beyond ~18m in deep darkness with no giveaways, crush slow "radar lock" accumulation.
                    if (targetLight < 0.22f && clampedDistance > 18f)
                    {
                        darkPenalty *= 0.35f;
                    }

                    mult *= darkPenalty;
                }
            }
        }

        // 2. Bush / foliage occlusion (EFT FoliageIntersectionPercent + Foliage layer linecast).
        if (RealisticBotsClientPlugin.EnableFoliageVisionPenalty.Value && clampedDistance > 4.5f && clampedDistance <= 60f)
        {
            var inOrBehindBush = foliageDepth > 0.15f || cache.FoliageBlocked;
            if (inOrBehindBush)
            {
                var bushScale = Mathf.Clamp(RealisticBotsClientPlugin.FoliageVisionMultiplier.Value, 0.05f, 0.85f);

                if (targetJustFiredAny)
                {
                    mult *= Mathf.Max(0.50f, bushScale);
                }
                else if (clampedDistance <= 7.5f)
                {
                    mult *= Mathf.Clamp(bushScale * 1.8f, 0.20f, 0.45f);
                }
                else
                {
                    mult *= bushScale;
                }
            }
        }

        // 3. Flashlight dazzling & NVG whiteout blinding (active visible Spot Light aimed into bot's face/NVGs).
        if (targetHasLight
            && (RealisticBotsClientPlugin.EnableFlashlightDazzle.Value
                || RealisticBotsClientPlugin.EnableNvgFlashlightBlind.Value))
        {
            var dazzleMult = BotFlashlightDazzle.EvaluateAndApply(
                bot,
                target,
                enemyAiData,
                clampedDistance,
                outdoorLight,
                targetInside);
            if (dazzleMult < 0.999f)
            {
                mult *= dazzleMult;
            }
        }

        cache.CachedMult = mult;
        return mult;
    }

    /// <summary>
    /// Returns outdoor daylight level in [0.08, 1.0] using TOD_Sky (preferred) with HourServer fallback,
    /// globally cached for 2.5 seconds to avoid per-bot IL2CPP singleton overhead.
    /// </summary>
    private static float GetOutdoorLightLevel(LookSensor lookSensor)
    {
        var now = Time.time;
        if (now < _nextOutdoorLightTime)
        {
            return _cachedOutdoorLight;
        }

        _nextOutdoorLightTime = now + 2.5f;

        try
        {
            var sky = MonoBehaviourSingleton<TOD_Sky>.Instance;
            if (sky != null)
            {
                var sunVis = Mathf.Clamp01(sky.SunVisibility);
                _cachedOutdoorLight = (sky.IsNight && sunVis < 0.05f)
                    ? 0.08f
                    : Mathf.Lerp(0.08f, 1.0f, sunVis);
                return _cachedOutdoorLight;
            }
        }
        catch
        {
            // Fall back to LookSensor.HourServer.
        }

        if (lookSensor != null)
        {
            var hour = lookSensor.HourServer;
            if (hour >= 22 || hour <= 4)
            {
                _cachedOutdoorLight = 0.08f;
                return _cachedOutdoorLight;
            }

            if (hour is 5 or 6 or 20 or 21)
            {
                _cachedOutdoorLight = 0.48f;
                return _cachedOutdoorLight;
            }
        }

        _cachedOutdoorLight = 1.0f;
        return _cachedOutdoorLight;
    }

    /// <summary>
    /// Samples Unity's baked SphericalHarmonicsL2 LightProbe at worldPos and returns L0 perceptual luminance,
    /// or -1f if no LightProbes are baked for the current scene/position.
    /// </summary>
    private static float SampleLightProbeLuminance(Vector3 worldPos)
    {
        try
        {
            var probes = LightmapSettings.lightProbes;
            if (probes == null || probes.count == 0)
            {
                return -1f;
            }

            LightProbes.GetInterpolatedProbe(worldPos, null, out var sh);
            var r = Mathf.Max(0f, sh[0, 0]);
            var g = Mathf.Max(0f, sh[1, 0]);
            var b = Mathf.Max(0f, sh[2, 0]);
            return 0.2126f * r + 0.7152f * g + 0.0722f * b;
        }
        catch
        {
            return -1f;
        }
    }
}

public sealed class BotFoliageAndDarknessEnemyPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(EnemyInfo), nameof(EnemyInfo.GetVisibilityChangeSpeedK));
    }

    [PatchPostfix]
    private static void Postfix(
        EnemyInfo __instance,
        IAIData enemyAiData,
        float clampedDistance,
        ref float __result)
    {
        if (!ModCompatibility.ShouldRunBotAi || __result <= 0.001f)
        {
            return;
        }

        if (!RealisticBotsClientPlugin.EnableNightAndDarknessVision.Value
            && !RealisticBotsClientPlugin.EnableFoliageVisionPenalty.Value
            && !RealisticBotsClientPlugin.EnableFlashlightDazzle.Value
            && !RealisticBotsClientPlugin.EnableNvgFlashlightBlind.Value)
        {
            return;
        }

        try
        {
            var mult = BotNightAndFoliageVision.ComputeEnemyVisionSpeedMultiplier(__instance, enemyAiData, clampedDistance);
            if (mult < 0.999f)
            {
                __result *= mult;
            }
        }
        catch
        {
            // Keep enemy vision updates safe under IL2CPP.
        }
    }
}
