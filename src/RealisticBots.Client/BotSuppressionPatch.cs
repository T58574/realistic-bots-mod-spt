using System;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Realistic suppression reaction when gunfire whizzes close to a bot (BotMemory.SetUnderFire).
/// Applies brief tremor and contextual cover/suppression callouts to scavs, Reshala, and guards
/// without spamming.
/// </summary>
public sealed class BotSuppressionPatch : ModulePatch
{
    private sealed class SuppressionState
    {
        public float NextAllowedTime;
    }

    private static readonly System.Random Rng = new();
    private static readonly BotIdStateStore<SuppressionState> States = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotMemory), nameof(BotMemory.SetUnderFire));
    }

    [PatchPostfix]
    private static void Postfix(BotMemory __instance, IPlayer source)
    {
        if (!ModCompatibility.ShouldRunBotAi
            || !RealisticBotsClientPlugin.EnableCombatMorale.Value
            || !RealisticBotsClientPlugin.EnableSuppressionMorale.Value)
        {
            return;
        }

        var bot = __instance?._owner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

        if (source != null)
        {
            BotTargetPriorityTracker.RecordGlobalShot(source, isUnsuppressed: false);
            BotTargetPriorityTracker.RecordEnemyShotNearBot(bot, source, 0f);
        }

        var now = Time.time;
        var state = States.GetOrCreate(bot);
        if (now < state.NextAllowedTime)
        {
            return;
        }

        state.NextAllowedTime = now + 10f;

        var role = bot.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
        if (!BotFleeController.IsCowardRole(role) && role is not ("followerbully" or "followerkojaniy" or "followerboar"))
        {
            BotVoiceMap.TrySpeak(bot, VoiceSituation.Suppressed, 9f);
            return;
        }

        try
        {
            var ahc = bot.HealthController.AsIl2Cpp<ActiveHealthController>();
            if (Rng.NextDouble() < 0.55 && ahc != null)
            {
                ahc.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 15f, 4f, 1f, null);
                if (RealisticBotsClientPlugin.DebugLogging.Value)
                {
                    RealisticBotsClientPlugin.Log.LogInfo($"Suppression [Tremor] triggered on '{role}'.");
                }
            }

            BotVoiceMap.TrySpeak(bot, VoiceSituation.Suppressed, 7f);
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"Suppression reaction failed: {ex.Message}");
            }
        }
    }
}
