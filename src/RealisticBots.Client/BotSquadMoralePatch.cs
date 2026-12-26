using System;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace RealisticBots.Client;

/// <summary>
/// Panic or Berserk reaction across squadmates when a boss or ally is killed.
/// Guards against non-death removals (extraction, despawn, cleanup).
/// </summary>
public sealed class BotSquadMoralePatch : ModulePatch
{
    private static readonly Random Rng = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotsGroup), nameof(BotsGroup.RemoveAlly));
    }

    [PatchPostfix]
    private static void Postfix(BotsGroup __instance, BotOwner ally)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.EnableAllyDeathMorale.Value)
        {
            return;
        }

        if (__instance == null || ally == null || !ally.IsDead)
        {
            return;
        }

        try
        {
            var wasBoss = ally.Boss?.IamBoss == true;
            var count = __instance.MembersCount;
            if (count <= 0)
            {
                return;
            }

            var deadPos = ally.Position;
            for (var i = 0; i < count; i++)
            {
                var member = __instance.Member(i);
                if (member == null || member.IsDead || ReferenceEquals(member, ally))
                {
                    continue;
                }

                if ((member.Position - deadPos).sqrMagnitude > 45f * 45f)
                {
                    continue;
                }

                var role = member.Profile?.Info?.Settings?.Role.ToString()?.ToLowerInvariant() ?? string.Empty;
                var ahc = member.HealthController as ActiveHealthController;

                if (wasBoss)
                {
                    BotVoiceMap.TrySpeak(member, VoiceSituation.BossDown, 2.5f, force: true);
                    if (role is "followergluharassault" or "followergluharscout" or "followergluharsecurity" or "bosskilla" or "bosstagilla")
                    {
                        ahc?.AddEffect<ActiveHealthController.Berserk>(EBodyPart.Head, 0f, 25f, 5f, 1f, null);
                        BotVoiceMap.TrySpeak(member, VoiceSituation.Berserk, 3f, force: true);
                    }
                    else
                    {
                        ahc?.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 45f, 5f, 1f, null);
                        BotFleeController.TriggerFlee(member, deadPos, 10f, "boss killed panic");
                    }
                }
                else if (Rng.NextDouble() < 0.45)
                {
                    BotVoiceMap.TrySpeak(member, VoiceSituation.AllyDown, 4f);
                    ahc?.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 25f, 5f, 1f, null);
                    if (BotFleeController.IsCowardRole(role) && Rng.NextDouble() < 0.40)
                    {
                        BotFleeController.TriggerFlee(member, deadPos, 7f, "ally killed panic");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"Squad morale patch failed: {ex.Message}");
            }
        }
    }
}
