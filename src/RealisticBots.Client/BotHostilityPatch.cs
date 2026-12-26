using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace RealisticBots.Client;

/// <summary>
/// Client-side safety net ensuring opposing PMC factions (pmcBEAR vs pmcUSEC) and PMCs vs Scavs
/// always evaluate as Hostile/Enemy in EFT 1.3.5's BotHostilityService, even on maps whose
/// backend hostility tables omit or randomize faction hostility. Own squadmates remain protected
/// because BotGroupHostility checks IsOwnedGroupMember before evaluating hostility rules.
/// </summary>
public sealed class BotPmcFactionHostilityPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(BackendAdditionalHostilityMainCheckHostilityRule),
            nameof(BackendAdditionalHostilityMainCheckHostilityRule.EvaluateHostility),
            [typeof(BotGroupInnerHostilityData), typeof(BotHostilityData)]);
    }

    [PatchPostfix]
    private static void Postfix(
        BotGroupInnerHostilityData botGroupHostilityData,
        BotHostilityData botHostilityData,
        ref BotHostilityStatus __result)
    {
        if (!RealisticBotsClientPlugin.EnablePlugin.Value
            || !RealisticBotsClientPlugin.EnablePmcFactionHostility.Value
            || __result == BotHostilityStatus.Enemy
            || __result == BotHostilityStatus.DeadTarget
            || botGroupHostilityData == null
            || botHostilityData == null)
        {
            return;
        }

        try
        {
            var groupRole = botGroupHostilityData._InitialBotRole_k__BackingField;
            var targetRole = botHostilityData.Role;

            // Opposing PMC factions ALWAYS fight each other.
            if ((groupRole == WildSpawnType.pmcBEAR && targetRole == WildSpawnType.pmcUSEC)
                || (groupRole == WildSpawnType.pmcUSEC && targetRole == WildSpawnType.pmcBEAR))
            {
                __result = BotHostilityStatus.Enemy;
                return;
            }

            // PMCs and regular scavs are always mutually hostile.
            var groupIsPmc = groupRole == WildSpawnType.pmcBEAR || groupRole == WildSpawnType.pmcUSEC;
            var targetIsPmc = targetRole == WildSpawnType.pmcBEAR || targetRole == WildSpawnType.pmcUSEC;
            var groupIsScav = groupRole == WildSpawnType.assault || groupRole == WildSpawnType.assaultGroup;
            var targetIsScav = targetRole == WildSpawnType.assault || targetRole == WildSpawnType.assaultGroup;

            if ((groupIsPmc && targetIsScav) || (groupIsScav && targetIsPmc))
            {
                __result = BotHostilityStatus.Enemy;
            }
        }
        catch
        {
            // Keep hostility evaluation resilient.
        }
    }
}
