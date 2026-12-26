using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace RealisticBots.Client;

public sealed class BotSpawnEffectsPatch : ModulePatch
{
    private sealed class AppliedMarker
    {
        public bool Applied;
    }

    private static readonly Random Rng = new();
    private static readonly BotIdStateStore<AppliedMarker> AppliedBots = new();

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotOwner), nameof(BotOwner.PostActivate));
    }

    [PatchPostfix]
    private static void Postfix(BotOwner __instance)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value || !RealisticBotsClientPlugin.EnableSpawnEffects.Value)
        {
            return;
        }

        if (__instance == null || __instance.IsDead)
        {
            return;
        }

        var marker = AppliedBots.GetOrCreate(__instance);
        if (marker.Applied)
        {
            return;
        }

        marker.Applied = true;

        var ahc = __instance.HealthController as ActiveHealthController;
        if (ahc == null)
        {
            return;
        }

        var role = __instance.Profile?.Info?.Settings?.Role.ToString();
        if (string.IsNullOrEmpty(role))
        {
            return;
        }

        try
        {
            ApplyForRole(ahc, role);
        }
        catch (Exception ex)
        {
            RealisticBotsClientPlugin.Log.LogWarning($"Failed applying spawn effects for '{role}': {ex.Message}");
        }
    }

    private static void ApplyForRole(ActiveHealthController ahc, string role)
    {
        var applied = new List<string>();
        var lower = role.ToLowerInvariant();

        switch (lower)
        {
            case "assault":
            case "cursedassault":
            case "crazyassaultevent":
                if (Roll(RealisticBotsClientPlugin.ScavPainChance.Value))
                {
                    ahc.DoPain(PickRandomTorso(), 0f, 300f, 30f, 0.5f);
                    applied.Add("Pain");
                }

                if (Roll(RealisticBotsClientPlugin.ScavContusionChance.Value))
                {
                    ahc.DoContusion(25f, 0.4f);
                    applied.Add("Contusion");
                }

                if (Roll(RealisticBotsClientPlugin.ScavTremorChance.Value))
                {
                    ahc.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 300f, 30f, 1f, null);
                    applied.Add("Tremor");
                }

                if (Roll(RealisticBotsClientPlugin.ScavArmFractureChance.Value))
                {
                    ahc.DoFracture(PickRandomArm());
                    applied.Add("ArmFracture");
                }

                if (Roll(RealisticBotsClientPlugin.ScavLightBleedChance.Value))
                {
                    ahc.DoBleed(false, PickRandomArm());
                    applied.Add("LightBleed");
                }

                break;

            case "marksman":
                if (Roll(RealisticBotsClientPlugin.ScavContusionChance.Value))
                {
                    ahc.DoContusion(25f, 0.4f);
                    applied.Add("Contusion");
                }

                if (Roll(RealisticBotsClientPlugin.ScavTremorChance.Value))
                {
                    ahc.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 300f, 30f, 1f, null);
                    applied.Add("Tremor");
                }

                if (Roll(RealisticBotsClientPlugin.ScavPainChance.Value * 0.7f))
                {
                    ahc.DoPain(PickRandomTorso(), 0f, 300f, 30f, 0.4f);
                    applied.Add("Pain");
                }

                break;

            case "pmcbear":
            case "pmcusec":
                if (Roll(RealisticBotsClientPlugin.PmcPainkillerChance.Value))
                {
                    ahc.DoPainKiller();
                    applied.Add("PainKiller");
                }

                break;

            case "pmcbot":
                if (Roll(RealisticBotsClientPlugin.BossContusionChance.Value))
                {
                    ahc.DoContusion(30f, 0.45f);
                    applied.Add("Contusion");
                }

                if (Roll(RealisticBotsClientPlugin.BossTremorChance.Value * 0.75f))
                {
                    ahc.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 240f, 25f, 1f, null);
                    applied.Add("Tremor");
                }

                break;

            case "exusec":
            case "bosskilla":
            case "bosskillaagro":
            case "bosskojaniy":
                if (Roll(RealisticBotsClientPlugin.BossContusionChance.Value))
                {
                    ahc.DoContusion(30f, 0.45f);
                    applied.Add("Contusion");
                }

                break;

            case "bosstagilla":
            case "bosstagillaagro":
                if (Roll(RealisticBotsClientPlugin.BossContusionChance.Value))
                {
                    ahc.DoContusion(30f, 0.45f);
                    applied.Add("Contusion");
                }

                if (Roll(RealisticBotsClientPlugin.BossTremorChance.Value))
                {
                    ahc.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 240f, 25f, 1f, null);
                    applied.Add("Tremor");
                }

                break;

            case "bosspartisan":
            case "bosssanitar":
            case "followersanitar":
                if (Roll(RealisticBotsClientPlugin.BossTremorChance.Value))
                {
                    ahc.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 240f, 25f, 1f, null);
                    applied.Add("Tremor");
                }

                break;

            case "sectantwarrior":
            case "sectantpriest":
            case "sectantoni":
            case "sectantpredvestnik":
            case "sectantprizrak":
                if (Roll(RealisticBotsClientPlugin.CultistContusionChance.Value))
                {
                    ahc.DoContusion(25f, 0.45f);
                    applied.Add("Contusion");
                }

                if (Roll(RealisticBotsClientPlugin.CultistTremorChance.Value))
                {
                    ahc.AddEffect<ActiveHealthController.Tremor>(EBodyPart.Head, 0f, 240f, 25f, 1f, null);
                    applied.Add("Tremor");
                }

                if (Roll(RealisticBotsClientPlugin.CultistLightBleedChance.Value))
                {
                    ahc.DoBleed(false, PickRandomArm());
                    applied.Add("LightBleed");
                }

                break;
        }

        if (applied.Count > 0 && RealisticBotsClientPlugin.DebugLogging.Value)
        {
            RealisticBotsClientPlugin.Log.LogInfo($"Applied [{string.Join(", ", applied)}] to bot '{role}'.");
        }
    }

    private static bool Roll(float chance) => chance > 0f && Rng.NextDouble() < chance;

    private static EBodyPart PickRandomArm() => Rng.Next(2) == 0 ? EBodyPart.LeftArm : EBodyPart.RightArm;

    private static EBodyPart PickRandomTorso() => Rng.Next(2) == 0 ? EBodyPart.Chest : EBodyPart.Stomach;
}
