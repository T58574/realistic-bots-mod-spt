using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.Interactive;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SPTushonka.Reflection.Il2Cpp;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

public struct BotMedicalStatus
{
    public float HpRatio;
    public bool HasBlackedLeg;
    public bool HasPainkiller;
    public bool HasHeavyBleed;
    public bool HasLightBleed;
    public bool HasFracture;
    public bool NeedsPainkiller => HasBlackedLeg && !HasPainkiller;
    public bool IsCriticallyCrippled => HpRatio < 0.25f || HasHeavyBleed;
    public bool NeedsMedicalAttention => HpRatio < 0.48f || HasHeavyBleed || HasLightBleed || NeedsPainkiller || HasFracture;
}

public sealed class MedScavengeTarget
{
    public string Id;
    public Vector3 NavPos;
    public LootItem SourceLoot;
    public Item MedItem;
    public bool IsPainkiller;
}

/// <summary>
/// Evaluates bot crippled/bleeding/blacked-leg state, applies painkillers or FirstAid,
/// and scavenges nearby corpses or loose ground meds via proper simulated network transactions.
/// </summary>
public static class BotMedSurvivalHelper
{
    private sealed class MedCache
    {
        public float ExpiresAt;
        public BotMedicalStatus Status;
    }

    private static readonly BotIdStateStore<MedCache> MedCaches = new();

    private static readonly EquipmentSlot[] StorageSlots =
    [
        EquipmentSlot.Pockets,
        EquipmentSlot.TacticalVest,
        EquipmentSlot.Backpack
    ];

    private static readonly EBodyPart[] AllBodyParts =
    [
        EBodyPart.Chest,
        EBodyPart.Head,
        EBodyPart.Stomach,
        EBodyPart.LeftArm,
        EBodyPart.RightArm,
        EBodyPart.LeftLeg,
        EBodyPart.RightLeg
    ];

    public static void InvalidateMedicalCache(BotOwner bot)
    {
        if (bot != null && MedCaches.TryGet(bot, out var cache))
        {
            cache.ExpiresAt = 0f;
        }
    }

    public static BotMedicalStatus EvaluateMedicalState(BotOwner bot)
    {
        var status = new BotMedicalStatus { HpRatio = 1f };
        var hc = bot?.HealthController;
        if (hc == null)
        {
            return status;
        }

        var now = Time.time;
        var cache = MedCaches.GetOrCreate(bot);
        if (now < cache.ExpiresAt)
        {
            return cache.Status;
        }

        try
        {
            var common = hc.GetBodyPartHealth(EBodyPart.Common, false);
            if (common.Maximum > 0f)
            {
                status.HpRatio = common.Current / common.Maximum;
            }

            status.HasBlackedLeg = hc.IsBodyPartDestroyed(EBodyPart.LeftLeg) || hc.IsBodyPartDestroyed(EBodyPart.RightLeg);

            var effects = hc.GetAllActiveEffects(EBodyPart.Common);
            if (effects != null)
            {
                foreach (var eff in effects)
                {
                    if (eff == null)
                    {
                        continue;
                    }

                    var name = GetIl2CppEffectClassName(eff);
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    if (name.IndexOf("PainKiller", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        status.HasPainkiller = true;
                    }
                    else if (name.IndexOf("HeavyBleeding", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        status.HasHeavyBleed = true;
                    }
                    else if (name.IndexOf("LightBleeding", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        status.HasLightBleed = true;
                    }
                    else if (name.IndexOf("Fracture", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        status.HasFracture = true;
                    }
                }
            }
        }
        catch
        {
            // Keep default status on any health controller quirk.
        }

        cache.Status = status;
        cache.ExpiresAt = now + 0.6f;
        return status;
    }

    private static string GetIl2CppEffectClassName(object eff)
    {
        if (eff is Il2CppObjectBase obj && obj.Pointer != IntPtr.Zero)
        {
            var klass = IL2CPP.il2cpp_object_get_class(obj.Pointer);
            if (klass != IntPtr.Zero)
            {
                var namePtr = IL2CPP.il2cpp_class_get_name(klass);
                if (namePtr != IntPtr.Zero)
                {
                    return Marshal.PtrToStringAnsi(namePtr) ?? string.Empty;
                }
            }
        }

        return eff.GetType().Name;
    }

    private static bool IsHpMedkit(Meds m)
    {
        if (m == null)
        {
            return false;
        }

        // Multi-use bandages/tourniquets/splints (CALOK-B 3/3, Army Bandage 2/2, ALU Splint 5/5)
        // also carry MedKitComponent with MaxHpResource = 2..5; real HP medkits are MedKit subclass (>= 50 HP).
        return m.AsIl2Cpp<MedKit>() != null
            || (m.MedKitComponent != null && m.MedKitComponent.MaxHpResource >= 50f);
    }

    public static bool HasUsablePainkiller(BotOwner bot, out Meds painkiller)
    {
        painkiller = null;
        var equipment = bot?.GetPlayer?.InventoryController?.Inventory?.Equipment;
        var hc = bot?.HealthController;
        if (equipment == null || hc == null)
        {
            return false;
        }

        for (var i = 0; i < StorageSlots.Length; i++)
        {
            var container = equipment.GetSlot(StorageSlots[i])?.ContainedItem;
            if (container == null)
            {
                continue;
            }

            foreach (var item in container.GetAllItems())
            {
                var med = item.AsIl2Cpp<Meds>();
                if (med != null && IsPainkillerItem(med) && hc.CanApplyItem(med, EBodyPart.Head))
                {
                    painkiller = med;
                    return true;
                }
            }
        }

        return false;
    }

    public static bool HasUsableHealOrBleedMed(BotOwner bot, BotMedicalStatus med)
    {
        if (bot == null)
        {
            return false;
        }

        var equipment = bot.GetPlayer?.InventoryController?.Inventory?.Equipment;
        if (equipment == null)
        {
            return false;
        }

        var hasDedicatedHeavyCure = false;
        var hasDedicatedLightCure = false;
        var hasDedicatedSplint = false;
        var hasMedkitHeavyCure = false;
        var hasMedkitLightCure = false;
        var hasHpMed = false;

        for (var i = 0; i < StorageSlots.Length; i++)
        {
            var container = equipment.GetSlot(StorageSlots[i])?.ContainedItem;
            if (container == null)
            {
                continue;
            }

            foreach (var item in container.GetAllItems())
            {
                var m = item.AsIl2Cpp<Meds>();
                if (m == null)
                {
                    continue;
                }

                var isMedkit = IsHpMedkit(m);
                var hpRes = m.MedKitComponent != null ? m.MedKitComponent.HpResource : 1f;
                if (m.MedKitComponent != null && hpRes < 1f)
                {
                    continue;
                }

                var effects = m.HealthEffectsComponent?.DamageEffects;

                if (effects != null)
                {
                    if (effects.ContainsKey(EDamageEffectType.HeavyBleeding))
                    {
                        if (!isMedkit)
                        {
                            hasDedicatedHeavyCure = true;
                        }
                        else if (hpRes >= 140f)
                        {
                            hasMedkitHeavyCure = true;
                        }
                    }

                    if (effects.ContainsKey(EDamageEffectType.LightBleeding))
                    {
                        if (!isMedkit)
                        {
                            hasDedicatedLightCure = true;
                        }
                        else if (hpRes >= 30f)
                        {
                            hasMedkitLightCure = true;
                        }
                    }

                    if (!isMedkit && effects.ContainsKey(EDamageEffectType.Fracture))
                    {
                        hasDedicatedSplint = true;
                    }
                }

                if (isMedkit && hpRes >= 25f)
                {
                    hasHpMed = true;
                }
            }
        }

        // Dedicated hemostatic/bandage/splint work directly via HealthController.ApplyItem even if BotFirstAid ignores them.
        if (med.HasHeavyBleed && (hasDedicatedHeavyCure || hasMedkitHeavyCure))
        {
            return true;
        }

        if (med.HasLightBleed && (hasDedicatedLightCure || hasMedkitLightCure))
        {
            return true;
        }

        if (med.HasFracture && hasDedicatedSplint)
        {
            return true;
        }

        if (med.HpRatio < 0.48f && hasHpMed)
        {
            var firstAid = bot.Medecine?.FirstAid;
            return firstAid != null && firstAid.CanUseByTime();
        }

        return false;
    }

    /// <summary>
    /// Applies a dedicated non-MedKit hemostatic (CALOK-B, CAT, Esmarch) for heavy bleeding or
    /// bandage (Army/Aseptic Bandage) for light bleeding directly via HealthController.ApplyItem,
    /// because vanilla BotFirstAid ignores standalone bandages/tourniquets and burns 175 HP of AFAK/IFAK instead.
    /// </summary>
    public static bool TryUseDedicatedBleedCure(BotOwner bot, bool heavyBleed)
    {
        var targetEffect = heavyBleed ? EDamageEffectType.HeavyBleeding : EDamageEffectType.LightBleeding;
        return TryUseDedicatedTreatment(bot, targetEffect, heavyBleed ? "hemostatic" : "bandage");
    }

    public static bool TryUseDedicatedSplint(BotOwner bot)
    {
        return TryUseDedicatedTreatment(bot, EDamageEffectType.Fracture, "splint");
    }

    private static bool TryUseDedicatedTreatment(BotOwner bot, EDamageEffectType effectType, string label)
    {
        var equipment = bot?.GetPlayer?.InventoryController?.Inventory?.Equipment;
        var hc = bot?.HealthController;
        if (equipment == null || hc == null)
        {
            return false;
        }

        try
        {
            for (var i = 0; i < StorageSlots.Length; i++)
            {
                var container = equipment.GetSlot(StorageSlots[i])?.ContainedItem;
                if (container == null)
                {
                    continue;
                }

                foreach (var item in container.GetAllItems())
                {
                    var med = item.AsIl2Cpp<Meds>();
                    if (med == null || IsHpMedkit(med))
                    {
                        continue;
                    }

                    if (med.MedKitComponent != null && med.MedKitComponent.HpResource < 1f)
                    {
                        continue;
                    }

                    var effects = med.HealthEffectsComponent?.DamageEffects;
                    if (effects == null || !effects.ContainsKey(effectType))
                    {
                        continue;
                    }

                    for (var p = 0; p < AllBodyParts.Length; p++)
                    {
                        var part = AllBodyParts[p];
                        if (hc.CanApplyItem(med, part) && hc.ApplyItem(med, part, null))
                        {
                            InvalidateMedicalCache(bot);
                            if (RealisticBotsClientPlugin.DebugLogging.Value)
                            {
                                var role = BotFleeController.GetLowerRole(bot);
                                RealisticBotsClientPlugin.Log.LogInfo(
                                    $"Bot '{role}' used {label} '{med.ShortName.Localized()}' on {part}.");
                            }

                            return true;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"TryUseDedicatedTreatment({label}) failed: {ex.Message}");
            }
        }

        return false;
    }

    public static bool TryUsePainkiller(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        try
        {
            var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";

            // Try bot stimulator first if available.
            var stims = bot.Medecine?.Stimulators;
            if (stims != null && stims.CanUseNow())
            {
                stims.TryApply(true, null, null);
                InvalidateMedicalCache(bot);
                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogInfo($"Bot '{role}' used stimulator for crippled leg / trauma.");
                }

                return true;
            }

            if (HasUsablePainkiller(bot, out var pk) && bot.HealthController != null)
            {
                if (bot.HealthController.ApplyItem(pk, EBodyPart.Head, null))
                {
                    InvalidateMedicalCache(bot);
                    if (RealisticBotsClientPlugin.DebugLogging.Value)
                    {
                        RealisticBotsClientPlugin.Log.LogInfo($"Bot '{role}' took painkiller '{pk.ShortName.Localized()}' for blacked leg.");
                    }

                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"TryUsePainkiller failed: {ex.Message}");
            }
        }

        return false;
    }

    public static bool TryFindCorpseOrLooseMeds(
        BotOwner bot,
        Vector3 threatPos,
        float maxRadius,
        bool needPainkiller,
        bool needHeal,
        HashSet<string> failedIds,
        out MedScavengeTarget bestTarget)
    {
        bestTarget = null;
        if (bot == null || bot.IsDead || (!needPainkiller && !needHeal))
        {
            return false;
        }

        var corpses = BotLootIndex.GetCorpses();
        var looseMeds = BotLootIndex.GetLooseMeds();
        if (corpses.Count == 0 && looseMeds.Count == 0)
        {
            return false;
        }

        var botPos = bot.Position;
        var maxDistSq = maxRadius * maxRadius;
        var bestScore = float.NegativeInfinity;

        EvaluateMedCandidates(corpses, botPos, threatPos, maxDistSq, needPainkiller, needHeal, failedIds, ref bestScore, ref bestTarget);
        EvaluateMedCandidates(looseMeds, botPos, threatPos, maxDistSq, needPainkiller, needHeal, failedIds, ref bestScore, ref bestTarget);

        return bestTarget != null;
    }

    private static void EvaluateMedCandidates(
        IReadOnlyList<BotLootIndex.Entry> entries,
        Vector3 botPos,
        Vector3 threatPos,
        float maxDistSq,
        bool needPainkiller,
        bool needHeal,
        HashSet<string> failedIds,
        ref float bestScore,
        ref MedScavengeTarget bestTarget)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (failedIds != null && failedIds.Contains(entry.Id))
            {
                continue;
            }

            var pos = entry.Position;
            var dSq = (pos - botPos).sqrMagnitude;
            if (dSq > maxDistSq)
            {
                continue;
            }

            // Skip items that cannot possibly beat our current bestScore before inspecting corpse/NavMesh.
            var dist = Mathf.Sqrt(dSq);
            if (-dist + 20f <= bestScore)
            {
                continue;
            }

            // Avoid running straight into the threat's feet.
            var threatDistSq = (pos - threatPos).sqrMagnitude;
            if (threatDistSq < 36f && dSq > threatDistSq)
            {
                continue;
            }

            var loot = entry.Loot;
            if (loot == null || loot.gameObject == null || !loot.gameObject.activeInHierarchy)
            {
                continue;
            }

            Meds foundMed = null;
            var isPk = false;

            if (entry.Corpse != null)
            {
                foundMed = FindMedOnCorpse(entry.Corpse, needPainkiller, needHeal, out isPk);
            }
            else
            {
                var looseMed = loot.Item.AsIl2Cpp<Meds>();
                if (looseMed != null)
                {
                    if (needPainkiller && IsPainkillerItem(looseMed))
                    {
                        foundMed = looseMed;
                        isPk = true;
                    }
                    else if (needHeal && IsHealOrBleedItem(looseMed))
                    {
                        foundMed = looseMed;
                        isPk = false;
                    }
                }
            }

            if (foundMed == null)
            {
                continue;
            }

            var score = -dist + (isPk && needPainkiller ? 12f : 0f);
            if (threatDistSq > 100f)
            {
                score += 8f;
            }

            if (score <= bestScore)
            {
                continue;
            }

            if (!NavMesh.SamplePosition(pos, out var navHit, 4.5f, NavMesh.AllAreas))
            {
                continue;
            }

            bestScore = score;
            bestTarget = new MedScavengeTarget
            {
                Id = entry.Id,
                NavPos = navHit.position,
                SourceLoot = loot,
                MedItem = foundMed,
                IsPainkiller = isPk
            };
        }
    }

    private static Meds FindMedOnCorpse(Corpse corpse, bool needPainkiller, bool needHeal, out bool isPainkiller)
    {
        isPainkiller = false;
        var equipment = corpse?.ItemOwner?.RootItem.AsIl2Cpp<InventoryEquipment>();
        if (equipment == null)
        {
            return null;
        }

        Meds fallbackHeal = null;
        for (var i = 0; i < StorageSlots.Length; i++)
        {
            var container = equipment.GetSlot(StorageSlots[i])?.ContainedItem;
            if (container == null)
            {
                continue;
            }

            foreach (var item in container.GetAllItems())
            {
                var med = item.AsIl2Cpp<Meds>();
                if (med == null)
                {
                    continue;
                }

                if (needPainkiller && IsPainkillerItem(med))
                {
                    isPainkiller = true;
                    return med;
                }

                if (needHeal && fallbackHeal == null && IsHealOrBleedItem(med))
                {
                    fallbackHeal = med;
                }
            }
        }

        return fallbackHeal;
    }

    public static bool IsTargetStillValid(MedScavengeTarget target)
    {
        if (target == null
            || target.SourceLoot == null
            || target.SourceLoot.gameObject == null
            || !target.SourceLoot.gameObject.activeInHierarchy
            || target.MedItem == null
            || target.MedItem.CurrentAddress == null)
        {
            return false;
        }

        // Verify the med still belongs to the original corpse/loose loot so bots never steal items
        // already looted into the player's or another bot's inventory.
        var expectedOwner = target.SourceLoot.ItemOwner;
        var currentOwner = target.MedItem.Owner;
        if (expectedOwner != null && currentOwner != null && expectedOwner.Pointer != currentOwner.Pointer)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Moves the medkit/painkiller into the bot's pockets/rig/backpack using simulate: true +
    /// TryRunNetworkTransaction so corpses never blink, then refreshes BotMedecine.
    /// </summary>
    public static bool TryPickupMedsAsync(BotOwner bot, MedScavengeTarget target, Action<bool> onComplete)
    {
        if (bot == null || bot.IsDead || !IsTargetStillValid(target))
        {
            onComplete?.Invoke(false);
            return false;
        }

        var invController = bot.GetPlayer?.InventoryController;
        var equipment = invController?.Inventory?.Equipment;
        if (invController == null || equipment == null)
        {
            onComplete?.Invoke(false);
            return false;
        }

        var containers = new List<CompoundItem>(3);
        for (var i = 0; i < StorageSlots.Length; i++)
        {
            var c = equipment.GetSlot(StorageSlots[i])?.ContainedItem.AsIl2Cpp<CompoundItem>();
            if (c != null)
            {
                containers.Add(c);
            }
        }

        if (containers.Count == 0)
        {
            onComplete?.Invoke(false);
            return false;
        }

        try
        {
            // ALWAYS simulate: true before TryRunNetworkTransaction!
            var il2CppContainers = containers.ToIl2CppList().Cast<Il2CppSystem.Collections.Generic.IEnumerable<CompoundItem>>();
            var op = ItemManipulator.QuickFindAppropriatePlace(
                target.MedItem,
                invController,
                il2CppContainers,
                ItemManipulator.EMoveItemOrder.PickUp,
                true);

            if (op.Failed)
            {
                onComplete?.Invoke(false);
                return false;
            }

            invController.TryRunNetworkTransaction(op, result =>
            {
                var ok = result != null && result.Succeed;
                if (ok && bot != null && !bot.IsDead)
                {
                    try
                    {
                        bot.Medecine?.RefreshCurMeds();
                        bot.Medecine?.FirstAid?.RefreshMeds();
                        bot.Medecine?.Stimulators?.Refresh();

                        if (RealisticBotsClientPlugin.DebugLogging.Value)
                        {
                            var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                            RealisticBotsClientPlugin.Log.LogInfo(
                                $"Bot '{role}' scavenged med '{target.MedItem.ShortName.Localized()}' (painkiller={target.IsPainkiller}).");
                        }
                    }
                    catch
                    {
                        // Ignore refresh error.
                    }
                }

                onComplete?.Invoke(ok);
            });

            return true;
        }
        catch
        {
            onComplete?.Invoke(false);
            return false;
        }
    }

    private static bool IsPainkillerItem(Meds med)
    {
        var effects = med?.HealthEffectsComponent?.DamageEffects;
        if (effects == null)
        {
            return false;
        }

        return effects.ContainsKey(EDamageEffectType.Pain);
    }

    private static bool IsHealOrBleedItem(Meds med)
    {
        if (med == null)
        {
            return false;
        }

        if (IsHpMedkit(med) && med.MedKitComponent != null && med.MedKitComponent.HpResource > 15f)
        {
            return true;
        }

        if (med.MedKitComponent != null && med.MedKitComponent.HpResource < 1f)
        {
            return false;
        }

        var effects = med.HealthEffectsComponent?.DamageEffects;
        if (effects != null
            && (effects.ContainsKey(EDamageEffectType.HeavyBleeding) || effects.ContainsKey(EDamageEffectType.LightBleeding)))
        {
            return true;
        }

        return false;
    }
}
