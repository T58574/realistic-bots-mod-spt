using System;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace RealisticBots.Client;

/// <summary>
/// Panic or Berserk reaction across squadmates when a boss or ally is killed.
/// Hooks Player.OnDead so it fires strictly on real deaths in EFT 1.3.5.1 (IL2CPP).
/// </summary>
public sealed class BotSquadMoralePatch : ModulePatch
{
    private static readonly Random Rng = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player), nameof(Player.OnDead));
    }

    [PatchPostfix]
    private static void Postfix(Player __instance)
    {
        if (!ModCompatibility.ShouldRunBotAi)
        {
            return;
        }

        if (ModCompatibility.NeedsLootIndex)
        {
            BotLootIndex.NotifyDeathOccurred();
        }

        if (!RealisticBotsClientPlugin.EnableAllyDeathMorale.Value)
        {
            return;
        }

        var ally = __instance?.AIData?.BotOwner;
        var group = ally?.BotsGroup;
        if (ally == null || group == null)
        {
            return;
        }

        try
        {
            var wasBoss = ally.Boss?.IamBoss == true;
            var count = group.MembersCount;
            if (count <= 0)
            {
                return;
            }

            var deadPos = ally.Position;
            for (var i = 0; i < count; i++)
            {
                if (group.Member(i) is not BotOwner member || member.IsDead || ReferenceEquals(member, ally))
                {
                    continue;
                }

                if ((member.Position - deadPos).sqrMagnitude > 45f * 45f)
                {
                    continue;
                }

                var role = BotFleeController.GetLowerRole(member);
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
