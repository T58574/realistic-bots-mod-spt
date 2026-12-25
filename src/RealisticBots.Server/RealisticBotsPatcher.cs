using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace RealisticBots.Server;

[Injectable(TypePriority = OnLoadOrder.PostLoad + 100)]
public class RealisticBotsPatcher(
    ISptLogger<RealisticBotsPatcher> logger,
    ModHelper modHelper,
    BotTable botTable,
    BotConfig botConfig) : IOnLoad
{
    private const string ConfigFileName = "config.json";

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var modPath = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        RealisticBotsConfig? config;

        try
        {
            config = modHelper.GetJsonDataFromFile<RealisticBotsConfig>(modPath, ConfigFileName);
        }
        catch (Exception ex)
        {
            logger.Error($"[RealisticBots] Failed to load {ConfigFileName}: {ex.Message}");
            return Task.CompletedTask;
        }

        if (config is null || !config.Enabled)
        {
            logger.Info("[RealisticBots] Mod is disabled in config.json.");
            return Task.CompletedTask;
        }

        var report = BotPatchEngine.Apply(botTable.Types, config);

        var finiteAmmoSummary = "unchanged";
        if (config.EnableFiniteAmmo)
        {
            var nextStacks = Math.Max(0, config.SecureContainerAmmoStackCount);
            var prevStacks = botConfig.SecureContainerAmmoStackCount;
            if (config.CapOnly)
            {
                nextStacks = Math.Min(prevStacks, nextStacks);
            }

            if (!config.DryRun)
            {
                botConfig.SecureContainerAmmoStackCount = nextStacks;
            }

            finiteAmmoSummary = $"{prevStacks}->{nextStacks} stacks";
        }

        if (config.DebugLogging)
        {
            foreach (var warning in report.Warnings)
            {
                logger.Warning($"[RealisticBots] {warning}");
            }

            foreach (var summary in report.RoleSummaries)
            {
                logger.Info($"[RealisticBots] {summary}");
            }
        }
        else if (report.Warnings.Count > 0)
        {
            logger.Warning($"[RealisticBots] {report.Warnings.Count} config warning(s) encountered. Set DebugLogging=true for details.");
        }

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.3.0";
        var modeLabel = config.DryRun ? "DRY-RUN" : "APPLIED";
        logger.Success(
            $"[RealisticBots] v{version} {modeLabel}: {report.TouchedRoles.Count} bot roles " +
            $"(HP: {report.HealthUpdated}, Energy/Hydration: {report.EnergyHydrationUpdated}, " +
            $"Difficulty: {report.DifficultyUpdated}, ReloadSkill: {report.ReloadSkillUpdated}, " +
            $"RandomDropOff: {report.RandomDropDisabled}, ReserveAmmo: {finiteAmmoSummary}, CapOnly: {config.CapOnly}).");

        return Task.CompletedTask;
    }
}
