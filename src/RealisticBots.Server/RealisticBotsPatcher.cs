using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.InRaid;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Bot;
using SPTarkov.Server.Core.Services.Profile;

namespace RealisticBots.Server;

[Injectable(TypePriority = OnLoadOrder.PostLoad + 100)]
public class RealisticBotsPatcher(
    ISptLogger<RealisticBotsPatcher> logger,
    ModHelper modHelper,
    BotTable botTable,
    BotConfig botConfig,
    PmcConfig pmcConfig,
    LocationTable locationTable,
    TemplateTable templateTable,
    ItemHelper itemHelper,
    PresetHelper presetHelper,
    BotInventoryContainerService containerService,
    BotEquipmentModPoolService modPoolService,
    ProfileActivityService profileActivityService,
    WeatherHelper weatherHelper) : IOnLoad
{
    private const string ConfigFileName = "config.json";
    private const string ArchetypesFileName = "pmc_archetypes.json";
    private const string BossArchetypesFileName = "boss_archetypes.json";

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

        var apbsInstalled = DetectApbsInstalled(modPath, out var apbsFolder);
        var deferHealthToApbs = config.EnableHealthTweaks
            && config.AutoDeferHealthToApbs
            && apbsInstalled
            && CheckApbsNormalizedHealthEnabled(apbsFolder);

        if (deferHealthToApbs)
        {
            logger.Warning(
                "[RealisticBots] Detected APBS with normalizedHealthPool.enable=true — automatically deferring bot health pools to APBS " +
                "(AutoDeferHealthToApbs=true). Keeping difficulty, finite ammo, hostility, responsiveness, and client AI active.");
        }

        var effectiveConfig = deferHealthToApbs ? config with { EnableHealthTweaks = false } : config;
        var report = BotPatchEngine.Apply(botTable.Types, effectiveConfig);
        var coreTweaksApplied = BotPatchEngine.ApplyCoreBotTweaks(botTable.Core, effectiveConfig);
        var equipFixesApplied = BotPatchEngine.ApplyBotEquipmentFixes(botConfig, effectiveConfig);
        var pmcTiersSpread = BotPatchEngine.ApplyPmcDifficultyTierSpread(botTable.Types, effectiveConfig);

        if (effectiveConfig.DisablePmcWeaponEnhancements && !effectiveConfig.DryRun)
        {
            pmcConfig.WeaponHasEnhancementChancePercent = 0;
        }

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

            var roleStacksUpdated = BotPatchEngine.ApplySecureAmmoStacks(
                botTable.Types,
                nextStacks,
                config.CapOnly,
                config.DryRun,
                config.ExcludedRoles);

            finiteAmmoSummary = $"{prevStacks}->{nextStacks} stacks ({roleStacksUpdated} role tables)";
        }

        var gravityInstalled = DetectGravityInstalled(modPath);
        var archetypeSummary = ApplyPmcArchetypes(modPath, config, apbsInstalled, gravityInstalled);
        var bossSummary = ApplyBossArchetypes(modPath, config, apbsInstalled, gravityInstalled);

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

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.4.0";
        var modeLabel = config.DryRun ? "DRY-RUN" : "APPLIED";
        var healthSummary = deferHealthToApbs ? "deferred-to-APBS" : report.HealthUpdated.ToString();
        logger.Success(
            $"[RealisticBots] v{version} {modeLabel}: {report.TouchedRoles.Count} bot roles " +
            $"(HP: {healthSummary}, Energy/Hydration: {report.EnergyHydrationUpdated}, " +
            $"Difficulty: {report.DifficultyUpdated}, ReloadSkill: {report.ReloadSkillUpdated}, " +
            $"SkillsCapped: {report.SkillsNormalized}, CoreTweaks: {coreTweaksApplied}, " +
            $"EquipFixes: {equipFixesApplied}, PmcTiers: {pmcTiersSpread}, " +
            $"RandomDropOff: {report.RandomDropDisabled}, ReserveAmmo: {finiteAmmoSummary}, " +
            $"PmcArchetypes: {archetypeSummary}, BossArchetypes: {bossSummary}, CapOnly: {config.CapOnly}).");

        return Task.CompletedTask;
    }

    private string ApplyPmcArchetypes(string modPath, RealisticBotsConfig mainConfig, bool apbsInstalled, bool gravityInstalled)
    {
        var filePath = System.IO.Path.Combine(modPath, ArchetypesFileName);
        if (!File.Exists(filePath))
        {
            return "not-found";
        }

        PmcArchetypesConfig? archConfig;
        try
        {
            archConfig = modHelper.GetJsonDataFromFile<PmcArchetypesConfig>(modPath, ArchetypesFileName);
        }
        catch (Exception ex)
        {
            logger.Error($"[RealisticBots] Failed to load {ArchetypesFileName}: {ex.Message}");
            return "load-error";
        }

        if (archConfig is null || !archConfig.Enabled)
        {
            return "disabled";
        }

        var apbsDeferLoadouts = archConfig.AutoDisableLoadoutsWithApbs && apbsInstalled;
        var gravityDeferAll = archConfig.AutoDisableLoadoutsAndWavesWithGravity && gravityInstalled;
        var deferLoadouts = apbsDeferLoadouts || gravityDeferAll;
        var deferWaves = gravityDeferAll;

        if (apbsDeferLoadouts)
        {
            logger.Warning(
                "[RealisticBots] Detected APBS (Acid's Progressive Bot System) — automatically deferring PMC loadout/gear generation to APBS " +
                "(AutoDisableLoadoutsWithApbs=true). Keeping finite ammo, PMC hostility, responsiveness, waves, and client AI active.");
        }

        if (gravityDeferAll)
        {
            logger.Warning(
                "[RealisticBots] Detected Gravity — automatically deferring PMC loadouts, waves, and map bot caps to Gravity " +
                "(AutoDisableLoadoutsAndWavesWithGravity=true). Keeping HP, finite ammo, 100% PMC hostility, responsiveness, and client AI active.");
        }

        PmcValidationSummary? validation = null;
        if (!deferLoadouts)
        {
            bool IsItemValid(string id) =>
                MongoId.IsValidMongoId(id) && itemHelper.IsItemInDb(new MongoId(id));

            bool IsWeaponValid(string id)
            {
                if (!IsItemValid(id)) return false;
                var tpl = new MongoId(id);
                var lookup = itemHelper.GetItem(tpl);
                if (!lookup.Key || lookup.Value is null) return false;

                // Ensure the weapon has either required slots satisfied or mod pool entries so BotWeaponGenerator won't fail.
                var slots = lookup.Value.Properties?.Slots;
                if (slots is null || !slots.Any()) return true;

                var modPool = modPoolService.GetModsForWeaponSlot(tpl);
                return modPool is not null && modPool.Count > 0;
            }

            validation = PmcArchetypeEngine.SanitizeAndValidatePools(archConfig, IsItemValid, IsWeaponValid);
            foreach (var warn in validation.Warnings)
            {
                logger.Warning($"[RealisticBots] {warn}");
            }
        }

        var seededModLinks = 0;
        var nightModLinks = 0;
        var mapsPatched = 0;
        var hostilePatched = 0;
        var responsivePatched = 0;

        if (!mainConfig.DryRun)
        {
            if (archConfig.ForceAllPmcsHostile)
            {
                hostilePatched = PmcArchetypeEngine.ApplyPmcHostility(
                    pmcConfig,
                    botTable.Types,
                    locationTable.GetDictionary());
            }

            if (archConfig.TunePmcResponsiveness)
            {
                responsivePatched = PmcArchetypeEngine.ApplyPmcResponsiveness(botTable.Types);
            }

            if (!deferWaves)
            {
                mapsPatched = ApplyCustomMapWavesAndCaps(archConfig);
            }

            if (!deferLoadouts)
            {
                if (botConfig.Equipment is not null
                    && botConfig.Equipment.TryGetValue("pmc", out var pmcEquip)
                    && pmcEquip is not null)
                {
                    if (archConfig.DisableLevelBasedEquipmentScaling)
                    {
                        pmcEquip.FilterPlatesByLevel = false;
                        pmcEquip.WeightingAdjustmentsByBotLevel?.Clear();
                    }

                    // Ensure PMCs actually activate flashlights and lower NVGs during night raids (vanilla SPT defaults light night chance to 0!)
                    pmcEquip.LightIsActiveNightChancePercent = 85;
                    pmcEquip.NvgIsActiveChanceNightPercent = 100;

                    // Allow thermal scopes (REAP-IR + mount, FLIR) to spawn on night raids (keep T-7 adapter blacklisted!)
                    if (pmcEquip.Blacklist is not null)
                    {
                        foreach (var bl in pmcEquip.Blacklist)
                        {
                            if (bl?.Equipment is not null && bl.Equipment.TryGetValue("mod_scope", out var scopeBl) && scopeBl is not null)
                            {
                                scopeBl.Remove(PmcModCatalog.ReapIrScope);
                                scopeBl.Remove(PmcModCatalog.ReapIrMount);
                                scopeBl.Remove(PmcModCatalog.FlirScope);
                            }
                        }
                    }
                }

                if (archConfig.DisablePmcSpawnLoot)
                {
                    pmcConfig.LooseWeaponInBackpackChancePercent = 0;
                    pmcConfig.AddSecureContainerLootFromBotConfig = false;
                    pmcConfig.ForceHealingItemsIntoSecure = false;
                }

                var modCatalog = PmcModCatalog.BuildFromItems(templateTable.Items);
                seededModLinks = SeedWeaponPresetsForPmcs(archConfig);
                nightModLinks = SeedNightAndTacticalModsForPmcs(modCatalog);

                PmcArchetypeRuntime.Initialize(
                    archConfig,
                    mainConfig.DebugLogging,
                    itemHelper,
                    containerService,
                    profileActivityService,
                    weatherHelper,
                    modCatalog,
                    templateTable.Items,
                    logger);
            }
        }

        if (deferLoadouts)
        {
            var owner = (apbsDeferLoadouts, gravityDeferAll) switch
            {
                (true, true) => "APBS+Gravity",
                (true, false) => "APBS",
                _ => "Gravity"
            };
            return $"deferred-to-{owner} (waveMaps:{mapsPatched}, hostile:{hostilePatched}, responsive:{responsivePatched})";
        }

        return $"{archConfig.Archetypes.Count} active (base:{validation!.BaseItemsValidated}, wtt:+{validation.WttItemsActivated}/-{validation.WttItemsSkipped}, modSeeds:{seededModLinks}, nightMods:{nightModLinks}, waveMaps:{mapsPatched}, hostile:{hostilePatched}, responsive:{responsivePatched}, noLevelScale:{archConfig.DisableLevelBasedEquipmentScaling}, noSpawnLoot:{archConfig.DisablePmcSpawnLoot})";
    }

    private string ApplyBossArchetypes(string modPath, RealisticBotsConfig mainConfig, bool apbsInstalled, bool gravityInstalled)
    {
        var filePath = System.IO.Path.Combine(modPath, BossArchetypesFileName);
        if (!File.Exists(filePath))
        {
            return "not-found";
        }

        BossArchetypesConfig? bossConfig;
        try
        {
            bossConfig = modHelper.GetJsonDataFromFile<BossArchetypesConfig>(modPath, BossArchetypesFileName);
        }
        catch (Exception ex)
        {
            logger.Error($"[RealisticBots] Failed to load {BossArchetypesFileName}: {ex.Message}");
            return "load-error";
        }

        if (bossConfig is null || !bossConfig.Enabled)
        {
            return "disabled";
        }

        var spawnOverrideSummary = string.Empty;
        var spawnCfg = bossConfig.BossSpawnChanceOverride;
        if (spawnCfg is { Enabled: true })
        {
            if (bossConfig.AutoDisableWithGravity && gravityInstalled)
            {
                spawnOverrideSummary = ", spawnChance:deferred-to-Gravity";
            }
            else if (!mainConfig.DryRun)
            {
                var res = BossArchetypeEngine.ApplyBossSpawnChanceOverrides(locationTable.GetDictionary(), spawnCfg);
                spawnOverrideSummary = $", spawnChance:{res.UpdatedEntries} entries/{res.TouchedMaps} maps ({Math.Clamp(spawnCfg.DefaultChancePercent, 0d, 100d):0}%)";
                logger.Info(
                    $"[RealisticBots] BossSpawnChanceOverride active: updated {res.UpdatedEntries} boss spawn entries across {res.TouchedMaps} maps " +
                    $"(default={Math.Clamp(spawnCfg.DefaultChancePercent, 0d, 100d):0}%, goons/partisan={spawnCfg.IncludeGoonsAndPartisan}, cultists={spawnCfg.IncludeCultists}).");
            }
            else
            {
                spawnOverrideSummary = ", spawnChance:dry-run";
            }
        }

        if (bossConfig.Bosses.Count == 0)
        {
            return string.IsNullOrEmpty(spawnOverrideSummary) ? "disabled" : $"0 presets{spawnOverrideSummary}";
        }

        if (bossConfig.AutoDisableWithApbs && apbsInstalled)
        {
            return $"deferred-to-APBS{spawnOverrideSummary}";
        }

        if (bossConfig.AutoDisableWithGravity && gravityInstalled)
        {
            return $"deferred-to-Gravity{spawnOverrideSummary}";
        }

        var rolesPatched = 0;
        var totalArchetypes = 0;
        var seededMods = 0;

        if (!mainConfig.DryRun)
        {
            var modCatalog = PmcArchetypeRuntime.ModCatalog ?? PmcModCatalog.BuildFromItems(templateTable.Items);
            var donorBotTypes = CollectDonorBotTypes(
                "pmcbear", "pmcusec", "pmcbot", "exusec",
                "bosskilla", "bossgluhar", "bossboar", "bosskolontay");

            foreach (var (canonicalRole, roleCfg) in bossConfig.Bosses)
            {
                if (roleCfg is null || !roleCfg.Enabled || roleCfg.Archetypes.Count == 0)
                {
                    continue;
                }

                totalArchetypes += roleCfg.Archetypes.Count;
                var weaponIds = BossArchetypeEngine.CollectAllWeaponIds(roleCfg);
                var equipIds = BossArchetypeEngine.CollectAllEquipmentIds(roleCfg);
                var validWeaponIds = new List<MongoId>();
                var presetTrees = new List<List<Item>>();

                foreach (var rawId in weaponIds)
                {
                    if (!MongoId.IsValidMongoId(rawId)) continue;
                    var tpl = new MongoId(rawId);
                    validWeaponIds.Add(tpl);
                    var preset = presetHelper.GetDefaultPreset(tpl);
                    if (preset?.Items is { Count: > 0 })
                    {
                        presetTrees.Add(preset.Items);
                    }
                }

                foreach (var rawId in equipIds)
                {
                    if (!MongoId.IsValidMongoId(rawId)) continue;
                    var tpl = new MongoId(rawId);
                    var preset = presetHelper.GetDefaultPreset(tpl);
                    if (preset?.Items is { Count: > 0 })
                    {
                        presetTrees.Add(preset.Items);
                    }
                }

                var targetRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { canonicalRole };
                foreach (var alias in roleCfg.AliasRoles)
                {
                    if (!string.IsNullOrWhiteSpace(alias))
                    {
                        targetRoles.Add(alias);
                    }
                }

                foreach (var targetRole in targetRoles)
                {
                    if (!botTable.Types.TryGetValue(targetRole, out var botType) || botType is null)
                    {
                        continue;
                    }

                    seededMods += BossArchetypeEngine.SeedWeaponModsFromDonorBots(botType, validWeaponIds, donorBotTypes);
                    seededMods += PmcArchetypeEngine.SeedPresetModsIntoBotType(botType, presetTrees);
                    seededMods += PmcArchetypeEngine.SeedRequiredModsIntoBotType(
                        botType,
                        validWeaponIds,
                        tpl => modPoolService.GetRequiredModsForWeaponSlot(tpl));
                    seededMods += modCatalog.SeedNightAndTacticalModsIntoBotType(botType, templateTable.Items, isBear: true);
                    seededMods += BossArchetypeEngine.SeedBossEquipmentMods(botType, roleCfg, templateTable.Items);
                    rolesPatched++;
                }
            }

            BossArchetypeRuntime.Initialize(
                bossConfig,
                mainConfig.DebugLogging,
                itemHelper,
                containerService,
                modCatalog,
                templateTable.Items,
                logger);
        }

        return $"{totalArchetypes} presets across {rolesPatched} boss roles (modSeeds:{seededMods}){spawnOverrideSummary}";
    }

    private static bool DetectApbsInstalled(string modPath, out string? apbsFolder)
    {
        apbsFolder = null;
        try
        {
            var modsRoot = System.IO.Path.GetDirectoryName(modPath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
            if (!string.IsNullOrEmpty(modsRoot) && Directory.Exists(modsRoot))
            {
                foreach (var dir in Directory.GetDirectories(modsRoot))
                {
                    var name = System.IO.Path.GetFileName(dir);
                    if (PmcArchetypeEngine.IsApbsPresent([name]))
                    {
                        apbsFolder = dir;
                        return true;
                    }
                }
            }

            var assemblyNames = AppDomain.CurrentDomain
                .GetAssemblies()
                .Select(a => a.GetName().Name);
            if (PmcArchetypeEngine.IsApbsPresent(assemblyNames))
            {
                return true;
            }
        }
        catch
        {
            // Never block mod startup on reflection/filesystem inspection quirks.
        }

        return false;
    }

    private static bool CheckApbsNormalizedHealthEnabled(string? apbsFolder)
    {
        if (string.IsNullOrEmpty(apbsFolder) || !Directory.Exists(apbsFolder))
        {
            return false;
        }

        try
        {
            string[] candidates =
            [
                System.IO.Path.Combine(apbsFolder, "config", "config.json"),
                System.IO.Path.Combine(apbsFolder, "config.json")
            ];

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    return PmcArchetypeEngine.IsApbsNormalizedHealthEnabled(File.ReadAllText(candidate));
                }
            }
        }
        catch
        {
            // Fall back safely to false if APBS config cannot be read.
        }

        return false;
    }

    private static bool DetectGravityInstalled(string modPath)
    {
        try
        {
            var assemblyNames = AppDomain.CurrentDomain
                .GetAssemblies()
                .Select(a => a.GetName().Name);
            if (PmcArchetypeEngine.IsGravityPresent(assemblyNames))
            {
                return true;
            }

            var modsRoot = System.IO.Path.GetDirectoryName(modPath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
            if (!string.IsNullOrEmpty(modsRoot) && Directory.Exists(modsRoot))
            {
                var dirNames = Directory.GetDirectories(modsRoot).Select(System.IO.Path.GetFileName);
                if (PmcArchetypeEngine.IsGravityPresent(dirNames))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Never block mod startup on reflection/filesystem inspection quirks.
        }

        return false;
    }

    private List<BotType> CollectDonorBotTypes(params string[] donorRoles)
    {
        var donors = new List<BotType>(donorRoles.Length);
        foreach (var donorRole in donorRoles)
        {
            if (botTable.Types.TryGetValue(donorRole, out var donor) && donor is not null)
            {
                donors.Add(donor);
            }
        }

        return donors;
    }

    private int SeedWeaponPresetsForPmcs(PmcArchetypesConfig archConfig)
    {
        var weaponIds = PmcArchetypeEngine.CollectAllConfiguredWeaponIds(archConfig);
        var validWeaponIds = new List<MongoId>();
        var presetTrees = new List<List<Item>>();
        foreach (var id in weaponIds)
        {
            if (!MongoId.IsValidMongoId(id)) continue;
            var tpl = new MongoId(id);
            validWeaponIds.Add(tpl);
            var preset = presetHelper.GetDefaultPreset(tpl);
            if (preset?.Items is { Count: > 0 })
            {
                presetTrees.Add(preset.Items);
            }
        }

        var donorBotTypes = CollectDonorBotTypes(
            "pmcbear", "pmcusec", "pmcbot", "exusec",
            "bossknight", "followerbirdeye", "followerbigpipe",
            "bossboar", "bossboarsniper", "bossgluhar", "bosskilla",
            "bosskolontay", "bosssanitar", "bosswedge",
            "marksman", "assault", "blackdivision");

        var totalLinks = 0;
        foreach (var role in new[] { "pmcbear", "pmcusec" })
        {
            if (botTable.Types.TryGetValue(role, out var botType) && botType is not null)
            {
                totalLinks += BossArchetypeEngine.SeedWeaponModsFromDonorBots(botType, validWeaponIds, donorBotTypes);
                totalLinks += PmcArchetypeEngine.SeedPresetModsIntoBotType(botType, presetTrees);
                totalLinks += PmcArchetypeEngine.SeedRequiredModsIntoBotType(
                    botType,
                    validWeaponIds,
                    tpl => modPoolService.GetRequiredModsForWeaponSlot(tpl));
                totalLinks += PmcArchetypeEngine.SeedPmcArmorAndHelmetDefaults(botType, archConfig, templateTable.Items);
            }
        }

        return totalLinks;
    }

    private int SeedNightAndTacticalModsForPmcs(PmcModCatalog modCatalog)
    {
        var totalLinks = 0;
        foreach (var (role, isBear) in new[] { ("pmcbear", true), ("pmcusec", false) })
        {
            if (botTable.Types.TryGetValue(role, out var botType) && botType is not null)
            {
                totalLinks += modCatalog.SeedNightAndTacticalModsIntoBotType(botType, templateTable.Items, isBear);
            }
        }

        return totalLinks;
    }

    private int ApplyCustomMapWavesAndCaps(PmcArchetypesConfig archConfig)
    {
        var touchedMaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (mapId, cap) in archConfig.MapBotCapOverrides)
        {
            if (cap.MaxBotCap.HasValue && botConfig.MaxBotCap is not null)
            {
                botConfig.MaxBotCap[mapId] = cap.MaxBotCap.Value;
                touchedMaps.Add(mapId);
            }

            var loc = locationTable.GetLocation(mapId);
            if (loc?.Base is not null)
            {
                if (cap.MaxBotPerZone.HasValue)
                {
                    loc.Base.MaxBotPerZone = cap.MaxBotPerZone.Value;
                }
                if (cap.BotMaxPvE.HasValue)
                {
                    loc.Base.BotMaxPvE = cap.BotMaxPvE.Value;
                }
                touchedMaps.Add(mapId);
            }
        }

        foreach (var (mapId, waves) in archConfig.CustomPmcWavesByMap)
        {
            if (waves is null || waves.Count == 0) continue;

            var spawns = PmcArchetypeEngine.BuildBossLocationSpawns(waves);

            var loc = locationTable.GetLocation(mapId);
            if (loc?.Base?.BossLocationSpawn is not null)
            {
                loc.Base.BossLocationSpawn.RemoveAll(b =>
                    string.Equals(b.BossName, "pmcBEAR", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(b.BossName, "pmcUSEC", StringComparison.OrdinalIgnoreCase));
                loc.Base.BossLocationSpawn.AddRange(spawns);
            }

            touchedMaps.Add(mapId);
        }

        foreach (var (mapId, extraWaves) in archConfig.AdditionalPmcWavesByMap)
        {
            if (extraWaves is null || extraWaves.Count == 0) continue;

            var spawns = PmcArchetypeEngine.BuildBossLocationSpawns(extraWaves);

            var loc = locationTable.GetLocation(mapId);
            if (loc?.Base?.BossLocationSpawn is not null)
            {
                loc.Base.BossLocationSpawn.AddRange(spawns);
                touchedMaps.Add(mapId);
            }
        }

        return touchedMaps.Count;
    }
}
