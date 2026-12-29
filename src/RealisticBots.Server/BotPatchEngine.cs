using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace RealisticBots.Server;

public sealed class PatchReport
{
    public HashSet<string> TouchedRoles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int HealthUpdated { get; set; }
    public int EnergyHydrationUpdated { get; set; }
    public int DifficultyUpdated { get; set; }
    public int ReloadSkillUpdated { get; set; }
    public int SkillsNormalized { get; set; }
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

        if (config.EnableSkillNormalization && config.SkillCaps.Count > 0 && NormalizeCommonSkills(botType, config.SkillCaps, config.CapOnly, config.DryRun))
        {
            report.SkillsNormalized++;
            changes.Add("Skills capped");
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

                if (limits.MaxGainSightCoef.HasValue && core.GainSightCoef.HasValue && core.GainSightCoef.Value > limits.MaxGainSightCoef.Value)
                {
                    if (!dryRun)
                    {
                        core.GainSightCoef = limits.MaxGainSightCoef.Value;
                    }

                    changed = true;
                }

                if (limits.MinWaitInCoverBetweenShotsSec.HasValue
                    && (!core.WaitInCoverBetweenShotsSec.HasValue || core.WaitInCoverBetweenShotsSec.Value < limits.MinWaitInCoverBetweenShotsSec.Value))
                {
                    if (!dryRun)
                    {
                        core.WaitInCoverBetweenShotsSec = limits.MinWaitInCoverBetweenShotsSec.Value;
                    }

                    changed = true;
                }
            }

            var aiming = difficulty.Aiming;
            if (aiming is not null)
            {
                if (limits.MinFirstContactAddSec.HasValue
                    && (!aiming.FirstContactAddSec.HasValue || aiming.FirstContactAddSec.Value < limits.MinFirstContactAddSec.Value))
                {
                    if (!dryRun)
                    {
                        aiming.FirstContactAddSec = limits.MinFirstContactAddSec.Value;
                    }

                    changed = true;
                }

                if (limits.MinCoefIfMove.HasValue
                    && (!aiming.CoefIfMove.HasValue || aiming.CoefIfMove.Value < limits.MinCoefIfMove.Value))
                {
                    if (!dryRun)
                    {
                        aiming.CoefIfMove = limits.MinCoefIfMove.Value;
                    }

                    changed = true;
                }

                if (limits.MinTimeCoefIfMove.HasValue
                    && (!aiming.TimeCoefIfMove.HasValue || aiming.TimeCoefIfMove.Value < limits.MinTimeCoefIfMove.Value))
                {
                    if (!dryRun)
                    {
                        aiming.TimeCoefIfMove = limits.MinTimeCoefIfMove.Value;
                    }

                    changed = true;
                }

                if (limits.MinMaxAimingUpgradeByTime.HasValue
                    && (!aiming.MaxAimingUpgradeByTime.HasValue || aiming.MaxAimingUpgradeByTime.Value < limits.MinMaxAimingUpgradeByTime.Value))
                {
                    if (!dryRun)
                    {
                        aiming.MaxAimingUpgradeByTime = limits.MinMaxAimingUpgradeByTime.Value;
                    }

                    changed = true;
                }

                if (limits.MaxDamageToDiscardAim.HasValue
                    && (!aiming.DamageToDiscardAim0100.HasValue || aiming.DamageToDiscardAim0100.Value > limits.MaxDamageToDiscardAim.Value))
                {
                    if (!dryRun)
                    {
                        aiming.DamageToDiscardAim0100 = limits.MaxDamageToDiscardAim.Value;
                    }

                    changed = true;
                }

                if (limits.MinTimeDiscardAimSec.HasValue
                    && (!aiming.MinTimeDiscardAimSec.HasValue || aiming.MinTimeDiscardAimSec.Value < limits.MinTimeDiscardAimSec.Value))
                {
                    if (!dryRun)
                    {
                        aiming.MinTimeDiscardAimSec = limits.MinTimeDiscardAimSec.Value;
                        if (aiming.MaxTimeDiscardAimSec.HasValue && aiming.MaxTimeDiscardAimSec.Value < limits.MinTimeDiscardAimSec.Value + 0.35f)
                        {
                            aiming.MaxTimeDiscardAimSec = limits.MinTimeDiscardAimSec.Value + 0.35f;
                        }
                    }

                    changed = true;
                }

                if (limits.MinBaseHitAffectionDelaySec.HasValue
                    && (!aiming.BaseHitAffectionDelaySec.HasValue || aiming.BaseHitAffectionDelaySec.Value < limits.MinBaseHitAffectionDelaySec.Value))
                {
                    if (!dryRun)
                    {
                        aiming.BaseHitAffectionDelaySec = limits.MinBaseHitAffectionDelaySec.Value;
                    }

                    changed = true;
                }

                if (limits.MinBaseHitAffectionMinAng.HasValue
                    && (!aiming.BaseHitAffectionMinAng.HasValue || aiming.BaseHitAffectionMinAng.Value < limits.MinBaseHitAffectionMinAng.Value))
                {
                    if (!dryRun)
                    {
                        aiming.BaseHitAffectionMinAng = limits.MinBaseHitAffectionMinAng.Value;
                    }

                    changed = true;
                }

                if (limits.MinBaseHitAffectionMaxAng.HasValue
                    && (!aiming.BaseHitAffectionMaxAng.HasValue || aiming.BaseHitAffectionMaxAng.Value < limits.MinBaseHitAffectionMaxAng.Value))
                {
                    if (!dryRun)
                    {
                        aiming.BaseHitAffectionMaxAng = limits.MinBaseHitAffectionMaxAng.Value;
                    }

                    changed = true;
                }

                if (limits.MinNextShotMissChance100.HasValue
                    && (!aiming.NextShotMissChance100.HasValue || aiming.NextShotMissChance100.Value < limits.MinNextShotMissChance100.Value))
                {
                    if (!dryRun)
                    {
                        aiming.NextShotMissChance100 = limits.MinNextShotMissChance100.Value;
                    }

                    changed = true;
                }
            }

            var hearing = difficulty.Hearing;
            if (hearing is not null)
            {
                if (limits.MaxHearingCloseDist.HasValue && hearing.CloseDist.HasValue && hearing.CloseDist.Value > limits.MaxHearingCloseDist.Value)
                {
                    if (!dryRun)
                    {
                        hearing.CloseDist = limits.MaxHearingCloseDist.Value;
                    }

                    changed = true;
                }

                if (limits.MaxHearingFarDist.HasValue && hearing.FarDist.HasValue && hearing.FarDist.Value > limits.MaxHearingFarDist.Value)
                {
                    if (!dryRun)
                    {
                        hearing.FarDist = limits.MaxHearingFarDist.Value;
                    }

                    changed = true;
                }
            }

            var grenade = difficulty.Grenade;
            if (grenade is not null && limits.MinDeltaGrenadeStartTime.HasValue)
            {
                if (!grenade.DeltaGrenadeStartTime.HasValue || grenade.DeltaGrenadeStartTime.Value < limits.MinDeltaGrenadeStartTime.Value)
                {
                    if (!dryRun)
                    {
                        grenade.DeltaGrenadeStartTime = limits.MinDeltaGrenadeStartTime.Value;
                    }

                    changed = true;
                }
            }

            var lay = difficulty.Lay;
            if (lay is not null)
            {
                if (limits.MaxAttackLayChance.HasValue && lay.AttackLayChance.HasValue && lay.AttackLayChance.Value > limits.MaxAttackLayChance.Value)
                {
                    if (!dryRun)
                    {
                        lay.AttackLayChance = limits.MaxAttackLayChance.Value;
                    }

                    changed = true;
                }

                if (limits.MaxLayChanceDanger.HasValue && lay.LayChanceDanger.HasValue && lay.LayChanceDanger.Value > limits.MaxLayChanceDanger.Value)
                {
                    if (!dryRun)
                    {
                        lay.LayChanceDanger = limits.MaxLayChanceDanger.Value;
                    }

                    changed = true;
                }
            }

            var move = difficulty.Move;
            if (move is not null)
            {
                if (limits.MaxBaseRotateSpeed.HasValue && move.BaseRotateSpeed.HasValue && move.BaseRotateSpeed.Value > limits.MaxBaseRotateSpeed.Value)
                {
                    if (!dryRun)
                    {
                        move.BaseRotateSpeed = limits.MaxBaseRotateSpeed.Value;
                    }

                    changed = true;
                }

                if (limits.DisableEternityStamina == true && move.EternityStamina == true)
                {
                    if (!dryRun)
                    {
                        move.EternityStamina = false;
                    }

                    changed = true;
                }
            }

            var shoot = difficulty.Shoot;
            if (shoot is not null && limits.EnableMissOnMoveAndSprint == true)
            {
                if (shoot.MissOnMove != true)
                {
                    if (!dryRun)
                    {
                        shoot.MissOnMove = true;
                    }

                    changed = true;
                }

                if (shoot.MissAfterSprint != true)
                {
                    if (!dryRun)
                    {
                        shoot.MissAfterSprint = true;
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

    /// <summary>
    /// Caps elite 5000-5100 bot RPG skills (RecoilControl, CovertMovement, BotSound, MagDrills,
    /// FirstAid, Endurance, Strength, etc.) across managed roles.
    /// </summary>
    public static bool NormalizeCommonSkills(
        BotType botType,
        IDictionary<string, double> skillCaps,
        bool capOnly,
        bool dryRun)
    {
        var common = botType.BotSkills?.Common;
        if (common is null || common.Count == 0 || skillCaps.Count == 0)
        {
            return false;
        }

        var changed = false;
        foreach (var (skillName, range) in common)
        {
            if (range is null || !skillCaps.TryGetValue(skillName, out var cap))
            {
                continue;
            }

            var target = Math.Max(0.0, cap);
            var nextMin = capOnly ? Math.Min(range.Min, target) : target;
            var nextMax = capOnly ? Math.Min(range.Max, target) : target;
            if (nextMin > nextMax)
            {
                nextMin = nextMax;
            }

            if (Math.Abs(range.Min - nextMin) >= 0.001 || Math.Abs(range.Max - nextMax) >= 0.001)
            {
                changed = true;
                if (!dryRun)
                {
                    range.Min = nextMin;
                    range.Max = nextMax;
                }
            }
        }

        return changed;
    }

    /// <summary>
    /// Patches global database/bots/core.json realism bounds (e.g. VERTICAL_DIST_TO_IGNORE_SOUND
    /// 116m -> 14m so bots stop hearing footsteps across dozens of concrete floors).
    /// </summary>
    public static int ApplyCoreBotTweaks(CoreBot? coreBot, RealisticBotsConfig config)
    {
        if (!config.Enabled || !config.EnableCoreBotTweaks || coreBot is null || config.CoreTweaks is null)
        {
            return 0;
        }

        var changes = 0;
        if (config.CoreTweaks.MaxVerticalDistToIgnoreSound.HasValue)
        {
            var cap = Math.Max(2.0, config.CoreTweaks.MaxVerticalDistToIgnoreSound.Value);
            var next = config.CapOnly ? Math.Min(coreBot.VERTICALDISTTOIGNORESOUND, cap) : cap;
            if (Math.Abs(coreBot.VERTICALDISTTOIGNORESOUND - next) >= 0.001)
            {
                if (!config.DryRun)
                {
                    coreBot.VERTICALDISTTOIGNORESOUND = next;
                }

                changes++;
            }
        }

        if (config.CoreTweaks.MinMovingAimCoef.HasValue)
        {
            var floor = Math.Max(0.05, config.CoreTweaks.MinMovingAimCoef.Value);
            var next = config.CapOnly ? Math.Max(coreBot.MOVINGAIMCOEF, floor) : floor;
            if (Math.Abs(coreBot.MOVINGAIMCOEF - next) >= 0.001)
            {
                if (!config.DryRun)
                {
                    coreBot.MOVINGAIMCOEF = next;
                }

                changes++;
            }
        }

        return changes;
    }

    private static readonly HashSet<string> TacticalLaserEquipmentKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "pmc",
        "pmcbot",
        "exusec",
        "exusecfree",
        "arenafighterevent",
        "blackdivision",
        "pmcbotblackdiv",
        "pmcbotblackdivseason",
        "bossbullyblackdiv",
        "followerbullyblackdiv",
        "vsrf",
        "vsrfsniper",
        "vsrffight",
        "bosstagilla",
        "bosstagillaagro",
        "bosskilla",
        "bosskillaagro",
        "bossgluhar",
        "bossknight",
        "followerbigpipe",
        "followerbirdeye",
        "bossboar",
        "bosskolontay",
        "bosssanitar"
    };

    private static readonly HashSet<string> PristineDurabilityRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "blackdivision",
        "bossbullyblackdiv",
        "followerbullyblackdiv",
        "pmcbotblackdiv",
        "bosswedge",
        "bosswedgelab",
        "bossscourgeeventlab"
    };

    /// <summary>
    /// Fixes vanilla SPT 5.0 bot.json equipment/durability quirks:
    /// - Caps daytime NVG activation chance (vanilla leaves PMC=90%, Scav=88%, Raider=82%, BirdEye/VSRF=100% lowered in daylight).
    /// - Enables tactical lasers on tactical roles (vanilla defaults to 0%) and night flashlights on combat roles (vanilla 0%).
    /// - Replaces immortal 100%-pristine (0-0 delta) durability on SPT 5.0 event/faction bots with realistic combat wear.
    /// </summary>
    public static int ApplyBotEquipmentFixes(BotConfig botConfig, RealisticBotsConfig config)
    {
        if (!config.Enabled || !config.EnableBotEquipmentFixes || config.EquipmentFixes is null)
        {
            return 0;
        }

        var fixes = config.EquipmentFixes;
        var excluded = new HashSet<string>(config.ExcludedRoles, StringComparer.OrdinalIgnoreCase);
        var changes = 0;

        if (botConfig.Equipment is { Count: > 0 })
        {
            foreach (var (roleKey, equip) in botConfig.Equipment)
            {
                if (equip is null)
                {
                    continue;
                }

                var roleChanged = false;

                if (fixes.MaxNvgDayActiveChancePercent.HasValue
                    && equip.NvgIsActiveChanceDayPercent.HasValue
                    && equip.NvgIsActiveChanceDayPercent.Value > fixes.MaxNvgDayActiveChancePercent.Value)
                {
                    if (!config.DryRun)
                    {
                        equip.NvgIsActiveChanceDayPercent = Math.Clamp(fixes.MaxNvgDayActiveChancePercent.Value, 0.0, 100.0);
                    }

                    roleChanged = true;
                }

                if (!excluded.Contains(roleKey) && !roleKey.StartsWith("infected", StringComparison.OrdinalIgnoreCase))
                {
                    if (fixes.TacticalLaserActiveChancePercent.HasValue
                        && TacticalLaserEquipmentKeys.Contains(roleKey)
                        && (!equip.LaserIsActiveChancePercent.HasValue || equip.LaserIsActiveChancePercent.Value <= 0.0))
                    {
                        if (!config.DryRun)
                        {
                            equip.LaserIsActiveChancePercent = Math.Clamp(fixes.TacticalLaserActiveChancePercent.Value, 0.0, 100.0);
                        }

                        roleChanged = true;
                    }

                    if (fixes.NightLightActiveChancePercent.HasValue
                        && (!equip.LightIsActiveNightChancePercent.HasValue || equip.LightIsActiveNightChancePercent.Value <= 0.0)
                        && (equip.LightIsActiveNightChancePercent.HasValue || TacticalLaserEquipmentKeys.Contains(roleKey)))
                    {
                        if (!config.DryRun)
                        {
                            equip.LightIsActiveNightChancePercent = Math.Clamp(fixes.NightLightActiveChancePercent.Value, 0.0, 100.0);
                        }

                        roleChanged = true;
                    }

                    // Tagilla fights inside dimly lit Factory/Labyrinth interiors even during daytime raids.
                    if (roleKey.Equals("bosstagilla", StringComparison.OrdinalIgnoreCase)
                        || roleKey.Equals("bosstagillaagro", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!equip.LightIsActiveDayChancePercent.HasValue || equip.LightIsActiveDayChancePercent.Value < 55.0)
                        {
                            if (!config.DryRun)
                            {
                                equip.LightIsActiveDayChancePercent = 55.0;
                            }

                            roleChanged = true;
                        }

                        if (!equip.LaserIsActiveChancePercent.HasValue || equip.LaserIsActiveChancePercent.Value < 65.0)
                        {
                            if (!config.DryRun)
                            {
                                equip.LaserIsActiveChancePercent = 65.0;
                            }

                            roleChanged = true;
                        }
                    }
                }

                if (roleChanged)
                {
                    changes++;
                }
            }
        }

        if (fixes.NormalizePristineDurability && botConfig.Durability?.BotDurabilities is { Count: > 0 } durabilities)
        {
            foreach (var roleKey in PristineDurabilityRoles)
            {
                if (!durabilities.TryGetValue(roleKey, out var entry) || entry is null)
                {
                    continue;
                }

                var isPristineArmor = entry.Armor is not null
                    && entry.Armor.MinDelta == 0
                    && entry.Armor.MaxDelta == 0
                    && entry.Armor.MinLimitPercent >= 100;
                var isPristineWeapon = entry.Weapon is not null
                    && entry.Weapon.LowestMax >= 100
                    && entry.Weapon.MinDelta == 0
                    && entry.Weapon.MaxDelta == 0;

                if (!isPristineArmor && !isPristineWeapon)
                {
                    continue;
                }

                if (!config.DryRun)
                {
                    if (isPristineArmor && entry.Armor is not null)
                    {
                        entry.Armor.MinDelta = 0;
                        entry.Armor.MaxDelta = 15;
                        entry.Armor.MinLimitPercent = 40;
                    }

                    if (isPristineWeapon && entry.Weapon is not null)
                    {
                        entry.Weapon.LowestMax = 85;
                        entry.Weapon.HighestMax = 100;
                        entry.Weapon.MinDelta = 5;
                        entry.Weapon.MaxDelta = 20;
                        entry.Weapon.MinLimitPercent = 30;
                    }
                }

                changes++;
            }
        }

        return changes;
    }

    /// <summary>
    /// Differentiates SPT 5.0's identical easy/normal/hard/impossible PMC difficulty tables so PMCs
    /// naturally span from rattled stranded contractors (easy) to disciplined operators (hard/impossible),
    /// while remaining strictly inside realistic human bounds.
    /// </summary>
    public static int ApplyPmcDifficultyTierSpread(
        IDictionary<string, BotType?> botTypes,
        RealisticBotsConfig config)
    {
        if (!config.Enabled || !config.EnablePmcDifficultyTierSpread)
        {
            return 0;
        }

        var updatedTiers = 0;
        foreach (var role in new[] { "pmcbear", "pmcusec" })
        {
            BotType? botType = null;
            foreach (var (k, v) in botTypes)
            {
                if (k.Equals(role, StringComparison.OrdinalIgnoreCase))
                {
                    botType = v;
                    break;
                }
            }

            if (botType?.BotDifficulty is null || botType.BotDifficulty.Count == 0)
            {
                continue;
            }

            foreach (var (tierName, diff) in botType.BotDifficulty)
            {
                if (diff is null) continue;
                var tier = tierName.ToLowerInvariant();
                if (tier is not ("easy" or "normal" or "hard" or "impossible"))
                {
                    continue;
                }

                if (!config.DryRun)
                {
                    // Strict monotonic progression: easy (slower/rattled) < normal (balanced) < hard (sharp) < impossible (elite).
                    if (tier == "easy")
                    {
                        if (diff.Core is not null)
                        {
                            diff.Core.VisibleDistance = Math.Min(diff.Core.VisibleDistance ?? 142f, 125f);
                            diff.Core.VisibleAngle = Math.Min(diff.Core.VisibleAngle ?? 160f, 140f);
                            diff.Core.AccuratySpeed = 0.36f;
                            diff.Core.ScatteringPerMeter = Math.Max(diff.Core.ScatteringPerMeter ?? 0.045f, 0.065f);
                            diff.Core.WaitInCoverBetweenShotsSec = 1.15f;
                        }

                        if (diff.Aiming is not null)
                        {
                            diff.Aiming.FirstContactAddSec = 0.48f;
                            diff.Aiming.CoefIfMove = 1.80f;
                            diff.Aiming.MaxAimingUpgradeByTime = 0.80f;
                            diff.Aiming.BaseHitAffectionDelaySec = Math.Max(diff.Aiming.BaseHitAffectionDelaySec ?? 0.7f, 0.95f);
                        }

                        if (diff.Move is not null)
                        {
                            diff.Move.BaseRotateSpeed = 175f;
                        }
                    }
                    else if (tier == "normal")
                    {
                        if (diff.Core is not null)
                        {
                            diff.Core.VisibleDistance = Math.Min(diff.Core.VisibleDistance ?? 142f, 142f);
                            diff.Core.AccuratySpeed = 0.28f;
                            diff.Core.ScatteringPerMeter = Math.Max(diff.Core.ScatteringPerMeter ?? 0.048f, 0.048f);
                            diff.Core.WaitInCoverBetweenShotsSec = 0.85f;
                        }

                        if (diff.Aiming is not null)
                        {
                            diff.Aiming.FirstContactAddSec = 0.32f;
                            diff.Aiming.CoefIfMove = 1.58f;
                            diff.Aiming.MaxAimingUpgradeByTime = 0.58f;
                        }

                        if (diff.Move is not null)
                        {
                            diff.Move.BaseRotateSpeed = 192f;
                        }
                    }
                    else if (tier == "hard")
                    {
                        if (diff.Core is not null)
                        {
                            diff.Core.VisibleDistance = Math.Min(diff.Core.VisibleDistance ?? 148f, 148f);
                            diff.Core.AccuratySpeed = 0.24f;
                            diff.Core.ScatteringPerMeter = Math.Max(diff.Core.ScatteringPerMeter ?? 0.044f, 0.044f);
                            diff.Core.WaitInCoverBetweenShotsSec = 0.72f;
                        }

                        if (diff.Aiming is not null)
                        {
                            diff.Aiming.FirstContactAddSec = 0.26f;
                            diff.Aiming.CoefIfMove = 1.50f;
                            diff.Aiming.MaxAimingUpgradeByTime = 0.50f;
                        }

                        if (diff.Move is not null)
                        {
                            diff.Move.BaseRotateSpeed = 202f;
                        }
                    }
                    else if (tier == "impossible")
                    {
                        if (diff.Core is not null)
                        {
                            diff.Core.VisibleDistance = Math.Min(diff.Core.VisibleDistance ?? 155f, 155f);
                            diff.Core.GainSightCoef = Math.Min(diff.Core.GainSightCoef ?? 1.35, 1.35);
                            diff.Core.AccuratySpeed = 0.21f;
                            diff.Core.ScatteringPerMeter = Math.Max(diff.Core.ScatteringPerMeter ?? 0.040f, 0.040f);
                            diff.Core.WaitInCoverBetweenShotsSec = 0.65f;
                        }

                        if (diff.Aiming is not null)
                        {
                            diff.Aiming.FirstContactAddSec = 0.22f;
                            diff.Aiming.CoefIfMove = 1.45f;
                            diff.Aiming.MaxAimingUpgradeByTime = 0.45f;
                        }

                        if (diff.Move is not null)
                        {
                            diff.Move.BaseRotateSpeed = 210f;
                        }
                    }
                }

                updatedTiers++;
            }
        }

        return updatedTiers;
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
            MaxGainSightCoef = overrideCfg?.MaxGainSightCoef ?? baseCfg?.MaxGainSightCoef,
            MinScatteringPerMeter = overrideCfg?.MinScatteringPerMeter ?? baseCfg?.MinScatteringPerMeter,
            MinAccuracySpeed = overrideCfg?.MinAccuracySpeed ?? baseCfg?.MinAccuracySpeed,
            MinWaitInCoverBetweenShotsSec = overrideCfg?.MinWaitInCoverBetweenShotsSec ?? baseCfg?.MinWaitInCoverBetweenShotsSec,
            MinFirstContactAddSec = overrideCfg?.MinFirstContactAddSec ?? baseCfg?.MinFirstContactAddSec,
            MinCoefIfMove = overrideCfg?.MinCoefIfMove ?? baseCfg?.MinCoefIfMove,
            MinTimeCoefIfMove = overrideCfg?.MinTimeCoefIfMove ?? baseCfg?.MinTimeCoefIfMove,
            MinMaxAimingUpgradeByTime = overrideCfg?.MinMaxAimingUpgradeByTime ?? baseCfg?.MinMaxAimingUpgradeByTime,
            MaxDamageToDiscardAim = overrideCfg?.MaxDamageToDiscardAim ?? baseCfg?.MaxDamageToDiscardAim,
            MinTimeDiscardAimSec = overrideCfg?.MinTimeDiscardAimSec ?? baseCfg?.MinTimeDiscardAimSec,
            MinBaseHitAffectionDelaySec = overrideCfg?.MinBaseHitAffectionDelaySec ?? baseCfg?.MinBaseHitAffectionDelaySec,
            MinBaseHitAffectionMinAng = overrideCfg?.MinBaseHitAffectionMinAng ?? baseCfg?.MinBaseHitAffectionMinAng,
            MinBaseHitAffectionMaxAng = overrideCfg?.MinBaseHitAffectionMaxAng ?? baseCfg?.MinBaseHitAffectionMaxAng,
            MinNextShotMissChance100 = overrideCfg?.MinNextShotMissChance100 ?? baseCfg?.MinNextShotMissChance100,
            MaxHearingCloseDist = overrideCfg?.MaxHearingCloseDist ?? baseCfg?.MaxHearingCloseDist,
            MaxHearingFarDist = overrideCfg?.MaxHearingFarDist ?? baseCfg?.MaxHearingFarDist,
            MinDeltaGrenadeStartTime = overrideCfg?.MinDeltaGrenadeStartTime ?? baseCfg?.MinDeltaGrenadeStartTime,
            MaxAttackLayChance = overrideCfg?.MaxAttackLayChance ?? baseCfg?.MaxAttackLayChance,
            MaxLayChanceDanger = overrideCfg?.MaxLayChanceDanger ?? baseCfg?.MaxLayChanceDanger,
            MaxBaseRotateSpeed = overrideCfg?.MaxBaseRotateSpeed ?? baseCfg?.MaxBaseRotateSpeed,
            DisableEternityStamina = overrideCfg?.DisableEternityStamina ?? baseCfg?.DisableEternityStamina,
            EnableMissOnMoveAndSprint = overrideCfg?.EnableMissOnMoveAndSprint ?? baseCfg?.EnableMissOnMoveAndSprint,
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
