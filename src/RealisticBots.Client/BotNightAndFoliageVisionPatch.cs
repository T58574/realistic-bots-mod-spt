using System;
using System.Runtime.CompilerServices;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticBots.Client;

/// <summary>
/// Realistic night/indoor darkness, bush/foliage vision penalties, and flashlight dazzling/NVG blinding:
/// 1) Darkness (outdoor night via TOD_Sky/HourServer + indoor dark zones via BotLight._isInDarkPlace,
///    AIData.IsInside, and indoor-only LightProbes.GetInterpolatedProbe) reduces vision distance and
///    spotting speed for naked-eye bots while preserving NVG, thermal optics, flashlights, and giveaways.
/// 2) Bushes &amp; foliage heavily attenuate spotting speed through dense bushes beyond CQB.
/// 3) Flashlight dazzling and NVG whiteout blinding via BotFlashlightDazzle.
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

    private static readonly ConditionalWeakTable<EnemyInfo, EnemyVisionCache> EnemyVisionCaches = new();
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
            lightLevel = Mathf.Min(lightLevel, 0.22f);
        }
        else if (isInside)
        {
            lightLevel = Mathf.Min(lightLevel, outdoorLight < 0.35f ? 0.18f : 0.70f);
        }

        // Only sample LightProbes indoors or in EFT dark-zone triggers so baked outdoor shade never blinds bots.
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
        var cache = EnemyVisionCaches.GetOrCreateValue(enemyInfo);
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

        if (BotGearPerception.HasThermalOptic(bot))
        {
            cache.CachedMult = 1f;
            return 1f;
        }

        var mult = 1f;
        var targetId = target.Id;

        var targetHasLight = enemyAiData != null && (enemyAiData.UsingLight || enemyAiData.GetFlare);
        var targetJustFiredLoud = BotTargetPriorityTracker.FiredRecently(targetId, 2.5f, unsuppressedOnly: true);
        var targetJustFiredAny = targetJustFiredLoud || BotTargetPriorityTracker.FiredRecently(targetId, 1.8f, unsuppressedOnly: false);

        var outdoorLight = GetOutdoorLightLevel(bot.LookSensor);
        var targetInside = enemyAiData != null && enemyAiData.IsInside;

        var foliageDepth = 0f;
        if (RealisticBotsClientPlugin.EnableFoliageVisionPenalty.Value && clampedDistance > 4.5f && clampedDistance <= 65f)
        {
            if (enemyAiData is AIData concreteAi)
            {
                foliageDepth = concreteAi.FoliageIntersectionPercent;
            }
        }

        var needTargetProbe = RealisticBotsClientPlugin.EnableNightAndDarknessVision.Value
            && clampedDistance > 6.0f
            && targetInside;
        var needFoliageRay = RealisticBotsClientPlugin.EnableFoliageVisionPenalty.Value
            && foliageDepth <= 0.15f
            && clampedDistance > 4.5f
            && clampedDistance <= 60f;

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

        // 1. Target-side darkness.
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
                    var t = Mathf.Clamp01((targetLight - 0.08f) / 0.37f);
                    var darkPenalty = Mathf.Lerp(0.18f, 1.0f, t);

                    if (targetLight < 0.22f && clampedDistance > 18f)
                    {
                        darkPenalty *= 0.35f;
                    }

                    mult *= darkPenalty;
                }
            }
        }

        // 2. Bush / foliage occlusion.
        if (RealisticBotsClientPlugin.EnableFoliageVisionPenalty.Value && clampedDistance > 4.5f && clampedDistance <= 65f)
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

        // 3. Flashlight dazzling & NVG whiteout blinding.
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

    private static float SampleLightProbeLuminance(Vector3 worldPos)
    {
        try
        {
            LightProbes.GetInterpolatedProbe(worldPos, null, out var sh);
            var r = Mathf.Max(0f, sh[0, 0]);
            var g = Mathf.Max(0f, sh[1, 0]);
            var b = Mathf.Max(0f, sh[2, 0]);
            var lum = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            return lum > 0.0005f ? lum : -1f;
        }
        catch
        {
            return -1f;
        }
    }
}

[HarmonyPatch(typeof(EnemyInfo), nameof(EnemyInfo.GetVisibilityChangeSpeedK))]
public static class BotFoliageAndDarknessEnemyPatch
{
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

        var mult = BotNightAndFoliageVision.ComputeEnemyVisionSpeedMultiplier(__instance, enemyAiData, clampedDistance);
        if (mult < 0.999f)
        {
            __result *= mult;
        }
    }
}
