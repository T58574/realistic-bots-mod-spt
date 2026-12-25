using EFT;
using HarmonyLib;
using UnityEngine;

namespace RealisticBots.Client;

/// <summary>
/// Scales incoming sound power in BotHearingSensor.OnSoundPlayed by sound type
/// (footsteps/doors vs silenced vs loud gunshots) and applies solid-wall occlusion
/// attenuation so bots don't hear footsteps through concrete walls while still
/// reacting normally to nearby open-air gunfire.
/// </summary>
[HarmonyPatch(typeof(BotHearingSensor), nameof(BotHearingSensor.OnSoundPlayed))]
public static class BotFairHearingPatch
{
    private static void Prefix(BotHearingSensor __instance, Vector3 position, ref float power, AISoundType type)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.EnableFairHearing.Value)
        {
            return;
        }

        var typeMult = type switch
        {
            AISoundType.step => RealisticBotsClientPlugin.StepHearingMultiplier.Value,
            AISoundType.silencedGun => RealisticBotsClientPlugin.SilencedGunHearingMultiplier.Value,
            AISoundType.gun => RealisticBotsClientPlugin.GunHearingMultiplier.Value,
            _ => RealisticBotsClientPlugin.StepHearingMultiplier.Value
        };

        power *= typeMult;

        if (__instance == null)
        {
            return;
        }

        var bot = __instance._botOwner;
        if (bot == null || bot.IsDead)
        {
            return;
        }

        // Dynamic headgear hearing modifier (active headset bonus vs deafening helmet penalty).
        power *= BotGearPerception.GetHearingModifier(bot, type);

        if (!RealisticBotsClientPlugin.EnableWallOcclusionHearing.Value)
        {
            return;
        }

        var headPos = bot.Position + Vector3.up * 1.45f;
        var soundPos = position + Vector3.up * 0.6f;
        var sqrDist = (soundPos - headPos).sqrMagnitude;

        // Skip point-blank (<2m) and very distant (>90m) sounds to avoid unnecessary raycasts.
        if (sqrDist < 4f || sqrDist > 8100f)
        {
            return;
        }

        if (Physics.Linecast(headPos, soundPos, LayersMaskController.HighPolyWithTerrainMask))
        {
            power *= RealisticBotsClientPlugin.WallOcclusionMultiplier.Value;
        }
    }
}
