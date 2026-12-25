using System;
using System.Runtime.CompilerServices;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Preserves sidearm switching when a bot still has compatible ammo in another weapon slot.
/// When ALL firearms are completely dry, stops endless weapon swapping and hands off to
/// BotFleeController.HandleDryNonMeleeBot (seek loaded weapon -> extract -> surrender -> cover flee),
/// or switches to melee + Berserk for Tagilla/Killa/Kolontay.
/// </summary>
[HarmonyPatch(typeof(BotWeaponSelector), nameof(BotWeaponSelector.TryChangeWeaponCauseNoAmmo))]
public static class BotNoAmmoSelectorPatch
{
    private static bool Prefix(BotWeaponSelector __instance)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.EnableOutOfAmmoPanic.Value)
        {
            return true;
        }

        var bot = __instance?._owner;
        if (bot == null || bot.IsDead)
        {
            return true;
        }

        if (BotFleeController.HasAnyAmmoLeft(bot))
        {
            BotFleeController.ResetEmptyHandled(bot);
            BotVoiceMap.TrySpeak(bot, VoiceSituation.DrySwitchSidearm, 4f);
            return true;
        }

        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        if (BotFleeController.IsMeleeRushRole(role))
        {
            if (BotFleeController.MarkEmptyHandled(bot))
            {
                __instance.ChangeToMelee();
                if (bot.HealthController is ActiveHealthController ahc)
                {
                    ahc.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 30f, 5f, 1f, null);
                }

                BotVoiceMap.TrySpeak(bot, VoiceSituation.MeleeRush, 3f, force: true);
            }

            return false;
        }

        BotFleeController.HandleDryNonMeleeBot(bot, role);
        return false;
    }
}

[HarmonyPatch(typeof(BotReload), nameof(BotReload.GetMagazineForReload))]
public static class BotOutOfAmmoPatch
{
    private static void Postfix(BotReload __instance, Magazine __result)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.EnableOutOfAmmoPanic.Value)
        {
            return;
        }

        if (__result != null || __instance == null)
        {
            return;
        }

        var bot = __instance._owner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

        if (BotFleeController.HasAnyAmmoLeft(bot))
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.DrySwitchSidearm, 4f);
            return;
        }

        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        if (BotFleeController.IsMeleeRushRole(role))
        {
            return;
        }

        BotFleeController.HandleDryNonMeleeBot(bot, role);
    }
}

[HarmonyPatch(typeof(BotReload), nameof(BotReload.Reload))]
public static class BotReloadStressPatch
{
    private sealed class ReloadStressState
    {
        public float NextAllowedTime;
    }

    private static readonly System.Random Rng = new();
    private static readonly ConditionalWeakTable<BotOwner, ReloadStressState> States = new();

    private static void Postfix(BotReload __instance)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value)
        {
            return;
        }

        var bot = __instance?._owner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

        BotVoiceMap.TrySpeak(bot, VoiceSituation.Reloading, 14f);

        if (!RealisticBotsClientPlugin.EnableCombatMorale.Value)
        {
            return;
        }

        // Prevent tube-fed shotguns / revolvers (which call Reload() per shell) from rolling tremor 5-6x per reload.
        var now = Time.time;
        var state = States.GetOrCreateValue(bot);
        if (now < state.NextAllowedTime)
        {
            return;
        }

        state.NextAllowedTime = now + 12f;

        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant();
        if (role is not ("assault" or "marksman" or "cursedassault" or "bossbully" or "pmcbot"))
        {
            return;
        }

        var chance = RealisticBotsClientPlugin.ScavReloadTremorChance.Value;
        if (chance <= 0f || Rng.NextDouble() >= chance)
        {
            return;
        }

        try
        {
            if (bot.HealthController is ActiveHealthController ahc)
            {
                ahc.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 20f, 5f, 1f, null);
                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogInfo($"Reload stress [Tremor] triggered on '{role}'.");
                }
            }
        }
        catch (Exception ex)
        {
            RealisticBotsClientPlugin.Log.LogWarning($"Failed reload stress tremor: {ex.Message}");
        }
    }
}
