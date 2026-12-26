using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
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
    }

    private static readonly ConditionalWeakTable<BotOwner, PerceptionCache> Caches = new();

    private static readonly EquipmentSlot[] HeadgearSlots =
    [
        EquipmentSlot.Headwear,
        EquipmentSlot.FaceCover
    ];

    public static void GetVisionModifiers(BotOwner bot, out float distMult, out float angleMult)
    {
        distMult = 1f;
        angleMult = 1f;

        if (!RealisticBotsClientPlugin.EnablePlugin.Value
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
        if (!RealisticBotsClientPlugin.EnablePlugin.Value
            || !RealisticBotsClientPlugin.EnableDynamicGearPerception.Value
            || bot == null
            || bot.IsDead)
        {
            return 1f;
        }

        var cache = GetOrRefresh(bot);
        return type == AISoundType.step ? cache.StepHearingMult : cache.GeneralHearingMult;
    }

    private static PerceptionCache GetOrRefresh(BotOwner bot)
    {
        var cache = Caches.GetOrCreateValue(bot);
        var now = Time.time;
        if (now < cache.NextScanTime)
        {
            return cache;
        }

        cache.NextScanTime = now + 3.0f;
        Compute(bot, cache);
        return cache;
    }

    private static void Compute(BotOwner bot, PerceptionCache cache)
    {
        cache.VisionDistMult = 1f;
        cache.VisionAngleMult = 1f;
        cache.StepHearingMult = 1f;
        cache.GeneralHearingMult = 1f;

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

[HarmonyPatch(typeof(LookSensor), nameof(LookSensor.CalcVisibleDistance))]
public static class BotGearVisionPatch
{
    private sealed class BaseVisionState
    {
        public float BaseVisibleAngle;
        public float LastAppliedAngleMult = 1f;
        public bool Captured;
    }

    private static readonly ConditionalWeakTable<LookSensor, BaseVisionState> BaseStates = new();
    private static readonly AccessTools.FieldRef<LookSensor, float> VisibleAngleRef = CreateVisibleAngleRef();

    private static AccessTools.FieldRef<LookSensor, float> CreateVisibleAngleRef()
    {
        try
        {
            return AccessTools.FieldRefAccess<LookSensor, float>(nameof(LookSensor.VISIBLE_ANGLE));
        }
        catch
        {
            return null;
        }
    }

    private static void Postfix(LookSensor __instance)
    {
        if (__instance == null || __instance._botOwner == null || __instance._botOwner.IsDead)
        {
            return;
        }

        var state = BaseStates.GetOrCreateValue(__instance);
        if (!state.Captured)
        {
            state.BaseVisibleAngle = __instance.VISIBLE_ANGLE;
            state.Captured = true;
        }

        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.EnableDynamicGearPerception.Value)
        {
            if (VisibleAngleRef != null && Mathf.Abs(state.LastAppliedAngleMult - 1f) > 0.001f)
            {
                VisibleAngleRef(__instance) = state.BaseVisibleAngle;
                state.LastAppliedAngleMult = 1f;
            }

            return;
        }

        BotGearPerception.GetVisionModifiers(__instance._botOwner, out var distMult, out var angleMult);

        if (distMult < 0.999f)
        {
            __instance.VisibleDist *= distMult;
            __instance.ClearVisibleDist *= distMult;
        }

        // Direct zero-alloc field write, only when angle multiplier actually changes.
        if (VisibleAngleRef != null && Mathf.Abs(angleMult - state.LastAppliedAngleMult) > 0.001f)
        {
            VisibleAngleRef(__instance) = state.BaseVisibleAngle * angleMult;
            state.LastAppliedAngleMult = angleMult;
        }
    }
}
