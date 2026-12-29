using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using SPTushonka.Reflection.Patching;

namespace RealisticBots.Client;

/// <summary>
/// Safe IL2CPP runtime cast helper. In Il2CppInterop, managed wrappers created for base types
/// (Item, LootItem, AbstractHandsController) or interfaces (IPlayer, IAIData, IHealthController)
/// return false/null on C# `is`/`as` checks; TryCast&lt;T&gt;() checks the real native IL2CPP class.
/// </summary>
internal static class Il2CppCastExtensions
{
    public static T AsIl2Cpp<T>(this object obj) where T : Il2CppObjectBase
    {
        if (obj == null)
        {
            return null;
        }

        if (obj is T direct)
        {
            return direct;
        }

        return obj is Il2CppObjectBase il2cpp ? il2cpp.TryCast<T>() : null;
    }
}

/// <summary>
/// IL2CPP-safe per-bot state store keyed by BotOwner.Id (int) instead of ConditionalWeakTable&lt;BotOwner, T&gt;,
/// because Il2CppInterop can create distinct managed wrapper instances for the same native BotOwner pointer.
/// Cleared cleanly on every raid start via BotRaidResetPatch.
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
/// IL2CPP-safe native-pointer state store (e.g. for LookSensor) keyed by Il2CppObjectBase.Pointer.
/// </summary>
public sealed class BotPtrStateStore<T> where T : class, new()
{
    private readonly Dictionary<IntPtr, T> _map = new(32);

    public BotPtrStateStore()
    {
        BotStateRegistry.RegisterClearAction(Clear);
    }

    public T GetOrCreate(IntPtr ptr)
    {
        if (!_map.TryGetValue(ptr, out var value))
        {
            value = new T();
            _map[ptr] = value;
        }

        return value;
    }

    public void Clear() => _map.Clear();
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
        BotTacticalCombat.ResetRaid();
        BotAiLimiter.ResetRaid();
    }
}

public sealed class BotRaidResetPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(GameWorld), nameof(GameWorld.OnGameStarted));
    }

    [PatchPostfix]
    private static void Postfix()
    {
        BotStateRegistry.ResetRaid();
        ModCompatibility.RefreshDetection(isRaidStart: true);
    }
}
