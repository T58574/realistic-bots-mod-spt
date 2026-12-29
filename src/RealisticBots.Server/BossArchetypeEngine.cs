using System.Collections.Concurrent;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Services.Bot;

namespace RealisticBots.Server;

public sealed class BossRolledContext
{
    public required string RoleKey { get; init; }
    public required string ArchetypeKey { get; init; }
    public required BossRoleConfig RoleConfig { get; init; }
    public required BossArchetypeSpec Spec { get; init; }
}

public static class BossArchetypeRuntime
{
    internal static BossArchetypesConfig? Config { get; private set; }
    internal static bool DebugLogging { get; private set; }
    internal static ItemHelper? ItemHelper { get; private set; }
    internal static BotInventoryContainerService? ContainerService { get; private set; }
    internal static PmcModCatalog? ModCatalog { get; private set; }
    internal static IDictionary<MongoId, TemplateItem>? TemplateItems { get; private set; }
    internal static ISptLogger<RealisticBotsPatcher>? Logger { get; private set; }

    public static ConcurrentDictionary<string, string> GeneratedBossArchetypes { get; } = new();

    [ThreadStatic]
    private static BossRolledContext? _currentContext;

    internal static BossRolledContext? CurrentContext
    {
        get => _currentContext;
        set => _currentContext = value;
    }

    private static bool _patchesEnabled;

    public static void Initialize(
        BossArchetypesConfig config,
        bool debugLogging,
        ItemHelper itemHelper,
        BotInventoryContainerService containerService,
        PmcModCatalog modCatalog,
        IDictionary<MongoId, TemplateItem> templateItems,
        ISptLogger<RealisticBotsPatcher> logger)
    {
        Config = config;
        DebugLogging = debugLogging;
        ItemHelper = itemHelper;
        ContainerService = containerService;
        ModCatalog = modCatalog;
        TemplateItems = templateItems;
        Logger = logger;

        if (!_patchesEnabled)
        {
            // Shared patches in PmcArchetypePatches handle both PMC and Boss contexts;
            // enable them here too in case PMC archetypes were deferred (e.g. APBS/Gravity) while bosses remain active.
            PmcArchetypeRuntime.EnsureHarmonyPatchesEnabled();
            _patchesEnabled = true;
        }
    }
}

public readonly record struct BossSpawnOverrideResult(int UpdatedEntries, int TouchedMaps);

public static class BossArchetypeEngine
{
    private static readonly HashSet<string> StandardMapBossRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "bosstagilla",
        "bosstagillaagro",
        "bosskilla",
        "bosskillaagro",
        "bossbully",
        "bosskojaniy",
        "bossgluhar",
        "bosssanitar",
        "bossboar",
        "bosskolontay"
    };

    private static readonly HashSet<string> RoamingBossRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "bossknight",
        "bosspartisan"
    };

    private static readonly HashSet<string> CultistBossRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "sectantpriest"
    };

    /// <summary>
    /// Overrides BossChance across map BossLocationSpawn entries for genuine map bosses.
    /// Never touches PMCs, raiders, rogues, regular scavs, or event zombies unless explicitly listed in PerBossChancePercent.
    /// </summary>
    public static BossSpawnOverrideResult ApplyBossSpawnChanceOverrides(
        IEnumerable<KeyValuePair<string, Location>>? locations,
        BossSpawnChanceOverrideConfig? cfg)
    {
        if (locations is null || cfg is null || !cfg.Enabled)
        {
            return default;
        }

        var defaultChance = Math.Clamp(cfg.DefaultChancePercent, 0d, 100d);
        var perBoss = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (cfg.PerBossChancePercent is not null)
        {
            foreach (var (k, v) in cfg.PerBossChancePercent)
            {
                if (!string.IsNullOrWhiteSpace(k))
                {
                    perBoss[k] = Math.Clamp(v, 0d, 100d);
                }
            }
        }

        var updatedEntries = 0;
        var touchedMaps = 0;

        foreach (var (_, location) in locations)
        {
            var spawns = location?.Base?.BossLocationSpawn;
            if (spawns is null || spawns.Count == 0)
            {
                continue;
            }

            var mapTouched = false;
            foreach (var spawn in spawns)
            {
                var name = spawn?.BossName;
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                double targetChance;
                if (perBoss.TryGetValue(name, out var explicitChance))
                {
                    targetChance = explicitChance;
                }
                else if (StandardMapBossRoles.Contains(name)
                    || (cfg.IncludeGoonsAndPartisan && RoamingBossRoles.Contains(name))
                    || (cfg.IncludeCultists && CultistBossRoles.Contains(name)))
                {
                    targetChance = defaultChance;
                }
                else
                {
                    continue;
                }

                if (!cfg.IncludeZeroChanceSpawns && spawn!.BossChance <= 0d)
                {
                    continue;
                }

                spawn!.BossChance = targetChance;
                updatedEntries++;
                mapTouched = true;
            }

            if (mapTouched)
            {
                touchedMaps++;
            }
        }

        return new BossSpawnOverrideResult(updatedEntries, touchedMaps);
    }

    private static readonly string[] ArmorPlateAndInsertSlots =
    [
        "front_plate",
        "back_plate",
        "left_side_plate",
        "right_side_plate",
        "soft_armor_front",
        "soft_armor_back",
        "soft_armor_left",
        "soft_armor_right",
        "groin",
        "groin_back",
        "collar",
        "shoulder_l",
        "shoulder_r",
        "helmet_top",
        "helmet_back",
        "helmet_ears",
        "mod_equipment",
        "mod_equipment_000",
        "mod_equipment_001"
    ];

    /// <summary>
    /// Resolves a bot role name (including case-insensitive AliasRoles such as bosstagillaagro -> bosstagilla)
    /// to its configured BossRoleConfig, or null if unmanaged/disabled.
    /// </summary>
    public static bool TryResolveBossRole(
        BossArchetypesConfig? cfg,
        string? role,
        out string canonicalKey,
        out BossRoleConfig? roleConfig)
    {
        canonicalKey = string.Empty;
        roleConfig = null;
        if (cfg is null || !cfg.Enabled || string.IsNullOrWhiteSpace(role))
        {
            return false;
        }

        // Never rely on Dictionary comparer surviving System.Text.Json deserialization (which constructs Ordinal dictionaries);
        // always match canonical keys and alias roles case-insensitively (e.g. SPT passes "bossTagilla" / "bossTagillaAgro").
        foreach (var (key, entry) in cfg.Bosses)
        {
            if (entry is null || !entry.Enabled || entry.Archetypes.Count == 0)
            {
                continue;
            }

            if (string.Equals(key, role, StringComparison.OrdinalIgnoreCase)
                || entry.AliasRoles.Any(a => string.Equals(a, role, StringComparison.OrdinalIgnoreCase)))
            {
                canonicalKey = key;
                roleConfig = entry;
                return true;
            }
        }

        return false;
    }

    public static List<string> GetAllTargetRoles(BossArchetypesConfig cfg)
    {
        var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, entry) in cfg.Bosses)
        {
            if (entry is null || !entry.Enabled)
            {
                continue;
            }

            roles.Add(key);
            foreach (var alias in entry.AliasRoles)
            {
                if (!string.IsNullOrWhiteSpace(alias))
                {
                    roles.Add(alias);
                }
            }
        }

        return roles.ToList();
    }

    public static HashSet<string> CollectAllWeaponIds(BossRoleConfig roleCfg)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in roleCfg.Archetypes.Values)
        {
            foreach (var w in spec.PrimaryWeapons) ids.Add(w);
            foreach (var w in spec.Sidearms) ids.Add(w);
        }

        return ids;
    }

    public static HashSet<string> CollectAllEquipmentIds(BossRoleConfig roleCfg)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in roleCfg.Archetypes.Values)
        {
            foreach (var x in spec.Headwear) ids.Add(x);
            foreach (var x in spec.FaceCover) ids.Add(x);
            foreach (var x in spec.ArmorVests) ids.Add(x);
            foreach (var x in spec.TacticalVests) ids.Add(x);
            foreach (var x in spec.ArmoredRigs) ids.Add(x);
            foreach (var x in spec.Earpiece) ids.Add(x);
        }

        return ids;
    }

    public static BossArchetypeSpec? PickWeightedArchetype(
        BossRoleConfig roleCfg,
        Random rng,
        out string pickedKey)
    {
        pickedKey = string.Empty;
        var candidates = roleCfg.Archetypes
            .Where(kv => kv.Value is not null && kv.Value.Weight > 0 && kv.Value.PrimaryWeapons.Count > 0)
            .ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        var total = candidates.Sum(kv => kv.Value.Weight);
        var roll = rng.Next(total);
        var acc = 0;
        foreach (var (key, spec) in candidates)
        {
            acc += spec.Weight;
            if (roll < acc)
            {
                pickedKey = key;
                return spec;
            }
        }

        pickedKey = candidates[^1].Key;
        return candidates[^1].Value;
    }

    /// <summary>
    /// Copies rich weapon attachment subtrees (railed handguards, dust covers, mounts, foregrips,
    /// muzzle brakes, optics, lights, extended mags) for every boss weapon from donor bot pools
    /// (e.g. PMC bear/usec, raiders, bosses) so custom boss guns like Tagilla's AK-104 never spawn bare stock.
    /// </summary>
    public static int SeedWeaponModsFromDonorBots(
        BotType targetBotType,
        IEnumerable<MongoId> rootWeaponIds,
        IEnumerable<BotType> donorBotTypes)
    {
        var roots = rootWeaponIds as IList<MongoId> ?? rootWeaponIds.ToList();
        var donors = donorBotTypes as IList<BotType> ?? donorBotTypes.ToList();
        if (roots.Count == 0 || donors.Count == 0)
        {
            return 0;
        }

        var mergedDonorMods = new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>();
        foreach (var donor in donors)
        {
            if (donor?.BotInventory?.Mods is { Count: > 0 } rootMods)
            {
                MergeModPool(mergedDonorMods, rootMods);
            }

            if (donor?.DifficultyVariants is { Count: > 0 })
            {
                foreach (var variant in donor.DifficultyVariants.Values)
                {
                    if (variant?.BotInventory?.Mods is { Count: > 0 } variantMods)
                    {
                        MergeModPool(mergedDonorMods, variantMods);
                    }
                }
            }
        }

        if (mergedDonorMods.Count == 0)
        {
            return 0;
        }

        targetBotType.BotInventory.Mods ??= new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>();
        var added = CopySubtreeFromDonor(targetBotType.BotInventory.Mods, roots, mergedDonorMods);

        if (targetBotType.DifficultyVariants is { Count: > 0 })
        {
            foreach (var variant in targetBotType.DifficultyVariants.Values)
            {
                if (variant?.BotInventory?.Mods is { } variantMods)
                {
                    added += CopySubtreeFromDonor(variantMods, roots, mergedDonorMods);
                }
            }
        }

        return added;
    }

    private static void MergeModPool(
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> dest,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> src)
    {
        foreach (var (parentId, slotMap) in src)
        {
            if (slotMap is null) continue;
            if (!dest.TryGetValue(parentId, out var destSlots))
            {
                destSlots = new Dictionary<string, HashSet<MongoId>>();
                dest[parentId] = destSlots;
            }

            foreach (var (slotName, modIds) in slotMap)
            {
                if (string.IsNullOrWhiteSpace(slotName) || modIds is null || modIds.Count == 0) continue;
                // Keep camora_* revolver cylinder slots intact; only skip magazine cartridges and chamber rounds.
                if (slotName.Equals("cartridges", StringComparison.OrdinalIgnoreCase)
                    || slotName.StartsWith("patron_in_weapon", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!destSlots.TryGetValue(slotName, out var destSet))
                {
                    destSet = [];
                    destSlots[slotName] = destSet;
                }

                foreach (var modId in modIds)
                {
                    destSet.Add(modId);
                }
            }
        }
    }

    private static int CopySubtreeFromDonor(
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> targetMods,
        IList<MongoId> roots,
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> donorMods)
    {
        var added = 0;
        var visited = new HashSet<MongoId>();
        var queue = new Queue<(MongoId id, int depth)>();

        for (var i = 0; i < roots.Count; i++)
        {
            if (visited.Add(roots[i]))
            {
                queue.Enqueue((roots[i], 0));
            }
        }

        while (queue.Count > 0)
        {
            var (parentId, depth) = queue.Dequeue();
            if (depth > 5 || !donorMods.TryGetValue(parentId, out var donorSlots))
            {
                continue;
            }

            if (!targetMods.TryGetValue(parentId, out var targetSlots))
            {
                targetSlots = new Dictionary<string, HashSet<MongoId>>();
                targetMods[parentId] = targetSlots;
            }

            foreach (var (slotName, modIds) in donorSlots)
            {
                if (!targetSlots.TryGetValue(slotName, out var targetSet))
                {
                    targetSet = [];
                    targetSlots[slotName] = targetSet;
                }

                foreach (var modId in modIds)
                {
                    if (targetSet.Add(modId))
                    {
                        added++;
                    }

                    if (depth < 5 && visited.Add(modId))
                    {
                        queue.Enqueue((modId, depth + 1));
                    }
                }
            }
        }

        return added;
    }

    /// <summary>
    /// Seeds armor plates, soft armor inserts, helmet inserts, and explicit ForcedEquipmentMods
    /// (such as Killa's Maska-1SCh class-6 face shield) into a boss BotType's inventory mods table
    /// so every configured armor/helmet spawns fully protected with zero missing slots.
    /// </summary>
    public static int SeedBossEquipmentMods(
        BotType botType,
        BossRoleConfig roleCfg,
        IDictionary<MongoId, TemplateItem> templateItems)
    {
        botType.BotInventory.Mods ??= new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>();
        var added = SeedBossEquipmentModsIntoPool(botType.BotInventory.Mods, roleCfg, templateItems);

        if (botType.DifficultyVariants is { Count: > 0 })
        {
            foreach (var variant in botType.DifficultyVariants.Values)
            {
                if (variant?.BotInventory?.Mods is { } variantMods)
                {
                    added += SeedBossEquipmentModsIntoPool(variantMods, roleCfg, templateItems);
                }
            }
        }

        // Ensure armor plates, inserts, and face shields have 100% spawn chance on this boss (lowercase SPT 5.0 keys).
        botType.BotChances.EquipmentModsChances ??= new Dictionary<string, double>();
        botType.BotChances.WeaponModsChances ??= new Dictionary<string, double>();
        foreach (var slotName in ArmorPlateAndInsertSlots)
        {
            botType.BotChances.EquipmentModsChances[slotName] = 100;
        }

        return added;
    }

    private static int SeedBossEquipmentModsIntoPool(
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        BossRoleConfig roleCfg,
        IDictionary<MongoId, TemplateItem> templateItems)
    {
        var added = 0;

        var equipIds = CollectAllEquipmentIds(roleCfg);
        foreach (var rawId in equipIds)
        {
            if (!MongoId.IsValidMongoId(rawId))
            {
                continue;
            }

            var eqTpl = new MongoId(rawId);
            if (!templateItems.TryGetValue(eqTpl, out var template) || template?.Properties?.Slots is null)
            {
                continue;
            }

            if (!mods.TryGetValue(eqTpl, out var slotMap))
            {
                slotMap = new Dictionary<string, HashSet<MongoId>>();
                mods[eqTpl] = slotMap;
            }

            foreach (var slot in template.Properties.Slots)
            {
                if (string.IsNullOrWhiteSpace(slot?.Name))
                {
                    continue;
                }

                var filter = slot.Properties?.Filters?.FirstOrDefault();
                if (filter is null)
                {
                    continue;
                }

                // Prefer the item's official default Plate (for armor plates/soft inserts), else first filter entry for required slots.
                var candidates = new List<MongoId>();
                if (filter.Plate.HasValue && !filter.Plate.Value.IsEmpty)
                {
                    candidates.Add(filter.Plate.Value);
                }
                else if (slot.Required == true && filter.Filter is { Count: > 0 })
                {
                    candidates.Add(filter.Filter.First());
                }

                if (candidates.Count == 0)
                {
                    continue;
                }

                if (!slotMap.TryGetValue(slot.Name, out var modSet))
                {
                    modSet = [];
                    slotMap[slot.Name] = modSet;
                }

                foreach (var c in candidates)
                {
                    if (modSet.Add(c))
                    {
                        added++;
                    }
                }
            }
        }

        // Apply explicit ForcedEquipmentMods (e.g. Killa Maska-1SCh KE -> Killa class-6 face shield).
        foreach (var (rawParent, slots) in roleCfg.ForcedEquipmentMods)
        {
            if (!MongoId.IsValidMongoId(rawParent))
            {
                continue;
            }

            var parentTpl = new MongoId(rawParent);
            if (!mods.TryGetValue(parentTpl, out var slotMap))
            {
                slotMap = new Dictionary<string, HashSet<MongoId>>();
                mods[parentTpl] = slotMap;
            }

            foreach (var (slotName, modIds) in slots)
            {
                var forcedSet = new HashSet<MongoId>();
                foreach (var rawMod in modIds)
                {
                    if (MongoId.IsValidMongoId(rawMod))
                    {
                        forcedSet.Add(new MongoId(rawMod));
                    }
                }

                if (forcedSet.Count > 0)
                {
                    slotMap[slotName] = forcedSet;
                    added += forcedSet.Count;
                }
            }
        }

        return added;
    }

    /// <summary>
    /// Mutates a cloned boss BotType template in-place inside BotGenerator.GenerateBot Prefix
    /// to apply a rolled boss archetype cleanly with big-caliber weapons, heavy armor/rigs,
    /// guaranteed visor/plates, and generous spare magazines.
    /// </summary>
    public static BossRolledContext? ApplyArchetypeToBotTemplate(
        BotType botTemplate,
        BossArchetypesConfig cfg,
        string? role,
        Random rng,
        PmcModCatalog? modCatalog = null)
    {
        if (!TryResolveBossRole(cfg, role, out var canonicalKey, out var roleCfg) || roleCfg is null)
        {
            return null;
        }

        var spec = PickWeightedArchetype(roleCfg, rng, out var archKey);
        if (spec is null)
        {
            return null;
        }

        var eq = botTemplate.BotInventory.Equipment;
        var eqChances = botTemplate.BotChances.EquipmentChances;

        // Clear SPT 5.0 pre-baked EquipmentBuilds / WeaponBuilds so vanilla AKS-74U / bare-helmet builds never override our archetype.
        if (botTemplate.BotInventory.EquipmentBuilds is { Count: > 0 })
        {
            botTemplate.BotInventory.EquipmentBuilds = new Dictionary<MongoId, List<BotItemBuild>>();
        }

        if (botTemplate.BotInventory.WeaponBuilds is { Count: > 0 })
        {
            botTemplate.BotInventory.WeaponBuilds = new Dictionary<MongoId, List<BotItemBuild>>();
        }

        // 1. Primary & Sidearm weapons + guaranteed Scabbard (e.g. Tagilla sledgehammer).
        SetEqualWeights(eq, EquipmentSlots.FirstPrimaryWeapon, spec.PrimaryWeapons);
        eqChances["FirstPrimaryWeapon"] = 100;
        eqChances["SecondPrimaryWeapon"] = 0;

        if (spec.Sidearms.Count > 0 && spec.SidearmChancePercent > 0)
        {
            SetEqualWeights(eq, EquipmentSlots.Holster, spec.Sidearms);
            eqChances["Holster"] = spec.SidearmChancePercent;
        }
        else
        {
            eq[EquipmentSlots.Holster] = new Dictionary<MongoId, double>();
            eqChances["Holster"] = 0;
        }

        if (!string.IsNullOrWhiteSpace(roleCfg.Scabbard) && MongoId.IsValidMongoId(roleCfg.Scabbard))
        {
            SetEqualWeights(eq, EquipmentSlots.Scabbard, [roleCfg.Scabbard]);
            eqChances["Scabbard"] = 100;
        }

        // 2. Headwear, FaceCover & Earpiece (mutually clean so Killa helmet never clips with welding masks).
        if (spec.Headwear.Count > 0 && spec.HeadwearChancePercent > 0)
        {
            SetEqualWeights(eq, EquipmentSlots.Headwear, spec.Headwear);
            eqChances["Headwear"] = spec.HeadwearChancePercent;
        }
        else
        {
            eq[EquipmentSlots.Headwear] = new Dictionary<MongoId, double>();
            eqChances["Headwear"] = 0;
        }

        if (spec.FaceCover.Count > 0 && spec.FaceCoverChancePercent > 0)
        {
            SetEqualWeights(eq, EquipmentSlots.FaceCover, spec.FaceCover);
            eqChances["FaceCover"] = spec.FaceCoverChancePercent;
        }
        else
        {
            eq[EquipmentSlots.FaceCover] = new Dictionary<MongoId, double>();
            eqChances["FaceCover"] = 0;
        }

        if (spec.Earpiece.Count > 0 && spec.EarpieceChancePercent > 0)
        {
            SetEqualWeights(eq, EquipmentSlots.Earpiece, spec.Earpiece);
            eqChances["Earpiece"] = spec.EarpieceChancePercent;
        }
        else
        {
            eq[EquipmentSlots.Earpiece] = new Dictionary<MongoId, double>();
            eqChances["Earpiece"] = 0;
        }

        // 3. Body Armor + Rig OR Armored Rig.
        var useSeparateArmor = spec.ArmorVests.Count > 0 && spec.TacticalVests.Count > 0;
        if (useSeparateArmor)
        {
            SetEqualWeights(eq, EquipmentSlots.ArmorVest, spec.ArmorVests);
            SetEqualWeights(eq, EquipmentSlots.TacticalVest, spec.TacticalVests);
            eqChances["ArmorVest"] = 100;
            eqChances["TacticalVest"] = 100;
        }
        else if (spec.ArmoredRigs.Count > 0)
        {
            eq[EquipmentSlots.ArmorVest] = new Dictionary<MongoId, double>();
            SetEqualWeights(eq, EquipmentSlots.TacticalVest, spec.ArmoredRigs);
            eqChances["ArmorVest"] = 0;
            eqChances["TacticalVest"] = 100;
        }

        // 4. Weighted big-caliber ammo pools.
        if (roleCfg.AmmoWeights.Count > 0)
        {
            botTemplate.BotInventory.Ammo ??= new Dictionary<string, Dictionary<MongoId, double>>();
            foreach (var (caliber, ammoMap) in roleCfg.AmmoWeights)
            {
                var dict = new Dictionary<MongoId, double>();
                foreach (var (rawId, w) in ammoMap)
                {
                    if (w > 0 && MongoId.IsValidMongoId(rawId))
                    {
                        dict[new MongoId(rawId)] = w;
                    }
                }

                if (dict.Count > 0)
                {
                    botTemplate.BotInventory.Ammo[caliber] = dict;
                }
            }
        }

        // 5. Generous spare magazines & grenades; zero vanilla Healing/Drugs/Stims so PmcGuaranteedKitLootPatch
        //    injects exact archetype meds/stims cleanly without double-spawning or overflowing pockets/rigs.
        var genItems = botTemplate.BotGeneration?.Items;
        if (genItems is not null)
        {
            genItems.Magazines = BuildUniformRangeGen(spec.PrimaryMagazines.Min, spec.PrimaryMagazines.Max);
            genItems.Grenades = BuildUniformRangeGen(spec.GrenadeCount.Min, spec.GrenadeCount.Max);
            genItems.Healing = BuildUniformRangeGen(0, 0);
            genItems.Drugs = BuildUniformRangeGen(0, 0);
            genItems.Stims = BuildUniformRangeGen(0, 0);
        }

        if (botTemplate.BotInventory.Items is not null && spec.Grenades.Count > 0)
        {
            // Keep existing pocket/vest valuables (e.g. Factory keys) intact while ensuring grenade pools are populated.
            botTemplate.BotInventory.Items.TacticalVest ??= new Dictionary<MongoId, double>();
            botTemplate.BotInventory.Items.Pockets ??= new Dictionary<MongoId, double>();
            foreach (var raw in spec.Grenades)
            {
                if (MongoId.IsValidMongoId(raw))
                {
                    var gid = new MongoId(raw);
                    botTemplate.BotInventory.Items.TacticalVest[gid] = 2;
                    botTemplate.BotInventory.Items.Pockets[gid] = 2;
                }
            }
        }

        // 6. CQB weapon mod chances (1x optics, lights, rails/mounts, LMG slots, suppressors, guaranteed helmet visor & plates).
        var wpnChances = botTemplate.BotChances.WeaponModsChances;
        wpnChances["mod_scope"] = spec.OpticChancePercent;
        wpnChances["mod_scope_000"] = spec.OpticChancePercent;
        wpnChances["mod_scope_001"] = spec.OpticChancePercent;
        wpnChances["mod_tactical"] = spec.FlashlightChancePercent;
        wpnChances["mod_tactical_000"] = spec.FlashlightChancePercent;
        wpnChances["mod_tactical_001"] = spec.FlashlightChancePercent;
        wpnChances["mod_tactical_002"] = spec.FlashlightChancePercent;
        wpnChances["mod_tactical_003"] = spec.FlashlightChancePercent;
        wpnChances["mod_mount"] = 90;
        wpnChances["mod_mount_000"] = 90;
        wpnChances["mod_mount_001"] = 90;
        wpnChances["mod_mount_002"] = 85;
        wpnChances["mod_mount_003"] = 85;
        wpnChances["mod_handguard"] = 100;
        wpnChances["mod_reciever"] = 100;
        wpnChances["mod_gas_block"] = 100;
        wpnChances["mod_sight_rear"] = 100;
        wpnChances["mod_charge"] = 85;
        wpnChances["mod_muzzle"] = 100;
        wpnChances["mod_muzzle_000"] = 100;
        wpnChances["mod_muzzle_001"] = 100;
        wpnChances["mod_silencer"] = spec.SuppressorChancePercent;
        wpnChances["mod_foregrip"] = 85;
        wpnChances["mod_bipod"] = 85;
        wpnChances["mod_barrel"] = 100;
        wpnChances["mod_stock"] = 100;
        wpnChances["mod_stock_000"] = 100;
        wpnChances["mod_stock_akms"] = 100;
        wpnChances["mod_pistol_grip"] = 100;
        wpnChances["mod_pistolgrip"] = 100;
        wpnChances["mod_magazine"] = 100;

        botTemplate.BotChances.EquipmentModsChances ??= new Dictionary<string, double>();
        foreach (var slotName in ArmorPlateAndInsertSlots)
        {
            botTemplate.BotChances.EquipmentModsChances[slotName] = 100;
        }

        // Keep CQB sights 1x-only (NEVER leave thermal or magnified scopes on daytime Factory bosses!)
        // and honor SuppressorChancePercent cleanly when modCatalog is available.
        if (modCatalog is not null && botTemplate.BotInventory.Mods is not null)
        {
            var wantSuppressor = spec.SuppressorChancePercent > 0 && rng.Next(100) < spec.SuppressorChancePercent;
            var filteredMods = new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>(botTemplate.BotInventory.Mods.Count);
            foreach (var (parentId, slotMap) in botTemplate.BotInventory.Mods)
            {
                var clonedSlots = new Dictionary<string, HashSet<MongoId>>(slotMap.Count);
                foreach (var (slotName, modSet) in slotMap)
                {
                    if (slotName.StartsWith("mod_scope", StringComparison.OrdinalIgnoreCase))
                    {
                        if (spec.IsCqb)
                        {
                            var oneX = modSet.Where(id => modCatalog.OneXOptics.Contains(id)).ToHashSet();
                            if (oneX.Count > 0)
                            {
                                clonedSlots[slotName] = oneX;
                            }
                            else
                            {
                                // Strip thermals, REAP-IR mount, and magnified optics even if slot becomes empty.
                                clonedSlots[slotName] = modSet
                                    .Where(id => !modCatalog.AllThermalScopes.Contains(id)
                                        && id != PmcModCatalog.ReapIrMount
                                        && !modCatalog.MagnifiedOptics.Contains(id))
                                    .ToHashSet();
                            }
                        }
                        else
                        {
                            clonedSlots[slotName] = modSet
                                .Where(id => !modCatalog.AllThermalScopes.Contains(id) && id != PmcModCatalog.ReapIrMount)
                                .ToHashSet();
                        }
                    }
                    else if (!wantSuppressor
                        && (slotName.StartsWith("mod_muzzle", StringComparison.OrdinalIgnoreCase)
                            || slotName.Equals("mod_silencer", StringComparison.OrdinalIgnoreCase)))
                    {
                        var nonSilencers = modSet.Where(id => !modCatalog.Silencers.Contains(id)).ToHashSet();
                        clonedSlots[slotName] = nonSilencers.Count > 0 ? nonSilencers : new HashSet<MongoId>(modSet);
                    }
                    else
                    {
                        clonedSlots[slotName] = new HashSet<MongoId>(modSet);
                    }
                }

                filteredMods[parentId] = clonedSlots;
            }

            botTemplate.BotInventory.Mods = filteredMods;
        }

        return new BossRolledContext
        {
            RoleKey = canonicalKey,
            ArchetypeKey = archKey,
            RoleConfig = roleCfg,
            Spec = spec
        };
    }

    public static List<string> RollGuaranteedKitTpls(BossRolledContext ctx, Random rng)
    {
        var result = new List<string>(8);
        var spec = ctx.Spec;

        if (spec.Medkits.Count > 0)
        {
            result.Add(spec.Medkits[rng.Next(spec.Medkits.Count)]);
        }

        if (spec.Tourniquets.Count > 0)
        {
            result.Add(spec.Tourniquets[rng.Next(spec.Tourniquets.Count)]);
        }

        if (spec.Stims.Count > 0)
        {
            var count = rng.Next(Math.Max(0, spec.StimCount.Min), Math.Max(spec.StimCount.Min, spec.StimCount.Max) + 1);
            for (var i = 0; i < count; i++)
            {
                result.Add(spec.Stims[rng.Next(spec.Stims.Count)]);
            }
        }

        return result;
    }

    private static void SetEqualWeights(
        Dictionary<EquipmentSlots, Dictionary<MongoId, double>> equipment,
        EquipmentSlots slot,
        List<string> ids)
    {
        var dict = new Dictionary<MongoId, double>();
        foreach (var raw in ids)
        {
            if (MongoId.IsValidMongoId(raw))
            {
                dict[new MongoId(raw)] = 1;
            }
        }

        equipment[slot] = dict;
    }

    private static GenerationData BuildUniformRangeGen(int min, int max)
    {
        var lo = Math.Max(0, min);
        var hi = Math.Max(lo, max);
        var weights = new Dictionary<double, double>();
        for (var v = lo; v <= hi; v++)
        {
            weights[v] = 1;
        }

        return new GenerationData
        {
            Weights = weights,
            Whitelist = new Dictionary<MongoId, double>()
        };
    }
}
