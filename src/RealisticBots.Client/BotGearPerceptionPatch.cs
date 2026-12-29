using System;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Dynamically scales bot vision (distance & cone angle) and hearing based on
/// actually equipped headgear: lowered face shields / narrow heavy masks (Killa,
/// Tagilla, Altyn, Rys-T), helmet deafening strength (EDeafStrength), and active
/// headsets (EquipmentSlot.Earpiece). Applies fairly to bosses, PMCs, and scavs alike.
/// </summary>
public static class BotGearPerception
{
    private sealed class PerceptionCache
    {
        public float NextScanTime;
        public float VisionDistMult = 1f;
        public float VisionAngleMult = 1f;
        public float StepHearingMult = 1f;
        public float GeneralHearingMult = 1f;
        public bool HasThermalOptic;
    }

    private static readonly BotIdStateStore<PerceptionCache> Caches = new();

    private static readonly EquipmentSlot[] HeadgearSlots =
    [
        EquipmentSlot.Headwear,
        EquipmentSlot.FaceCover
    ];

    public static void GetVisionModifiers(BotOwner bot, out float distMult, out float angleMult)
    {
        distMult = 1f;
        angleMult = 1f;

        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableDynamicGearPerception.Value
            || bot == null
            || bot.IsDead)
        {
            return;
        }

        var cache = GetOrRefresh(bot);
        distMult = cache.VisionDistMult;
        angleMult = cache.VisionAngleMult;
    }

    public static float GetHearingModifier(BotOwner bot, AISoundType type)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableDynamicGearPerception.Value
            || bot == null
            || bot.IsDead)
        {
            return 1f;
        }

        var cache = GetOrRefresh(bot);
        return type == AISoundType.step ? cache.StepHearingMult : cache.GeneralHearingMult;
    }

    public static bool HasThermalOptic(BotOwner bot)
    {
        if (!ModCompatibility.ShouldRunBotAi || bot == null || bot.IsDead)
        {
            return false;
        }

        return GetOrRefresh(bot).HasThermalOptic;
    }

    public static void Invalidate(BotOwner bot)
    {
        if (bot != null && Caches.TryGet(bot, out var cache))
        {
            cache.NextScanTime = 0f;
        }
    }

    private static PerceptionCache GetOrRefresh(BotOwner bot)
    {
        var cache = Caches.GetOrCreate(bot);
        var now = Time.time;
        if (now < cache.NextScanTime)
        {
            return cache;
        }

        cache.NextScanTime = now + 12.0f;
        Compute(bot, cache);
        return cache;
    }

    private static void Compute(BotOwner bot, PerceptionCache cache)
    {
        cache.VisionDistMult = 1f;
        cache.VisionAngleMult = 1f;
        cache.StepHearingMult = 1f;
        cache.GeneralHearingMult = 1f;
        cache.HasThermalOptic = false;

        try
        {
            var equipment = bot.GetPlayer?.InventoryController?.Inventory?.Equipment;
            if (equipment == null)
            {
                return;
            }

            var worstMask = FaceShieldComponent.EMask.NoMask;
            byte maxHits = 0;
            var worstDeaf = EDeafStrength.None;

            for (var i = 0; i < HeadgearSlots.Length; i++)
            {
                var rootItem = equipment.GetSlot(HeadgearSlots[i])?.ContainedItem;
                if (rootItem == null)
                {
                    continue;
                }

                foreach (var subItem in rootItem.GetAllItems())
                {
                    if (subItem.TryGetItemComponent<FaceShieldComponent>(out var fs) && fs != null)
                    {
                        var isDown = fs.Togglable == null || fs.Togglable.On;
                        if (isDown && fs.Mask != FaceShieldComponent.EMask.NoMask)
                        {
                            // Narrow (1) is stricter than Wide (2).
                            if (worstMask == FaceShieldComponent.EMask.NoMask
                                || fs.Mask == FaceShieldComponent.EMask.Narrow)
                            {
                                worstMask = fs.Mask;
                            }

                            if (fs.Hits > maxHits)
                            {
                                maxHits = fs.Hits;
                            }
                        }
                    }

                    if (subItem.TryGetItemComponent<ArmorComponent>(out var armor) && armor != null)
                    {
                        if (armor.Deaf > worstDeaf)
                        {
                            worstDeaf = armor.Deaf;
                        }
                    }

                    if (!cache.HasThermalOptic
                        && subItem.TryGetItemComponent<ThermalVisionComponent>(out var headThermal)
                        && headThermal != null
                        && (headThermal.Togglable == null || headThermal.Togglable.On))
                    {
                        cache.HasThermalOptic = true;
                    }
                }
            }

            // Also detect thermal optics mounted on the bot's currently held weapon (FLIR, REAP-IR, Echo1, Zeus, etc.).
            var curWeapon = bot.WeaponManager?.CurrentWeapon.AsIl2Cpp<Weapon>();
            if (!cache.HasThermalOptic && curWeapon != null)
            {
                foreach (var mod in curWeapon.GetAllItems())
                {
                    if (mod.TryGetItemComponent<ThermalVisionComponent>(out _))
                    {
                        cache.HasThermalOptic = true;
                        break;
                    }
                }
            }

            // Vision penalties from lowered face shields / welding masks / heavy slits.
            if (worstMask == FaceShieldComponent.EMask.Narrow)
            {
                cache.VisionDistMult = 0.72f;
                cache.VisionAngleMult = 0.68f;
            }
            else if (worstMask == FaceShieldComponent.EMask.Wide)
            {
                cache.VisionDistMult = 0.88f;
                cache.VisionAngleMult = 0.86f;
            }

            // Cracked visor penalty when the bot's face shield has taken hits.
            if (worstMask != FaceShieldComponent.EMask.NoMask && maxHits >= 2)
            {
                cache.VisionDistMult *= 0.85f;
                cache.VisionAngleMult *= 0.90f;
            }

            // Hearing modifiers: deafening helmet vs active headset (Earpiece).
            var hasHeadset = equipment.GetSlot(EquipmentSlot.Earpiece)?.ContainedItem != null;
            if (worstDeaf == EDeafStrength.High)
            {
                cache.StepHearingMult = 0.58f;
                cache.GeneralHearingMult = 0.72f;
            }
            else if (worstDeaf == EDeafStrength.Low)
            {
                cache.StepHearingMult = hasHeadset ? 0.98f : 0.82f;
                cache.GeneralHearingMult = hasHeadset ? 1.0f : 0.90f;
            }
            else if (hasHeadset)
            {
                cache.StepHearingMult = 1.18f;
                cache.GeneralHearingMult = 1.05f;
            }
        }
        catch
        {
            // Keep default 1f multipliers on any inventory quirk.
        }
    }
}

public sealed class BotGearVisionPatch : ModulePatch
{
    private sealed class BaseVisionState
    {
        public float BaseVisibleAngle;
        public float LastAppliedAngleMult = 1f;
        public float NextModRefreshTime;
        public float CachedDistMult = 1f;
        public float CachedAngleMult = 1f;
        public float CachedMaxCap = float.PositiveInfinity;
        public bool Captured;
    }

    private static readonly BotIdStateStore<BaseVisionState> BaseStates = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(LookSensor), nameof(LookSensor.CalcVisibleDistance));
    }

    [PatchPostfix]
    private static void Postfix(LookSensor __instance)
    {
        if (__instance == null)
        {
            return;
        }

        try
        {
            var bot = __instance._botOwner;
            if (bot == null || bot.IsDead)
            {
                return;
            }

            var state = BaseStates.GetOrCreate(bot);
            if (!state.Captured)
            {
                state.BaseVisibleAngle = __instance.VISIBLE_ANGLE;
                state.Captured = true;
            }

            if (!ModCompatibility.ShouldRunBotAi
                || (!RealisticBotsClientPlugin.EnableDynamicGearPerception.Value
                    && !RealisticBotsClientPlugin.EnableNightAndDarknessVision.Value))
            {
                if (Mathf.Abs(state.LastAppliedAngleMult - 1f) > 0.001f)
                {
                    __instance.VISIBLE_ANGLE = state.BaseVisibleAngle;
                    state.LastAppliedAngleMult = 1f;
                }

                return;
            }

            var now = Time.time;
            if (now >= state.NextModRefreshTime)
            {
                state.NextModRefreshTime = now + 1.0f;

                BotGearPerception.GetVisionModifiers(bot, out var gearDistMult, out var gearAngleMult);
                BotNightAndFoliageVision.GetDarknessVisionModifiers(
                    __instance,
                    bot,
                    out var darkDistMult,
                    out var darkAngleMult,
                    out var darkMaxCap);

                state.CachedDistMult = gearDistMult * darkDistMult;
                state.CachedAngleMult = Mathf.Max(0.55f, gearAngleMult * darkAngleMult);
                state.CachedMaxCap = darkMaxCap;
            }

            if (state.CachedDistMult < 0.999f)
            {
                // Keep a 14m floor in deep darkness/heavy visors and 22m floor in dim/overcast conditions,
                // but NEVER boost vision above vanilla EFT's current distance (e.g. smoke/flashbang/fog).
                var minFloor = state.CachedDistMult < 0.55f ? 14f : 22f;
                var origDist = __instance.VisibleDist;
                var origClear = __instance.ClearVisibleDist;
                __instance.VisibleDist = Mathf.Min(origDist, Mathf.Max(minFloor, origDist * state.CachedDistMult));
                __instance.ClearVisibleDist = Mathf.Min(origClear, Mathf.Max(minFloor, origClear * state.CachedDistMult));
            }

            if (!float.IsPositiveInfinity(state.CachedMaxCap))
            {
                __instance.VisibleDist = Mathf.Min(__instance.VisibleDist, state.CachedMaxCap);
                __instance.ClearVisibleDist = Mathf.Min(__instance.ClearVisibleDist, state.CachedMaxCap);
            }

            // Direct IL2CPP property write (all game fields are public properties in interop).
            if (Mathf.Abs(state.CachedAngleMult - state.LastAppliedAngleMult) > 0.001f)
            {
                __instance.VISIBLE_ANGLE = state.BaseVisibleAngle * state.CachedAngleMult;
                state.LastAppliedAngleMult = state.CachedAngleMult;
            }
        }
        catch
        {
            // Keep LookSensor.CalcVisibleDistance resilient.
        }
    }
}

/// <summary>
/// Guards LookSensor.UpdateLook against destroyed/disposed bot transforms in EFT 1.3.5.1 / SPT 5.0,
/// throttling transform validity checks on alive bots to 0.20s to avoid per-frame native Unity overhead.
/// Only permanently unregisters a sensor when the bot is dead/disposed or its native transforms are destroyed;
/// transient PreActive/NonActive ticks simply skip the frame so spawning bots are never permanently blinded.
/// </summary>
public sealed class LookSensorSafetyPatch : ModulePatch
{
    private sealed class SensorCheckState
    {
        public float NextTransformCheckTime;
    }

    private static readonly BotPtrStateStore<SensorCheckState> CheckStates = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(LookSensor), nameof(LookSensor.UpdateLook));
    }

    [PatchPrefix]
    private static bool Prefix(LookSensor __instance)
    {
        if (__instance == null)
        {
            return false;
        }

        var bot = __instance._botOwner;
        if (bot == null || bot.IsDead || bot.BotState == EBotState.Disposed)
        {
            UnregisterSensor(__instance);
            return false;
        }

        // Transient spawn/standby states: skip this tick WITHOUT unregistering LookSensor!
        if (bot.BotState != EBotState.Active)
        {
            return false;
        }

        if (__instance._ownerTransform == null || __instance._weaponRootTransform == null)
        {
            return false;
        }

        var state = CheckStates.GetOrCreate(__instance.Pointer);
        var now = Time.time;
        if (now < state.NextTransformCheckTime)
        {
            return true;
        }

        state.NextTransformCheckTime = now + 0.20f;
        if (IsTransformDestroyed(__instance._ownerTransform)
            || IsTransformDestroyed(__instance._weaponRootTransform))
        {
            UnregisterSensor(__instance);
            return false;
        }

        return true;
    }

    private static void UnregisterSensor(LookSensor sensor)
    {
        try
        {
            var task = sensor.TryCast<IAITaskUpdatable>();
            if (task != null)
            {
                sensor._taskManager?.UnregisterRegularTask(task);
            }
        }
        catch
        {
            // Keep AI update loop clean.
        }
    }

    private static bool IsTransformDestroyed(BifacialTransform bt)
    {
        if (bt == null)
        {
            return true;
        }

        return !bt.UseImitation && bt.Original == null;
    }
}
