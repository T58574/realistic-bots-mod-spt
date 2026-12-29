using System;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Directly switches bots to the exact equipped firearm slot that actually has ammo
/// (FirstPrimary -> SecondPrimary -> Holster), eliminating vanilla EFT's dry rifle
/// ping-pong loop when a loaded pistol is sitting in Holster.
/// When ALL firearms are completely dry, hands off to BotFleeController.HandleDryNonMeleeBot
/// or switches to melee + Berserk for Tagilla/Killa/Kolontay.
/// </summary>
public sealed class BotNoAmmoSelectorPatch : ModulePatch
{
    private sealed class SwitchState
    {
        public float NextAllowedSwitchTime;
    }

    private static readonly BotIdStateStore<SwitchState> SwitchStates = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotWeaponSelector), nameof(BotWeaponSelector.TryChangeWeaponCauseNoAmmo));
    }

    [PatchPrefix]
    private static bool Prefix(BotWeaponSelector __instance)
    {
        if (!ModCompatibility.ShouldRunBotAi || !RealisticBotsClientPlugin.EnableOutOfAmmoPanic.Value)
        {
            return true;
        }

        var bot = __instance?._owner;
        if (bot == null || bot.IsDead || bot.WeaponManager == null || !bot.WeaponManager.IsReady)
        {
            return true;
        }

        // Never yank a bot off melee while actively charging in MeleeRush unless it actually found loaded ammo.
        if (BotFleeController.GetActiveIntent(bot) == BotMoraleIntent.MeleeRush
            && !BotFleeController.HasAnyAmmoLeft(bot, forceRefresh: false))
        {
            return false;
        }

        if (BotWeaponScavenger.TryFindBestLoadedWeaponSlot(bot, out var loadedSlot))
        {
            BotFleeController.ResetEmptyHandled(bot);

            var now = Time.time;
            var swState = SwitchStates.GetOrCreate(bot);
            if (now < swState.NextAllowedSwitchTime)
            {
                return false;
            }

            if (BotWeaponScavenger.TrySwitchToBestLoadedSlot(bot, out var switchedSlot))
            {
                swState.NextAllowedSwitchTime = now + 2.5f;
                BotVoiceMap.TrySpeak(bot, VoiceSituation.DrySwitchSidearm, 8f);

                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                    RealisticBotsClientPlugin.Log.LogInfo(
                        $"Smart dry switch on '{role}': {__instance.LastEquipmentSlot} -> {switchedSlot}.");
                }
            }

            return false;
        }

        HandleCompletelyDryBot(bot, __instance);
        return false;
    }

    internal static void HandleCompletelyDryBot(BotOwner bot, BotWeaponSelector selector)
    {
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var lowerRole = BotFleeController.GetLowerRole(bot);
        if (BotFleeController.IsMeleeRushRole(lowerRole))
        {
            BotFleeController.MarkEmptyHandled(bot);
            BotFleeController.TriggerMeleeRush(bot, 25f, "boss dry melee berserk", maxChaseDist: 36f, forceBerserk: true);
            return;
        }

        if (BotFleeController.TryTriggerDesperateMeleeRush(bot, selector, lowerRole))
        {
            return;
        }

        BotFleeController.HandleDryNonMeleeBot(bot, lowerRole);
    }
}

/// <summary>
/// Prevents vanilla EFT from switching BACK to a completely dry firearm (0 ammo in gun and 0 compatible ammo
/// in inventory) while the bot has another loaded weapon slot (e.g. prevents switching from loaded M9A3 back to dry AKMS/MP7).
/// </summary>
public sealed class BotPreventDrySlotSwitchPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotWeaponSelector), nameof(BotWeaponSelector.TryChangeToSlot));
    }

    [PatchPrefix]
    private static bool Prefix(BotWeaponSelector __instance, EquipmentSlot slot, ref bool __result)
    {
        if (!ModCompatibility.ShouldRunBotAi || !RealisticBotsClientPlugin.EnableOutOfAmmoPanic.Value)
        {
            return true;
        }

        if (slot is not (EquipmentSlot.FirstPrimaryWeapon or EquipmentSlot.SecondPrimaryWeapon or EquipmentSlot.Holster))
        {
            return true;
        }

        var bot = __instance?._owner;
        if (bot == null || bot.IsDead || bot.WeaponManager == null || !bot.WeaponManager.IsReady)
        {
            return true;
        }

        // Never yank a bot off melee while actively charging in MeleeRush unless it actually found loaded ammo.
        if (BotFleeController.GetActiveIntent(bot) == BotMoraleIntent.MeleeRush
            && !BotFleeController.HasAnyAmmoLeft(bot, forceRefresh: false))
        {
            __result = false;
            return false;
        }

        var equipment = bot.GetPlayer?.InventoryController?.Inventory?.Equipment;
        if (equipment == null)
        {
            return true;
        }

        var targetWeapon = equipment.GetSlot(slot)?.ContainedItem.AsIl2Cpp<Weapon>();
        if (targetWeapon != null
            && !BotWeaponScavenger.HasAmmoForWeapon(bot, targetWeapon))
        {
            if (BotWeaponScavenger.TryFindBestLoadedWeaponSlot(bot, out var loadedSlot))
            {
                if (loadedSlot != slot)
                {
                    // Block switching to a dry weapon when a loaded weapon exists in another slot.
                    __result = false;
                    return false;
                }
            }
            else
            {
                // ALL firearms are dry: block endless rifle <-> pistol ping-pong (and never yank a bot off melee!)
                // unless the bot currently holds nothing in its hands.
                var handsItem = bot.GetPlayer?.HandsController?.Item;
                if (handsItem != null)
                {
                    BotNoAmmoSelectorPatch.HandleCompletelyDryBot(bot, __instance);
                    __result = false;
                    return false;
                }
            }
        }

        return true;
    }
}

public sealed class BotOutOfAmmoPatch : ModulePatch
{
    private sealed class SwitchCooldownState
    {
        public float NextSwitchTime;
    }

    private static readonly BotIdStateStore<SwitchCooldownState> SwitchCooldowns = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotReload), nameof(BotReload.GetMagazineForReload));
    }

    [PatchPostfix]
    private static void Postfix(BotReload __instance, ref Magazine __result)
    {
        if (!ModCompatibility.ShouldRunBotAi || !RealisticBotsClientPlugin.EnableOutOfAmmoPanic.Value)
        {
            return;
        }

        if (__instance == null)
        {
            return;
        }

        // Never let a bot reload an empty 0-round magazine in an endless loop!
        if (__result != null && __result.Count <= 0)
        {
            __result = null;
        }

        if (__result != null)
        {
            return;
        }

        var bot = __instance._owner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

        if (BotFleeController.HasAnyAmmoLeft(bot, forceRefresh: true))
        {
            var now = Time.time;
            var cd = SwitchCooldowns.GetOrCreate(bot);
            if (now >= cd.NextSwitchTime && BotWeaponScavenger.TrySwitchToBestLoadedSlot(bot, out var switchedSlot))
            {
                cd.NextSwitchTime = now + 2.5f;
                BotVoiceMap.TrySpeak(bot, VoiceSituation.DrySwitchSidearm, 8f);
                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogInfo(
                        $"No-mag reload fallback switched '{BotFleeController.GetLowerRole(bot)}' -> {switchedSlot}.");
                }
            }
            else
            {
                BotVoiceMap.TrySpeak(bot, VoiceSituation.DrySwitchSidearm, 8f);
            }

            return;
        }

        BotNoAmmoSelectorPatch.HandleCompletelyDryBot(bot, bot.WeaponManager?.Selector);
    }
}

public sealed class BotReloadStressPatch : ModulePatch
{
    private sealed class ReloadStressState
    {
        public float NextAllowedTime;
        public string LastWeaponId;
        public int LastAmmoCount;
        public float LoopWindowStart;
        public int StaleReloadCount;
    }

    private static readonly System.Random Rng = new();
    private static readonly BotIdStateStore<ReloadStressState> States = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotReload), nameof(BotReload.Reload));
    }

    [PatchPostfix]
    private static void Postfix(BotReload __instance)
    {
        if (!ModCompatibility.ShouldRunBotAi)
        {
            return;
        }

        var bot = __instance?._owner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);

        // Reload-loop breaker: if a bot keeps reloading the same dry/stale weapon >= 3 times in 14s
        // without gaining ammo (or has no compatible ammo left for it), abort reload and switch to a loaded slot or disengage.
        if (RealisticBotsClientPlugin.EnableOutOfAmmoPanic.Value && bot.WeaponManager?.IsReady == true)
        {
            var curWeapon = bot.WeaponManager.CurrentWeapon.AsIl2Cpp<Weapon>();
            if (curWeapon != null)
            {
                var curAmmo = curWeapon.ChamberAmmoCount + curWeapon.GetCurrentMagazineCount();
                var wpnId = curWeapon.Id ?? string.Empty;
                var noCompatibleForCur = !BotWeaponScavenger.HasAmmoForWeapon(bot, curWeapon);

                if (noCompatibleForCur)
                {
                    BreakDryReloadLoop(bot, __instance, "no compatible mags in rig/pockets");
                    return;
                }

                if (wpnId == state.LastWeaponId && now - state.LoopWindowStart <= 14f && curAmmo <= state.LastAmmoCount && curAmmo == 0)
                {
                    state.StaleReloadCount++;
                    if (state.StaleReloadCount >= 3)
                    {
                        state.StaleReloadCount = 0;
                        state.LoopWindowStart = now;
                        BreakDryReloadLoop(bot, __instance, "repeated dry reload loop");
                        return;
                    }
                }
                else
                {
                    state.LastWeaponId = wpnId;
                    state.LastAmmoCount = curAmmo;
                    state.LoopWindowStart = now;
                    state.StaleReloadCount = curAmmo == 0 ? 1 : 0;
                }
            }
        }

        BotVoiceMap.TrySpeak(bot, VoiceSituation.Reloading, 14f);

        if (!RealisticBotsClientPlugin.EnableCombatMorale.Value)
        {
            return;
        }

        // Prevent tube-fed shotguns / revolvers (which call Reload() per shell) from rolling tremor 5-6x per reload.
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
            var ahc = bot.HealthController.AsIl2Cpp<ActiveHealthController>();
            if (ahc != null)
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

    private static void BreakDryReloadLoop(BotOwner bot, BotReload reload, string reason)
    {
        try
        {
            reload.TryStopReload();
            reload.NoAmmoForReloadCached = true;
        }
        catch
        {
            // Keep reload cancellation safe.
        }

        if (BotWeaponScavenger.TrySwitchToBestLoadedSlot(bot, out var switchedSlot))
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.DrySwitchSidearm, 8f);
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"Reload-loop breaker ({reason}) on '{BotFleeController.GetLowerRole(bot)}' -> switched to {switchedSlot}.");
            }
        }
        else if (!BotFleeController.HasAnyAmmoLeft(bot, forceRefresh: true))
        {
            BotNoAmmoSelectorPatch.HandleCompletelyDryBot(bot, bot.WeaponManager?.Selector);
        }
    }
}
