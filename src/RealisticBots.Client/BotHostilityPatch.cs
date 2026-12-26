using EFT;
using HarmonyLib;

namespace RealisticBots.Client;

/// <summary>
/// Client-side safety net ensuring opposing PMC factions (pmcBEAR vs pmcUSEC) and PMCs vs Scavs
/// always evaluate as hostile in EFT 0.16.9's BotsGroup.IsPlayerEnemy, even on maps whose backend
/// hostility tables omit or randomize faction hostility. Own squadmates and explicit allies remain
/// protected via BotsGroup reference and IsAlly checks.
/// </summary>
[HarmonyPatch(typeof(BotsGroup), nameof(BotsGroup.IsPlayerEnemy))]
public static class BotPmcFactionHostilityPatch
{
    private static void Postfix(BotsGroup __instance, IPlayer player, ref bool __result)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value
            || !RealisticBotsClientPlugin.EnablePmcFactionHostility.Value
            || __result
            || __instance == null
            || player == null)
        {
            return;
        }

        try
        {
            if (player.HealthController?.IsAlive != true)
            {
                return;
            }

            // Never mark explicit allies or own squadmates as enemies.
            if (__instance.IsAlly(player))
            {
                return;
            }

            if (player.AIData?.IsAI != true)
            {
                return;
            }

            var targetBot = player.AIData.BotOwner;
            if (targetBot == null || ReferenceEquals(targetBot.BotsGroup, __instance))
            {
                return;
            }

            var settings = targetBot.Profile?.Info?.Settings;
            if (settings == null)
            {
                return;
            }

            var groupRole = __instance.InitialBotType;
            var targetRole = settings.Role;

            // Opposing PMC factions ALWAYS fight each other.
            if ((groupRole == WildSpawnType.pmcBEAR && targetRole == WildSpawnType.pmcUSEC)
                || (groupRole == WildSpawnType.pmcUSEC && targetRole == WildSpawnType.pmcBEAR))
            {
                __result = true;
                return;
            }

            // PMCs and regular scavs are always mutually hostile.
            var groupIsPmc = groupRole == WildSpawnType.pmcBEAR || groupRole == WildSpawnType.pmcUSEC;
            var targetIsPmc = targetRole == WildSpawnType.pmcBEAR || targetRole == WildSpawnType.pmcUSEC;
            var groupIsScav = groupRole == WildSpawnType.assault || groupRole == WildSpawnType.assaultGroup;
            var targetIsScav = targetRole == WildSpawnType.assault || targetRole == WildSpawnType.assaultGroup;

            if ((groupIsPmc && targetIsScav) || (groupIsScav && targetIsPmc))
            {
                __result = true;
            }
        }
        catch
        {
            // Keep hostility evaluation resilient.
        }
    }
}
