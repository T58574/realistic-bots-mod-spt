using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace RealisticBots.Server;

[Injectable(TypePriority = OnLoadOrder.PostLoad + 100)]
public class RealisticBotsPatcher(
    ISptLogger<RealisticBotsPatcher> logger,
    ModHelper modHelper,
    BotTable botTable) : IOnLoad
{
    private const string ConfigFileName = "config.json";
    private const string BotReloadSkillName = "BotReload";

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

        var excluded = new HashSet<string>(config.ExcludedRoles, StringComparer.OrdinalIgnoreCase);
        var rolesCaseInsensitive = new Dictionary<string, BotType>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in botTable.Types)
        {
            rolesCaseInsensitive[key] = value;
        }

        var touchedRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var healthCount = 0;
        var hydrationEnergyCount = 0;
        var difficultyCount = 0;
        var reloadCount = 0;

        foreach (var (groupName, group) in config.Groups)
        {
            if (!group.Enabled)
            {
                continue;
            }

            foreach (var roleName in group.Roles)
            {
                if (excluded.Contains(roleName))
                {
                    continue;
                }

                if (!rolesCaseInsensitive.TryGetValue(roleName, out var botType))
                {
                    if (config.DebugLogging)
                    {
                        logger.Warning($"[RealisticBots] Group '{groupName}': role '{roleName}' not found in botTable.Types.");
                    }

                    continue;
                }

                config.RoleOverrides.TryGetValue(roleName, out var roleOverride);
                if (roleOverride?.Enabled == false)
                {
                    continue;
                }

                var effectiveBodyParts = MergeBodyParts(group.BodyParts, roleOverride?.BodyParts);
                var effectiveEnergy = roleOverride?.Energy ?? group.Energy;
                var effectiveHydration = roleOverride?.Hydration ?? group.Hydration;
                var effectiveReload = roleOverride?.NormalizeReloadSkill ?? group.NormalizeReloadSkill;
                var effectiveDifficulty = MergeDifficulty(group.Difficulty, roleOverride?.Difficulty);

                var changed = false;

                if (config.EnableHealthTweaks && effectiveBodyParts is not null && ApplyBodyParts(botType, effectiveBodyParts, config.CapOnly))
                {
                    healthCount++;
                    changed = true;
                }

                if (config.EnableEnergyHydrationTweaks && ApplyEnergyHydration(botType, effectiveEnergy, effectiveHydration, config.CapOnly))
                {
                    hydrationEnergyCount++;
                    changed = true;
                }

                if (config.EnableDifficultyTweaks && effectiveDifficulty is not null && ApplyDifficulty(botType, effectiveDifficulty))
                {
                    difficultyCount++;
                    changed = true;
                }

                if (config.EnableReloadSkillNormalization && effectiveReload && NormalizeReloadSkill(botType))
                {
                    reloadCount++;
                    changed = true;
                }

                if (changed)
                {
                    touchedRoles.Add(roleName);
                    if (config.DebugLogging)
                    {
                        logger.Info($"[RealisticBots] Patched role '{roleName}' (group '{groupName}').");
                    }
                }
            }
        }

        // Apply standalone role overrides for roles not listed in any group.
        foreach (var (roleName, roleOverride) in config.RoleOverrides)
        {
            if (excluded.Contains(roleName) || touchedRoles.Contains(roleName) || roleOverride.Enabled == false)
            {
                continue;
            }

            if (!rolesCaseInsensitive.TryGetValue(roleName, out var botType))
            {
                continue;
            }

            if (config.EnableHealthTweaks && roleOverride.BodyParts is not null && ApplyBodyParts(botType, roleOverride.BodyParts, config.CapOnly))
            {
                healthCount++;
                touchedRoles.Add(roleName);
            }

            if (config.EnableEnergyHydrationTweaks && ApplyEnergyHydration(botType, roleOverride.Energy, roleOverride.Hydration, config.CapOnly))
            {
                hydrationEnergyCount++;
                touchedRoles.Add(roleName);
            }

            if (config.EnableDifficultyTweaks && roleOverride.Difficulty is not null && ApplyDifficulty(botType, roleOverride.Difficulty))
            {
                difficultyCount++;
                touchedRoles.Add(roleName);
            }

            if (config.EnableReloadSkillNormalization && roleOverride.NormalizeReloadSkill == true && NormalizeReloadSkill(botType))
            {
                reloadCount++;
                touchedRoles.Add(roleName);
            }
        }

        logger.Success(
            $"[RealisticBots] Stage 1 applied to {touchedRoles.Count} bot roles " +
            $"(HP: {healthCount}, Energy/Hydration: {hydrationEnergyCount}, Difficulty: {difficultyCount}, ReloadSkill: {reloadCount}, CapOnly: {config.CapOnly}).");

        return Task.CompletedTask;
    }

    private static bool ApplyBodyParts(BotType botType, BodyPartsConfig target, bool capOnly)
    {
        if (botType.BotHealth?.BodyParts is null)
        {
            return false;
        }

        var changed = false;
        foreach (var part in botType.BotHealth.BodyParts)
        {
            changed |= ApplySingleValue(part.Head, target.Head, capOnly);
            changed |= ApplySingleValue(part.Chest, target.Chest, capOnly);
            changed |= ApplySingleValue(part.Stomach, target.Stomach, capOnly);
            changed |= ApplySingleValue(part.LeftArm, target.LeftArm, capOnly);
            changed |= ApplySingleValue(part.RightArm, target.RightArm, capOnly);
            changed |= ApplySingleValue(part.LeftLeg, target.LeftLeg, capOnly);
            changed |= ApplySingleValue(part.RightLeg, target.RightLeg, capOnly);
        }

        return changed;
    }

    private static bool ApplySingleValue(MinMax<double>? field, double? desired, bool capOnly)
    {
        if (field is null || !desired.HasValue)
        {
            return false;
        }

        var next = Math.Max(1, desired.Value);
        var newMin = capOnly ? Math.Min(field.Min, next) : next;
        var newMax = capOnly ? Math.Min(field.Max, next) : next;

        if (Math.Abs(field.Min - newMin) < 0.001 && Math.Abs(field.Max - newMax) < 0.001)
        {
            return false;
        }

        field.Min = newMin;
        field.Max = newMax;
        return true;
    }

    private static bool ApplyEnergyHydration(BotType botType, RangeConfig? energy, RangeConfig? hydration, bool capOnly)
    {
        if (botType.BotHealth is null)
        {
            return false;
        }

        var changed = false;
        if (energy is not null && botType.BotHealth.Energy is not null)
        {
            changed |= ApplyRange(botType.BotHealth.Energy, energy, capOnly);
        }

        if (hydration is not null && botType.BotHealth.Hydration is not null)
        {
            changed |= ApplyRange(botType.BotHealth.Hydration, hydration, capOnly);
        }

        return changed;
    }

    private static bool ApplyRange(MinMax<double> field, RangeConfig desired, bool capOnly)
    {
        var minVal = Math.Clamp(desired.Min, 1, 100);
        var maxVal = Math.Clamp(Math.Max(minVal, desired.Max), 1, 100);

        var newMin = capOnly ? Math.Min(field.Min, minVal) : minVal;
        var newMax = capOnly ? Math.Min(field.Max, maxVal) : maxVal;

        if (newMin > newMax)
        {
            newMin = newMax;
        }

        if (Math.Abs(field.Min - newMin) < 0.001 && Math.Abs(field.Max - newMax) < 0.001)
        {
            return false;
        }

        field.Min = newMin;
        field.Max = newMax;
        return true;
    }

    private static bool ApplyDifficulty(BotType botType, DifficultyLimitsConfig limits)
    {
        if (botType.BotDifficulty is null || botType.BotDifficulty.Count == 0)
        {
            return false;
        }

        var changed = false;
        foreach (var difficulty in botType.BotDifficulty.Values)
        {
            var core = difficulty.Core;
            if (core is not null)
            {
                if (limits.MaxVisibleDistance.HasValue && core.VisibleDistance.HasValue && core.VisibleDistance.Value > limits.MaxVisibleDistance.Value)
                {
                    core.VisibleDistance = limits.MaxVisibleDistance.Value;
                    changed = true;
                }

                if (limits.MaxVisibleAngle.HasValue && core.VisibleAngle.HasValue && core.VisibleAngle.Value > limits.MaxVisibleAngle.Value)
                {
                    core.VisibleAngle = limits.MaxVisibleAngle.Value;
                    changed = true;
                }

                if (limits.MaxHearingSense.HasValue && core.HearingSense.HasValue && core.HearingSense.Value > limits.MaxHearingSense.Value)
                {
                    core.HearingSense = limits.MaxHearingSense.Value;
                    changed = true;
                }

                if (limits.MinScatteringPerMeter.HasValue && core.ScatteringPerMeter.HasValue && core.ScatteringPerMeter.Value < limits.MinScatteringPerMeter.Value)
                {
                    core.ScatteringPerMeter = limits.MinScatteringPerMeter.Value;
                    changed = true;
                }

                if (limits.MinAccuracySpeed.HasValue && core.AccuratySpeed.HasValue && core.AccuratySpeed.Value < limits.MinAccuracySpeed.Value)
                {
                    core.AccuratySpeed = limits.MinAccuracySpeed.Value;
                    changed = true;
                }
            }

            var aiming = difficulty.Aiming;
            if (aiming is not null && limits.MinFirstContactAddSec.HasValue)
            {
                if (!aiming.FirstContactAddSec.HasValue || aiming.FirstContactAddSec.Value < limits.MinFirstContactAddSec.Value)
                {
                    aiming.FirstContactAddSec = limits.MinFirstContactAddSec.Value;
                    changed = true;
                }
            }

            var look = difficulty.Look;
            if (look is not null)
            {
                if (limits.MaxFarDistance.HasValue && look.FarDistance.HasValue && look.FarDistance.Value > limits.MaxFarDistance.Value)
                {
                    look.FarDistance = limits.MaxFarDistance.Value;
                    changed = true;
                }

                if (limits.DisableLookThroughGrass == true && look.LookThroughGrass == true)
                {
                    look.LookThroughGrass = false;
                    changed = true;
                }
            }
        }

        return changed;
    }

    private static bool NormalizeReloadSkill(BotType botType)
    {
        var common = botType.BotSkills?.Common;
        if (common is null)
        {
            return false;
        }

        return common.Remove(BotReloadSkillName);
    }

    private static BodyPartsConfig? MergeBodyParts(BodyPartsConfig? baseCfg, BodyPartsConfig? overrideCfg)
    {
        if (baseCfg is null && overrideCfg is null)
        {
            return null;
        }

        return new BodyPartsConfig
        {
            Head = overrideCfg?.Head ?? baseCfg?.Head,
            Chest = overrideCfg?.Chest ?? baseCfg?.Chest,
            Stomach = overrideCfg?.Stomach ?? baseCfg?.Stomach,
            LeftArm = overrideCfg?.LeftArm ?? baseCfg?.LeftArm,
            RightArm = overrideCfg?.RightArm ?? baseCfg?.RightArm,
            LeftLeg = overrideCfg?.LeftLeg ?? baseCfg?.LeftLeg,
            RightLeg = overrideCfg?.RightLeg ?? baseCfg?.RightLeg
        };
    }

    private static DifficultyLimitsConfig? MergeDifficulty(DifficultyLimitsConfig? baseCfg, DifficultyLimitsConfig? overrideCfg)
    {
        if (baseCfg is null && overrideCfg is null)
        {
            return null;
        }

        return new DifficultyLimitsConfig
        {
            MaxVisibleDistance = overrideCfg?.MaxVisibleDistance ?? baseCfg?.MaxVisibleDistance,
            MaxVisibleAngle = overrideCfg?.MaxVisibleAngle ?? baseCfg?.MaxVisibleAngle,
            MaxHearingSense = overrideCfg?.MaxHearingSense ?? baseCfg?.MaxHearingSense,
            MinScatteringPerMeter = overrideCfg?.MinScatteringPerMeter ?? baseCfg?.MinScatteringPerMeter,
            MinAccuracySpeed = overrideCfg?.MinAccuracySpeed ?? baseCfg?.MinAccuracySpeed,
            MinFirstContactAddSec = overrideCfg?.MinFirstContactAddSec ?? baseCfg?.MinFirstContactAddSec,
            MaxFarDistance = overrideCfg?.MaxFarDistance ?? baseCfg?.MaxFarDistance,
            DisableLookThroughGrass = overrideCfg?.DisableLookThroughGrass ?? baseCfg?.DisableLookThroughGrass
        };
    }
}
