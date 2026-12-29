using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Bot.GlobalSettings;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace RealisticBots.Server;

public static class PmcArchetypeEngine
{
    private static readonly string[] ScavAndRaiderEnemies = ["assault", "assaultGroup", "pmcBot"];

    /// <summary>
    /// Detects Acid's Progressive Bot System (APBS) from loaded assembly names, mod GUIDs, or user/mods folder names
    /// so RealisticBots can automatically defer PMC loadout/gear generation to APBS without conflicts.
    /// </summary>
    public static bool IsApbsPresent(IEnumerable<string?> assemblyOrModNames)
    {
        foreach (var name in assemblyOrModNames)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (name.Contains("progressivebotsystem", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Detects Gravity (com.realfeels.gravity / Gravity.Server) from loaded assembly names, mod GUIDs,
    /// or user/mods folder names so RealisticBots automatically defers PMC loadouts and spawn waves to Gravity
    /// while keeping hostility, responsiveness, HP, finite ammo, and client AI active.
    /// </summary>
    public static bool IsGravityPresent(IEnumerable<string?> assemblyOrModNames)
    {
        foreach (var raw in assemblyOrModNames)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var name = raw.Trim();
            if (name.Equals("Gravity", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Gravity.Server", StringComparison.OrdinalIgnoreCase)
                || name.Equals("com.realfeels.gravity", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Gravity-", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Gravity_", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".Gravity", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("-Gravity", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Parses an APBS config.json string and returns true when normalizedHealthPool.enable is true.
    /// Tolerates JSON comments and trailing commas; returns false on missing/invalid content.
    /// </summary>
    public static bool IsApbsNormalizedHealthEnabled(string? jsonContent)
    {
        if (string.IsNullOrWhiteSpace(jsonContent))
        {
            return false;
        }

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(
                jsonContent,
                new System.Text.Json.JsonDocumentOptions
                {
                    CommentHandling = System.Text.Json.JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });

            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                return false;
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!prop.Name.Equals("normalizedHealthPool", StringComparison.OrdinalIgnoreCase)
                    || prop.Value.ValueKind != System.Text.Json.JsonValueKind.Object)
                {
                    continue;
                }

                foreach (var inner in prop.Value.EnumerateObject())
                {
                    if (inner.Name.Equals("enable", StringComparison.OrdinalIgnoreCase)
                        && inner.Value.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)
                    {
                        return inner.Value.GetBoolean();
                    }
                }
            }
        }
        catch
        {
            // Keep startup resilient if user edited APBS config with invalid JSON.
        }

        return false;
    }

    private static readonly HashSet<string> NonPlayableLocationIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "hideout",
        "develop",
        "privatearea",
        "suburbs",
        "town"
    };

    /// <summary>
    /// Backwards-compatible overload patching PmcConfig hostility only.
    /// </summary>
    public static int ApplyPmcHostility(PmcConfig pmcConfig)
    {
        return ApplyPmcHostility(pmcConfig, botTypes: null, locations: null);
    }

    /// <summary>
    /// Forces 100% PMC hostility across opposing factions (BEAR vs USEC), same-faction squads,
    /// scavs, and player encounters across ALL three SPT 5.0 layers:
    /// 1) PmcConfig.HostilitySettings (applied by LocationLifecycleService.AdjustBotHostilitySettings),
    /// 2) BotType.BotDifficulty.Mind (DefaultHostilityRule ENEMY_BOT_TYPES),
    /// 3) Location.Base.BotLocationModifier.AdditionalHostilitySettings across every playable map
    ///    (including maps like Sandbox where AdditionalHostilitySettings was null and scav Neutral lists).
    /// </summary>
    public static int ApplyPmcHostility(
        PmcConfig pmcConfig,
        IDictionary<string, BotType?>? botTypes,
        IEnumerable<KeyValuePair<string, Location>>? locations)
    {
        var updated = 0;

        // Layer 1: PmcConfig.HostilitySettings
        if (pmcConfig.HostilitySettings is { Count: > 0 })
        {
            foreach (var (key, settings) in pmcConfig.HostilitySettings)
            {
                if (settings is null) continue;

                var isBear = key.Equals("pmcbear", StringComparison.OrdinalIgnoreCase);
                var isUsec = key.Equals("pmcusec", StringComparison.OrdinalIgnoreCase);
                if (!isBear && !isUsec) continue;

                var opposingRole = isBear ? "pmcUSEC" : "pmcBEAR";
                var ownRole = isBear ? "pmcBEAR" : "pmcUSEC";

                settings.BearEnemyChance = 100;
                settings.UsecEnemyChance = 100;
                settings.SavageEnemyChance = 100;
                settings.SavagePlayerBehaviour = "AlwaysEnemies";

                settings.AdditionalEnemyTypes ??= [];
                AddUniqueIgnoreCase(settings.AdditionalEnemyTypes, opposingRole);
                foreach (var enemy in ScavAndRaiderEnemies)
                {
                    AddUniqueIgnoreCase(settings.AdditionalEnemyTypes, enemy);
                }

                if (settings.AdditionalFriendlyTypes is not null)
                {
                    settings.AdditionalFriendlyTypes.RemoveAll(r =>
                        string.Equals(r, opposingRole, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(r, "assault", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(r, "assaultGroup", StringComparison.OrdinalIgnoreCase));
                }

                settings.ChancedEnemies ??= [];
                UpsertChancedEnemy(settings.ChancedEnemies, ownRole, 100);
                UpsertChancedEnemy(settings.ChancedEnemies, opposingRole, 100);
                UpsertChancedEnemy(settings.ChancedEnemies, "assault", 100);
                UpsertChancedEnemy(settings.ChancedEnemies, "assaultGroup", 100);

                updated++;
            }
        }

        // Layer 2: BotType Mind ENEMY_BOT_TYPES (used by DefaultHostilityRule on client)
        if (botTypes is not null)
        {
            var scavRoles = new[]
            {
                WildSpawnType.assault,
                WildSpawnType.assaultGroup,
                WildSpawnType.pmcBot
            };

            foreach (var (roleKey, opposingRole) in new[]
            {
                ("pmcbear", WildSpawnType.pmcUSEC),
                ("pmcusec", WildSpawnType.pmcBEAR)
            })
            {
                var botType = FindBotTypeIgnoreCase(botTypes, roleKey);
                if (botType?.BotDifficulty is null) continue;

                foreach (var diff in botType.BotDifficulty.Values)
                {
                    var mind = diff?.Mind;
                    if (mind is null) continue;

                    mind.EnemyBotTypes ??= [];
                    if (!mind.EnemyBotTypes.Contains(opposingRole)) mind.EnemyBotTypes.Add(opposingRole);
                    foreach (var enemy in scavRoles)
                    {
                        if (!mind.EnemyBotTypes.Contains(enemy)) mind.EnemyBotTypes.Add(enemy);
                    }

                    mind.WarnBotTypes?.RemoveAll(r =>
                        r == opposingRole || r == WildSpawnType.assault || r == WildSpawnType.assaultGroup);

                    mind.FriendlyBotTypes?.RemoveAll(r =>
                        r == opposingRole || r == WildSpawnType.assault || r == WildSpawnType.assaultGroup);

                    mind.DefaultBearBehaviour = BotGlobalsMindSettings.EWarnBehaviour.AlwaysEnemies;
                    mind.DefaultUsecBehaviour = BotGlobalsMindSettings.EWarnBehaviour.AlwaysEnemies;
                    mind.DefaultSavageBehaviour = BotGlobalsMindSettings.EWarnBehaviour.AlwaysEnemies;
                }
            }
        }

        // Layer 3: Per-location BotLocationModifier.AdditionalHostilitySettings
        if (locations is not null)
        {
            foreach (var (locKey, location) in locations)
            {
                if (NonPlayableLocationIds.Contains(locKey)) continue;
                var modifier = location?.Base?.BotLocationModifier;
                if (modifier is null) continue;

                var list = modifier.AdditionalHostilitySettings is null
                    ? new List<AdditionalHostilitySettings>()
                    : modifier.AdditionalHostilitySettings.ToList();

                EnsureLocationPmcHostility(list, "pmcBEAR", "pmcUSEC");
                EnsureLocationPmcHostility(list, "pmcUSEC", "pmcBEAR");

                // Make regular scavs actively hostile to AI PMCs instead of Neutral (upsert if missing, e.g. Ground Zero).
                EnsureScavHostileToPmcs(list, "assault");
                EnsureScavHostileToPmcs(list, "assaultGroup");

                modifier.AdditionalHostilitySettings = list;
            }
        }

        return updated;
    }

    private static void EnsureScavHostileToPmcs(List<AdditionalHostilitySettings> entries, string scavRole)
    {
        var entry = entries.FirstOrDefault(e =>
            e is not null && string.Equals(e.BotRole, scavRole, StringComparison.OrdinalIgnoreCase));

        if (entry is null)
        {
            entry = new AdditionalHostilitySettings
            {
                BotRole = scavRole,
                AlwaysEnemies = [],
                AlwaysFriends = [],
                Neutral = [],
                ChancedEnemies = []
            };
            entries.Add(entry);
        }

        entry.AlwaysEnemies ??= [];
        entry.AlwaysEnemies.Add("pmcBEAR");
        entry.AlwaysEnemies.Add("pmcUSEC");
        entry.Neutral?.Remove("pmcBEAR");
        entry.Neutral?.Remove("pmcUSEC");
        entry.AlwaysFriends?.Remove("pmcBEAR");
        entry.AlwaysFriends?.Remove("pmcUSEC");
    }

    private static void EnsureLocationPmcHostility(
        List<AdditionalHostilitySettings> entries,
        string botRole,
        string opposingRole)
    {
        var entry = entries.FirstOrDefault(e =>
            e is not null && string.Equals(e.BotRole, botRole, StringComparison.OrdinalIgnoreCase));

        if (entry is null)
        {
            entry = new AdditionalHostilitySettings
            {
                BotRole = botRole,
                AlwaysEnemies = [],
                AlwaysFriends = [],
                Neutral = [],
                ChancedEnemies = []
            };
            entries.Add(entry);
        }

        entry.AlwaysEnemies ??= [];
        entry.AlwaysEnemies.Add(opposingRole);
        foreach (var enemy in ScavAndRaiderEnemies)
        {
            entry.AlwaysEnemies.Add(enemy);
        }

        entry.AlwaysFriends?.Remove(opposingRole);
        entry.AlwaysFriends?.Remove("assault");
        entry.AlwaysFriends?.Remove("assaultGroup");
        entry.Neutral?.Remove(opposingRole);
        entry.Neutral?.Remove("assault");
        entry.Neutral?.Remove("assaultGroup");
        if (entry.Warn is not null)
        {
            entry.Warn = entry.Warn
                .Where(r => !string.Equals(r, opposingRole, StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(r, "assault", StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(r, "assaultGroup", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        entry.ChancedEnemies ??= [];
        UpsertChancedEnemy(entry.ChancedEnemies, botRole, 100);
        UpsertChancedEnemy(entry.ChancedEnemies, opposingRole, 100);
        UpsertChancedEnemy(entry.ChancedEnemies, "assault", 100);
        UpsertChancedEnemy(entry.ChancedEnemies, "assaultGroup", 100);

        entry.BearPlayerBehaviour = "AlwaysEnemies";
        entry.UsecPlayerBehaviour = "AlwaysEnemies";
        entry.SavagePlayerBehaviour = "AlwaysEnemies";
        entry.BearEnemyChance = 100;
        entry.UsecEnemyChance = 100;
        entry.SavageEnemyChance = 100;
    }

    private static void AddUniqueIgnoreCase(List<string> list, string value)
    {
        if (!list.Any(x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase)))
        {
            list.Add(value);
        }
    }

    private static void UpsertChancedEnemy(List<ChancedEnemy> list, string role, int chance)
    {
        var existing = list.FirstOrDefault(c =>
            c is not null && string.Equals(c.Role, role, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            existing.EnemyChance = chance;
        }
        else
        {
            list.Add(new ChancedEnemy { Role = role, EnemyChance = chance });
        }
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

        // Also tune map bosses, boss guards, and elite faction bots out of vanilla's 7.8s WaitNewLookSensor / 1m BotClosePanicDist.
        foreach (var bossOrEliteRole in new[]
        {
            "bosstagilla", "bosstagillaagro", "bosskilla", "bosskillaagro",
            "bossbully", "bosskojaniy", "bossgluhar", "bosssanitar", "bossboar", "bosskolontay",
            "bossknight", "followerbigpipe", "followerbirdeye", "bosspartisan",
            "followergluharassault", "followergluharscout", "followergluharsecurity",
            "followerbully", "followerkojaniy", "followersanitar", "followerboar",
            "followerkolontayassault", "followerkolontaysecurity",
            "blackdivision", "vsrf", "vsrffight", "vsrfsniper"
        })
        {
            var bt = FindBotTypeIgnoreCase(botTypes, bossOrEliteRole);
            if (bt?.BotDifficulty is null) continue;

            foreach (var diff in bt.BotDifficulty.Values)
            {
                if (diff is null) continue;
                if (diff.Look is not null)
                {
                    CapFloat(diff.Look.WaitNewLookSensor, 1.2f, v => diff.Look.WaitNewLookSensor = v);
                    CapFloat(diff.Look.WaitNewSensor, 0.7f, v => diff.Look.WaitNewSensor = v);
                }

                if (diff.Hearing is not null)
                {
                    FloorFloat(diff.Hearing.BotClosePanicDist, 8.0f, v => diff.Hearing.BotClosePanicDist = v);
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
                foreach (var id in fac.CqbPrimaryWeapons) ids.Add(id);
                foreach (var id in fac.OpenPrimaryWeapons) ids.Add(id);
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
        var trees = presetItemTrees as IList<List<Item>> ?? presetItemTrees.ToList();
        var addedLinks = SeedPresetModsIntoModPool(botType.BotInventory.Mods, trees);

        if (botType.DifficultyVariants is { Count: > 0 })
        {
            foreach (var variant in botType.DifficultyVariants.Values)
            {
                if (variant?.BotInventory?.Mods is { } variantMods)
                {
                    addedLinks += SeedPresetModsIntoModPool(variantMods, trees);
                }
            }
        }

        return addedLinks;
    }

    private static int SeedPresetModsIntoModPool(
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        IList<List<Item>> presetItemTrees)
    {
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

                // Skip ammo inside magazines/chambers (preserve camora_* revolver cylinders!); BotWeaponGenerator fills cartridges from BotInventory.Ammo.
                if (child.SlotId.Equals("cartridges", StringComparison.OrdinalIgnoreCase)
                    || child.SlotId.StartsWith("patron_in_weapon", StringComparison.OrdinalIgnoreCase))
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

    /// <summary>
    /// Seeds default armor plates and required helmet/soft-armor inserts for all configured PMC
    /// Helmets, ArmorVests, and ArmoredRigs across root BotInventory.Mods and DifficultyVariants.
    /// Must run BEFORE SeedNightAndTacticalModsIntoBotType so adding mod_nvg to a helmet never
    /// defeats SPT 5.0's default helmet armor insert fallback!
    /// </summary>
    public static int SeedPmcArmorAndHelmetDefaults(
        BotType botType,
        PmcArchetypesConfig archConfig,
        IDictionary<MongoId, TemplateItem> templateItems)
    {
        var equipIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var arch in archConfig.Archetypes.Values)
        {
            foreach (var fac in arch.Factions.Values)
            {
                foreach (var id in fac.Helmets) equipIds.Add(id);
                foreach (var id in fac.OptionalWttHelmets) equipIds.Add(id);
                foreach (var id in fac.ArmorVests) equipIds.Add(id);
                foreach (var id in fac.OptionalWttArmorVests) equipIds.Add(id);
                foreach (var id in fac.ArmoredRigs) equipIds.Add(id);
                foreach (var id in fac.OptionalWttArmoredRigs) equipIds.Add(id);
            }
        }

        botType.BotInventory.Mods ??= new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>();
        var added = SeedDefaultArmorSlotsIntoPool(botType.BotInventory.Mods, equipIds, templateItems);

        if (botType.DifficultyVariants is { Count: > 0 })
        {
            foreach (var variant in botType.DifficultyVariants.Values)
            {
                if (variant?.BotInventory?.Mods is { } variantMods)
                {
                    added += SeedDefaultArmorSlotsIntoPool(variantMods, equipIds, templateItems);
                }
            }
        }

        return added;
    }

    private static int SeedDefaultArmorSlotsIntoPool(
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        HashSet<string> equipIds,
        IDictionary<MongoId, TemplateItem> templateItems)
    {
        var added = 0;
        foreach (var rawId in equipIds)
        {
            if (!MongoId.IsValidMongoId(rawId)) continue;
            var eqTpl = new MongoId(rawId);
            if (!templateItems.TryGetValue(eqTpl, out var template) || template?.Properties?.Slots is null) continue;

            foreach (var slot in template.Properties.Slots)
            {
                if (string.IsNullOrWhiteSpace(slot?.Name)) continue;
                var filter = slot.Properties?.Filters?.FirstOrDefault();
                if (filter is null) continue;

                MongoId? chosen = null;
                if (filter.Plate.HasValue && !filter.Plate.Value.IsEmpty)
                {
                    chosen = filter.Plate.Value;
                }
                else if (slot.Required == true && filter.Filter is { Count: > 0 })
                {
                    chosen = filter.Filter.First();
                }

                if (!chosen.HasValue) continue;

                if (!mods.TryGetValue(eqTpl, out var slotMap))
                {
                    slotMap = new Dictionary<string, HashSet<MongoId>>();
                    mods[eqTpl] = slotMap;
                }

                if (!slotMap.TryGetValue(slot.Name, out var modSet))
                {
                    modSet = [];
                    slotMap[slot.Name] = modSet;
                }

                if (modSet.Add(chosen.Value))
                {
                    added++;
                }
            }
        }

        return added;
    }

    public static int SeedRequiredModsIntoBotType(
        BotType botType,
        IEnumerable<MongoId> rootWeaponIds,
        Func<MongoId, Dictionary<string, HashSet<MongoId>>?> getRequiredMods)
    {
        var roots = rootWeaponIds as IList<MongoId> ?? rootWeaponIds.ToList();
        var addedLinks = SeedRequiredModsIntoModPool(botType.BotInventory.Mods, roots, getRequiredMods);

        if (botType.DifficultyVariants is { Count: > 0 })
        {
            foreach (var variant in botType.DifficultyVariants.Values)
            {
                if (variant?.BotInventory?.Mods is { } variantMods)
                {
                    addedLinks += SeedRequiredModsIntoModPool(variantMods, roots, getRequiredMods);
                }
            }
        }

        return addedLinks;
    }

    private static int SeedRequiredModsIntoModPool(
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        IList<MongoId> rootWeaponIds,
        Func<MongoId, Dictionary<string, HashSet<MongoId>>?> getRequiredMods)
    {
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

                // Seed required fallback candidates whenever slot is empty or only has 1 preset item
                // (prevents empty required slots if a single preset item is blacklisted or conflicts).
                if (allowed.Count <= 1)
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
                FilterList(fac.CqbPrimaryWeapons, isWeaponModdable, isOptional: false, $"{ctx}.CqbPrimaryWeapons", summary);
                FilterList(fac.OpenPrimaryWeapons, isWeaponModdable, isOptional: false, $"{ctx}.OpenPrimaryWeapons", summary);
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

                foreach (var (cal, weightedMap) in fac.AmmoWeights)
                {
                    var invalidKeys = new List<string>();
                    foreach (var (ammoId, weight) in weightedMap)
                    {
                        if (weight <= 0 || !isItemInDb(ammoId))
                        {
                            invalidKeys.Add(ammoId);
                            summary.MissingBaseItems++;
                            summary.Warnings.Add($"Missing or non-positive ammo {ammoId} in {ctx}.AmmoWeights.{cal}; removed.");
                        }
                        else
                        {
                            summary.BaseItemsValidated++;
                        }
                    }

                    foreach (var k in invalidKeys)
                    {
                        weightedMap.Remove(k);
                    }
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

    public static bool IsCqbMap(PmcArchetypesConfig config, string? mapId)
    {
        if (string.IsNullOrWhiteSpace(mapId)) return false;
        var norm = mapId.Trim();
        return config.CqbMaps.Any(m => string.Equals(m, norm, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsNightMap(PmcArchetypesConfig config, string? mapId)
    {
        if (string.IsNullOrWhiteSpace(mapId)) return false;
        var norm = mapId.Trim();
        return config.NightMaps.Any(m => string.Equals(m, norm, StringComparison.OrdinalIgnoreCase));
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

    /// <summary>
    /// Backwards-compatible 6-argument overload for tests and callers without raid time/mod catalog.
    /// </summary>
    public static PmcRolledContext? ApplyArchetypeToBotTemplate(
        BotType botTemplate,
        PmcArchetypesConfig config,
        string? mapId,
        string? side,
        string? role,
        Random rng)
    {
        return ApplyArchetypeToBotTemplate(
            botTemplate, config, mapId, side, role, rng, isNightRaid: false, modCatalog: null);
    }

    public static PmcRolledContext? ApplyArchetypeToBotTemplate(
        BotType botTemplate,
        PmcArchetypesConfig config,
        string? mapId,
        string? side,
        string? role,
        Random rng,
        bool isNightRaid,
        PmcModCatalog? modCatalog)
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

        var isCqbMap = IsCqbMap(config, mapId);
        var effectiveNight = isNightRaid || IsNightMap(config, mapId);

        var eq = botTemplate.BotInventory.Equipment;
        var eqChances = botTemplate.BotChances.EquipmentChances;

        // 1. Primary weapon pool (CQB vs Open map split, falling back to PrimaryWeapons)
        List<string> primaries;
        if (isCqbMap && fac.CqbPrimaryWeapons.Count > 0)
        {
            primaries = fac.CqbPrimaryWeapons;
        }
        else if (!isCqbMap && fac.OpenPrimaryWeapons.Count > 0)
        {
            primaries = CombinePools(fac.OpenPrimaryWeapons, fac.OptionalWttPrimaryWeapons, config.EnableOptionalWttPools);
        }
        else
        {
            primaries = CombinePools(fac.PrimaryWeapons, fac.OptionalWttPrimaryWeapons, config.EnableOptionalWttPools);
        }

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

        // 4. Headwear + Night NVG readiness
        var helmets = CombinePools(fac.Helmets, fac.OptionalWttHelmets, config.EnableOptionalWttPools);
        var wantThermal = effectiveNight
            && modCatalog is not null
            && modCatalog.AllThermalScopes.Count > 0
            && RollPercent(arch.NightThermalChancePercent, rng);

        var wantNvg = effectiveNight && !wantThermal && RollPercent(arch.NightNvgChancePercent, rng);

        if (wantNvg)
        {
            // On night raids, restrict headwear to NVG-compatible helmets (no Altyn/Rys-T/Vulkan/ULACH)
            List<string> nvgHelmets = helmets;
            if (modCatalog is not null && modCatalog.NvgCapableHelmets.Count > 0)
            {
                var compatible = helmets
                    .Where(h => MongoId.IsValidMongoId(h) && modCatalog.NvgCapableHelmets.Contains(new MongoId(h)))
                    .ToList();
                if (compatible.Count > 0)
                {
                    nvgHelmets = compatible;
                }
            }

            if (nvgHelmets.Count > 0)
            {
                eq[EquipmentSlots.Headwear] = BuildEqualWeights(nvgHelmets);
                eqChances["Headwear"] = 100;
            }
            else
            {
                // Fallback to NVG head mount / strap if archetype has no NVG helmets
                eq[EquipmentSlots.Headwear] = new Dictionary<MongoId, double>
                {
                    [PmcModCatalog.HeadMountNvgStrap] = 1,
                    [PmcModCatalog.HeadMountSkullLock] = 1
                };
                eqChances["Headwear"] = 100;
            }

            botTemplate.BotChances.EquipmentModsChances["mod_nvg"] = 100;
        }
        else
        {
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

            // Never spawn bots wearing NVGs in broad daylight
            botTemplate.BotChances.EquipmentModsChances["mod_nvg"] = effectiveNight ? 50 : 0;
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

        // 7. Ammo tiers by caliber (weighted rarity takes precedence over equal-weight Ammo)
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

        if (fac.AmmoWeights.Count > 0)
        {
            foreach (var (caliber, weighted) in fac.AmmoWeights)
            {
                var built = BuildWeightedPool(weighted);
                if (built.Count > 0)
                {
                    botTemplate.BotInventory.Ammo[caliber] = built;
                }
            }
        }

        // 8. Weapon mod chances & CQB/Night mod filtering
        var effectiveSuppressorChance = arch.SuppressorChancePercent;
        if (isCqbMap && arch.CqbSuppressorChancePercent.HasValue)
        {
            effectiveSuppressorChance = Math.Max(effectiveSuppressorChance, arch.CqbSuppressorChancePercent.Value);
        }
        if (effectiveNight && arch.NightSuppressorChancePercent.HasValue)
        {
            effectiveSuppressorChance = Math.Max(effectiveSuppressorChance, arch.NightSuppressorChancePercent.Value);
        }

        var effectiveOpticChance = isCqbMap && arch.CqbOpticChancePercent.HasValue
            ? arch.CqbOpticChancePercent.Value
            : arch.OpticChancePercent;
        if (wantThermal)
        {
            effectiveOpticChance = 100;
        }

        var effectiveTacticalChance = arch.TacticalDeviceChancePercent;
        if (isCqbMap && arch.CqbTacticalDeviceChancePercent.HasValue)
        {
            effectiveTacticalChance = Math.Max(effectiveTacticalChance, arch.CqbTacticalDeviceChancePercent.Value);
        }
        if (effectiveNight && arch.NightTacticalDeviceChancePercent.HasValue)
        {
            effectiveTacticalChance = Math.Max(effectiveTacticalChance, arch.NightTacticalDeviceChancePercent.Value);
        }

        var wantSuppressor = RollPercent(effectiveSuppressorChance, rng);
        var enforceOneXOnly = isCqbMap && arch.CqbOnlyOneXOptics && !wantThermal;
        var wantFlashlight = (isCqbMap || effectiveNight) && !wantThermal && RollPercent(effectiveTacticalChance, rng);
        var preferFlashlightLaser = (isCqbMap || effectiveNight) && !wantThermal && effectiveTacticalChance >= 70;

        var modChances = botTemplate.BotChances.WeaponModsChances;
        modChances["mod_barrel"] = 100;
        modChances["mod_barrel_000"] = 100;
        modChances["mod_gas_block"] = 100;
        modChances["mod_handguard"] = 100;
        modChances["mod_handguard_000"] = 100;
        modChances["mod_magazine"] = 100;
        modChances["mod_muzzle"] = 100;
        modChances["mod_muzzle_000"] = 100;
        modChances["mod_muzzle_001"] = wantSuppressor ? 100 : ClampChance(effectiveSuppressorChance);
        modChances["mod_pistol_grip"] = 100;
        modChances["mod_pistolgrip"] = 100;
        modChances["mod_pistol_grip_akms"] = 100;
        modChances["mod_pistolgrip_000"] = 100;
        modChances["mod_reciever"] = 100;
        modChances["mod_stock"] = 100;
        modChances["mod_stock_000"] = 100;
        modChances["mod_stock_001"] = 100;
        modChances["mod_stock_002"] = 100;
        modChances["mod_stock_akms"] = 100;
        modChances["mod_stock_axis"] = 100;
        modChances["mod_charge"] = 100;
        modChances["mod_silencer"] = wantSuppressor ? 100 : 0;
        modChances["mod_scope"] = ClampChance(effectiveOpticChance);
        modChances["mod_scope_000"] = ClampChance(effectiveOpticChance);
        modChances["mod_scope_001"] = ClampChance(effectiveOpticChance);

        var tacChanceClamped = wantThermal
            ? Math.Min(35.0, ClampChance(effectiveTacticalChance))
            : ClampChance(effectiveTacticalChance);
        modChances["mod_tactical"] = tacChanceClamped;
        modChances["mod_tactical_000"] = tacChanceClamped;
        modChances["mod_tactical_001"] = tacChanceClamped;
        modChances["mod_tactical_002"] = tacChanceClamped;
        modChances["mod_tactical_003"] = tacChanceClamped;
        modChances["mod_flashlight"] = wantThermal ? 0 : tacChanceClamped;

        if (isCqbMap || effectiveNight)
        {
            modChances["mod_foregrip"] = 95;
            if (!wantThermal)
            {
                modChances["mod_mount"] = 90;
                modChances["mod_mount_000"] = 90;
                modChances["mod_mount_001"] = 95;
                modChances["mod_mount_002"] = 90;
            }
        }

        if (modCatalog is not null && botTemplate.BotInventory.Mods.Count > 0)
        {
            botTemplate.BotInventory.Mods = BuildFilteredModPool(
                botTemplate.BotInventory.Mods,
                modCatalog,
                wantSuppressor,
                wantThermal,
                enforceOneXOnly,
                preferFlashlightLaser,
                isCqbMap);
        }

        // 8b. Copy-on-write filter SPT 5.0 pre-baked EquipmentBuilds (helmets) & WeaponBuilds so
        //     pre-recorded daytime snapshots don't override night NVGs, thermals, CQB 1x optics, or suppressors.
        if (modCatalog is not null)
        {
            if (botTemplate.BotInventory.EquipmentBuilds is { Count: > 0 } eqBuilds
                && eq.TryGetValue(EquipmentSlots.Headwear, out var headwearPool)
                && headwearPool.Count > 0)
            {
                var filteredEqBuilds = new Dictionary<MongoId, List<BotItemBuild>>(eqBuilds.Count);
                foreach (var (tplId, builds) in eqBuilds)
                {
                    // Bypass pre-baked helmet snapshots (which often have bare NVG mounts with no goggles!)
                    if (headwearPool.ContainsKey(tplId) || modCatalog.NvgCapableHelmets.Contains(tplId))
                    {
                        continue;
                    }

                    filteredEqBuilds[tplId] = builds;
                }

                botTemplate.BotInventory.EquipmentBuilds = filteredEqBuilds;
            }

            if (botTemplate.BotInventory.WeaponBuilds is { Count: > 0 } wpnBuilds)
            {
                botTemplate.BotInventory.WeaponBuilds = FilterWeaponBuilds(
                    wpnBuilds,
                    modCatalog,
                    wantSuppressor,
                    wantThermal,
                    enforceOneXOnly);
            }
        }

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
            Loadout = fac,
            IsCqbMap = isCqbMap,
            IsNightRaid = effectiveNight,
            WantNvg = wantNvg,
            WantThermal = wantThermal,
            WantSuppressor = wantSuppressor,
            WantFlashlight = wantFlashlight
        };
    }

    private static Dictionary<MongoId, List<BotItemBuild>> FilterWeaponBuilds(
        Dictionary<MongoId, List<BotItemBuild>> sourceBuilds,
        PmcModCatalog catalog,
        bool wantSuppressor,
        bool wantThermal,
        bool enforceOneXOnly)
    {
        if (wantThermal)
        {
            // Force dynamic generation so thermal scopes are mounted cleanly.
            return new Dictionary<MongoId, List<BotItemBuild>>();
        }

        if (!wantSuppressor && !enforceOneXOnly)
        {
            return sourceBuilds;
        }

        var result = new Dictionary<MongoId, List<BotItemBuild>>(sourceBuilds.Count);
        foreach (var (weaponId, builds) in sourceBuilds)
        {
            if (builds is null || builds.Count == 0) continue;

            var matching = new List<BotItemBuild>(builds.Count);
            foreach (var build in builds)
            {
                if (build?.Items is null) continue;
                if (!wantThermal && build.Items.Any(i => catalog.AllThermalScopes.Contains(i.Template)))
                {
                    continue;
                }
                if (enforceOneXOnly && build.Items.Any(i => catalog.MagnifiedOptics.Contains(i.Template)))
                {
                    continue;
                }
                if (wantSuppressor && !build.Items.Any(i => catalog.Silencers.Contains(i.Template)))
                {
                    continue;
                }

                matching.Add(build);
            }

            if (matching.Count > 0)
            {
                result[weaponId] = matching;
            }
        }

        return result;
    }

    /// <summary>
    /// Copy-on-write filtering of BotInventory.Mods so shared BotTable mod pools are never mutated.
    /// Enforces CQB 1x optics, night thermals, suppressor preference on mod_muzzle, and flashlight/laser preference.
    /// </summary>
    private static Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> BuildFilteredModPool(
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> sourceMods,
        PmcModCatalog catalog,
        bool wantSuppressor,
        bool wantThermal,
        bool enforceOneXOnly,
        bool preferFlashlightLaser,
        bool isCqbMap)
    {
        var thermalSet = isCqbMap && catalog.CqbThermalScopes.Count > 0
            ? catalog.CqbThermalScopes
            : catalog.AllThermalScopes;

        var result = new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>(sourceMods.Count);
        foreach (var (parentId, slotMap) in sourceMods)
        {
            Dictionary<string, HashSet<MongoId>>? clonedSlots = null;

            foreach (var (slotName, allowed) in slotMap)
            {
                if (allowed is null || allowed.Count == 0) continue;

                HashSet<MongoId>? replacement = null;

                if (slotName.StartsWith("mod_scope", StringComparison.OrdinalIgnoreCase))
                {
                    if (wantThermal)
                    {
                        var thermals = allowed
                            .Where(id => thermalSet.Contains(id) || id == PmcModCatalog.ReapIrMount)
                            .ToHashSet();
                        if (thermals.Count > 0)
                        {
                            replacement = thermals;
                        }
                    }
                    else if (enforceOneXOnly)
                    {
                        var oneX = allowed.Where(id => catalog.OneXOptics.Contains(id)).ToHashSet();
                        if (oneX.Count > 0)
                        {
                            replacement = oneX;
                        }
                        else if (allowed.Any(id => catalog.MagnifiedOptics.Contains(id) || catalog.AllThermalScopes.Contains(id)))
                        {
                            // Strip magnified scopes from sniper-only rails/mounts on CQB maps
                            var stripped = allowed
                                .Where(id => !catalog.MagnifiedOptics.Contains(id) && !catalog.AllThermalScopes.Contains(id))
                                .ToHashSet();
                            replacement = stripped;
                        }
                    }
                    else
                    {
                        // Daytime/non-thermal: don't randomly roll thermal scopes from our seeded night pool
                        if (allowed.Any(id => catalog.AllThermalScopes.Contains(id)))
                        {
                            var nonThermal = allowed.Where(id => !catalog.AllThermalScopes.Contains(id)).ToHashSet();
                            if (nonThermal.Count > 0)
                            {
                                replacement = nonThermal;
                            }
                        }
                    }
                }
                else if (wantSuppressor
                    && (slotName.StartsWith("mod_muzzle", StringComparison.OrdinalIgnoreCase)
                        || slotName.Equals("mod_silencer", StringComparison.OrdinalIgnoreCase)))
                {
                    var silencers = allowed
                        .Where(id => catalog.Silencers.Contains(id) || catalog.SilencerAdapters.Contains(id))
                        .ToHashSet();
                    if (silencers.Count > 0)
                    {
                        replacement = silencers;
                    }
                }
                else if (preferFlashlightLaser && slotName.StartsWith("mod_tactical", StringComparison.OrdinalIgnoreCase))
                {
                    var lights = allowed.Where(id => catalog.FlashlightAndLaserDevices.Contains(id)).ToHashSet();
                    if (lights.Count > 0)
                    {
                        replacement = lights;
                    }
                }

                if (replacement is not null)
                {
                    clonedSlots ??= new Dictionary<string, HashSet<MongoId>>(slotMap);
                    clonedSlots[slotName] = replacement;
                }
            }

            result[parentId] = clonedSlots ?? slotMap;
        }

        return result;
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

    private static Dictionary<MongoId, double> BuildWeightedPool(Dictionary<string, int> weights)
    {
        var dict = new Dictionary<MongoId, double>(weights.Count);
        foreach (var (id, weight) in weights)
        {
            if (weight > 0 && MongoId.IsValidMongoId(id))
            {
                dict[new MongoId(id)] = weight;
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
