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

        var reconBear = cfg.Archetypes["Recon"].Factions["BEAR"];
        var reconUsec = cfg.Archetypes["Recon"].Factions["USEC"];
        Assert.DoesNotContain("5a367e5dc4a282000e49738f", reconBear.PrimaryWeapons); // No RSASS
        Assert.DoesNotContain("5a367e5dc4a282000e49738f", reconUsec.PrimaryWeapons); // No RSASS

        // BEAR faction purity across ALL archetypes: no NL545, Mk47 Mutant, UZI, or NATO rifles; includes Russian LMGs
        var forbiddenBearWeapons = new HashSet<string>
        {
            "68c2940aecc41cc5490bd40e", // NL545 GP
            "68c16b9ab6b75a8a480520a6", // NL545 DI
            "606587252535c57a13424cfd", // Mk47 Mutant
            "628a60ae6b1d481ff772e9c8", // RD-704
            "66992b349950f5f4cd06029f", // UZI
            "5447a9cd4bdc2dbd208b4567", // M4A1
            "5bb2475ed4351e00853264e3"  // HK 416A5
        };
        foreach (var (archName, arch) in cfg.Archetypes)
        {
            Assert.True(arch.Factions.ContainsKey("BEAR"), $"{archName} missing BEAR faction");
            Assert.True(arch.Factions.ContainsKey("USEC"), $"{archName} missing USEC faction");
            var bear = arch.Factions["BEAR"];
            var allBearWpns = bear.PrimaryWeapons.Concat(bear.CqbPrimaryWeapons).Concat(bear.OpenPrimaryWeapons).Concat(bear.OptionalWttPrimaryWeapons);
            foreach (var w in allBearWpns)
            {
                Assert.DoesNotContain(w, forbiddenBearWeapons);
            }
        }

        // BEAR Assault Open includes Russian LMGs (PKM, PKP, RPK-16, RPD)
        Assert.Contains("64637076203536ad5600c990", assaultBear.OpenPrimaryWeapons); // PKM
        Assert.Contains("64ca3d3954fc657e230529cc", assaultBear.OpenPrimaryWeapons); // PKP
        Assert.Contains("5beed0f50db834001c062b12", assaultBear.OpenPrimaryWeapons); // RPK-16
        Assert.Contains("6513ef33e06849f06c0957ca", assaultBear.OpenPrimaryWeapons); // RPD

        // Assault rebalance: leaner mags & zero ultra-rare AP (M995, SSA AP, MAI AP, Igolnik, BS, PBP)
        var assaultGen = cfg.Archetypes["Assault"].Generation;
        Assert.True(assaultGen.PrimaryMagazines.Max <= 4);
        Assert.True(assaultGen.Grenades.Max <= 3);
        var assaultUsec = cfg.Archetypes["Assault"].Factions["USEC"];
        Assert.DoesNotContain("59e690b686f7746c9f75e848", assaultUsec.AmmoWeights["Caliber556x45NATO"].Keys); // No M995
        Assert.DoesNotContain("601949593ae8f707c4608daa", assaultUsec.AmmoWeights["Caliber556x45NATO"].Keys); // No SSA AP
        Assert.DoesNotContain("601aa3d2b2bcb34913271e6d", assaultBear.AmmoWeights["Caliber762x39"].Keys);     // No MAI AP
        Assert.DoesNotContain("5c0d5e4486f77478390952fe", assaultBear.AmmoWeights["Caliber545x39"].Keys);     // No Igolnik
        Assert.DoesNotContain("5efb0da7a29a85116f6ea05f", assaultBear.AmmoWeights["Caliber9x19PARA"].Keys);   // No PBP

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
        Assert.Equal(16, cfg.MapBotCapOverrides["factory4_day"].MaxBotCap);
        Assert.True(cfg.CustomPmcWavesByMap.ContainsKey("factory4_day"));
        Assert.True(cfg.AdditionalPmcWavesByMap.ContainsKey("bigmap"));
        Assert.True(cfg.AdditionalPmcWavesByMap.ContainsKey("woods"));
        Assert.True(cfg.AdditionalPmcWavesByMap.ContainsKey("tarkovstreets"));

        var spawns = PmcArchetypeEngine.BuildBossLocationSpawns(cfg.CustomPmcWavesByMap["factory4_day"]);
        Assert.Equal(6, spawns.Count);
        Assert.Contains(spawns, s => s.BossName == "pmcBEAR" && s.Time == -1 && s.BossChance == 100);
        Assert.Contains(spawns, s => s.BossName == "pmcUSEC" && s.Time == -1 && s.BossChance == 100);
        Assert.All(spawns, s => Assert.True(s.IgnoreMaxBots));

        var bigmapExtra = PmcArchetypeEngine.BuildBossLocationSpawns(cfg.AdditionalPmcWavesByMap["bigmap"]);
        Assert.Equal(2, bigmapExtra.Count);
        Assert.All(bigmapExtra, s => Assert.True(s.Time > 0 && s.IgnoreMaxBots == false));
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
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_stock_000"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_stock_001"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_stock_akms"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_stock_axis"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_reciever"]);
        Assert.Equal(100, bot.BotChances.WeaponModsChances["mod_muzzle"]);
    }

    [Fact]
    public void ApplyPmcHostility_PatchesConfigMindAndLocationsForOpposingFactions()
    {
        var pmcCfg = (PmcConfig)RuntimeHelpers.GetUninitializedObject(typeof(PmcConfig));
        pmcCfg.HostilitySettings = new Dictionary<string, HostilitySettings>
        {
            ["pmcbear"] = new() { AdditionalEnemyTypes = [], ChancedEnemies = [] },
            ["pmcusec"] = new() { AdditionalEnemyTypes = [], ChancedEnemies = [] }
        };

        var bearNorm = (DifficultyCategories)RuntimeHelpers.GetUninitializedObject(typeof(DifficultyCategories));
        bearNorm.Mind = new BotGlobalsMindSettings { EnemyBotTypes = [], WarnBotTypes = [WildSpawnType.assault] };
        var bear = CreateEmptyBotType();
        bear.BotDifficulty = new Dictionary<string, DifficultyCategories> { ["normal"] = bearNorm };

        var usecNorm = (DifficultyCategories)RuntimeHelpers.GetUninitializedObject(typeof(DifficultyCategories));
        usecNorm.Mind = new BotGlobalsMindSettings { EnemyBotTypes = [], WarnBotTypes = [WildSpawnType.assault] };
        var usec = CreateEmptyBotType();
        usec.BotDifficulty = new Dictionary<string, DifficultyCategories> { ["normal"] = usecNorm };

        var factoryLoc = (Location)RuntimeHelpers.GetUninitializedObject(typeof(Location));
        var factoryBase = (LocationBase)RuntimeHelpers.GetUninitializedObject(typeof(LocationBase));
        var modifier = (BotLocationModifier)RuntimeHelpers.GetUninitializedObject(typeof(BotLocationModifier));
        modifier.AdditionalHostilitySettings =
        [
            new AdditionalHostilitySettings
            {
                BotRole = "pmcBEAR",
                AlwaysEnemies = [],
                Neutral = [],
                ChancedEnemies = [new ChancedEnemy { Role = "pmcUSEC", EnemyChance = 25 }]
            },
            new AdditionalHostilitySettings
            {
                BotRole = "assault",
                AlwaysEnemies = [],
                Neutral = ["pmcBEAR", "pmcUSEC"]
            }
        ];
        factoryBase.BotLocationModifier = modifier;
        factoryLoc.Base = factoryBase;

        var patched = PmcArchetypeEngine.ApplyPmcHostility(
            pmcCfg,
            new Dictionary<string, BotType?> { ["pmcbear"] = bear, ["pmcusec"] = usec },
            new Dictionary<string, Location> { ["factory4_day"] = factoryLoc });

        Assert.Equal(2, patched);
        Assert.Contains("pmcUSEC", pmcCfg.HostilitySettings["pmcbear"].AdditionalEnemyTypes!);
        Assert.Contains("pmcBEAR", pmcCfg.HostilitySettings["pmcusec"].AdditionalEnemyTypes!);
        Assert.Contains(WildSpawnType.pmcUSEC, bearNorm.Mind.EnemyBotTypes!);
        Assert.Contains(WildSpawnType.pmcBEAR, usecNorm.Mind.EnemyBotTypes!);
        Assert.DoesNotContain(WildSpawnType.assault, bearNorm.Mind.WarnBotTypes!);

        var locEntries = factoryBase.BotLocationModifier.AdditionalHostilitySettings!.ToList();
        var bearEntry = locEntries.Single(e => e.BotRole == "pmcBEAR");
        var usecEntry = locEntries.Single(e => e.BotRole == "pmcUSEC");
        var scavEntry = locEntries.Single(e => e.BotRole == "assault");
        Assert.Contains("pmcUSEC", bearEntry.AlwaysEnemies!);
        Assert.Contains("pmcBEAR", usecEntry.AlwaysEnemies!);
        Assert.Contains("pmcBEAR", scavEntry.AlwaysEnemies!);
        Assert.Contains("pmcUSEC", scavEntry.AlwaysEnemies!);
        Assert.DoesNotContain("pmcBEAR", scavEntry.Neutral!);
    }

    [Fact]
    public void CqbAndNightLoadouts_EnforceOneXOptics_NvgHelmets_AndWeightedAmmo()
    {
        var cfg = LoadBundledConfig();
        cfg.ArchetypeSpawnWeightsByMap["factory4_day"] = new Dictionary<string, int> { ["Assault"] = 100 };
        cfg.ArchetypeSpawnWeightsByMap["factory4_night"] = new Dictionary<string, int> { ["Assault"] = 100 };

        var catalog = new PmcModCatalog();
        var oneX = new MongoId("558022b54bdc2dac148b458d");
        var scope4x = new MongoId("544a3a774bdc2d3a388b4567");
        var silencer = new MongoId("5a0c59791526d8dba737bba7");
        var comp = new MongoId("5ac72e945acfc43f3b691116");
        var nvgHelmet = new MongoId("5b432d215acfc4771e1c6624"); // LShZ
        var nonNvgHelmet = new MongoId("5aa7e276e5b5b000171d0647"); // Altyn

        catalog.OneXOptics.Add(oneX);
        catalog.MagnifiedOptics.Add(scope4x);
        catalog.Silencers.Add(silencer);
        catalog.NvgCapableHelmets.Add(nvgHelmet);

        // 1. CQB Daytime Factory: strips 4x optics, disables NVG, applies weighted ammo
        var dayTemplate = CreateEmptyBotType();
        var railId = new MongoId("5ac66d9b5acfc4001633997a");
        dayTemplate.BotInventory.Mods[railId] = new Dictionary<string, HashSet<MongoId>>
        {
            ["mod_scope"] = [oneX, scope4x],
            ["mod_muzzle"] = [silencer, comp]
        };

        var dayCtx = PmcArchetypeEngine.ApplyArchetypeToBotTemplate(
            dayTemplate, cfg, "factory4_day", "Bear", "pmcBEAR", new Random(7), isNightRaid: false, modCatalog: catalog);

        Assert.NotNull(dayCtx);
        Assert.True(dayCtx!.IsCqbMap);
        Assert.False(dayCtx.IsNightRaid);
        Assert.Contains(oneX, dayTemplate.BotInventory.Mods[railId]["mod_scope"]);
        Assert.DoesNotContain(scope4x, dayTemplate.BotInventory.Mods[railId]["mod_scope"]);
        Assert.Equal(0, dayTemplate.BotChances.EquipmentModsChances["mod_nvg"]);

        // Weighted ammo applied (5.45 PP has higher weight than BP)
        var ammo545 = dayTemplate.BotInventory.Ammo["Caliber545x39"];
        Assert.True(ammo545[new MongoId("56dff2ced2720bb4668b4567")] > ammo545[new MongoId("56dfef82d2720bbd668b4567")]);

        // 2. Night Factory: enforces NVG-capable helmet & mod_nvg = 100
        cfg.Archetypes["Assault"].NightNvgChancePercent = 100;
        cfg.Archetypes["Assault"].NightThermalChancePercent = 0;

        var nightTemplate = CreateEmptyBotType();
        var nightCtx = PmcArchetypeEngine.ApplyArchetypeToBotTemplate(
            nightTemplate, cfg, "factory4_night", "Bear", "pmcBEAR", new Random(7), isNightRaid: true, modCatalog: catalog);

        Assert.NotNull(nightCtx);
        Assert.True(nightCtx!.IsNightRaid);
        Assert.Equal(100, nightTemplate.BotChances.EquipmentModsChances["mod_nvg"]);
        Assert.True(nightTemplate.BotInventory.Equipment[EquipmentSlots.Headwear].ContainsKey(nvgHelmet));
        Assert.False(nightTemplate.BotInventory.Equipment[EquipmentSlots.Headwear].ContainsKey(nonNvgHelmet));
    }

    [Fact]
    public void EnsureNightAndCqbGearOnBot_ReplacesBareNvgMount_AndAttachesFlashlightViaSideRail()
    {
        var helmetId = new MongoId("5a7c4850e899ef00150be885"); // 6B47
        var ak12Id = new MongoId("6499849fc93611967b034949");
        var ak12HgId = new MongoId("649ec127c93611967b034957");
        var sideRailId = new MongoId("5beecbb80db834001d2c465e");

        static Slot MakeSlot(string name, params MongoId[] allowed) => new()
        {
            Id = new MongoId(),
            Name = name,
            Parent = new MongoId(),
            Properties = new SlotProperties
            {
                Filters = [new SlotFilter { Filter = allowed.ToHashSet() }]
            }
        };

        var items = new Dictionary<MongoId, TemplateItem>
        {
            [helmetId] = new() { Id = helmetId, Parent = PmcModCatalog.HeadwearParent, Properties = new TemplateItemProperties { Slots = [MakeSlot("mod_nvg", PmcModCatalog.NvgMountTatm)] } },
            [PmcModCatalog.NvgMountTatm] = new() { Id = PmcModCatalog.NvgMountTatm, Properties = new TemplateItemProperties { Slots = [MakeSlot("mod_nvg", PmcModCatalog.NvgAdapter10T)] } },
            [PmcModCatalog.NvgAdapter10T] = new() { Id = PmcModCatalog.NvgAdapter10T, Properties = new TemplateItemProperties { Slots = [MakeSlot("mod_nvg", PmcModCatalog.NvgPnv10T)] } },
            [PmcModCatalog.NvgPnv10T] = new() { Id = PmcModCatalog.NvgPnv10T, Parent = PmcModCatalog.NightVisionParent, Properties = new TemplateItemProperties() },
            [ak12Id] = new() { Id = ak12Id, Properties = new TemplateItemProperties { Slots = [MakeSlot("mod_handguard", ak12HgId)] } },
            [ak12HgId] = new() { Id = ak12HgId, Properties = new TemplateItemProperties { Slots = [MakeSlot("mod_mount_001", sideRailId)] } },
            [sideRailId] = new() { Id = sideRailId, Properties = new TemplateItemProperties { Slots = [MakeSlot("mod_tactical", PmcModCatalog.Klesch2P)] } },
            [PmcModCatalog.Klesch2P] = new() { Id = PmcModCatalog.Klesch2P, Parent = PmcModCatalog.TacticalComboParent, Properties = new TemplateItemProperties() }
        };

        var catalog = PmcModCatalog.BuildFromItems(items);

        var eqRootId = new MongoId();
        var helmetItemId = new MongoId();
        var bareTatmId = new MongoId();
        var ak12ItemId = new MongoId();
        var hgItemId = new MongoId();

        var bot = (BotBase)RuntimeHelpers.GetUninitializedObject(typeof(BotBase));
        bot.Inventory = new BotBaseInventory
        {
            Equipment = eqRootId,
            Items =
            [
                new Item { Id = eqRootId, Template = new MongoId("55d7217a4bdc2d86028b456d") },
                new Item { Id = helmetItemId, Template = helmetId, ParentId = eqRootId.ToString(), SlotId = "Headwear" },
                new Item { Id = bareTatmId, Template = PmcModCatalog.NvgMountTatm, ParentId = helmetItemId.ToString(), SlotId = "mod_nvg" },
                new Item { Id = ak12ItemId, Template = ak12Id, ParentId = eqRootId.ToString(), SlotId = "FirstPrimaryWeapon" },
                new Item { Id = hgItemId, Template = ak12HgId, ParentId = ak12ItemId.ToString(), SlotId = "mod_handguard" }
            ]
        };

        var ctx = new PmcRolledContext
        {
            ArchetypeKey = "Assault",
            Faction = "BEAR",
            Profile = new PmcArchetypeProfile(),
            Loadout = new PmcFactionLoadout(),
            IsCqbMap = true,
            IsNightRaid = true,
            WantNvg = true,
            WantThermal = false,
            WantSuppressor = true,
            WantFlashlight = true
        };

        PmcModCatalog.EnsureNightAndCqbGearOnBot(bot, ctx, items, catalog, new Random(1));

        // Bare TATM mount replaced with full chain ending in PNV-10T with Togglable.On = true
        var goggles = bot.Inventory.Items.Single(i => i.Template == PmcModCatalog.NvgPnv10T);
        Assert.True(goggles.Upd?.Togglable?.On);

        // AK-12 got side rail + Klesch-2P flashlight with Light.IsActive = true
        var rail = bot.Inventory.Items.Single(i => i.Template == sideRailId);
        Assert.Equal(hgItemId.ToString(), rail.ParentId);
        var light = bot.Inventory.Items.Single(i => i.Template == PmcModCatalog.Klesch2P);
        Assert.Equal(rail.Id.ToString(), light.ParentId);
        Assert.True(light.Upd?.Light?.IsActive);
    }

    [Fact]
    public void SeedingAndSecureAmmoClamp_PropagateToDifficultyVariants()
    {
        var bot = CreateEmptyBotType();
        var easyVariant = (BotTypeVariant)RuntimeHelpers.GetUninitializedObject(typeof(BotTypeVariant));
        easyVariant.BotInventory = new BotTypeInventory
        {
            Mods = new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>()
        };
        easyVariant.BotGeneration = new Generation
        {
            Items = new GenerationWeightingItems
            {
                SecureAmmoStacks = new Dictionary<string, GenerationData>
                {
                    ["default"] = new() { Weights = new Dictionary<double, double> { [15] = 1 } }
                }
            }
        };
        bot.DifficultyVariants = new Dictionary<string, BotTypeVariant> { ["easy"] = easyVariant };

        var weaponTpl = new MongoId("6513ef33e06849f06c0957ca"); // RPD
        var stockTpl = new MongoId("6513f0a194c72326990a3868");
        var altStockTpl = new MongoId("6513f0b594c72326990a3869");
        var rootItemId = new MongoId();
        var presetTree = new List<Item>
        {
            new() { Id = rootItemId, Template = weaponTpl },
            new() { Id = new MongoId(), Template = stockTpl, ParentId = rootItemId.ToString(), SlotId = "mod_stock" }
        };

        var presetLinks = PmcArchetypeEngine.SeedPresetModsIntoBotType(bot, [presetTree]);
        var reqLinks = PmcArchetypeEngine.SeedRequiredModsIntoBotType(
            bot,
            [weaponTpl],
            tpl => tpl == weaponTpl
                ? new Dictionary<string, HashSet<MongoId>> { ["mod_stock"] = [stockTpl, altStockTpl] }
                : null);
        var clamped = BotPatchEngine.ApplyRoleSecureAmmoStacks(bot, 0, capOnly: true, dryRun: false);

        Assert.True(presetLinks >= 2);
        Assert.True(reqLinks >= 2);
        Assert.True(clamped);
        Assert.Contains(stockTpl, easyVariant.BotInventory.Mods[weaponTpl]["mod_stock"]);
        Assert.Contains(altStockTpl, easyVariant.BotInventory.Mods[weaponTpl]["mod_stock"]);
        Assert.Equal(new Dictionary<double, double> { [0] = 1 }, easyVariant.BotGeneration.Items.SecureAmmoStacks!["default"].Weights);
    }

    [Fact]
    public void IsApbsPresent_DetectsAssemblyGuidAndFolderNames()
    {
        Assert.True(PmcArchetypeEngine.IsApbsPresent(["RealisticBots.Server", "acidphantasm-progressivebotsystem"]));
        Assert.True(PmcArchetypeEngine.IsApbsPresent(["com.acidphantasm.progressivebotsystem"]));
        Assert.True(PmcArchetypeEngine.IsApbsPresent(["ProgressiveBotSystem"]));
        Assert.False(PmcArchetypeEngine.IsApbsPresent(["RealisticBots.Server", "mpstark-dynamicmaps", null, ""]));
    }

    [Fact]
    public void IsGravityPresent_DetectsAssemblyGuidAndFolderNames()
    {
        Assert.True(PmcArchetypeEngine.IsGravityPresent(["RealisticBots.Server", "Gravity.Server"]));
        Assert.True(PmcArchetypeEngine.IsGravityPresent(["com.realfeels.gravity"]));
        Assert.True(PmcArchetypeEngine.IsGravityPresent(["Gravity"]));
        Assert.True(PmcArchetypeEngine.IsGravityPresent(["realfeels-gravity"]));
        Assert.False(PmcArchetypeEngine.IsGravityPresent(["RealisticBots.Server", "ZeroGravityPhysics", null, ""]));
    }

    [Fact]
    public void IsApbsNormalizedHealthEnabled_ParsesConfigSafely()
    {
        Assert.True(PmcArchetypeEngine.IsApbsNormalizedHealthEnabled("""{ "normalizedHealthPool": { "enable": true, "healthHead": 35 } }"""));
        Assert.False(PmcArchetypeEngine.IsApbsNormalizedHealthEnabled("""{ "normalizedHealthPool": { "enable": false } }"""));
        Assert.False(PmcArchetypeEngine.IsApbsNormalizedHealthEnabled("""{ "generalConfig": { "onlyChads": false } }"""));
        Assert.False(PmcArchetypeEngine.IsApbsNormalizedHealthEnabled("not valid json"));
        Assert.False(PmcArchetypeEngine.IsApbsNormalizedHealthEnabled(null));
    }
}
