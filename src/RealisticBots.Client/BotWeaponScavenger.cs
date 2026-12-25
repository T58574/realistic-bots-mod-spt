using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

public enum ScavengeKind
{
    None,
    CorpseWeapon,
    LooseWeapon,
    CorpseAmmo,
    LooseAmmo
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
}

/// <summary>
/// Pure, recursion-free caliber/slot-compatible ammo detection and real weapon/ammo scavenging
/// from nearby corpses and loose ground items using EFT's native ItemManipulator.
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

    /// <summary>
    /// Returns true ONLY if the bot has rounds loaded in an equipped firearm OR
    /// compatible magazines / compatible loose ammo for at least one of its equipped firearms.
    /// Avoids false positives from random wrong-caliber loot picked up in raid.
    /// </summary>
    public static bool HasCompatibleAmmo(BotOwner bot)
    {
        var equipment = bot?.GetPlayer?.InventoryController?.Inventory?.Equipment;
        if (equipment == null)
        {
            return true;
        }

        List<Weapon> equippedWeapons = null;
        HashSet<string> calibers = null;

        for (var i = 0; i < WeaponSlots.Length; i++)
        {
            if (equipment.GetSlot(WeaponSlots[i])?.ContainedItem is Weapon weapon)
            {
                if (IsWeaponLoaded(weapon))
                {
                    return true;
                }

                equippedWeapons ??= new List<Weapon>(3);
                equippedWeapons.Add(weapon);

                var cal = weapon.AmmoCaliber;
                if (!string.IsNullOrEmpty(cal))
                {
                    calibers ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    calibers.Add(cal);
                }
            }
        }

        if (equippedWeapons == null || equippedWeapons.Count == 0)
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
                if (item is Magazine mag && mag.Count > 0)
                {
                    if (IsMagazineCompatibleWithAny(mag, equippedWeapons, calibers))
                    {
                        return true;
                    }
                }
                else if (item is Ammo ammo && ammo.StackObjectsCount > 0)
                {
                    if (calibers != null && !string.IsNullOrEmpty(ammo.Caliber) && calibers.Contains(ammo.Caliber))
                    {
                        return true;
                    }
                }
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

    private static bool IsMagazineCompatibleWithAny(Magazine mag, List<Weapon> weapons, HashSet<string> calibers)
    {
        for (var i = 0; i < weapons.Count; i++)
        {
            var magSlot = weapons[i].GetMagazineSlot();
            if (magSlot != null && magSlot.CheckCompatibility(mag))
            {
                return true;
            }
        }

        // Fallback: if ammo inside mag matches caliber of an internal-mag or reloadable weapon.
        if (calibers != null && mag.Cartridges?.Last is Ammo topRound && !string.IsNullOrEmpty(topRound.Caliber))
        {
            return calibers.Contains(topRound.Caliber);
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

        var gameWorld = Singleton<GameWorld>.Instance;
        var lootItems = gameWorld?.LootItems;
        if (lootItems == null || lootItems.Count == 0)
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
                if (botEquipment.GetSlot(WeaponSlots[i])?.ContainedItem is Weapon w)
                {
                    botWeapons ??= new List<Weapon>(3);
                    botWeapons.Add(w);
                    if (!string.IsNullOrEmpty(w.AmmoCaliber))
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

        var count = lootItems.Count;
        for (var i = 0; i < count; i++)
        {
            LootItem loot;
            try
            {
                loot = lootItems.GetByIndex(i);
            }
            catch
            {
                continue;
            }

            if (loot == null || loot.gameObject == null || !loot.gameObject.activeInHierarchy)
            {
                continue;
            }

            var itemId = loot.ItemId ?? loot.name;
            if (failedIds != null && failedIds.Contains(itemId))
            {
                continue;
            }

            var pos = loot.transform.position;
            var dSq = (pos - botPos).sqrMagnitude;
            if (dSq > maxDistSq)
            {
                continue;
            }

            // Don't suicide-sprint straight into the enemy's feet to grab a gun.
            var threatDistSq = (pos - threatPos).sqrMagnitude;
            if (threatDistSq < 36f && dSq > threatDistSq)
            {
                continue;
            }

            ScavengeKind kind = ScavengeKind.None;
            Weapon foundWeapon = null;
            Item foundAmmo = null;
            Corpse foundCorpse = null;

            if (loot is Corpse corpse)
            {
                if (TryInspectCorpse(corpse, botWeapons, botCalibers, out foundWeapon, out foundAmmo))
                {
                    foundCorpse = corpse;
                    kind = foundWeapon != null ? ScavengeKind.CorpseWeapon : ScavengeKind.CorpseAmmo;
                }
            }
            else if (loot.Item is Weapon looseWeapon && IsWeaponLoaded(looseWeapon))
            {
                foundWeapon = looseWeapon;
                kind = ScavengeKind.LooseWeapon;
            }
            else if (botWeapons != null && loot.Item is Magazine looseMag && looseMag.Count > 0 && IsMagazineCompatibleWithAny(looseMag, botWeapons, botCalibers))
            {
                foundAmmo = looseMag;
                kind = ScavengeKind.LooseAmmo;
            }
            else if (botCalibers != null && loot.Item is Ammo looseAmmo && looseAmmo.StackObjectsCount > 0 && !string.IsNullOrEmpty(looseAmmo.Caliber) && botCalibers.Contains(looseAmmo.Caliber))
            {
                foundAmmo = looseAmmo;
                kind = ScavengeKind.LooseAmmo;
            }

            if (kind == ScavengeKind.None)
            {
                continue;
            }

            if (!NavMesh.SamplePosition(pos, out var navHit, 4.5f, NavMesh.AllAreas))
            {
                continue;
            }

            var dist = Mathf.Sqrt(dSq);
            // Strongly prefer loaded weapons over loose ammo, and closer/safer targets.
            var score = -dist;
            if (kind is ScavengeKind.CorpseWeapon or ScavengeKind.LooseWeapon)
            {
                score += 20f;
            }

            if (threatDistSq > 100f)
            {
                score += 10f;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestTarget = new ScavengeTarget
                {
                    Id = itemId,
                    Kind = kind,
                    NavPos = navHit.position,
                    Corpse = foundCorpse,
                    LooseLoot = loot,
                    TargetWeapon = foundWeapon,
                    TargetAmmoOrMag = foundAmmo
                };
            }
        }

        return bestTarget != null;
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

        var corpseEquipment = corpse?.ItemOwner?.RootItem as InventoryEquipment;
        if (corpseEquipment == null)
        {
            return false;
        }

        // First look for a loaded weapon on the corpse (prefer primary over holster).
        for (var i = 0; i < WeaponSlots.Length; i++)
        {
            if (corpseEquipment.GetSlot(WeaponSlots[i])?.ContainedItem is Weapon w && IsWeaponLoaded(w))
            {
                bestWeapon = w;
                return true;
            }
        }

        // Otherwise check if the corpse has compatible loaded mags or ammo for the bot's own guns.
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
                if (item is Magazine mag && mag.Count > 0 && IsMagazineCompatibleWithAny(mag, botWeapons, botCalibers))
                {
                    bestAmmo = mag;
                    return true;
                }

                if (item is Ammo ammo && ammo.StackObjectsCount > 0 && botCalibers != null && !string.IsNullOrEmpty(ammo.Caliber) && botCalibers.Contains(ammo.Caliber))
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

        if (target.TargetAmmoOrMag is Magazine mag)
        {
            return mag.Count > 0 && mag.CurrentAddress != null;
        }

        if (target.TargetAmmoOrMag is Ammo ammo)
        {
            return ammo.StackObjectsCount > 0 && ammo.CurrentAddress != null;
        }

        return false;
    }

    /// <summary>
    /// Equips the scavenged loaded weapon (and grabs up to 2 compatible spare mags from the corpse)
    /// or picks up compatible ammo/magazines into the bot's vest/pockets/backpack.
    /// </summary>
    public static bool TryExecuteScavenge(BotOwner bot, ScavengeTarget target)
    {
        if (bot == null || bot.IsDead || !IsTargetStillValid(target))
        {
            return false;
        }

        var invController = bot.GetPlayer?.InventoryController;
        var equipment = invController?.Inventory?.Equipment;
        if (invController == null || equipment == null)
        {
            return false;
        }

        var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";

        try
        {
            if (target.TargetWeapon != null)
            {
                if (TryEquipWeapon(bot, invController, equipment, target.TargetWeapon, out var equippedSlot))
                {
                    // Also grab up to 2 spare compatible mags from the corpse if available.
                    if (target.Corpse != null)
                    {
                        TryGrabSpareMagsFromCorpse(invController, equipment, target.Corpse, target.TargetWeapon, maxMags: 2);
                    }

                    RefreshAndSwitchWeapon(bot, equippedSlot);

                    if (RealisticBotsClientPlugin.DebugLogging.Value)
                    {
                        RealisticBotsClientPlugin.Log.LogInfo(
                            $"Bot '{role}' scavenged loaded weapon '{target.TargetWeapon.ShortName.Localized()}' into {equippedSlot} ({target.Kind}).");
                    }

                    return true;
                }

                return false;
            }

            if (target.TargetAmmoOrMag != null)
            {
                var moved = TryPickupItemToStorage(invController, equipment, target.TargetAmmoOrMag);
                if (moved && RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogInfo(
                        $"Bot '{role}' scavenged ammo/mag '{target.TargetAmmoOrMag.ShortName.Localized()}' ({target.Kind}).");
                }

                return moved;
            }
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"Scavenge execution failed for '{role}': {ex.Message}");
            }
        }

        return false;
    }

    private static bool TryEquipWeapon(
        BotOwner bot,
        InventoryController invController,
        InventoryEquipment equipment,
        Weapon weapon,
        out EquipmentSlot chosenSlot)
    {
        chosenSlot = EquipmentSlot.FirstPrimaryWeapon;

        // Pass 1: prefer an EMPTY compatible slot (cleanest single Move, never blocked by hands-busy).
        for (var i = 0; i < WeaponSlots.Length; i++)
        {
            var slot = equipment.GetSlot(WeaponSlots[i]);
            if (slot == null || slot.ContainedItem != null || !slot.CheckCompatibility(weapon))
            {
                continue;
            }

            var moveRes = ItemManipulator.Move(weapon, slot.CreateItemAddress(), invController, false);
            if (!moveRes.Failed)
            {
                invController.TryRunNetworkTransaction(moveRes, null);
                chosenSlot = WeaponSlots[i];
                return true;
            }
        }

        // Pass 2: replace an EMPTY (dry) firearm in a compatible slot.
        // Prefer a slot that is NOT currently in the bot's hands to avoid hands-busy conflicts.
        var currentSlot = bot.WeaponManager?.Selector?.EquipmentSlot;
        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i < WeaponSlots.Length; i++)
            {
                var slotId = WeaponSlots[i];
                if (pass == 0 && currentSlot.HasValue && slotId == currentSlot.Value)
                {
                    continue;
                }

                var slot = equipment.GetSlot(slotId);
                if (slot?.ContainedItem is not Weapon existing || IsWeaponLoaded(existing) || !slot.CheckCompatibility(weapon))
                {
                    continue;
                }

                var destAddr = slot.CreateItemAddress();
                var srcAddr = weapon.CurrentAddress;
                if (srcAddr != null)
                {
                    var swapRes = ItemManipulator.Swap(weapon, destAddr, existing, srcAddr, invController, false);
                    if (!swapRes.Failed)
                    {
                        invController.TryRunNetworkTransaction(swapRes, null);
                        chosenSlot = slotId;
                        return true;
                    }
                }

                // Fallback for loose ground weapon where Swap isn't allowed: throw dry gun, then move loaded gun in.
                var throwOpt = invController.TryThrowItem(existing, null, true);
                if (!throwOpt.Failed)
                {
                    var moveRes = ItemManipulator.Move(weapon, slot.CreateItemAddress(), invController, false);
                    if (!moveRes.Failed)
                    {
                        invController.TryRunNetworkTransaction(moveRes, null);
                        chosenSlot = slotId;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static void TryGrabSpareMagsFromCorpse(
        InventoryController invController,
        InventoryEquipment botEquipment,
        Corpse corpse,
        Weapon weapon,
        int maxMags)
    {
        var corpseEquipment = corpse?.ItemOwner?.RootItem as InventoryEquipment;
        if (corpseEquipment == null)
        {
            return;
        }

        var magSlot = weapon.GetMagazineSlot();
        var cal = weapon.AmmoCaliber;
        var grabbed = 0;

        for (var i = 0; i < StorageSlots.Length && grabbed < maxMags; i++)
        {
            var container = corpseEquipment.GetSlot(StorageSlots[i])?.ContainedItem;
            if (container == null)
            {
                continue;
            }

            var toGrab = new List<Item>();
            foreach (var item in container.GetAllItems())
            {
                if (item is Magazine mag && mag.Count > 0)
                {
                    if ((magSlot != null && magSlot.CheckCompatibility(mag))
                        || (!string.IsNullOrEmpty(cal) && mag.Cartridges?.Last is Ammo a && string.Equals(a.Caliber, cal, StringComparison.OrdinalIgnoreCase)))
                    {
                        toGrab.Add(mag);
                        if (toGrab.Count >= maxMags - grabbed)
                        {
                            break;
                        }
                    }
                }
            }

            for (var j = 0; j < toGrab.Count && grabbed < maxMags; j++)
            {
                if (TryPickupItemToStorage(invController, botEquipment, toGrab[j]))
                {
                    grabbed++;
                }
            }
        }
    }

    private static bool TryPickupItemToStorage(InventoryController invController, InventoryEquipment equipment, Item item)
    {
        var targets = new List<CompoundItem>(3);
        for (var i = 0; i < StorageSlots.Length; i++)
        {
            if (equipment.GetSlot(StorageSlots[i])?.ContainedItem is CompoundItem container)
            {
                targets.Add(container);
            }
        }

        if (targets.Count == 0)
        {
            return false;
        }

        var op = ItemManipulator.QuickFindAppropriatePlace(item, invController, targets, ItemManipulator.EMoveItemOrder.PickUp, false);
        if (op.Failed)
        {
            return false;
        }

        invController.TryRunNetworkTransaction(op, null);
        return true;
    }

    private static void RefreshAndSwitchWeapon(BotOwner bot, EquipmentSlot slot)
    {
        try
        {
            bot.WeaponManager?.UpdateWeaponsList();
            bot.WeaponManager?.Selector?.UpdateWeaponsList();
            bot.WeaponManager?.Selector?.TryChangeToSlot(slot, false, null);
        }
        catch
        {
            // Weapon will still be picked up by vanilla weapon selector on next combat tick.
        }
    }
}
