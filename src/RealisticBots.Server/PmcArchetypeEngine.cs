using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace RealisticBots.Server;

public static class PmcArchetypeEngine
{
    /// <summary>
    /// Forces 100% PMC hostility across same-faction and cross-faction encounters so AI BEAR/USEC
    /// never spawn passive/friendly toward the player and ignore them until shot.
    /// </summary>
    public static int ApplyPmcHostility(PmcConfig pmcConfig)
    {
        if (pmcConfig.HostilitySettings is null || pmcConfig.HostilitySettings.Count == 0)
        {
            return 0;
        }

        var updated = 0;
        foreach (var (key, settings) in pmcConfig.HostilitySettings)
        {
            if (settings is null)
            {
                continue;
            }

            if (!key.Equals("pmcbear", StringComparison.OrdinalIgnoreCase)
                && !key.Equals("pmcusec", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            settings.BearEnemyChance = 100;
            settings.UsecEnemyChance = 100;
            settings.SavageEnemyChance = 100;
            settings.SavagePlayerBehaviour = "AlwaysEnemies";

            if (settings.ChancedEnemies is not null)
            {
                foreach (var ce in settings.ChancedEnemies)
                {
                    if (ce is null) continue;
                    if (string.Equals(ce.Role, "pmcBEAR", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ce.Role, "pmcUSEC", StringComparison.OrdinalIgnoreCase))
                    {
                        ce.EnemyChance = 100;
                    }
                }
            }

            updated++;
        }

        return updated;
    }

    /// <summary>
    /// Eliminates vanilla EFT spawn blindness (7.8s WaitNewLookSensor), 72-325s bathroom/spawn camping
    /// (ReserveTimeStay/ChangeWayTime), and 1m rear-hearing deafness (BotClosePanicDist) on PMCs and scavs.
    /// </summary>
    public static int ApplyPmcResponsiveness(IDictionary<string, BotType?> botTypes)
    {
        var touched = 0;
        var tacticalRoles = new[] { "pmcbear", "pmcusec", "pmcbot", "exusec" };

        foreach (var role in tacticalRoles)
        {
            var botType = FindBotTypeIgnoreCase(botTypes, role);
            if (botType?.BotDifficulty is null || botType.BotDifficulty.Count == 0)
            {
                continue;
            }

            foreach (var diff in botType.BotDifficulty.Values)
            {
                if (diff is null) continue;

                var look = diff.Look;
                if (look is not null)
                {
                    CapFloat(look.WaitNewSensor, 0.65f, v => look.WaitNewSensor = v);
                    CapFloat(look.WaitNewLookSensor, 1.0f, v => look.WaitNewLookSensor = v);
                    CapFloat(look.LookAroundDelta, 0.6f, v => look.LookAroundDelta = v);
                    CapFloat(look.CloseDeltaTimeSec, 0.05f, v => look.CloseDeltaTimeSec = v);
                    CapFloat(look.MiddleDeltaTimeSec, 0.4f, v => look.MiddleDeltaTimeSec = v);
                    FloorFloat(look.VisibilityChangeSpeed, 2.2f, v => look.VisibilityChangeSpeed = v);
                    FloorFloat(look.GoalToFullDissapear, 0.7f, v => look.GoalToFullDissapear = v);
                }

                var hearing = diff.Hearing;
                if (hearing is not null)
                {
                    FloorFloat(hearing.BotClosePanicDist, 10.0f, v => hearing.BotClosePanicDist = v);
                }

                var mind = diff.Mind;
                if (mind is not null)
                {
                    FloorFloat(mind.AttackImmediatlyChance0100, 85f, v => mind.AttackImmediatlyChance0100 = v);
                }

                var patrol = diff.Patrol;
                if (patrol is not null)
                {
                    CapFloat(patrol.LookTimeBase, 5.0f, v => patrol.LookTimeBase = v);
                    CapFloat(patrol.ReserveTimeStay, 10.0f, v => patrol.ReserveTimeStay = v);
                    CapFloat(patrol.ChangeWayTime, 40.0f, v => patrol.ChangeWayTime = v);
                    FloorFloat(patrol.VisionDistanceCoefPeace, 0.92f, v => patrol.VisionDistanceCoefPeace = v);
                    patrol.TryChooseReserveWayOnStart = false;
                }
            }

            touched++;
        }

        // Also ensure regular scavs aren't completely deaf to a PMC walking up 3m behind them.
        var scav = FindBotTypeIgnoreCase(botTypes, "assault");
        if (scav?.BotDifficulty is not null)
        {
            foreach (var diff in scav.BotDifficulty.Values)
            {
                if (diff is null) continue;
                if (diff.Hearing is not null)
                {
                    FloorFloat(diff.Hearing.BotClosePanicDist, 7.0f, v => diff.Hearing.BotClosePanicDist = v);
                }

                if (diff.Look is not null)
                {
                    CapFloat(diff.Look.WaitNewLookSensor, 2.2f, v => diff.Look.WaitNewLookSensor = v);
                }
            }

            touched++;
        }

        return touched;
    }

    private static BotType? FindBotTypeIgnoreCase(IDictionary<string, BotType?> botTypes, string role)
    {
        if (botTypes.TryGetValue(role, out var direct))
        {
            return direct;
        }

        foreach (var (k, v) in botTypes)
        {
            if (k.Equals(role, StringComparison.OrdinalIgnoreCase))
            {
                return v;
            }
        }

        return null;
    }

    private static void CapFloat(float? current, float maxVal, Action<float> setter)
    {
        if (!current.HasValue || current.Value > maxVal)
        {
            setter(maxVal);
        }
    }

    private static void FloorFloat(float? current, float minVal, Action<float> setter)
    {
        if (!current.HasValue || current.Value < minVal)
        {
            setter(minVal);
        }
    }

    public static List<BossLocationSpawn> BuildBossLocationSpawns(IEnumerable<CustomPmcWaveConfig> waves)
    {
        var result = new List<BossLocationSpawn>();
        foreach (var w in waves)
        {
            var role = string.IsNullOrWhiteSpace(w.Faction) ? "pmcUSEC" : w.Faction;
            var diff = string.IsNullOrWhiteSpace(w.Difficulty) ? "normal" : w.Difficulty;
            result.Add(new BossLocationSpawn
            {
                BossName = role,
                BossChance = Math.Clamp(w.Chance, 0, 100),
                BossDifficulty = diff,
                BossEscortType = role,
                BossEscortDifficulty = diff,
                BossEscortAmount = string.IsNullOrWhiteSpace(w.EscortAmount) ? "1,2" : w.EscortAmount,
                BossZone = w.Zone ?? string.Empty,
                Time = w.Time,
                Delay = w.Delay,
                IgnoreMaxBots = w.IgnoreMaxBots,
                IsRandomTimeSpawn = w.RandomTimeSpawn,
                IsBossPlayer = false,
                SpawnMode = ["pve", "regular"],
                TriggerId = string.Empty,
                TriggerName = string.Empty
            });
        }

        return result;
    }

    public static HashSet<string> CollectAllConfiguredWeaponIds(PmcArchetypesConfig config)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var arch in config.Archetypes.Values)
        {
            foreach (var fac in arch.Factions.Values)
            {
                foreach (var id in fac.PrimaryWeapons) ids.Add(id);
                foreach (var id in fac.OptionalWttPrimaryWeapons) ids.Add(id);
                foreach (var id in fac.SecondarySmgs) ids.Add(id);
                foreach (var id in fac.Sidearms) ids.Add(id);
                foreach (var id in fac.OptionalWttSidearms) ids.Add(id);
            }
        }

        return ids;
    }

    public static int SeedPresetModsIntoBotType(
        BotType botType,
        IEnumerable<List<Item>> presetItemTrees)
    {
        var mods = botType.BotInventory.Mods;
        var addedLinks = 0;

        foreach (var items in presetItemTrees)
        {
            if (items.Count == 0) continue;

            var byId = new Dictionary<string, Item>(items.Count, StringComparer.Ordinal);
            foreach (var it in items)
            {
                byId[it.Id.ToString()] = it;
            }

            foreach (var child in items)
            {
                if (string.IsNullOrEmpty(child.ParentId) || string.IsNullOrEmpty(child.SlotId))
                {
                    continue;
                }

                // Skip ammo inside magazines/chambers; BotWeaponGenerator fills cartridges from BotInventory.Ammo.
                if (child.SlotId.Equals("cartridges", StringComparison.OrdinalIgnoreCase)
                    || child.SlotId.StartsWith("patron_in_weapon", StringComparison.OrdinalIgnoreCase)
                    || child.SlotId.StartsWith("camora_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!byId.TryGetValue(child.ParentId, out var parent))
                {
                    continue;
                }

                if (!mods.TryGetValue(parent.Template, out var slotMap))
                {
                    slotMap = new Dictionary<string, HashSet<MongoId>>();
                    mods[parent.Template] = slotMap;
                }

                if (!slotMap.TryGetValue(child.SlotId, out var allowed))
                {
                    allowed = [];
                    slotMap[child.SlotId] = allowed;
                }

                if (allowed.Add(child.Template))
                {
                    addedLinks++;
                }
            }
        }

        return addedLinks;
    }

    public static int SeedRequiredModsIntoBotType(
        BotType botType,
        IEnumerable<MongoId> rootWeaponIds,
        Func<MongoId, Dictionary<string, HashSet<MongoId>>?> getRequiredMods)
    {
        var mods = botType.BotInventory.Mods;
        var addedLinks = 0;
        var visited = new HashSet<MongoId>();
        var queue = new Queue<MongoId>();

        foreach (var root in rootWeaponIds)
        {
            if (visited.Add(root))
            {
                queue.Enqueue(root);
            }
        }

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var requiredBySlot = getRequiredMods(current);
            if (requiredBySlot is null || requiredBySlot.Count == 0)
            {
                continue;
            }

            if (!mods.TryGetValue(current, out var slotMap))
            {
                slotMap = new Dictionary<string, HashSet<MongoId>>();
                mods[current] = slotMap;
            }

            foreach (var (slotName, candidates) in requiredBySlot)
            {
                if (candidates is null || candidates.Count == 0)
                {
                    continue;
                }

                if (!slotMap.TryGetValue(slotName, out var allowed))
                {
                    allowed = [];
                    slotMap[slotName] = allowed;
                }

                if (allowed.Count == 0)
                {
                    foreach (var modTpl in candidates)
                    {
                        if (allowed.Add(modTpl))
                        {
                            addedLinks++;
                        }
                    }
                }

                foreach (var modTpl in allowed)
                {
                    if (visited.Add(modTpl))
                    {
                        queue.Enqueue(modTpl);
                    }
                }
            }
        }

        return addedLinks;
    }
    public static PmcValidationSummary SanitizeAndValidatePools(
        PmcArchetypesConfig config,
        Func<string, bool> isItemInDb,
        Func<string, bool>? isWeaponModdable = null)
    {
        var summary = new PmcValidationSummary();
        isWeaponModdable ??= isItemInDb;

        foreach (var (archName, arch) in config.Archetypes)
        {
            foreach (var (facName, fac) in arch.Factions)
            {
                string ctx = $"{archName}.{facName}";

                FilterList(fac.PrimaryWeapons, isWeaponModdable, isOptional: false, $"{ctx}.PrimaryWeapons", summary);
                FilterList(fac.SecondarySmgs, isWeaponModdable, isOptional: false, $"{ctx}.SecondarySmgs", summary);
                FilterList(fac.Sidearms, isWeaponModdable, isOptional: false, $"{ctx}.Sidearms", summary);
                FilterList(fac.ArmoredRigs, isItemInDb, isOptional: false, $"{ctx}.ArmoredRigs", summary);
                FilterList(fac.ArmorVests, isItemInDb, isOptional: false, $"{ctx}.ArmorVests", summary);
                FilterList(fac.UnarmoredRigs, isItemInDb, isOptional: false, $"{ctx}.UnarmoredRigs", summary);
                FilterList(fac.Helmets, isItemInDb, isOptional: false, $"{ctx}.Helmets", summary);
                FilterList(fac.NonArmorHeadwear, isItemInDb, isOptional: false, $"{ctx}.NonArmorHeadwear", summary);
                FilterList(fac.Headsets, isItemInDb, isOptional: false, $"{ctx}.Headsets", summary);
                FilterList(fac.FaceCovers, isItemInDb, isOptional: false, $"{ctx}.FaceCovers", summary);
                FilterList(fac.Backpacks, isItemInDb, isOptional: false, $"{ctx}.Backpacks", summary);
                FilterList(fac.Grenades, isItemInDb, isOptional: false, $"{ctx}.Grenades", summary);
                FilterList(fac.Medkits, isItemInDb, isOptional: false, $"{ctx}.Medkits", summary);
                FilterList(fac.Tourniquets, isItemInDb, isOptional: false, $"{ctx}.Tourniquets", summary);
                FilterList(fac.Bandages, isItemInDb, isOptional: false, $"{ctx}.Bandages", summary);
                FilterList(fac.Splints, isItemInDb, isOptional: false, $"{ctx}.Splints", summary);
                FilterList(fac.Drugs, isItemInDb, isOptional: false, $"{ctx}.Drugs", summary);
                FilterList(fac.Stims, isItemInDb, isOptional: false, $"{ctx}.Stims", summary);
                FilterList(fac.Drinks, isItemInDb, isOptional: false, $"{ctx}.Drinks", summary);
                FilterList(fac.Food, isItemInDb, isOptional: false, $"{ctx}.Food", summary);

                foreach (var (cal, ammoIds) in fac.Ammo)
                {
                    FilterList(ammoIds, isItemInDb, isOptional: false, $"{ctx}.Ammo.{cal}", summary);
                }

                if (config.EnableOptionalWttPools && config.ValidateOptionalItemsOnStartup)
                {
                    FilterList(fac.OptionalWttPrimaryWeapons, isWeaponModdable, isOptional: true, $"{ctx}.OptionalWttPrimaryWeapons", summary);
                    FilterList(fac.OptionalWttSidearms, isWeaponModdable, isOptional: true, $"{ctx}.OptionalWttSidearms", summary);
                    FilterList(fac.OptionalWttArmoredRigs, isItemInDb, isOptional: true, $"{ctx}.OptionalWttArmoredRigs", summary);
                    FilterList(fac.OptionalWttArmorVests, isItemInDb, isOptional: true, $"{ctx}.OptionalWttArmorVests", summary);
                    FilterList(fac.OptionalWttUnarmoredRigs, isItemInDb, isOptional: true, $"{ctx}.OptionalWttUnarmoredRigs", summary);
                    FilterList(fac.OptionalWttHelmets, isItemInDb, isOptional: true, $"{ctx}.OptionalWttHelmets", summary);
                    FilterList(fac.OptionalWttHeadsets, isItemInDb, isOptional: true, $"{ctx}.OptionalWttHeadsets", summary);
                    FilterList(fac.OptionalWttBackpacks, isItemInDb, isOptional: true, $"{ctx}.OptionalWttBackpacks", summary);
                }
                else if (!config.EnableOptionalWttPools)
                {
                    fac.OptionalWttPrimaryWeapons.Clear();
                    fac.OptionalWttSidearms.Clear();
                    fac.OptionalWttArmoredRigs.Clear();
                    fac.OptionalWttArmorVests.Clear();
                    fac.OptionalWttUnarmoredRigs.Clear();
                    fac.OptionalWttHelmets.Clear();
                    fac.OptionalWttHeadsets.Clear();
                    fac.OptionalWttBackpacks.Clear();
                }
            }
        }

        return summary;
    }

    public static string? SelectArchetypeForMap(PmcArchetypesConfig config, string? mapId, Random rng)
    {
        if (config.Archetypes.Count == 0)
        {
            return null;
        }

        var normalizedMap = (mapId ?? string.Empty).Trim().ToLowerInvariant();
        Dictionary<string, int>? weights = null;

        if (!string.IsNullOrEmpty(normalizedMap))
        {
            config.ArchetypeSpawnWeightsByMap.TryGetValue(normalizedMap, out weights);
        }

        if (weights is null || weights.Count == 0)
        {
            config.ArchetypeSpawnWeightsByMap.TryGetValue("bigmap", out weights);
        }

        var eligible = new List<(string Key, int Weight)>();
        if (weights is not null)
        {
            foreach (var (archKey, weight) in weights)
            {
                if (weight <= 0 || !config.Archetypes.TryGetValue(archKey, out var arch))
                {
                    continue;
                }

                if (!IsArchetypeAllowedOnMap(arch, normalizedMap))
                {
                    continue;
                }

                eligible.Add((archKey, weight));
            }
        }

        if (eligible.Count == 0)
        {
            foreach (var (archKey, arch) in config.Archetypes)
            {
                if (IsArchetypeAllowedOnMap(arch, normalizedMap))
                {
                    eligible.Add((archKey, 1));
                }
            }
        }

        if (eligible.Count == 0)
        {
            return null;
        }

        var totalWeight = eligible.Sum(e => e.Weight);
        var roll = rng.Next(totalWeight);
        var acc = 0;
        foreach (var (key, weight) in eligible)
        {
            acc += weight;
            if (roll < acc)
            {
                return key;
            }
        }

        return eligible[0].Key;
    }

    public static bool IsArchetypeAllowedOnMap(PmcArchetypeProfile arch, string normalizedMap)
    {
        if (string.IsNullOrEmpty(normalizedMap))
        {
            return true;
        }

        if (arch.ExcludedMaps.Any(m => string.Equals(m, normalizedMap, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (arch.AllowedMaps.Count == 0 || arch.AllowedMaps.Contains("*"))
        {
            return true;
        }

        return arch.AllowedMaps.Any(m => string.Equals(m, normalizedMap, StringComparison.OrdinalIgnoreCase));
    }

    public static string NormalizeFaction(string? side, string? role)
    {
        if (!string.IsNullOrWhiteSpace(side))
        {
            if (side.Contains("bear", StringComparison.OrdinalIgnoreCase)) return "BEAR";
            if (side.Contains("usec", StringComparison.OrdinalIgnoreCase)) return "USEC";
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            if (role.Contains("bear", StringComparison.OrdinalIgnoreCase)) return "BEAR";
            if (role.Contains("usec", StringComparison.OrdinalIgnoreCase)) return "USEC";
        }

        return "USEC";
    }

    public static PmcFactionLoadout? ResolveFactionLoadout(PmcArchetypeProfile arch, string faction)
    {
        if (arch.Factions.TryGetValue(faction, out var exact))
        {
            return exact;
        }

        if (arch.Factions.TryGetValue("ANY", out var any))
        {
            return any;
        }

        return arch.Factions.Values.FirstOrDefault();
    }

    public static PmcRolledContext? ApplyArchetypeToBotTemplate(
        BotType botTemplate,
        PmcArchetypesConfig config,
        string? mapId,
        string? side,
        string? role,
        Random rng)
    {
        var archetypeKey = SelectArchetypeForMap(config, mapId, rng);
        if (archetypeKey is null || !config.Archetypes.TryGetValue(archetypeKey, out var arch))
        {
            return null;
        }

        var faction = NormalizeFaction(side, role);
        var fac = ResolveFactionLoadout(arch, faction);
        if (fac is null)
        {
            return null;
        }

        var eq = botTemplate.BotInventory.Equipment;
        var eqChances = botTemplate.BotChances.EquipmentChances;

        // 1. Primary weapon pool
        var primaries = CombinePools(fac.PrimaryWeapons, fac.OptionalWttPrimaryWeapons, config.EnableOptionalWttPools);
        if (primaries.Count > 0)
        {
            eq[EquipmentSlots.FirstPrimaryWeapon] = BuildEqualWeights(primaries);
            eqChances["FirstPrimaryWeapon"] = 100;
        }

        // 2. Sidearm vs Secondary SMG (e.g. Recon backup SMG or pistol)
        var sidearms = CombinePools(fac.Sidearms, fac.OptionalWttSidearms, config.EnableOptionalWttPools);
        var hasSecondarySmg = fac.SecondarySmgs.Count > 0
            && RollPercent(arch.SidearmChancePercent, rng)
            && RollPercent(arch.SecondarySmgInsteadOfPistolChancePercent, rng);

        if (hasSecondarySmg)
        {
            eq[EquipmentSlots.SecondPrimaryWeapon] = BuildEqualWeights(fac.SecondarySmgs);
            eqChances["SecondPrimaryWeapon"] = 100;
            eqChances["Holster"] = 0;
        }
        else
        {
            eqChances["SecondPrimaryWeapon"] = 0;
            if (sidearms.Count > 0)
            {
                eq[EquipmentSlots.Holster] = BuildEqualWeights(sidearms);
                eqChances["Holster"] = ClampChance(arch.SidearmChancePercent);
            }
            else
            {
                eqChances["Holster"] = 0;
            }
        }

        // 3. Mutually exclusive ArmorVest + UnarmoredRig vs ArmoredRig vs Unarmored-only
        var armoredRigs = CombinePools(fac.ArmoredRigs, fac.OptionalWttArmoredRigs, config.EnableOptionalWttPools);
        var armorVests = CombinePools(fac.ArmorVests, fac.OptionalWttArmorVests, config.EnableOptionalWttPools);
        var unarmoredRigs = CombinePools(fac.UnarmoredRigs, fac.OptionalWttUnarmoredRigs, config.EnableOptionalWttPools);

        var wearsProtection = RollPercent(arch.ArmorOrArmoredRigChancePercent, rng);
        if (wearsProtection)
        {
            var useArmoredRig = armoredRigs.Count > 0 && (armorVests.Count == 0 || RollPercent(arch.ArmoredRigVsVestRatioPercent, rng));
            if (useArmoredRig)
            {
                eq[EquipmentSlots.TacticalVest] = BuildEqualWeights(armoredRigs);
                eqChances["TacticalVest"] = 100;
                eqChances["ArmorVest"] = 0;
            }
            else if (armorVests.Count > 0)
            {
                eq[EquipmentSlots.ArmorVest] = BuildEqualWeights(armorVests);
                eqChances["ArmorVest"] = 100;
                if (unarmoredRigs.Count > 0)
                {
                    eq[EquipmentSlots.TacticalVest] = BuildEqualWeights(unarmoredRigs);
                    eqChances["TacticalVest"] = 100;
                }
            }
        }
        else
        {
            eqChances["ArmorVest"] = 0;
            if (unarmoredRigs.Count > 0)
            {
                eq[EquipmentSlots.TacticalVest] = BuildEqualWeights(unarmoredRigs);
                eqChances["TacticalVest"] = 100;
            }
        }

        // 4. Headwear (Helmet vs Boonie/Cap vs bare)
        var helmets = CombinePools(fac.Helmets, fac.OptionalWttHelmets, config.EnableOptionalWttPools);
        var headRoll = rng.NextDouble() * 100.0;
        if (helmets.Count > 0 && headRoll < arch.HelmetChancePercent)
        {
            eq[EquipmentSlots.Headwear] = BuildEqualWeights(helmets);
            eqChances["Headwear"] = 100;
        }
        else if (fac.NonArmorHeadwear.Count > 0 && headRoll < arch.HelmetChancePercent + arch.NonArmorHeadwearChancePercent)
        {
            eq[EquipmentSlots.Headwear] = BuildEqualWeights(fac.NonArmorHeadwear);
            eqChances["Headwear"] = 100;
        }
        else
        {
            eqChances["Headwear"] = 0;
        }

        // 5. Headsets, FaceCover, Backpack
        var headsets = CombinePools(fac.Headsets, fac.OptionalWttHeadsets, config.EnableOptionalWttPools);
        if (headsets.Count > 0)
        {
            eq[EquipmentSlots.Earpiece] = BuildEqualWeights(headsets);
            eqChances["Earpiece"] = ClampChance(arch.HeadsetChancePercent);
        }
        else
        {
            eqChances["Earpiece"] = 0;
        }

        if (fac.FaceCovers.Count > 0)
        {
            eq[EquipmentSlots.FaceCover] = BuildEqualWeights(fac.FaceCovers);
            eqChances["FaceCover"] = ClampChance(arch.FaceCoverChancePercent);
        }
        else
        {
            eqChances["FaceCover"] = 0;
        }

        var backpacks = CombinePools(fac.Backpacks, fac.OptionalWttBackpacks, config.EnableOptionalWttPools);
        if (backpacks.Count > 0)
        {
            eq[EquipmentSlots.Backpack] = BuildEqualWeights(backpacks);
            eqChances["Backpack"] = ClampChance(arch.BackpackChancePercent);
        }
        else
        {
            eqChances["Backpack"] = 0;
        }

        // 6. Clothing (Appearance.Body / Appearance.Feet)
        var bodyClothing = fac.ClothingBody.Count > 0
            ? fac.ClothingBody
            : (faction == "BEAR" ? fac.ClothingBodyBear : fac.ClothingBodyUsec);
        var feetClothing = fac.ClothingFeet.Count > 0
            ? fac.ClothingFeet
            : (faction == "BEAR" ? fac.ClothingFeetBear : fac.ClothingFeetUsec);

        if (bodyClothing.Count > 0)
        {
            botTemplate.BotAppearance.Body = BuildEqualWeights(bodyClothing);
        }
        if (feetClothing.Count > 0)
        {
            botTemplate.BotAppearance.Feet = BuildEqualWeights(feetClothing);
        }

        // 7. Ammo tiers by caliber
        if (fac.Ammo.Count > 0)
        {
            foreach (var (caliber, ammoIds) in fac.Ammo)
            {
                if (ammoIds.Count > 0)
                {
                    botTemplate.BotInventory.Ammo[caliber] = BuildEqualWeights(ammoIds);
                }
            }
        }

        // 8. Weapon mod chances (ensure required structural slots never roll empty on SPT 5.0 templates, plus archetype attachments)
        var modChances = botTemplate.BotChances.WeaponModsChances;
        modChances["mod_barrel"] = 100;
        modChances["mod_gas_block"] = 100;
        modChances["mod_handguard"] = 100;
        modChances["mod_magazine"] = 100;
        modChances["mod_muzzle"] = 100;
        modChances["mod_pistol_grip"] = 100;
        modChances["mod_pistolgrip"] = 100;
        modChances["mod_reciever"] = 100;
        modChances["mod_stock"] = 100;
        modChances["mod_charge"] = 100;
        modChances["mod_silencer"] = ClampChance(arch.SuppressorChancePercent);
        modChances["mod_scope"] = ClampChance(arch.OpticChancePercent);
        modChances["mod_scope_000"] = ClampChance(arch.OpticChancePercent);
        modChances["mod_scope_001"] = ClampChance(arch.OpticChancePercent);
        modChances["mod_tactical"] = ClampChance(arch.TacticalDeviceChancePercent);
        modChances["mod_tactical_000"] = ClampChance(arch.TacticalDeviceChancePercent);
        modChances["mod_tactical_001"] = ClampChance(arch.TacticalDeviceChancePercent);

        // 9. Generation counts & strict zero-junk spawn loot
        var gen = botTemplate.BotGeneration.Items;
        SetUniformWeights(gen.Magazines, arch.Generation.PrimaryMagazines);
        SetUniformWeights(gen.Grenades, arch.Generation.Grenades);
        SetUniformWeights(gen.Drugs, arch.Generation.Drugs);
        SetUniformWeights(gen.Stims, arch.Generation.Stims);

        // Guaranteed structured Medkits / Tourniquets / Bandages / Splints / Drinks / Food are injected in Loot Postfix
        SetZeroWeights(gen.Healing);
        SetZeroWeights(gen.Food);
        SetZeroWeights(gen.Drink);

        if (config.DisablePmcSpawnLoot)
        {
            SetZeroWeights(gen.BackpackLoot);
            SetZeroWeights(gen.PocketLoot);
            SetZeroWeights(gen.VestLoot);
            SetZeroWeights(gen.Currency);
            SetZeroWeights(gen.SpecialItems);
            SetZeroWeights(gen.LooseLoot);

            botTemplate.BotInventory.Items.Backpack.Clear();
            botTemplate.BotInventory.Items.Pockets.Clear();
            botTemplate.BotInventory.Items.TacticalVest.Clear();
            botTemplate.BotInventory.Items.SecuredContainer.Clear();
            botTemplate.BotInventory.Items.SpecialLoot.Clear();

            // Populate TacticalVest & Pockets strictly with combat consumables (grenades, drugs, stims)
            var combatConsumables = new List<string>();
            combatConsumables.AddRange(fac.Grenades);
            combatConsumables.AddRange(fac.Drugs);
            combatConsumables.AddRange(fac.Stims);
            if (combatConsumables.Count > 0)
            {
                var pool = BuildEqualWeights(combatConsumables);
                botTemplate.BotInventory.Items.TacticalVest = new Dictionary<MongoId, double>(pool);
                botTemplate.BotInventory.Items.Pockets = new Dictionary<MongoId, double>(pool);
            }
        }

        return new PmcRolledContext
        {
            ArchetypeKey = archetypeKey,
            Faction = faction,
            Profile = arch,
            Loadout = fac
        };
    }

    public static List<string> RollGuaranteedKitTpls(PmcRolledContext ctx, Random rng)
    {
        var result = new List<string>();
        var g = ctx.Profile.Generation;
        var f = ctx.Loadout;

        AddRolled(result, f.Medkits, g.Medkits, rng);
        AddRolled(result, f.Tourniquets, g.Tourniquets, rng);
        AddRolled(result, f.Bandages, g.Bandages, rng);
        AddRolled(result, f.Splints, g.Splints, rng);
        AddRolled(result, f.Drinks, g.Drinks, rng);
        AddRolled(result, f.Food, g.Food, rng);
        return result;
    }

    private static void AddRolled(List<string> dest, List<string> pool, CountRange range, Random rng)
    {
        if (pool.Count == 0 || range.Max <= 0)
        {
            return;
        }

        var min = Math.Max(0, range.Min);
        var max = Math.Max(min, range.Max);
        var count = rng.Next(min, max + 1);
        for (var i = 0; i < count; i++)
        {
            dest.Add(pool[rng.Next(pool.Count)]);
        }
    }

    private static void FilterList(
        List<string> list,
        Func<string, bool> predicate,
        bool isOptional,
        string label,
        PmcValidationSummary summary)
    {
        for (var i = list.Count - 1; i >= 0; i--)
        {
            var id = list[i];
            if (predicate(id))
            {
                if (isOptional) summary.WttItemsActivated++;
                else summary.BaseItemsValidated++;
            }
            else
            {
                list.RemoveAt(i);
                if (isOptional)
                {
                    summary.WttItemsSkipped++;
                }
                else
                {
                    summary.MissingBaseItems++;
                    summary.Warnings.Add($"Missing base item {id} in {label}; removed from pool.");
                }
            }
        }
    }

    private static List<string> CombinePools(List<string> basePool, List<string> optionalPool, bool enableOptional)
    {
        if (!enableOptional || optionalPool.Count == 0)
        {
            return basePool;
        }

        var combined = new List<string>(basePool.Count + optionalPool.Count);
        combined.AddRange(basePool);
        combined.AddRange(optionalPool);
        return combined;
    }

    private static Dictionary<MongoId, double> BuildEqualWeights(List<string> ids)
    {
        var dict = new Dictionary<MongoId, double>(ids.Count);
        foreach (var id in ids)
        {
            if (MongoId.IsValidMongoId(id))
            {
                dict[new MongoId(id)] = 1;
            }
        }

        return dict;
    }

    private static void SetUniformWeights(GenerationData? data, CountRange range)
    {
        if (data is null) return;
        data.Weights.Clear();
        var min = Math.Max(0, range.Min);
        var max = Math.Max(min, range.Max);
        for (var c = min; c <= max; c++)
        {
            data.Weights[c] = 1;
        }
    }

    private static void SetZeroWeights(GenerationData? data)
    {
        if (data is null) return;
        data.Weights.Clear();
        data.Weights[0] = 1;
    }

    private static bool RollPercent(double pct, Random rng)
    {
        if (pct <= 0) return false;
        if (pct >= 100) return true;
        return rng.NextDouble() * 100.0 < pct;
    }

    private static double ClampChance(double pct) => Math.Clamp(pct, 0.0, 100.0);
}
