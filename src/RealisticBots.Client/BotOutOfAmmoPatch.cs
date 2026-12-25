using System;
using System.Runtime.CompilerServices;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;

namespace RealisticBots.Client;

/// <summary>
/// Makes bots react realistically when running out of magazines/ammo (panic/retreat + phrase)
/// and adds stress tremor when scavs/Reshala/raiders reload under fire.
/// </summary>
[HarmonyPatch(typeof(BotReload), nameof(BotReload.GetMagazineForReload))]
public static class BotOutOfAmmoPatch
{
    private sealed class AmmoState
    {
        public bool AnnouncedEmpty;
    }

    private static readonly ConditionalWeakTable<BotOwner, AmmoState> States = new();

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

        if (!__instance.NoAmmoForReloadCached && bot.WeaponManager?.HaveBullets == true)
        {
            return;
        }

        var state = States.GetOrCreateValue(bot);
        if (state.AnnouncedEmpty)
        {
            return;
        }

        state.AnnouncedEmpty = true;

        try
        {
            var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
            bot.Memory.ShallRunIfNoAmmo = true;
            bot.BotTalk?.TrySay(EPhraseTrigger.OnOutOfAmmo);

            if (role is not ("bosstagilla" or "bosstagillaagro" or "bosskilla" or "bosskillaagro" or "bosskolontay"))
            {
                bot.Memory.SetPanicPoint(new PlaceForCheck(bot.Position, PlaceForCheckType.danger), true);
            }

            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo($"Bot '{role}' ran out of ammo -> ShallRunIfNoAmmo + OnOutOfAmmo.");
            }
        }
        catch (Exception ex)
        {
            RealisticBotsClientPlugin.Log.LogWarning($"Failed out-of-ammo panic reaction: {ex.Message}");
        }
    }
}

[HarmonyPatch(typeof(BotReload), nameof(BotReload.Reload))]
public static class BotReloadStressPatch
{
    private static readonly Random Rng = new();

    private static void Postfix(BotReload __instance)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.EnableCombatMorale.Value)
        {
            return;
        }

        var bot = __instance?._owner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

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
