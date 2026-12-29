using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Il2Cpp;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

public enum ScavengeKind
{
    None,
    CorpseWeapon,
    LooseWeapon,
    CorpseAmmo,
    LooseAmmo,
    CorpseArmorUpgrade
}

public sealed class ScavengeTarget
{
    public string Id;
    public ScavengeKind Kind;
    public Vector3 NavPos;
    public Corpse Corpse;
    public LootItem LooseLoot;
    public Weapon TargetWeapon;
    public Item TargetAmmoOrMag;
    public Item TargetArmor;
    public EquipmentSlot ArmorSlot;
}

/// <summary>
/// Pure, recursion-free caliber/slot-compatible ammo detection, smart weapon rotation
/// (stash dry PMC gun in backpack if space permits, else throw dry gun & empty mags),
/// ruined-armor upgrades, tactical mag repacking, and proper simulated network transactions
/// (simulate: true + TryRunNetworkTransaction callback -> zero blinking corpse slots).
/// </summary>
public static class BotWeaponScavenger
{
    private static readonly EquipmentSlot[] WeaponSlots =
    [
        EquipmentSlot.FirstPrimaryWeapon,
        EquipmentSlot.SecondPrimaryWeapon,
        EquipmentSlot.Holster
    ];

    private static readonly EquipmentSlot[] StorageSlots =
    [
        EquipmentSlot.TacticalVest,
        EquipmentSlot.Pockets,
        EquipmentSlot.Backpack
    ];

    private static readonly EquipmentSlot[] RigAndPocketSlots =
    [
        EquipmentSlot.TacticalVest,
        EquipmentSlot.Pockets
    ];

    public static bool HasCompatibleAmmo(BotOwner bot)
    {
        return TryFindBestLoadedWeaponSlot(bot, out _);
    }

    /// <summary>
    /// True when the weapon can be reloaded directly from loose cartridges in combat
    /// (internal magazines, tube-fed shotguns, bolt-actions, break-action barrels).
    /// External-magazine-only rifles and pistols (AK, M4, AS VAL, MP7, Glock, etc.) return false.
    /// </summary>
    public static bool SupportsInternalOrChamberReload(Weapon weapon)
    {
        if (weapon == null)
        {
            return false;
        }

        return weapon.SupportsInternalReload
            || weapon.ReloadMode is Weapon.EReloadMode.InternalMagazine
                or Weapon.EReloadMode.OnlyBarrel
                or Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport;
    }

    /// <summary>
    /// Returns true if a specific equipped weapon has ammo in chamber/mag OR immediately reloadable
    /// compatible mags/ammo in TacticalVest/Pockets (EFT BotReload never reloads from Backpack, and
    /// ExternalMagazine-only guns cannot reload from loose bullets in combat).
    /// Strictly excludes cartridges nested inside incompatible magazines and magazines seated in stashed weapons.
    /// </summary>
    public static bool HasAmmoForWeapon(BotOwner bot, Weapon weapon)
    {
        if (weapon == null)
        {
            return false;
        }

        if (IsWeaponLoaded(weapon))
        {
            return true;
        }

        var equipment = bot?.GetPlayer?.InventoryController?.Inventory?.Equipment;
        if (equipment == null)
        {
            return false;
        }

        var singleList = new List<Weapon>(1) { weapon };
        var allowLooseAmmo = SupportsInternalOrChamberReload(weapon);
        HashSet<string> calibers = null;
        if (allowLooseAmmo)
        {
            var cal = weapon.AmmoCaliber;
            if (!string.IsNullOrEmpty(cal))
            {
                calibers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { cal };
            }
        }

        for (var i = 0; i < RigAndPocketSlots.Length; i++)
        {
            var container = equipment.GetSlot(RigAndPocketSlots[i])?.ContainedItem;
            if (container == null)
            {
                continue;
            }

            foreach (var item in container.GetAllItems())
            {
                var mag = item.AsIl2Cpp<Magazine>();
                if (mag != null && mag.Count > 0 && !IsMagazineSeatedInWeapon(mag))
                {
                    if (IsMagazineCompatibleWithAny(mag, singleList))
                    {
                        return true;
                    }
                }
                else if (allowLooseAmmo)
                {
                    var ammo = item.AsIl2Cpp<Ammo>();
                    if (ammo != null && IsLooseAmmo(ammo) && calibers != null && !string.IsNullOrEmpty(ammo.Caliber) && calibers.Contains(ammo.Caliber))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Finds the highest-priority equipped firearm slot (FirstPrimary -> SecondPrimary -> Holster)
    /// that actually has ammo in the gun or compatible spare ammo/mags in storage.
    /// Prefers immediately loaded weapons (chamber/mag > 0) over weapons that need a reload.
    /// </summary>
    public static bool TryFindBestLoadedWeaponSlot(BotOwner bot, out EquipmentSlot bestSlot)
    {
        bestSlot = EquipmentSlot.FirstPrimaryWeapon;
        var equipment = bot?.GetPlayer?.InventoryController?.Inventory?.Equipment;
        if (equipment == null)
        {
            return true;
        }

        // Pass 1: immediately loaded firearm (can shoot right now without reloading).
        for (var i = 0; i < WeaponSlots.Length; i++)
        {
            var w = equipment.GetSlot(WeaponSlots[i])?.ContainedItem.AsIl2Cpp<Weapon>();
            if (w != null && IsWeaponLoaded(w))
            {
                bestSlot = WeaponSlots[i];
                return true;
            }
        }

        // Pass 2: firearm that has compatible spare mag or loose ammo in rig/pockets/backpack.
        for (var i = 0; i < WeaponSlots.Length; i++)
        {
            var w = equipment.GetSlot(WeaponSlots[i])?.ContainedItem.AsIl2Cpp<Weapon>();
            if (w != null && HasAmmoForWeapon(bot, w))
            {
                bestSlot = WeaponSlots[i];
                return true;
            }
        }

        return false;
    }

    public static bool IsWeaponLoaded(Weapon weapon)
    {
        if (weapon == null)
        {
            return false;
        }

        return weapon.ChamberAmmoCount > 0 || weapon.GetCurrentMagazineCount() > 0;
    }

    /// <summary>
    /// Returns true only for genuinely loose ammo stacks (not cartridges seated inside a Magazine or Weapon chamber).
    /// Prevents GetAllItems() recursive traversal from treating magazine cartridges as loose rounds.
    /// </summary>
    private static bool IsLooseAmmo(Ammo ammo)
    {
        if (ammo == null || ammo.StackObjectsCount <= 0)
        {
            return false;
        }

        var addr = ammo.CurrentAddress;
        if (addr == null)
        {
            return false;
        }

        if (string.Equals(addr.ContainerName, "cartridges", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var container = addr.Container;
        if (container != null)
        {
            if (container.TryCast<StackSlot>() != null)
            {
                return false;
            }

            var parentItem = container.ParentItem;
            if (parentItem != null && (parentItem.TryCast<Magazine>() != null || parentItem.TryCast<Weapon>() != null))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsMagazineSeatedInWeapon(Magazine mag)
    {
        var parentItem = mag?.CurrentAddress?.Container?.ParentItem;
        return parentItem != null && parentItem.TryCast<Weapon>() != null;
    }

    private static bool IsMagazineCompatibleWithAny(Magazine mag, List<Weapon> weapons)
    {
        if (mag == null || weapons == null)
        {
            return false;
        }

        for (var i = 0; i < weapons.Count; i++)
        {
            var magSlot = weapons[i].GetMagazineSlot();
            if (magSlot != null && magSlot.CheckCompatibility(mag))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Scans GameWorld.LootItems for nearby corpses and loose weapons/ammo that can actually rearm this bot.
    /// </summary>
    public static bool TryFindWeaponOrAmmoTarget(
        BotOwner bot,
        Vector3 threatPos,
        float maxRadius,
        HashSet<string> failedIds,
        out ScavengeTarget bestTarget)
    {
        bestTarget = null;
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        var corpses = BotLootIndex.GetCorpses();
        var looseWeapons = BotLootIndex.GetLooseWeaponsAndAmmo();
        if (corpses.Count == 0 && looseWeapons.Count == 0)
        {
            return false;
        }

        var botEquipment = bot.GetPlayer?.InventoryController?.Inventory?.Equipment;
        List<Weapon> botWeapons = null;
        HashSet<string> botCalibers = null;
        if (botEquipment != null)
        {
            for (var i = 0; i < WeaponSlots.Length; i++)
            {
                var w = botEquipment.GetSlot(WeaponSlots[i])?.ContainedItem.AsIl2Cpp<Weapon>();
                if (w != null)
                {
                    botWeapons ??= new List<Weapon>(3);
                    botWeapons.Add(w);
                    if (SupportsInternalOrChamberReload(w) && !string.IsNullOrEmpty(w.AmmoCaliber))
                    {
                        botCalibers ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        botCalibers.Add(w.AmmoCaliber);
                    }
                }
            }
        }

        var botPos = bot.Position;
        var maxDistSq = maxRadius * maxRadius;
        var bestScore = float.NegativeInfinity;

        EvaluateWeaponCandidates(corpses, botPos, threatPos, maxDistSq, failedIds, botWeapons, botCalibers, ref bestScore, ref bestTarget);
        EvaluateWeaponCandidates(looseWeapons, botPos, threatPos, maxDistSq, failedIds, botWeapons, botCalibers, ref bestScore, ref bestTarget);

        return bestTarget != null;
    }

    private static void EvaluateWeaponCandidates(
        IReadOnlyList<BotLootIndex.Entry> entries,
        Vector3 botPos,
        Vector3 threatPos,
        float maxDistSq,
        HashSet<string> failedIds,
        List<Weapon> botWeapons,
        HashSet<string> botCalibers,
        ref float bestScore,
        ref ScavengeTarget bestTarget)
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

            // Skip items that cannot beat bestScore before IL2CPP corpse inspection or NavMesh queries.
            var dist = Mathf.Sqrt(dSq);
            if (-dist + 30f <= bestScore)
            {
                continue;
            }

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

            ScavengeKind kind = ScavengeKind.None;
            Weapon foundWeapon = null;
            Item foundAmmo = null;
            Corpse foundCorpse = null;

            if (entry.Corpse != null)
            {
                if (TryInspectCorpse(entry.Corpse, botWeapons, botCalibers, out foundWeapon, out foundAmmo))
                {
                    foundCorpse = entry.Corpse;
                    kind = foundWeapon != null ? ScavengeKind.CorpseWeapon : ScavengeKind.CorpseAmmo;
                }
            }
            else if (loot.Item.AsIl2Cpp<Weapon>() is { } looseWeapon && IsWeaponLoaded(looseWeapon))
            {
                foundWeapon = looseWeapon;
                kind = ScavengeKind.LooseWeapon;
            }
            else if (botWeapons != null && loot.Item.AsIl2Cpp<Magazine>() is { } looseMag && looseMag.Count > 0 && IsMagazineCompatibleWithAny(looseMag, botWeapons))
            {
                foundAmmo = looseMag;
                kind = ScavengeKind.LooseAmmo;
            }
            else if (botCalibers != null && loot.Item.AsIl2Cpp<Ammo>() is { } looseAmmo && looseAmmo.StackObjectsCount > 0 && !string.IsNullOrEmpty(looseAmmo.Caliber) && botCalibers.Contains(looseAmmo.Caliber))
            {
                foundAmmo = looseAmmo;
                kind = ScavengeKind.LooseAmmo;
            }

            if (kind == ScavengeKind.None)
            {
                continue;
            }

            var score = -dist;
            if (kind is ScavengeKind.CorpseWeapon or ScavengeKind.LooseWeapon)
            {
                score += 20f;
            }

            if (threatDistSq > 100f)
            {
                score += 10f;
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
            bestTarget = new ScavengeTarget
            {
                Id = entry.Id,
                Kind = kind,
                NavPos = navHit.position,
                Corpse = foundCorpse,
                LooseLoot = loot,
                TargetWeapon = foundWeapon,
                TargetAmmoOrMag = foundAmmo
            };
        }
    }

    /// <summary>
    /// Calm post-combat upgrade scan:
    /// 1) If bot's ArmorVest is ruined (<25% durability), look for intact armor (>=55%) on a nearby corpse.
    /// 2) If bot is a scav with a low-tier gun (pistol/shotgun/small mag), upgrade to a loaded high-cap rifle on a nearby corpse.
    /// </summary>
    public static bool TryFindCombatUpgradeTarget(
        BotOwner bot,
        float maxRadius,
        HashSet<string> failedIds,
        out ScavengeTarget upgradeTarget)
    {
        upgradeTarget = null;
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        var equipment = bot.GetPlayer?.InventoryController?.Inventory?.Equipment;
        var corpses = BotLootIndex.GetCorpses();
        if (equipment == null || corpses.Count == 0)
        {
            return false;
        }

        var currentArmor = equipment.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem;
        var hasArmoredRig = equipment.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem?.TryGetItemComponent<ArmorHolderComponent>(out _) == true
            || equipment.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem?.TryGetItemComponent<ArmorComponent>(out _) == true;

        var needsArmorUpgrade = !hasArmoredRig && (currentArmor == null || GetArmorDurabilityRatio(currentArmor) < 0.25f);
        var currentArmorClass = currentArmor != null ? GetMaxArmorClass(currentArmor) : 0;

        var primary = equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem.AsIl2Cpp<Weapon>();
        var role = BotFleeController.GetLowerRole(bot);
        var isWeakScavGun = BotFleeController.IsCowardRole(role)
            && (primary == null || primary.GetMaxMagazineCount() <= 10);

        if (!needsArmorUpgrade && !isWeakScavGun)
        {
            return false;
        }

        var botPos = bot.Position;
        var maxDistSq = maxRadius * maxRadius;
        var bestDistSq = maxDistSq;

        for (var i = 0; i < corpses.Count; i++)
        {
            var entry = corpses[i];
            if (failedIds != null && failedIds.Contains(entry.Id))
            {
                continue;
            }

            var dSq = (entry.Position - botPos).sqrMagnitude;
            if (dSq > bestDistSq)
            {
                continue;
            }

            var corpse = entry.Corpse;
            if (corpse == null || corpse.gameObject == null || !corpse.gameObject.activeInHierarchy)
            {
                continue;
            }

            var corpseEq = corpse.ItemOwner?.RootItem.AsIl2Cpp<InventoryEquipment>();
            if (corpseEq == null)
            {
                continue;
            }

            if (needsArmorUpgrade)
            {
                var corpseArmor = corpseEq.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem;
                if (corpseArmor != null
                    && GetArmorDurabilityRatio(corpseArmor) >= 0.55f
                    && (currentArmor == null || GetArmorDurabilityRatio(currentArmor) < 0.25f || GetMaxArmorClass(corpseArmor) > currentArmorClass)
                    && NavMesh.SamplePosition(entry.Position, out var navHit, 4f, NavMesh.AllAreas))
                {
                    bestDistSq = dSq;
                    upgradeTarget = new ScavengeTarget
                    {
                        Id = entry.Id,
                        Kind = ScavengeKind.CorpseArmorUpgrade,
                        NavPos = navHit.position,
                        Corpse = corpse,
                        LooseLoot = corpse,
                        TargetArmor = corpseArmor,
                        ArmorSlot = EquipmentSlot.ArmorVest
                    };
                    continue;
                }
            }

            if (isWeakScavGun)
            {
                var corpseGun = corpseEq.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem.AsIl2Cpp<Weapon>();
                if (corpseGun != null
                    && IsWeaponLoaded(corpseGun)
                    && corpseGun.GetMaxMagazineCount() >= 20
                    && NavMesh.SamplePosition(entry.Position, out var navHit, 4f, NavMesh.AllAreas))
                {
                    bestDistSq = dSq;
                    upgradeTarget = new ScavengeTarget
                    {
                        Id = entry.Id,
                        Kind = ScavengeKind.CorpseWeapon,
                        NavPos = navHit.position,
                        Corpse = corpse,
                        LooseLoot = corpse,
                        TargetWeapon = corpseGun
                    };
                }
            }
        }

        return upgradeTarget != null;
    }

    private static float GetArmorDurabilityRatio(Item armorItem)
    {
        if (armorItem == null)
        {
            return 0f;
        }

        float totalCur = 0f;
        float totalMax = 0f;

        foreach (var sub in armorItem.GetAllItems())
        {
            if (sub.TryGetItemComponent<ArmorComponent>(out var ac) && ac?.Repairable != null && ac.Repairable.MaxDurability > 0f)
            {
                totalCur += ac.Repairable.Durability;
                totalMax += ac.Repairable.MaxDurability;
            }
        }

        return totalMax > 0f ? totalCur / totalMax : 1f;
    }

    private static int GetMaxArmorClass(Item armorItem)
    {
        var maxClass = 0;
        if (armorItem == null)
        {
            return 0;
        }

        foreach (var sub in armorItem.GetAllItems())
        {
            if (sub.TryGetItemComponent<ArmorComponent>(out var ac) && ac != null && ac.ArmorClass > maxClass)
            {
                maxClass = ac.ArmorClass;
            }
        }

        return maxClass;
    }

    private static bool TryInspectCorpse(
        Corpse corpse,
        List<Weapon> botWeapons,
        HashSet<string> botCalibers,
        out Weapon bestWeapon,
        out Item bestAmmo)
    {
        bestWeapon = null;
        bestAmmo = null;

        var corpseEquipment = corpse?.ItemOwner?.RootItem.AsIl2Cpp<InventoryEquipment>();
        if (corpseEquipment == null)
        {
            return false;
        }

        for (var i = 0; i < WeaponSlots.Length; i++)
        {
            var w = corpseEquipment.GetSlot(WeaponSlots[i])?.ContainedItem.AsIl2Cpp<Weapon>();
            if (w != null && IsWeaponLoaded(w))
            {
                bestWeapon = w;
                return true;
            }
        }

        if (botWeapons == null || botWeapons.Count == 0)
        {
            return false;
        }

        for (var i = 0; i < StorageSlots.Length; i++)
        {
            var container = corpseEquipment.GetSlot(StorageSlots[i])?.ContainedItem;
            if (container == null)
            {
                continue;
            }

            foreach (var item in container.GetAllItems())
            {
                var mag = item.AsIl2Cpp<Magazine>();
                if (mag != null && mag.Count > 0 && !IsMagazineSeatedInWeapon(mag) && IsMagazineCompatibleWithAny(mag, botWeapons))
                {
                    bestAmmo = mag;
                    return true;
                }

                var ammo = item.AsIl2Cpp<Ammo>();
                if (ammo != null && IsLooseAmmo(ammo) && botCalibers != null && !string.IsNullOrEmpty(ammo.Caliber) && botCalibers.Contains(ammo.Caliber))
                {
                    bestAmmo = ammo;
                    return true;
                }
            }
        }

        return false;
    }

    public static bool IsTargetStillValid(ScavengeTarget target)
    {
        if (target == null || target.LooseLoot == null || target.LooseLoot.gameObject == null || !target.LooseLoot.gameObject.activeInHierarchy)
        {
            return false;
        }

        if (target.TargetWeapon != null)
        {
            return IsWeaponLoaded(target.TargetWeapon) && target.TargetWeapon.CurrentAddress != null;
        }

        if (target.TargetArmor != null)
        {
            return target.TargetArmor.CurrentAddress != null && GetArmorDurabilityRatio(target.TargetArmor) >= 0.45f;
        }

        var targetMag = target.TargetAmmoOrMag.AsIl2Cpp<Magazine>();
        if (targetMag != null)
        {
            return targetMag.Count > 0 && targetMag.CurrentAddress != null;
        }

        var targetAmmo = target.TargetAmmoOrMag.AsIl2Cpp<Ammo>();
        if (targetAmmo != null)
        {
            return targetAmmo.StackObjectsCount > 0 && targetAmmo.CurrentAddress != null;
        }

        return false;
    }

    /// <summary>
    /// Executes weapon scavenge / armor upgrade using STRICT simulate: true + TryRunNetworkTransaction
    /// callbacks so corpse slots NEVER blink and bot hands NEVER lock up.
    /// </summary>
    public static bool TryExecuteScavengeAsync(BotOwner bot, ScavengeTarget target, Action<bool> onComplete)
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

        try
        {
            if (target.Kind == ScavengeKind.CorpseArmorUpgrade && target.TargetArmor != null)
            {
                return TrySwapArmorAsync(bot, invController, equipment, target.TargetArmor, target.ArmorSlot, onComplete);
            }

            if (target.TargetWeapon != null)
            {
                return TryEquipWeaponSmartAsync(bot, invController, equipment, target, onComplete);
            }

            if (target.TargetAmmoOrMag != null)
            {
                return TryPickupItemToStorageAsync(invController, equipment, target.TargetAmmoOrMag, ok =>
                {
                    if (ok && RealisticBotsClientPlugin.DebugLogging.Value && bot != null && !bot.IsDead)
                    {
                        var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                        RealisticBotsClientPlugin.Log.LogInfo(
                            $"Bot '{role}' scavenged ammo/mag '{target.TargetAmmoOrMag.ShortName.Localized()}' ({target.Kind}).");
                    }

                    onComplete?.Invoke(ok);
                });
            }
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"Scavenge async start failed: {ex.Message}");
            }
        }

        onComplete?.Invoke(false);
        return false;
    }

    private static bool TrySwapArmorAsync(
        BotOwner bot,
        InventoryController invController,
        InventoryEquipment equipment,
        Item newArmor,
        EquipmentSlot armorSlotId,
        Action<bool> onComplete)
    {
        var slot = equipment.GetSlot(armorSlotId);
        if (slot == null || !slot.CheckCompatibility(newArmor))
        {
            onComplete?.Invoke(false);
            return false;
        }

        var oldArmor = slot.ContainedItem;
        if (oldArmor == null)
        {
            return MoveItemToSlotAsync(invController, newArmor, slot, ok =>
            {
                if (ok && RealisticBotsClientPlugin.DebugLogging.Value && bot != null && !bot.IsDead)
                {
                    var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                    RealisticBotsClientPlugin.Log.LogInfo($"Bot '{role}' equipped intact armor '{newArmor.ShortName.Localized()}'.");
                }

                onComplete?.Invoke(ok);
            });
        }

        // Drop ruined armor first, then equip intact armor in callback.
        invController.ThrowItem(oldArmor, true, throwRes =>
        {
            if (bot == null || bot.IsDead || newArmor.CurrentAddress == null)
            {
                onComplete?.Invoke(false);
                return;
            }

            MoveItemToSlotAsync(invController, newArmor, slot, ok =>
            {
                if (ok && RealisticBotsClientPlugin.DebugLogging.Value && bot != null && !bot.IsDead)
                {
                    var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                    RealisticBotsClientPlugin.Log.LogInfo(
                        $"Bot '{role}' dropped ruined '{oldArmor.ShortName.Localized()}' and equipped '{newArmor.ShortName.Localized()}'.");
                }

                onComplete?.Invoke(ok);
            });
        });

        return true;
    }

    private static bool TryEquipWeaponSmartAsync(
        BotOwner bot,
        InventoryController invController,
        InventoryEquipment equipment,
        ScavengeTarget target,
        Action<bool> onComplete)
    {
        var weapon = target.TargetWeapon;
        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        var isPmcLike = role is "pmcbear" or "pmcusec" or "pmcbot" or "exusec";

        // Determine ideal slot: FirstPrimaryWeapon for rifles/SMGs/shotguns, Holster for pistols.
        var firstSlot = equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon);
        var secondSlot = equipment.GetSlot(EquipmentSlot.SecondPrimaryWeapon);
        var holsterSlot = equipment.GetSlot(EquipmentSlot.Holster);

        // Pass 1: Smart rotation into FirstPrimaryWeapon if compatible.
        if (RealisticBotsClientPlugin.EnableSmartWeaponRotation.Value && firstSlot != null && firstSlot.CheckCompatibility(weapon))
        {
            if (firstSlot.ContainedItem == null)
            {
                return MoveWeaponAndFinalizeAsync(bot, invController, equipment, target, firstSlot, EquipmentSlot.FirstPrimaryWeapon, onComplete);
            }

            var existingPrimary = firstSlot.ContainedItem.AsIl2Cpp<Weapon>();
            if (existingPrimary != null && (!IsWeaponLoaded(existingPrimary) || existingPrimary.GetMaxMagazineCount() <= 10))
            {
                // PMCs try stashing their dry primary weapon into their backpack first if space permits.
                var backpack = equipment.GetSlot(EquipmentSlot.Backpack)?.ContainedItem.AsIl2Cpp<CompoundItem>();
                if (isPmcLike && !IsWeaponLoaded(existingPrimary) && backpack != null)
                {
                    var backpackTargets = new List<CompoundItem>(1) { backpack }
                        .ToIl2CppList()
                        .Cast<Il2CppSystem.Collections.Generic.IEnumerable<CompoundItem>>();
                    var stashOp = ItemManipulator.QuickFindAppropriatePlace(
                        existingPrimary,
                        invController,
                        backpackTargets,
                        ItemManipulator.EMoveItemOrder.PickUp,
                        true);

                    if (!stashOp.Failed)
                    {
                        invController.TryRunNetworkTransaction(stashOp, stashRes =>
                        {
                            if (bot == null || bot.IsDead || weapon.CurrentAddress == null)
                            {
                                onComplete?.Invoke(false);
                                return;
                            }

                            if (stashRes != null && stashRes.Succeed)
                            {
                                if (RealisticBotsClientPlugin.DebugLogging.Value)
                                {
                                    RealisticBotsClientPlugin.Log.LogInfo(
                                        $"Bot '{role}' stashed dry '{existingPrimary.ShortName.Localized()}' into backpack.");
                                }

                                MoveWeaponAndFinalizeAsync(bot, invController, equipment, target, firstSlot, EquipmentSlot.FirstPrimaryWeapon, onComplete);
                            }
                            else
                            {
                                DropOldAndMoveWeaponAsync(bot, invController, equipment, target, existingPrimary, firstSlot, EquipmentSlot.FirstPrimaryWeapon, onComplete);
                            }
                        });

                        return true;
                    }
                }

                // Scavs or full-backpack PMCs drop the empty/inferior gun to grab the loaded trophy into primary slot!
                return DropOldAndMoveWeaponAsync(bot, invController, equipment, target, existingPrimary, firstSlot, EquipmentSlot.FirstPrimaryWeapon, onComplete);
            }
        }

        // Pass 2: Any empty compatible slot (FirstPrimary, SecondPrimary, Holster).
        Slot[] allSlots = [firstSlot, secondSlot, holsterSlot];
        for (var i = 0; i < allSlots.Length; i++)
        {
            var slot = allSlots[i];
            if (slot != null && slot.ContainedItem == null && slot.CheckCompatibility(weapon))
            {
                return MoveWeaponAndFinalizeAsync(bot, invController, equipment, target, slot, WeaponSlots[i], onComplete);
            }
        }

        // Pass 3: Replace an empty dry firearm in SecondPrimary or Holster.
        for (var i = 1; i < allSlots.Length; i++)
        {
            var slot = allSlots[i];
            var dryOld = slot?.ContainedItem.AsIl2Cpp<Weapon>();
            if (dryOld != null && !IsWeaponLoaded(dryOld) && slot.CheckCompatibility(weapon))
            {
                return DropOldAndMoveWeaponAsync(bot, invController, equipment, target, dryOld, slot, WeaponSlots[i], onComplete);
            }
        }

        onComplete?.Invoke(false);
        return false;
    }

    private static bool DropOldAndMoveWeaponAsync(
        BotOwner bot,
        InventoryController invController,
        InventoryEquipment equipment,
        ScavengeTarget target,
        Weapon oldWeapon,
        Slot targetSlot,
        EquipmentSlot slotId,
        Action<bool> onComplete)
    {
        invController.ThrowItem(oldWeapon, true, throwRes =>
        {
            if (bot == null || bot.IsDead || target.TargetWeapon == null || target.TargetWeapon.CurrentAddress == null)
            {
                onComplete?.Invoke(false);
                return;
            }

            if (RealisticBotsClientPlugin.DebugLogging.Value && throwRes != null && throwRes.Succeed)
            {
                var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"Bot '{role}' dropped dry/old '{oldWeapon.ShortName.Localized()}' to equip trophy.");
            }

            MoveWeaponAndFinalizeAsync(bot, invController, equipment, target, targetSlot, slotId, onComplete);
        });

        return true;
    }

    private static bool MoveWeaponAndFinalizeAsync(
        BotOwner bot,
        InventoryController invController,
        InventoryEquipment equipment,
        ScavengeTarget target,
        Slot destSlot,
        EquipmentSlot slotId,
        Action<bool> onComplete)
    {
        var weapon = target.TargetWeapon;
        return MoveItemToSlotAsync(invController, weapon, destSlot, movedOk =>
        {
            if (!movedOk || bot == null || bot.IsDead)
            {
                onComplete?.Invoke(false);
                return;
            }

            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"Bot '{role}' equipped loaded '{weapon.ShortName.Localized()}' into {slotId} ({target.Kind}).");
            }

            // Clean up useless empty mags of old calibers, then grab up to 2 matching spare mags from corpse.
            if (RealisticBotsClientPlugin.EnableSmartWeaponRotation.Value)
            {
                DropUselessEmptyMags(invController, equipment, weapon, maxDrops: 2);
            }

            if (target.Corpse != null)
            {
                GrabSpareMagsFromCorpseAsync(invController, equipment, target.Corpse, weapon, maxMags: 2);
            }

            RefreshAndSwitchWeapon(bot, slotId);
            onComplete?.Invoke(true);
        });
    }

    private static bool MoveItemToSlotAsync(InventoryController invController, Item item, Slot destSlot, Action<bool> onDone)
    {
        // STRICT simulate: true before TryRunNetworkTransaction so source corpse UI updates cleanly without blinking!
        var moveOp = ItemManipulator.Move(item, destSlot.CreateItemAddress(), invController, true);
        if (moveOp.Failed)
        {
            onDone?.Invoke(false);
            return false;
        }

        invController.TryRunNetworkTransaction(moveOp, res =>
        {
            onDone?.Invoke(res != null && res.Succeed);
        });

        return true;
    }

    private static void DropUselessEmptyMags(InventoryController invController, InventoryEquipment equipment, Weapon newWeapon, int maxDrops)
    {
        try
        {
            var equipped = new List<Weapon>(3);
            var calibers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < WeaponSlots.Length; i++)
            {
                var w = equipment.GetSlot(WeaponSlots[i])?.ContainedItem.AsIl2Cpp<Weapon>();
                if (w != null)
                {
                    equipped.Add(w);
                    if (!string.IsNullOrEmpty(w.AmmoCaliber))
                    {
                        calibers.Add(w.AmmoCaliber);
                    }
                }
            }

            var toDrop = new List<Magazine>(maxDrops);
            for (var i = 0; i < RigAndPocketSlots.Length && toDrop.Count < maxDrops; i++)
            {
                var container = equipment.GetSlot(RigAndPocketSlots[i])?.ContainedItem;
                if (container == null)
                {
                    continue;
                }

                foreach (var item in container.GetAllItems())
                {
                    var mag = item.AsIl2Cpp<Magazine>();
                    if (mag != null && mag.Count == 0 && !IsMagazineSeatedInWeapon(mag) && !IsMagazineCompatibleWithAny(mag, equipped))
                    {
                        toDrop.Add(mag);
                        if (toDrop.Count >= maxDrops)
                        {
                            break;
                        }
                    }
                }
            }

            for (var i = 0; i < toDrop.Count; i++)
            {
                invController.ThrowItem(toDrop[i], true, null);
            }
        }
        catch
        {
            // Keep transaction stable.
        }
    }

    private static void GrabSpareMagsFromCorpseAsync(
        InventoryController invController,
        InventoryEquipment botEquipment,
        Corpse corpse,
        Weapon weapon,
        int maxMags)
    {
        try
        {
            var corpseEquipment = corpse?.ItemOwner?.RootItem.AsIl2Cpp<InventoryEquipment>();
            if (corpseEquipment == null)
            {
                return;
            }

            var magSlot = weapon.GetMagazineSlot();
            var cal = weapon.AmmoCaliber;
            var toGrab = new List<Item>(maxMags);

            for (var i = 0; i < StorageSlots.Length && toGrab.Count < maxMags; i++)
            {
                var container = corpseEquipment.GetSlot(StorageSlots[i])?.ContainedItem;
                if (container == null)
                {
                    continue;
                }

                foreach (var item in container.GetAllItems())
                {
                    var mag = item.AsIl2Cpp<Magazine>();
                    if (mag != null && mag.Count > 0)
                    {
                        var lastAmmo = mag.Cartridges?.Last.AsIl2Cpp<Ammo>();
                        if ((magSlot != null && magSlot.CheckCompatibility(mag))
                            || (!string.IsNullOrEmpty(cal) && lastAmmo != null && string.Equals(lastAmmo.Caliber, cal, StringComparison.OrdinalIgnoreCase)))
                        {
                            toGrab.Add(mag);
                            if (toGrab.Count >= maxMags)
                            {
                                break;
                            }
                        }
                    }
                }
            }

            ChainPickupItems(invController, botEquipment, toGrab, 0);
        }
        catch
        {
            // Ignore spare mag grab errors.
        }
    }

    private static void ChainPickupItems(InventoryController invController, InventoryEquipment botEquipment, List<Item> items, int index)
    {
        if (index >= items.Count)
        {
            return;
        }

        var item = items[index];
        if (item == null || item.CurrentAddress == null)
        {
            ChainPickupItems(invController, botEquipment, items, index + 1);
            return;
        }

        TryPickupItemToStorageAsync(invController, botEquipment, item, _ =>
        {
            ChainPickupItems(invController, botEquipment, items, index + 1);
        });
    }

    private static bool TryPickupItemToStorageAsync(
        InventoryController invController,
        InventoryEquipment equipment,
        Item item,
        Action<bool> onDone)
    {
        var targets = new List<CompoundItem>(3);
        for (var i = 0; i < StorageSlots.Length; i++)
        {
            var container = equipment.GetSlot(StorageSlots[i])?.ContainedItem.AsIl2Cpp<CompoundItem>();
            if (container != null)
            {
                targets.Add(container);
            }
        }

        if (targets.Count == 0)
        {
            onDone?.Invoke(false);
            return false;
        }

        // STRICT simulate: true!
        var il2CppTargets = targets.ToIl2CppList().Cast<Il2CppSystem.Collections.Generic.IEnumerable<CompoundItem>>();
        var op = ItemManipulator.QuickFindAppropriatePlace(item, invController, il2CppTargets, ItemManipulator.EMoveItemOrder.PickUp, true);
        if (op.Failed)
        {
            onDone?.Invoke(false);
            return false;
        }

        invController.TryRunNetworkTransaction(op, res =>
        {
            onDone?.Invoke(res != null && res.Succeed);
        });

        return true;
    }

    private static void RefreshAndSwitchWeapon(BotOwner bot, EquipmentSlot slot)
    {
        try
        {
            BotGearPerception.Invalidate(bot);
            var selector = bot.WeaponManager?.Selector;
            bot.WeaponManager?.UpdateWeaponsList();
            if (selector != null)
            {
                selector.UpdateWeaponsList();

                var handsItem = bot.GetPlayer?.HandsController?.Item;
                var slotItem = bot.GetPlayer?.InventoryController?.Inventory?.Equipment?.GetSlot(slot)?.ContainedItem;
                if (handsItem != null && slotItem != null && handsItem.Id == slotItem.Id)
                {
                    return;
                }

                // Never clobber an active hand transition (can leave IsWeaponReady stuck false!).
                if (selector.IsChanging)
                {
                    return;
                }

                if (!selector.TryChangeToSlot(slot, slot == EquipmentSlot.FirstPrimaryWeapon, null))
                {
                    selector.SetSlotItem((Action<Result<IHandsController>>)(res => selector.OnWeaponTaken(res)), true);
                }
            }
        }
        catch
        {
            // Vanilla selector will pick up the weapon cleanly on next combat tick.
        }
    }

    /// <summary>
    /// Checks if the bot has a partially empty spare magazine in storage and loose compatible rounds.
    /// </summary>
    public static bool CanRepackAnyMag(BotOwner bot)
    {
        return TryFindRepackPair(bot, out _, out _);
    }

    /// <summary>
    /// Packs a single compatible loose round into a partially empty spare magazine via native
    /// Magazine.Apply(..., simulate: true) + TryRunNetworkTransaction.
    /// </summary>
    public static bool TryRepackOneRound(BotOwner bot)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        var invController = bot.GetPlayer?.InventoryController;
        if (invController == null)
        {
            return false;
        }

        if (!TryFindRepackPair(bot, out var mag, out var ammo))
        {
            return false;
        }

        try
        {
            // Extra safety: never transfer cartridges from a magazine into itself or another magazine.
            if (!IsLooseAmmo(ammo) || IsMagazineSeatedInWeapon(mag))
            {
                return false;
            }

            var op = mag.Apply(invController, ammo, 1, true);
            if (op.Failed)
            {
                return false;
            }

            invController.TryRunNetworkTransaction(op, null);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryFindRepackPair(BotOwner bot, out Magazine targetMag, out Ammo sourceAmmo)
    {
        targetMag = null;
        sourceAmmo = null;

        var equipment = bot?.GetPlayer?.InventoryController?.Inventory?.Equipment;
        if (equipment == null)
        {
            return false;
        }

        List<Magazine> partialMags = null;
        List<Ammo> looseAmmo = null;

        for (var i = 0; i < StorageSlots.Length; i++)
        {
            var slot = StorageSlots[i];
            var isReloadableSlot = slot is EquipmentSlot.TacticalVest or EquipmentSlot.Pockets;
            var container = equipment.GetSlot(slot)?.ContainedItem;
            if (container == null)
            {
                continue;
            }

            foreach (var item in container.GetAllItems())
            {
                var mag = isReloadableSlot ? item.AsIl2Cpp<Magazine>() : null;
                if (mag != null && mag.Count < mag.MaxCount && mag.MaxCount > 1 && !IsMagazineSeatedInWeapon(mag))
                {
                    partialMags ??= new List<Magazine>(4);
                    partialMags.Add(mag);
                }
                else
                {
                    var ammo = item.AsIl2Cpp<Ammo>();
                    if (ammo != null && IsLooseAmmo(ammo))
                    {
                        looseAmmo ??= new List<Ammo>(4);
                        looseAmmo.Add(ammo);
                    }
                }
            }
        }

        if (partialMags == null || looseAmmo == null)
        {
            return false;
        }

        for (var m = 0; m < partialMags.Count; m++)
        {
            var mag = partialMags[m];
            for (var a = 0; a < looseAmmo.Count; a++)
            {
                var ammo = looseAmmo[a];
                if (mag.CheckCompatibility(ammo))
                {
                    targetMag = mag;
                    sourceAmmo = ammo;
                    return true;
                }
            }
        }

        return false;
    }
}
