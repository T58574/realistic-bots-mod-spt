using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Shared, incrementally updated spatial index of corpses, loose weapons/ammo, and loose meds.
/// Replaces per-bot full-map loops over thousands of IL2CPP GameWorld.LootItems (which caused
/// periodic frame stutters and GC pauses on large maps like Customs) with a bounded 64-item/tick
/// amortized scan shared across all bots.
/// </summary>
public static class BotLootIndex
{
    public sealed class Entry
    {
        public string Id;
        public IntPtr Ptr;
        public LootItem Loot;
        public Corpse Corpse;
        public Vector3 Position;
    }

    private const float TickIntervalSec = 0.50f;
    private const int MaxItemsPerTick = 64;
    private const int MaxTailItemsPerTick = 24;
    private const int MaxPruneChecksPerTick = 16;

    private static readonly List<Entry> Corpses = new(32);
    private static readonly List<Entry> LooseWeaponsAndAmmo = new(64);
    private static readonly List<Entry> LooseMeds = new(64);
    private static readonly Dictionary<IntPtr, Entry> KnownByPtr = new(160);

    private static float _nextTickTime;
    private static int _scanCursor;
    private static int _lastLootCount;
    private static int _corpsePruneCursor;
    private static int _weaponPruneCursor;
    private static int _medPruneCursor;
    private static bool _prioritizeTail;

    static BotLootIndex()
    {
        BotStateRegistry.RegisterClearAction(Clear);
    }

    public static void Clear()
    {
        Corpses.Clear();
        LooseWeaponsAndAmmo.Clear();
        LooseMeds.Clear();
        KnownByPtr.Clear();
        _nextTickTime = 0f;
        _scanCursor = 0;
        _lastLootCount = 0;
        _corpsePruneCursor = 0;
        _weaponPruneCursor = 0;
        _medPruneCursor = 0;
        _prioritizeTail = false;
    }

    public static void NotifyDeathOccurred()
    {
        _prioritizeTail = true;
    }

    /// <summary>
    /// Advances the shared loot index by a tiny bounded slice (at most once every 0.5s globally).
    /// Safe to invoke from any bot tick on the Unity main thread.
    /// </summary>
    public static void TickIncremental()
    {
        var now = Time.time;
        if (now < _nextTickTime)
        {
            return;
        }

        _nextTickTime = now + TickIntervalSec;

        var lootItems = Singleton<GameWorld>.Instance?.LootItems;
        if (lootItems == null)
        {
            return;
        }

        var count = lootItems.Count;
        if (count <= 0)
        {
            return;
        }

        // 1. Capture newly appended corpses / dropped weapons near the tail promptly.
        if (_prioritizeTail || count > _lastLootCount)
        {
            _prioritizeTail = false;
            var tailStart = Math.Max(0, count - MaxTailItemsPerTick);
            if (_lastLootCount > 0 && _lastLootCount < count && count - _lastLootCount <= MaxTailItemsPerTick)
            {
                tailStart = _lastLootCount;
            }

            for (var i = tailStart; i < count; i++)
            {
                try
                {
                    TryIndexLoot(lootItems.GetByIndex(i));
                }
                catch
                {
                    // Ignore concurrent collection change.
                }
            }
        }

        _lastLootCount = count;

        // 2. Bounded incremental sweep across LootItems so static loose weapons/meds are discovered smoothly.
        if (_scanCursor >= count)
        {
            _scanCursor = 0;
        }

        var budget = Math.Min(MaxItemsPerTick, count);
        for (var step = 0; step < budget; step++)
        {
            try
            {
                TryIndexLoot(lootItems.GetByIndex(_scanCursor));
            }
            catch
            {
                // Ignore concurrent collection change.
            }

            _scanCursor++;
            if (_scanCursor >= count)
            {
                _scanCursor = 0;
            }
        }

        // 3. Lightly prune picked-up or destroyed entries with independent cursors per list.
        PruneSlice(Corpses, ref _corpsePruneCursor);
        PruneSlice(LooseWeaponsAndAmmo, ref _weaponPruneCursor);
        PruneSlice(LooseMeds, ref _medPruneCursor);
    }

    public static IReadOnlyList<Entry> GetCorpses()
    {
        TickIncremental();
        return Corpses;
    }

    public static IReadOnlyList<Entry> GetLooseWeaponsAndAmmo()
    {
        TickIncremental();
        return LooseWeaponsAndAmmo;
    }

    public static IReadOnlyList<Entry> GetLooseMeds()
    {
        TickIncremental();
        return LooseMeds;
    }

    private static void TryIndexLoot(LootItem loot)
    {
        if (loot == null)
        {
            return;
        }

        var corpse = loot.AsIl2Cpp<Corpse>();
        var item = corpse == null ? loot.Item : null;
        var isWeaponOrAmmo = corpse == null && item != null
            && (item.AsIl2Cpp<Weapon>() != null || item.AsIl2Cpp<Magazine>() != null || item.AsIl2Cpp<Ammo>() != null);
        var isMed = corpse == null && item.AsIl2Cpp<Meds>() != null;

        if (corpse == null && !isWeaponOrAmmo && !isMed)
        {
            return;
        }

        var go = loot.gameObject;
        if (go == null || !go.activeInHierarchy)
        {
            return;
        }

        var ptr = loot.Pointer;
        if (ptr == IntPtr.Zero)
        {
            return;
        }

        var id = !string.IsNullOrEmpty(loot.ItemId)
            ? loot.ItemId
            : $"{loot.name}_{ptr.ToInt64():X}";

        var pos = loot.transform.position;
        if (KnownByPtr.TryGetValue(ptr, out var existing))
        {
            existing.Loot = loot;
            existing.Corpse = corpse;
            existing.Position = pos;
            return;
        }

        var entry = new Entry
        {
            Id = id,
            Ptr = ptr,
            Loot = loot,
            Corpse = corpse,
            Position = pos
        };

        KnownByPtr[ptr] = entry;
        if (corpse != null)
        {
            Corpses.Add(entry);
        }
        else if (isWeaponOrAmmo)
        {
            LooseWeaponsAndAmmo.Add(entry);
        }
        else if (isMed)
        {
            LooseMeds.Add(entry);
        }
    }

    private static void PruneSlice(List<Entry> list, ref int cursor)
    {
        if (list.Count == 0)
        {
            return;
        }

        var checks = Math.Min(MaxPruneChecksPerTick, list.Count);
        for (var i = 0; i < checks && list.Count > 0; i++)
        {
            if (cursor >= list.Count)
            {
                cursor = 0;
            }

            var entry = list[cursor];
            var alive = false;
            try
            {
                alive = entry.Loot != null && entry.Loot.gameObject != null && entry.Loot.gameObject.activeInHierarchy;
                if (alive)
                {
                    entry.Position = entry.Loot.transform.position;
                }
            }
            catch
            {
                alive = false;
            }

            if (!alive)
            {
                KnownByPtr.Remove(entry.Ptr);
                var lastIdx = list.Count - 1;
                list[cursor] = list[lastIdx];
                list.RemoveAt(lastIdx);
            }
            else
            {
                cursor++;
            }
        }
    }
}
