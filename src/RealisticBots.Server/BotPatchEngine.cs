using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace RealisticBots.Server;

public sealed class PatchReport
{
    public HashSet<string> TouchedRoles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int HealthUpdated { get; set; }
    public int EnergyHydrationUpdated { get; set; }
    public int DifficultyUpdated { get; set; }
    public int ReloadSkillUpdated { get; set; }
    public int RandomDropDisabled { get; set; }
    public List<string> Warnings { get; } = [];
    public List<string> RoleSummaries { get; } = [];
}

public static class BotPatchEngine
{
    public const string BotReloadSkillName = "BotReload";

    public static PatchReport Apply(
        IDictionary<string, BotType?> botTypes,
        RealisticBotsConfig config)
    {
        var report = new PatchReport();
        if (!config.Enabled)
        {
            return report;
        }

        ValidateConfig(config, report);

        var excluded = new HashSet<string>(config.ExcludedRoles, StringComparer.OrdinalIgnoreCase);
        var rolesCaseInsensitive = new Dictionary<string, BotType>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in botTypes)
        {
            if (value is not null)
            {
                rolesCaseInsensitive[key] = value;
            }
        }

        var assignedGroups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (groupName, group) in config.Groups)
        {
            if (!group.Enabled)
            {
                continue;
            }

            foreach (var roleName in group.Roles)
            {
                if (assignedGroups.TryGetValue(roleName, out var firstGroup))
                {
                    report.Warnings.Add(
                        $"Role '{roleName}' is listed in multiple enabled groups ('{firstGroup}' and '{groupName}'); keeping '{firstGroup}'.");
                    continue;
                }

                assignedGroups[roleName] = groupName;

                if (excluded.Contains(roleName))
                {
                    report.Warnings.Add(
                        $"Role '{roleName}' is in both group '{groupName}' and ExcludedRoles; skipping because ExcludedRoles takes precedence.");
                    continue;
                }

                if (!rolesCaseInsensitive.TryGetValue(roleName, out var botType))
                {
                    report.Warnings.Add($"Group '{groupName}': role '{roleName}' not found in botTable.Types.");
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

                ApplyRole(
                    roleName,
                    groupName,
                    botType,
                    config,
                    effectiveBodyParts,
                    effectiveEnergy,
                    effectiveHydration,
                    effectiveDifficulty,
                    effectiveReload,
                    report);
            }
        }

        foreach (var (roleName, roleOverride) in config.RoleOverrides)
        {
            if (excluded.Contains(roleName) || assignedGroups.ContainsKey(roleName) || roleOverride.Enabled == false)
            {
                continue;
            }

            if (!rolesCaseInsensitive.TryGetValue(roleName, out var botType))
            {
                report.Warnings.Add($"RoleOverride: role '{roleName}' not found in botTable.Types.");
                continue;
            }

            ApplyRole(
                roleName,
                "override",
                botType,
                config,
                roleOverride.BodyParts,
                roleOverride.Energy,
                roleOverride.Hydration,
                roleOverride.Difficulty,
                roleOverride.NormalizeReloadSkill == true,
                report);
        }

        return report;
    }

    private static void ApplyRole(
        string roleName,
        string sourceLabel,
        BotType botType,
        RealisticBotsConfig config,
        BodyPartsConfig? bodyParts,
        RangeConfig? energy,
        RangeConfig? hydration,
        DifficultyLimitsConfig? difficulty,
        bool normalizeReload,
        PatchReport report)
    {
        var changes = new List<string>();

        if (config.EnableHealthTweaks && bodyParts is not null)
        {
            var beforeHp = GetFirstVariantSummary(botType.BotHealth);
            if (ApplyBodyParts(botType, bodyParts, config.CapOnly, config.DryRun, out var afterPreview))
            {
                report.HealthUpdated++;
                changes.Add(config.DryRun
                    ? $"HP {beforeHp}->{afterPreview} (dry-run)"
                    : $"HP {beforeHp}->{GetFirstVariantSummary(botType.BotHealth)}");
            }
        }

        if (config.EnableEnergyHydrationTweaks && ApplyEnergyHydration(botType, energy, hydration, config.CapOnly, config.DryRun))
        {
            report.EnergyHydrationUpdated++;
            changes.Add("Energy/Hydration");
        }

        if (config.EnableDifficultyTweaks)
        {
            var effectiveLimits = difficulty;
            if (config.DisableLookThroughGrassGlobally && effectiveLimits?.DisableLookThroughGrass != false)
            {
                effectiveLimits = effectiveLimits is null
                    ? new DifficultyLimitsConfig { DisableLookThroughGrass = true }
                    : effectiveLimits with { DisableLookThroughGrass = true };
            }

            if (effectiveLimits is not null && ApplyDifficulty(botType, effectiveLimits, config.DryRun))
            {
                report.DifficultyUpdated++;
                changes.Add("Difficulty");
            }
        }

        if (config.EnableReloadSkillNormalization && normalizeReload && NormalizeReloadSkill(botType, config.DryRun))
        {
            report.ReloadSkillUpdated++;
            changes.Add("BotReload removed");
        }

        if (config.DisableRandomItemDrop && DisableRandomDropItem(botType, config.DryRun))
        {
            report.RandomDropDisabled++;
            changes.Add("RandomDrop disabled");
        }

        if (changes.Count > 0)
        {
            report.TouchedRoles.Add(roleName);
            report.RoleSummaries.Add($"{roleName} ({sourceLabel}): {string.Join(", ", changes)}");
        }
    }

    public static bool ApplyBodyParts(
        BotType botType,
        BodyPartsConfig target,
        bool capOnly,
        bool dryRun,
        out string firstVariantPreview)
    {
        firstVariantPreview = "n/a";
        if (botType.BotHealth?.BodyParts is null)
        {
            return false;
        }

        var changed = false;
        var isFirst = true;

        foreach (var part in botType.BotHealth.BodyParts)
        {
            var head = ComputeValue(part.Head, target.Head, capOnly, out var headChanged);
            var chest = ComputeValue(part.Chest, target.Chest, capOnly, out var chestChanged);
            var stomach = ComputeValue(part.Stomach, target.Stomach, capOnly, out var stomachChanged);
            var leftArm = ComputeValue(part.LeftArm, target.LeftArm, capOnly, out var leftArmChanged);
            var rightArm = ComputeValue(part.RightArm, target.RightArm, capOnly, out var rightArmChanged);
            var leftLeg = ComputeValue(part.LeftLeg, target.LeftLeg, capOnly, out var leftLegChanged);
            var rightLeg = ComputeValue(part.RightLeg, target.RightLeg, capOnly, out var rightLegChanged);

            if (isFirst)
            {
                var total = (head.max ?? 0) + (chest.max ?? 0) + (stomach.max ?? 0)
                    + (leftArm.max ?? 0) + (rightArm.max ?? 0)
                    + (leftLeg.max ?? 0) + (rightLeg.max ?? 0);
                firstVariantPreview = $"{total:0} (H:{head.max ?? 0:0}/C:{chest.max ?? 0:0})";
                isFirst = false;
            }

            if (headChanged || chestChanged || stomachChanged || leftArmChanged || rightArmChanged || leftLegChanged || rightLegChanged)
            {
                changed = true;
                if (!dryRun)
                {
                    WriteValue(part.Head, head, headChanged);
                    WriteValue(part.Chest, chest, chestChanged);
                    WriteValue(part.Stomach, stomach, stomachChanged);
                    WriteValue(part.LeftArm, leftArm, leftArmChanged);
                    WriteValue(part.RightArm, rightArm, rightArmChanged);
                    WriteValue(part.LeftLeg, leftLeg, leftLegChanged);
                    WriteValue(part.RightLeg, rightLeg, rightLegChanged);
                }
            }
        }

        return changed;
    }

    private static (double? min, double? max) ComputeValue(
        MinMax<double>? field,
        double? desired,
        bool capOnly,
        out bool changed)
    {
        changed = false;
        if (field is null)
        {
            return (null, null);
        }

        if (!desired.HasValue)
        {
            return (field.Min, field.Max);
        }

        var next = Math.Max(1, desired.Value);
        var newMin = capOnly ? Math.Min(field.Min, next) : next;
        var newMax = capOnly ? Math.Min(field.Max, next) : next;
        if (newMin > newMax)
        {
            newMin = newMax;
        }

        changed = Math.Abs(field.Min - newMin) >= 0.001 || Math.Abs(field.Max - newMax) >= 0.001;
        return (newMin, newMax);
    }

    private static void WriteValue(MinMax<double>? field, (double? min, double? max) value, bool changed)
    {
        if (!changed || field is null || !value.min.HasValue || !value.max.HasValue)
        {
            return;
        }

        field.Min = value.min.Value;
        field.Max = value.max.Value;
    }

    public static bool ApplyEnergyHydration(
        BotType botType,
        RangeConfig? energy,
        RangeConfig? hydration,
        bool capOnly,
        bool dryRun)
    {
        if (botType.BotHealth is null)
        {
            return false;
        }

        var changed = false;
        if (energy is not null && botType.BotHealth.Energy is not null)
        {
            changed |= ApplyRange(botType.BotHealth.Energy, energy, capOnly, dryRun);
        }

        if (hydration is not null && botType.BotHealth.Hydration is not null)
        {
            changed |= ApplyRange(botType.BotHealth.Hydration, hydration, capOnly, dryRun);
        }

        return changed;
    }

    private static bool ApplyRange(MinMax<double> field, RangeConfig desired, bool capOnly, bool dryRun)
    {
        var minVal = Math.Clamp(desired.Min, 1, 100);
        var maxVal = Math.Clamp(Math.Max(minVal, desired.Max), 1, 100);

        var newMin = capOnly ? Math.Min(field.Min, minVal) : minVal;
        var newMax = capOnly ? Math.Min(field.Max, maxVal) : maxVal;

        if (newMin > newMax)
        {
            newMin = newMax;
        }

        var changed = Math.Abs(field.Min - newMin) >= 0.001 || Math.Abs(field.Max - newMax) >= 0.001;
        if (changed && !dryRun)
        {
            field.Min = newMin;
            field.Max = newMax;
        }

        return changed;
    }

    public static bool ApplyDifficulty(BotType botType, DifficultyLimitsConfig limits, bool dryRun)
    {
        if (botType.BotDifficulty is null || botType.BotDifficulty.Count == 0)
        {
            return false;
        }

        var changed = false;
        var effectiveLightDist = limits.MaxVisibleDistanceWithLight ?? limits.MaxVisibleDistance;
        var effectiveMiddleDist = limits.MaxMiddleDistance ?? limits.MaxVisibleDistance;

        foreach (var difficulty in botType.BotDifficulty.Values)
        {
            var core = difficulty.Core;
            if (core is not null)
            {
                if (limits.MaxVisibleDistance.HasValue && core.VisibleDistance.HasValue && core.VisibleDistance.Value > limits.MaxVisibleDistance.Value)
                {
                    if (!dryRun)
                    {
                        core.VisibleDistance = limits.MaxVisibleDistance.Value;
                    }

                    changed = true;
                }

                if (limits.MaxVisibleAngle.HasValue && core.VisibleAngle.HasValue && core.VisibleAngle.Value > limits.MaxVisibleAngle.Value)
                {
                    if (!dryRun)
                    {
                        core.VisibleAngle = limits.MaxVisibleAngle.Value;
                    }

                    changed = true;
                }

                if (limits.MaxHearingSense.HasValue && core.HearingSense.HasValue && core.HearingSense.Value > limits.MaxHearingSense.Value)
                {
                    if (!dryRun)
                    {
                        core.HearingSense = limits.MaxHearingSense.Value;
                    }

                    changed = true;
                }

                if (limits.MinScatteringPerMeter.HasValue && core.ScatteringPerMeter.HasValue && core.ScatteringPerMeter.Value < limits.MinScatteringPerMeter.Value)
                {
                    if (!dryRun)
                    {
                        core.ScatteringPerMeter = limits.MinScatteringPerMeter.Value;
                    }

                    changed = true;
                }

                if (limits.MinAccuracySpeed.HasValue && core.AccuratySpeed.HasValue && core.AccuratySpeed.Value < limits.MinAccuracySpeed.Value)
                {
                    if (!dryRun)
                    {
                        core.AccuratySpeed = limits.MinAccuracySpeed.Value;
                    }

                    changed = true;
                }
            }

            var aiming = difficulty.Aiming;
            if (aiming is not null && limits.MinFirstContactAddSec.HasValue)
            {
                if (!aiming.FirstContactAddSec.HasValue || aiming.FirstContactAddSec.Value < limits.MinFirstContactAddSec.Value)
                {
                    if (!dryRun)
                    {
                        aiming.FirstContactAddSec = limits.MinFirstContactAddSec.Value;
                    }

                    changed = true;
                }
            }

            var look = difficulty.Look;
            if (look is not null)
            {
                if (limits.MaxFarDistance.HasValue && look.FarDistance.HasValue && look.FarDistance.Value > limits.MaxFarDistance.Value)
                {
                    if (!dryRun)
                    {
                        look.FarDistance = limits.MaxFarDistance.Value;
                    }

                    changed = true;
                }

                if (effectiveMiddleDist.HasValue && look.MiddleDist.HasValue && look.MiddleDist.Value > effectiveMiddleDist.Value)
                {
                    if (!dryRun)
                    {
                        look.MiddleDist = effectiveMiddleDist.Value;
                    }

                    changed = true;
                }

                if (effectiveLightDist.HasValue && look.VisibleDisnaceWithLight.HasValue && look.VisibleDisnaceWithLight.Value > effectiveLightDist.Value)
                {
                    if (!dryRun)
                    {
                        look.VisibleDisnaceWithLight = effectiveLightDist.Value;
                    }

                    changed = true;
                }

                if (limits.DisableLookThroughGrass == true && look.LookThroughGrass == true)
                {
                    if (!dryRun)
                    {
                        look.LookThroughGrass = false;
                    }

                    changed = true;
                }
            }
        }

        return changed;
    }

    public static bool NormalizeReloadSkill(BotType botType, bool dryRun)
    {
        var common = botType.BotSkills?.Common;
        if (common is null || !common.ContainsKey(BotReloadSkillName))
        {
            return false;
        }

        if (!dryRun)
        {
            common.Remove(BotReloadSkillName);
        }

        return true;
    }

    public static bool DisableRandomDropItem(BotType botType, bool dryRun)
    {
        if (botType.BotDifficulty is null || botType.BotDifficulty.Count == 0)
        {
            return false;
        }

        var changed = false;
        foreach (var difficulty in botType.BotDifficulty.Values)
        {
            if (difficulty.Patrol?.DoRandomDropItem == true)
            {
                if (!dryRun)
                {
                    difficulty.Patrol.DoRandomDropItem = false;
                }

                changed = true;
            }
        }

        return changed;
    }

    /// <summary>
    /// Clamps per-role/per-weapon <c>BotGeneration.Items.SecureAmmoStacks</c> introduced in SPT 5.0,
    /// which otherwise overrides <c>BotConfig.SecureContainerAmmoStackCount</c> with 10-27 hidden ammo stacks.
    /// </summary>
    public static int ApplySecureAmmoStacks(
        IDictionary<string, BotType?> botTypes,
        int targetStacks,
        bool capOnly,
        bool dryRun,
        IEnumerable<string>? excludedRoles = null)
    {
        var clampedTarget = Math.Max(0, targetStacks);
        var excluded = excludedRoles is not null
            ? new HashSet<string>(excludedRoles, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var updatedRoles = 0;

        foreach (var (roleName, botType) in botTypes)
        {
            if (botType is null || excluded.Contains(roleName))
            {
                continue;
            }

            if (ApplyRoleSecureAmmoStacks(botType, clampedTarget, capOnly, dryRun))
            {
                updatedRoles++;
            }
        }

        return updatedRoles;
    }

    public static bool ApplyRoleSecureAmmoStacks(
        BotType botType,
        int targetStacks,
        bool capOnly,
        bool dryRun)
    {
        var roleChanged = ApplySecureAmmoStacksToGeneration(botType.BotGeneration, targetStacks, capOnly, dryRun);

        if (botType.DifficultyVariants is { Count: > 0 })
        {
            foreach (var variant in botType.DifficultyVariants.Values)
            {
                if (variant?.BotGeneration is not null)
                {
                    roleChanged |= ApplySecureAmmoStacksToGeneration(variant.BotGeneration, targetStacks, capOnly, dryRun);
                }
            }
        }

        return roleChanged;
    }

    private static bool ApplySecureAmmoStacksToGeneration(
        Generation? generation,
        int targetStacks,
        bool capOnly,
        bool dryRun)
    {
        var secureStacks = generation?.Items?.SecureAmmoStacks;
        if (secureStacks is null || secureStacks.Count == 0)
        {
            return false;
        }

        var target = (double)Math.Max(0, targetStacks);
        var changed = false;

        foreach (var genData in secureStacks.Values)
        {
            var weights = genData?.Weights;
            if (weights is null || weights.Count == 0)
            {
                continue;
            }

            var entryChanged = false;
            var nextWeights = new Dictionary<double, double>(weights.Count);

            foreach (var (count, weight) in weights)
            {
                var nextCount = capOnly ? Math.Min(count, target) : target;
                if (Math.Abs(nextCount - count) >= 0.001)
                {
                    entryChanged = true;
                }

                if (nextWeights.TryGetValue(nextCount, out var existingWeight))
                {
                    nextWeights[nextCount] = existingWeight + weight;
                }
                else
                {
                    nextWeights[nextCount] = weight;
                }
            }

            if (entryChanged)
            {
                changed = true;
                if (!dryRun)
                {
                    genData!.Weights = nextWeights;
                }
            }
        }

        return changed;
    }

    public static BodyPartsConfig? MergeBodyParts(BodyPartsConfig? baseCfg, BodyPartsConfig? overrideCfg)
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

    public static DifficultyLimitsConfig? MergeDifficulty(DifficultyLimitsConfig? baseCfg, DifficultyLimitsConfig? overrideCfg)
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
            MaxMiddleDistance = overrideCfg?.MaxMiddleDistance ?? baseCfg?.MaxMiddleDistance,
            MaxVisibleDistanceWithLight = overrideCfg?.MaxVisibleDistanceWithLight ?? baseCfg?.MaxVisibleDistanceWithLight,
            DisableLookThroughGrass = overrideCfg?.DisableLookThroughGrass ?? baseCfg?.DisableLookThroughGrass
        };
    }

    private static void ValidateConfig(RealisticBotsConfig config, PatchReport report)
    {
        foreach (var (groupName, group) in config.Groups)
        {
            ValidateBodyParts($"group '{groupName}'", group.BodyParts, report);
            ValidateRange($"group '{groupName}'.Energy", group.Energy, report);
            ValidateRange($"group '{groupName}'.Hydration", group.Hydration, report);
            ValidateDifficulty($"group '{groupName}'.Difficulty", group.Difficulty, report);
        }

        foreach (var (roleName, ov) in config.RoleOverrides)
        {
            ValidateBodyParts($"override '{roleName}'", ov.BodyParts, report);
            ValidateRange($"override '{roleName}'.Energy", ov.Energy, report);
            ValidateRange($"override '{roleName}'.Hydration", ov.Hydration, report);
            ValidateDifficulty($"override '{roleName}'.Difficulty", ov.Difficulty, report);
        }
    }

    private static void ValidateBodyParts(string scope, BodyPartsConfig? bp, PatchReport report)
    {
        if (bp is null)
        {
            return;
        }

        CheckPositive(scope, nameof(bp.Head), bp.Head, report);
        CheckPositive(scope, nameof(bp.Chest), bp.Chest, report);
        CheckPositive(scope, nameof(bp.Stomach), bp.Stomach, report);
        CheckPositive(scope, nameof(bp.LeftArm), bp.LeftArm, report);
        CheckPositive(scope, nameof(bp.RightArm), bp.RightArm, report);
        CheckPositive(scope, nameof(bp.LeftLeg), bp.LeftLeg, report);
        CheckPositive(scope, nameof(bp.RightLeg), bp.RightLeg, report);
    }

    private static void CheckPositive(string scope, string field, double? value, PatchReport report)
    {
        if (value.HasValue && value.Value < 1)
        {
            report.Warnings.Add($"{scope}: {field}={value.Value} is below 1; clamping to 1.");
        }
    }

    private static void ValidateRange(string scope, RangeConfig? range, PatchReport report)
    {
        if (range is null)
        {
            return;
        }

        if (range.Min > range.Max)
        {
            report.Warnings.Add($"{scope}: Min ({range.Min}) > Max ({range.Max}); using Min for both bounds.");
        }

        if (range.Min < 1 || range.Max > 100)
        {
            report.Warnings.Add($"{scope}: range {range.Min}..{range.Max} exceeds 1..100; clamping.");
        }
    }

    private static void ValidateDifficulty(string scope, DifficultyLimitsConfig? diff, PatchReport report)
    {
        if (diff is null)
        {
            return;
        }

        if (diff.MaxVisibleAngle.HasValue && (diff.MaxVisibleAngle.Value < 1 || diff.MaxVisibleAngle.Value > 360))
        {
            report.Warnings.Add($"{scope}: MaxVisibleAngle ({diff.MaxVisibleAngle.Value}) is outside 1..360.");
        }

        if (diff.MaxVisibleDistance.HasValue && diff.MaxVisibleDistance.Value < 1)
        {
            report.Warnings.Add($"{scope}: MaxVisibleDistance ({diff.MaxVisibleDistance.Value}) should be >= 1.");
        }
    }

    private static string GetFirstVariantSummary(BotTypeHealth? health)
    {
        var part = health?.BodyParts?.FirstOrDefault();
        if (part is null)
        {
            return "n/a";
        }

        var head = part.Head?.Max ?? 0;
        var chest = part.Chest?.Max ?? 0;
        var total = head + chest + (part.Stomach?.Max ?? 0)
            + (part.LeftArm?.Max ?? 0) + (part.RightArm?.Max ?? 0)
            + (part.LeftLeg?.Max ?? 0) + (part.RightLeg?.Max ?? 0);
        return $"{total:0} (H:{head:0}/C:{chest:0})";
    }
}
