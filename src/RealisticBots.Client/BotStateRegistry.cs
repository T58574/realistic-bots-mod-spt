using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;

namespace RealisticBots.Client;

/// <summary>
/// Fast per-bot state store keyed by BotOwner.Id (int), cleared cleanly on every raid start
/// via BotRaidResetPatch. Avoids ConditionalWeakTable allocation/lookup overhead on hot paths.
/// </summary>
public sealed class BotIdStateStore<T> where T : class, new()
{
    private readonly Dictionary<int, T> _map = new(32);

    public BotIdStateStore()
    {
        BotStateRegistry.RegisterClearAction(Clear);
    }

    public T GetOrCreate(BotOwner bot)
    {
        var id = bot.Id;
        if (!_map.TryGetValue(id, out var value))
        {
            value = new T();
            _map[id] = value;
        }

        return value;
    }

    public bool TryGet(BotOwner bot, out T value)
    {
        if (bot == null)
        {
            value = null;
            return false;
        }

        return _map.TryGetValue(bot.Id, out value);
    }

    public void Clear() => _map.Clear();
}

/// <summary>
/// Resolves obfuscated Mono EFT 4.1.x component fields (BotOwner, Player, WeaponPrefab) by field type
/// once at startup so Harmony patches never hardcode obfuscated Unicode member names.
/// </summary>
internal static class BotReflectionHelper
{
    private const BindingFlags HierarchyFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static FieldInfo FindFieldByType(Type startType, Type targetFieldType)
    {
        var cur = startType;
        while (cur != null && cur != typeof(object))
        {
            var fields = cur.GetFields(HierarchyFlags);
            for (var i = 0; i < fields.Length; i++)
            {
                if (fields[i].FieldType == targetFieldType)
                {
                    return fields[i];
                }
            }

            cur = cur.BaseType;
        }

        return null;
    }

    public static BotOwner ReadBotOwner(object instance, FieldInfo cachedField)
    {
        if (instance == null || cachedField == null)
        {
            return null;
        }

        try
        {
            return cachedField.GetValue(instance) as BotOwner;
        }
        catch
        {
            return null;
        }
    }

    public static T ReadField<T>(object instance, FieldInfo cachedField) where T : class
    {
        if (instance == null || cachedField == null)
        {
            return null;
        }

        try
        {
            return cachedField.GetValue(instance) as T;
        }
        catch
        {
            return null;
        }
    }
}

public static class BotStateRegistry
{
    private static readonly List<Action> ClearActions = new();

    public static void RegisterClearAction(Action action)
    {
        if (action != null)
        {
            ClearActions.Add(action);
        }
    }

    public static void ResetRaid()
    {
        for (var i = 0; i < ClearActions.Count; i++)
        {
            try
            {
                ClearActions[i]();
            }
            catch
            {
                // Keep raid start clean.
            }
        }

        BotCombatSoundTracker.Clear();
        BotFleeController.ResetRaid();
    }
}

[HarmonyPatch(typeof(GameWorld), nameof(GameWorld.OnGameStarted))]
public static class BotRaidResetPatch
{
    private static void Postfix()
    {
        BotStateRegistry.ResetRaid();
        ModCompatibility.RefreshDetection(isRaidStart: true);
    }
}
