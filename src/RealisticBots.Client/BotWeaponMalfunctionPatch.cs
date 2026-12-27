using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Makes weapon durability and sustained-fire overheating genuinely matter for AI bots:
/// - Applies strictly to AI bots (player.IsAI == true), never altering human player malfunction odds.
/// - Leaves pristine weapons (>=93% durability and cool) untouched.
/// - Scales realistic per-shot malfunction floors for worn weapons (e.g. beat-up 40-70% Scav guns)
///   and overheated barrels so EFT's native MalfunctionLayer (BigBrain priority 78) clears real jams.
/// - Enforces an 18-second per-bot cooldown after a jam so worn weapons never lock a bot into
///   consecutive back-to-back jams.
/// </summary>
public static class BotWeaponMalfunctionHelper
{
    private static readonly Dictionary<int, float> NextJamAllowedByPlayerId = new(32);

    static BotWeaponMalfunctionHelper()
    {
        BotStateRegistry.RegisterClearAction(() => NextJamAllowedByPlayerId.Clear());
    }

    public static bool IsOnJamCooldown(int playerId)
    {
        return NextJamAllowedByPlayerId.TryGetValue(playerId, out var nextAllowed) && Time.time < nextAllowed;
    }

    public static void RecordJamTriggered(int playerId)
    {
        if (NextJamAllowedByPlayerId.Count >= 128)
        {
            NextJamAllowedByPlayerId.Clear();
        }

        NextJamAllowedByPlayerId[playerId] = Time.time + 18f;
    }

    public static float ComputeWearMalfunctionFloor(Weapon weapon, float overheat)
    {
        if (weapon == null || !weapon.AllowMalfunction)
        {
            return 0f;
        }

        var repairable = weapon.Repairable;
        if (repairable == null)
        {
            return 0f;
        }

        var templateDur = repairable.TemplateDurability > 0 ? (float)repairable.TemplateDurability : 100f;
        var durRatio = Mathf.Clamp01(repairable.Durability / templateDur);

        if (durRatio >= 0.93f && overheat < 110f)
        {
            return 0f;
        }

        var baseChance = 0f;
        if (durRatio < 0.93f)
        {
            if (durRatio >= 0.75f)
            {
                baseChance = Mathf.Lerp(0.010f, 0.002f, (durRatio - 0.75f) / 0.18f);
            }
            else if (durRatio >= 0.50f)
            {
                baseChance = Mathf.Lerp(0.030f, 0.010f, (durRatio - 0.50f) / 0.25f);
            }
            else
            {
                baseChance = Mathf.Lerp(0.060f, 0.030f, Mathf.Clamp01(durRatio / 0.50f));
            }
        }

        if (overheat > 110f)
        {
            baseChance += Mathf.Clamp((overheat - 110f) * 0.0005f, 0f, 0.035f);
        }

        var mult = Mathf.Clamp(RealisticBotsClientPlugin.BotMalfunctionChanceMultiplier.Value, 0.25f, 3.0f);
        return Mathf.Clamp(baseChance * mult, 0f, 0.12f);
    }
}

[HarmonyPatch(typeof(Player.FirearmController), nameof(Player.FirearmController.GetTotalMalfunctionChance))]
public static class BotWearMalfunctionChancePatch
{
    private static readonly FieldInfo PlayerField = BotReflectionHelper.FindFieldByType(typeof(Player.FirearmController), typeof(Player));

    private static void Postfix(Player.FirearmController __instance, float overheat, ref float __result)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableWearWeaponMalfunctions.Value
            || __instance == null)
        {
            return;
        }

        try
        {
            var player = BotReflectionHelper.ReadField<Player>(__instance, PlayerField);
            if (player == null || !player.IsAI)
            {
                return;
            }

            if (BotWeaponMalfunctionHelper.IsOnJamCooldown(player.Id))
            {
                __result = 0f;
                return;
            }

            var floorChance = BotWeaponMalfunctionHelper.ComputeWearMalfunctionFloor(__instance.Weapon, overheat);
            if (floorChance > __result)
            {
                __result = floorChance;
            }
        }
        catch
        {
            // Never disrupt firearm firing calculations.
        }
    }
}

[HarmonyPatch(typeof(BotMalfunctionData), nameof(BotMalfunctionData.ValidateMalfunction))]
public static class BotMalfunctionValidatedPatch
{
    private static readonly FieldInfo OwnerField = BotReflectionHelper.FindFieldByType(typeof(BotMalfunctionData), typeof(BotOwner));
    private static readonly FieldInfo IgnoreMalfField = typeof(BotMalfunctionData).GetField("_ignoreMalfunction", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    private static void Prefix(BotMalfunctionData __instance)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableWearWeaponMalfunctions.Value
            || __instance == null)
        {
            return;
        }

        try
        {
            var bot = BotReflectionHelper.ReadBotOwner(__instance, OwnerField);
            var player = bot?.GetPlayer;
            if (bot == null || bot.IsDead || player == null || !player.IsAI)
            {
                return;
            }

            if (BotWeaponMalfunctionHelper.IsOnJamCooldown(player.Id))
            {
                return;
            }

            var weapon = bot.WeaponManager?.CurrentWeapon;
            if (weapon?.Repairable == null || !weapon.AllowMalfunction)
            {
                return;
            }

            var templateDur = weapon.Repairable.TemplateDurability > 0 ? (float)weapon.Repairable.TemplateDurability : 100f;
            if (weapon.Repairable.Durability / templateDur < 0.93f)
            {
                IgnoreMalfField?.SetValue(__instance, false);
            }
        }
        catch
        {
            // Keep validation prefix safe.
        }
    }

    private static void Postfix(BotMalfunctionData __instance, Weapon.EMalfunctionState malfState, bool __result)
    {
        if (!__result || __instance == null)
        {
            return;
        }

        try
        {
            var bot = BotReflectionHelper.ReadBotOwner(__instance, OwnerField);
            var player = bot?.GetPlayer;
            if (bot == null || player == null)
            {
                return;
            }

            BotWeaponMalfunctionHelper.RecordJamTriggered(player.Id);
            BotVoiceMap.TrySpeak(bot, VoiceSituation.WeaponJammed, 5f, force: true);

            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                var role = BotFleeController.GetLowerRole(bot);
                var dur = bot.WeaponManager?.CurrentWeapon?.Repairable?.Durability ?? -1f;
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"[WeaponMalfunction] '{role}' jammed ({malfState}, dur={dur:0.0}).");
            }
        }
        catch
        {
            // Keep callback safe.
        }
    }
}
