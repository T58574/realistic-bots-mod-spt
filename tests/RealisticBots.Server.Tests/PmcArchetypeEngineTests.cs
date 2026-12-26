using System.Runtime.CompilerServices;
using System.Text.Json;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Bot.GlobalSettings;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using Xunit;

namespace RealisticBots.Server.Tests;

public sealed class PmcArchetypeEngineTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static PmcArchetypesConfig LoadBundledConfig()
    {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "pmc_archetypes.json");
        Assert.True(File.Exists(path), $"Expected pmc_archetypes.json at {path}");
        var cfg = JsonSerializer.Deserialize<PmcArchetypesConfig>(File.ReadAllText(path), JsonOptions);
        Assert.NotNull(cfg);
        return cfg!;
    }

    private static BotType CreateEmptyBotType()
    {
        return new BotType
        {
            BotAppearance = new Appearance
            {
                Body = new Dictionary<MongoId, double>(),
                Feet = new Dictionary<MongoId, double>(),
                Hands = new Dictionary<MongoId, double>(),
                Head = new Dictionary<MongoId, double>(),
                Voice = new Dictionary<MongoId, double>()
            },
            BotChances = new Chances
            {
                EquipmentChances = new Dictionary<string, double>(),
                WeaponModsChances = new Dictionary<string, double>(),
                EquipmentModsChances = new Dictionary<string, double>()
            },
            BotGeneration = new Generation
            {
                Items = new GenerationWeightingItems
                {
                    Grenades = new GenerationData { Weights = new Dictionary<double, double>(), Whitelist = new Dictionary<MongoId, double>() },
                    Healing = new GenerationData { Weights = new Dictionary<double, double>(), Whitelist = new Dictionary<MongoId, double>() },
                    Drugs = new GenerationData { Weights = new Dictionary<double, double>(), Whitelist = new Dictionary<MongoId, double>() },
                    Food = new GenerationData { Weights = new Dictionary<double, double>(), Whitelist = new Dictionary<MongoId, double>() },
                    Drink = new GenerationData { Weights = new Dictionary<double, double>(), Whitelist = new Dictionary<MongoId, double>() },
                    Currency = new GenerationData { Weights = new Dictionary<double, double>(), Whitelist = new Dictionary<MongoId, double>() },
                    Stims = new GenerationData { Weights = new Dictionary<double, double>(), Whitelist = new Dictionary<MongoId, double>() },
                    BackpackLoot = new GenerationData { Weights = new Dictionary<double, double> { [5] = 1 }, Whitelist = new Dictionary<MongoId, double>() },
                    PocketLoot = new GenerationData { Weights = new Dictionary<double, double> { [3] = 1 }, Whitelist = new Dictionary<MongoId, double>() },
                    VestLoot = new GenerationData { Weights = new Dictionary<double, double> { [3] = 1 }, Whitelist = new Dictionary<MongoId, double>() },
                    Magazines = new GenerationData { Weights = new Dictionary<double, double>(), Whitelist = new Dictionary<MongoId, double>() },
                    SpecialItems = new GenerationData { Weights = new Dictionary<double, double> { [2] = 1 }, Whitelist = new Dictionary<MongoId, double>() },
                    LooseLoot = new GenerationData { Weights = new Dictionary<double, double> { [2] = 1 }, Whitelist = new Dictionary<MongoId, double>() }
                }
            },
            BotInventory = new BotTypeInventory
            {
                Equipment = new Dictionary<EquipmentSlots, Dictionary<MongoId, double>>(),
                Ammo = new Dictionary<string, Dictionary<MongoId, double>>(),
                Mods = new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>(),
                Items = new ItemPools
                {
                    Backpack = new Dictionary<MongoId, double> { [new MongoId("59faff1d86f7746c51718c9c")] = 1 },
                    Pockets = new Dictionary<MongoId, double> { [new MongoId("59faff1d86f7746c51718c9c")] = 1 },
                    TacticalVest = new Dictionary<MongoId, double> { [new MongoId("59faff1d86f7746c51718c9c")] = 1 },
                    SecuredContainer = new Dictionary<MongoId, double> { [new MongoId("59faff1d86f7746c51718c9c")] = 1 },
                    SpecialLoot = new Dictionary<MongoId, double> { [new MongoId("59faff1d86f7746c51718c9c")] = 1 }
                }
            }
        };
    }

    [Fact]
    public void BundledArchetypesJson_DeserializesAndMeetsRealismInvariants()
    {
        var cfg = LoadBundledConfig();
        Assert.True(cfg.Enabled);
        Assert.True(cfg.DisableLevelBasedEquipmentScaling);
        Assert.True(cfg.DisablePmcSpawnLoot);
        Assert.Equal(4, cfg.Archetypes.Count);

        var assaultBear = cfg.Archetypes["Assault"].Factions["BEAR"];
        Assert.Single(assaultBear.Headsets);
        Assert.Equal("5b432b965acfc47a8774094e", assaultBear.Headsets[0]); // GSSh-01 only
        Assert.DoesNotContain("5c0e541586f7747fa54205c9", assaultBear.ArmorVests); // No Killa armor
        Assert.DoesNotContain("67a9cc9cf05be177170bcd76", assaultBear.FaceCovers); // No neon green balaclava

        var recon = cfg.Archetypes["Recon"].Factions["ANY"];
        Assert.DoesNotContain("5a367e5dc4a282000e49738f", recon.PrimaryWeapons); // No RSASS

        var loneGen = cfg.Archetypes["LonePro"].Generation;
        Assert.True(loneGen.Medkits.Min >= 1);
        Assert.True(loneGen.Tourniquets.Min >= 1);
        Assert.True(loneGen.Bandages.Min >= 1);
        Assert.True(loneGen.Splints.Min >= 1);
        Assert.True(loneGen.Drinks.Min >= 1);
        Assert.True(loneGen.Food.Min >= 1);
    }

    [Theory]
    [InlineData("factory4_day")]
    [InlineData("factory4_night")]
    [InlineData("laboratory")]
    [InlineData("labyrinth")]
    public void Recon_NeverSelectedOnClosedMaps(string closedMap)
    {
        var cfg = LoadBundledConfig();
        var rng = new Random(42);
        for (var i = 0; i < 300; i++)
        {
            var picked = PmcArchetypeEngine.SelectArchetypeForMap(cfg, closedMap, rng);
            Assert.NotNull(picked);
            Assert.NotEqual("Recon", picked);
        }
    }

    [Fact]
    public void ApplyArchetype_ClearsSpawnJunkLoot_AndSetsStrictFactionEquipment()
    {
        var cfg = LoadBundledConfig();
        // Force Assault only for deterministic check
        cfg.ArchetypeSpawnWeightsByMap["factory4_day"] = new Dictionary<string, int> { ["Assault"] = 100 };

        var template = CreateEmptyBotType();
        var ctx = PmcArchetypeEngine.ApplyArchetypeToBotTemplate(
            template, cfg, "factory4_day", "Bear", "pmcBEAR", new Random(123));

        Assert.NotNull(ctx);
        Assert.Equal("Assault", ctx!.ArchetypeKey);
        Assert.Equal("BEAR", ctx.Faction);

        // Zero junk loot weights & cleared backpack/secure junk
        Assert.Equal(new Dictionary<double, double> { [0] = 1 }, template.BotGeneration.Items.BackpackLoot.Weights);
        Assert.Equal(new Dictionary<double, double> { [0] = 1 }, template.BotGeneration.Items.PocketLoot.Weights);
        Assert.Equal(new Dictionary<double, double> { [0] = 1 }, template.BotGeneration.Items.VestLoot.Weights);
        Assert.Empty(template.BotInventory.Items.Backpack);
        Assert.Empty(template.BotInventory.Items.SecuredContainer);

        // GSSh-01 only in Earpiece
        Assert.Single(template.BotInventory.Equipment[EquipmentSlots.Earpiece]);
        Assert.True(template.BotInventory.Equipment[EquipmentSlots.Earpiece].ContainsKey(new MongoId("5b432b965acfc47a8774094e")));

        // Clothing applied
        Assert.NotEmpty(template.BotAppearance.Body);
        Assert.NotEmpty(template.BotAppearance.Feet);
    }

    [Fact]
    public void RollGuaranteedKit_LoneProAlwaysGetsMedkitTourniquetBandageSplintDrinkAndFood()
    {
        var cfg = LoadBundledConfig();
        cfg.ArchetypeSpawnWeightsByMap["woods"] = new Dictionary<string, int> { ["LonePro"] = 100 };

        var rng = new Random(77);
        for (var i = 0; i < 50; i++)
        {
            var template = CreateEmptyBotType();
            var ctx = PmcArchetypeEngine.ApplyArchetypeToBotTemplate(template, cfg, "woods", "Usec", "pmcUSEC", rng);
            Assert.NotNull(ctx);

            var kit = PmcArchetypeEngine.RollGuaranteedKitTpls(ctx!, rng);
            var fac = ctx!.Loadout;
            Assert.Contains(kit, id => fac.Medkits.Contains(id));
            Assert.Contains(kit, id => fac.Tourniquets.Contains(id));
            Assert.Contains(kit, id => fac.Bandages.Contains(id));
            Assert.Contains(kit, id => fac.Splints.Contains(id));
            Assert.Contains(kit, id => fac.Drinks.Contains(id));
            Assert.Contains(kit, id => fac.Food.Contains(id));
        }
    }

    [Fact]
    public void SanitizePools_SkipsMissingOptionalWttWithoutWarnings()
    {
        var cfg = LoadBundledConfig();
        var summary = PmcArchetypeEngine.SanitizeAndValidatePools(
            cfg,
            id => !id.StartsWith("69") && !id.StartsWith("6a") && !id.StartsWith("6894"));

        Assert.True(summary.WttItemsSkipped > 0);
        Assert.True(summary.BaseItemsValidated > 50);
    }

    [Fact]
    public void FactoryWavesAndCaps_BuildValidBossLocationSpawns()
    {
        var cfg = LoadBundledConfig();
        Assert.True(cfg.MapBotCapOverrides.ContainsKey("factory4_day"));
        Assert.True(cfg.MapBotCapOverrides["factory4_day"].MaxBotCap >= 18);
        Assert.True(cfg.CustomPmcWavesByMap.ContainsKey("factory4_day"));

        var spawns = PmcArchetypeEngine.BuildBossLocationSpawns(cfg.CustomPmcWavesByMap["factory4_day"]);
        Assert.True(spawns.Count >= 6);
        Assert.Contains(spawns, s => s.BossName == "pmcBEAR" && s.Time == -1 && s.BossChance == 100);
        Assert.Contains(spawns, s => s.BossName == "pmcUSEC" && s.Time == -1 && s.BossChance == 100);
        Assert.All(spawns, s => Assert.True(s.IgnoreMaxBots));
    }

    [Fact]
    public void SeedPresetMods_PopulatesRequiredSlotsAndSkipsCartridges()
    {
        var botType = CreateEmptyBotType();
        var weaponId = new MongoId("6671ebcdd32bd95eb398e920");
        var gripTpl = new MongoId("55802f5d4bdc2dac148b458f");
        var magTpl = new MongoId("55d4887d4bdc2d962f8b4570");
        var ammoTpl = new MongoId("54527ac44bdc2d36668b4567");

        var rootItemId = new MongoId();
        var magItemId = new MongoId();
        var presetTree = new List<Item>
        {
            new() { Id = rootItemId, Template = weaponId },
            new() { Id = new MongoId(), Template = gripTpl, ParentId = rootItemId.ToString(), SlotId = "mod_pistol_grip" },
            new() { Id = magItemId, Template = magTpl, ParentId = rootItemId.ToString(), SlotId = "mod_magazine" },
            new() { Id = new MongoId(), Template = ammoTpl, ParentId = magItemId.ToString(), SlotId = "cartridges" }
        };

        var added = PmcArchetypeEngine.SeedPresetModsIntoBotType(botType, [presetTree]);
        Assert.Equal(2, added);
        Assert.Contains(gripTpl, botType.BotInventory.Mods[weaponId]["mod_pistol_grip"]);
        Assert.Contains(magTpl, botType.BotInventory.Mods[weaponId]["mod_magazine"]);
        Assert.False(botType.BotInventory.Mods.ContainsKey(magTpl));
    }

    [Fact]
    public void ApplyPmcHostility_Forces100PercentAcrossFactions()
    {
        var pmcCfg = (PmcConfig)RuntimeHelpers.GetUninitializedObject(typeof(PmcConfig));
        pmcCfg.HostilitySettings = new Dictionary<string, HostilitySettings>
        {
            ["pmcbear"] = new()
            {
                BearEnemyChance = 85,
                UsecEnemyChance = 100,
                SavageEnemyChance = 95,
                ChancedEnemies =
                [
                    new ChancedEnemy { Role = "pmcBEAR", EnemyChance = 85 },
                    new ChancedEnemy { Role = "pmcUSEC", EnemyChance = 100 }
                ]
            },
            ["pmcusec"] = new()
            {
                BearEnemyChance = 100,
                UsecEnemyChance = 85,
                SavageEnemyChance = 95,
                ChancedEnemies =
                [
                    new ChancedEnemy { Role = "pmcUSEC", EnemyChance = 85 }
                ]
            }
        };

        var patched = PmcArchetypeEngine.ApplyPmcHostility(pmcCfg);
        Assert.Equal(2, patched);
        Assert.Equal(100, pmcCfg.HostilitySettings["pmcbear"].BearEnemyChance);
        Assert.Equal(100, pmcCfg.HostilitySettings["pmcbear"].SavageEnemyChance);
        Assert.Equal(100, pmcCfg.HostilitySettings["pmcbear"].ChancedEnemies![0].EnemyChance);
        Assert.Equal(100, pmcCfg.HostilitySettings["pmcusec"].UsecEnemyChance);
        Assert.Equal(100, pmcCfg.HostilitySettings["pmcusec"].ChancedEnemies![0].EnemyChance);
    }

    [Fact]
    public void ApplyPmcResponsiveness_FixesSpawnBlindnessAndCamping()
    {
        var bearNorm = (DifficultyCategories)RuntimeHelpers.GetUninitializedObject(typeof(DifficultyCategories));
        bearNorm.Look = new BotGlobalLookData
        {
            WaitNewSensor = 2.1f,
            WaitNewLookSensor = 7.8f,
            VisibilityChangeSpeed = 1.2f,
            GoalToFullDissapear = 0.2f
        };
        bearNorm.Hearing = new BotGlobalsHearingSettings { BotClosePanicDist = 1.0f };
        bearNorm.Mind = new BotGlobalsMindSettings { AttackImmediatlyChance0100 = 40f };
        bearNorm.Patrol = new BotGlobalPatrolSettings
        {
            ReserveTimeStay = 72f,
            ChangeWayTime = 325.1f,
            VisionDistanceCoefPeace = 0.75f,
            TryChooseReserveWayOnStart = true
        };

        var bear = CreateEmptyBotType();
        bear.BotDifficulty = new Dictionary<string, DifficultyCategories> { ["normal"] = bearNorm };

        var scavNorm = (DifficultyCategories)RuntimeHelpers.GetUninitializedObject(typeof(DifficultyCategories));
        scavNorm.Look = new BotGlobalLookData { WaitNewLookSensor = 7.8f };
        scavNorm.Hearing = new BotGlobalsHearingSettings { BotClosePanicDist = 1.0f };

        var scav = CreateEmptyBotType();
        scav.BotDifficulty = new Dictionary<string, DifficultyCategories> { ["normal"] = scavNorm };

        var raiderNorm = (DifficultyCategories)RuntimeHelpers.GetUninitializedObject(typeof(DifficultyCategories));
        raiderNorm.Look = new BotGlobalLookData { WaitNewLookSensor = 7.8f };
        raiderNorm.Hearing = new BotGlobalsHearingSettings { BotClosePanicDist = 1.0f };
        raiderNorm.Patrol = new BotGlobalPatrolSettings { ReserveTimeStay = 72f };

        var raider = CreateEmptyBotType();
        raider.BotDifficulty = new Dictionary<string, DifficultyCategories> { ["normal"] = raiderNorm };

        var dict = new Dictionary<string, BotType?> { ["pmcbear"] = bear, ["pmcbot"] = raider, ["assault"] = scav };
        var touched = PmcArchetypeEngine.ApplyPmcResponsiveness(dict);

        Assert.Equal(3, touched);
        Assert.True(bearNorm.Look.WaitNewLookSensor <= 1.0f);
        Assert.True(bearNorm.Look.VisibilityChangeSpeed >= 2.2f);
        Assert.True(bearNorm.Hearing.BotClosePanicDist >= 10.0f);
        Assert.True(bearNorm.Patrol.ReserveTimeStay <= 10.0f);
        Assert.True(bearNorm.Patrol.ChangeWayTime <= 40.0f);
        Assert.False(bearNorm.Patrol.TryChooseReserveWayOnStart);
        Assert.True(raiderNorm.Look.WaitNewLookSensor <= 1.0f);
        Assert.True(raiderNorm.Hearing.BotClosePanicDist >= 10.0f);
        Assert.True(raiderNorm.Patrol.ReserveTimeStay <= 10.0f);
        Assert.True(scavNorm.Hearing.BotClosePanicDist >= 7.0f);
    }

    [Fact]
    public void SeedRequiredModsAndStructuralModChancesPreventEmptyRequiredSlots()
    {
        var bot = CreateEmptyBotType();
        bot.BotChances.WeaponModsChances["mod_pistol_grip"] = 0;
        bot.BotChances.WeaponModsChances["mod_stock"] = 76;

        var weaponTpl = new MongoId("5cc82d76e24e8d00134b4b83");
        var barrelTpl = new MongoId("5cc82796e24e8d000f5859a8");
        var muzzleTpl = new MongoId("5cc82d76e24e8d00134b4b84");

        var added = PmcArchetypeEngine.SeedRequiredModsIntoBotType(
            bot,
            [weaponTpl],
            tpl =>
            {
                if (tpl == weaponTpl)
                {
                    return new Dictionary<string, HashSet<MongoId>>
                    {
                        ["mod_barrel"] = [barrelTpl]
                    };
                }

                if (tpl == barrelTpl)
                {
                    return new Dictionary<string, HashSet<MongoId>>
                    {
                        ["mod_muzzle"] = [muzzleTpl]
                    };
                }

                return null;
            });

        Assert.Equal(2, added);
        Assert.Contains(barrelTpl, bot.BotInventory.Mods[weaponTpl]["mod_barrel"]);
        Assert.Contains(muzzleTpl, bot.BotInventory.Mods[barrelTpl]["mod_muzzle"]);

        var cfg = new PmcArchetypesConfig
        {
            Enabled = true,
            Archetypes = new Dictionary<string, PmcArchetypeProfile>
            {
                ["assault"] = new()
                {
                    SuppressorChancePercent = 20,
                    Factions = new Dictionary<string, PmcFactionLoadout>
                    {
                        ["BEAR"] = new() { PrimaryWeapons = [weaponTpl.ToString()] }
                    }
                }
            },
            ArchetypeSpawnWeightsByMap = new Dictionary<string, Dictionary<string, int>>
            {
                ["bigmap"] = new() { ["assault"] = 100 }
            }
        };

        PmcArchetypeEngine.ApplyArchetypeToBotTemplate(bot, cfg, "bigmap", "Bear", "pmcbear", new Random(1));

        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_pistol_grip"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_barrel"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_gas_block"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_stock"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_reciever"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_muzzle"]);
    }
}
