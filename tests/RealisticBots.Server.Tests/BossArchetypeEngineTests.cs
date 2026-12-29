using System.Runtime.CompilerServices;
using System.Text.Json;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using Xunit;

namespace RealisticBots.Server.Tests;

public class BossArchetypeEngineTests
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static BossArchetypesConfig LoadBundledBossConfig()
    {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "boss_archetypes.json");
        var cfg = JsonSerializer.Deserialize<BossArchetypesConfig>(File.ReadAllText(path), JsonOpts);
        Assert.NotNull(cfg);
        return cfg!;
    }

    private static BotType CreateEmptyBossBotType() => new()
    {
        BotChances = new Chances
        {
            EquipmentChances = new Dictionary<string, double>(),
            WeaponModsChances = new Dictionary<string, double>(),
            EquipmentModsChances = new Dictionary<string, double>()
        },
        BotInventory = new BotTypeInventory
        {
            Equipment = new Dictionary<EquipmentSlots, Dictionary<MongoId, double>>(),
            Ammo = new Dictionary<string, Dictionary<MongoId, double>>(),
            Items = new ItemPools(),
            Mods = new Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>>()
        },
        BotGeneration = new Generation
        {
            Items = new GenerationWeightingItems()
        }
    };

    [Fact]
    public void BundledBossConfig_HasTagillaFourBigCaliberArchetypesAndZero545()
    {
        var cfg = LoadBundledBossConfig();
        Assert.True(cfg.Enabled);
        Assert.True(BossArchetypeEngine.TryResolveBossRole(cfg, "bosstagilla", out var key1, out var role1));
        Assert.True(BossArchetypeEngine.TryResolveBossRole(cfg, "bossTagilla", out var keyMixed, out var roleMixed));
        Assert.True(BossArchetypeEngine.TryResolveBossRole(cfg, "bosstagillaagro", out var key2, out var role2));
        Assert.True(BossArchetypeEngine.TryResolveBossRole(cfg, "bossTagillaAgro", out var keyMixed2, out var roleMixed2));
        Assert.Equal("bosstagilla", key1);
        Assert.Equal("bosstagilla", keyMixed);
        Assert.Equal("bosstagilla", key2);
        Assert.Equal("bosstagilla", keyMixed2);
        Assert.Same(role1, roleMixed);
        Assert.Same(role1, role2);
        Assert.Same(role1, roleMixed2);
        Assert.Equal(4, role1!.Archetypes.Count);

        // Zero 5.45 ammo in Tagilla's big-caliber overhaul
        Assert.False(role1.AmmoWeights.ContainsKey("Caliber545x39"));
        Assert.True(role1.AmmoWeights.ContainsKey("Caliber12g"));
        Assert.True(role1.AmmoWeights.ContainsKey("Caliber762x39"));
        Assert.True(role1.AmmoWeights.ContainsKey("Caliber762x54R"));
        Assert.True(role1.AmmoWeights.ContainsKey("Caliber127x55"));
        Assert.True(role1.AmmoWeights.ContainsKey("Caliber23x75"));

        // Generous spare magazine counts (5-7) across all Tagilla archetypes
        foreach (var spec in role1.Archetypes.Values)
        {
            Assert.True(spec.PrimaryMagazines.Min >= 5);
            Assert.True(spec.PrimaryMagazines.Max >= 6);
        }
    }

    [Fact]
    public void TagillaBrothersMaskJuggernaut_EquipsKillaHelmetWithoutWeldingMaskClipAndSeedsVisor()
    {
        var cfg = LoadBundledBossConfig();
        var tagilla = cfg.Bosses["bosstagilla"];

        // Isolate BrothersMaskJuggernaut for deterministic verification
        foreach (var (k, v) in tagilla.Archetypes)
        {
            v.Weight = k == "BrothersMaskJuggernaut" ? 100 : 0;
        }

        var bot = CreateEmptyBossBotType();
        var seeded = BossArchetypeEngine.SeedBossEquipmentMods(bot, tagilla, new Dictionary<MongoId, TemplateItem>());
        var ctx = BossArchetypeEngine.ApplyArchetypeToBotTemplate(bot, cfg, "bosstagilla", new Random(42));

        Assert.NotNull(ctx);
        Assert.Equal("BrothersMaskJuggernaut", ctx!.ArchetypeKey);
        Assert.True(seeded >= 4);

        var killaHelmet = new MongoId("5c0e874186f7745dc7616606");
        var killaVisor = new MongoId("5c0e842486f77443a74d2976");
        var sledgehammer = new MongoId("6087e570b998180e9f76dc24");

        Assert.Contains(killaHelmet, bot.BotInventory.Equipment[EquipmentSlots.Headwear].Keys);
        Assert.Equal(100, bot.BotChances.EquipmentChances["Headwear"]);
        Assert.Empty(bot.BotInventory.Equipment[EquipmentSlots.FaceCover]);
        Assert.Equal(0, bot.BotChances.EquipmentChances["FaceCover"]);
        Assert.Contains(sledgehammer, bot.BotInventory.Equipment[EquipmentSlots.Scabbard].Keys);
        Assert.Contains(killaVisor, bot.BotInventory.Mods[killaHelmet]["mod_equipment"]);
        Assert.Equal(100, bot.BotChances.EquipmentModsChances["mod_equipment"]);
        Assert.Equal(100, bot.BotChances.EquipmentChances["ArmorVest"]);
        Assert.Equal(100, bot.BotChances.EquipmentChances["TacticalVest"]);
    }

    [Fact]
    public void TagillaBerserker_UsesDarkHeavyArmorAndIncludesMedkitsInLootPools()
    {
        var cfg = LoadBundledBossConfig();
        var tagilla = cfg.Bosses["bosstagilla"];
        foreach (var (k, v) in tagilla.Archetypes)
        {
            v.Weight = k == "Berserker" ? 100 : 0;
        }

        var bot = CreateEmptyBossBotType();
        var ctx = BossArchetypeEngine.ApplyArchetypeToBotTemplate(bot, cfg, "bosstagilla", new Random(7));

        Assert.NotNull(ctx);
        Assert.Equal("Berserker", ctx!.ArchetypeKey);
        Assert.Equal(100, bot.BotChances.EquipmentChances["ArmorVest"]);
        Assert.Contains(new MongoId("5f5f41476bdad616ad46d631"), bot.BotInventory.Equipment[EquipmentSlots.ArmorVest].Keys); // Korund-VM Black
        Assert.Contains(new MongoId("5ca21c6986f77479963115a7"), bot.BotInventory.Equipment[EquipmentSlots.ArmorVest].Keys); // Redut-T5 Smog
        Assert.Equal(100, bot.BotChances.EquipmentChances["TacticalVest"]);
        Assert.Contains(new MongoId("603648ff5a45383c122086ac"), bot.BotInventory.Equipment[EquipmentSlots.TacticalVest].Keys); // Zhuk Black
        Assert.Equal(100, bot.BotChances.EquipmentChances["FaceCover"]);
        Assert.Contains(new MongoId("5a0c27731526d80618476ac4"), bot.BotInventory.Items.Pockets.Keys); // VOG-25 grenade pool
        Assert.NotNull(bot.BotGeneration.Items.Healing);
        Assert.True(bot.BotGeneration.Items.Healing!.Weights.ContainsKey(0)); // Managed via PmcGuaranteedKitLootPatch (no double-spawn)
        Assert.Equal(100, bot.BotChances.EquipmentModsChances["left_side_plate"]);
        Assert.Equal(100, bot.BotChances.EquipmentModsChances["right_side_plate"]);
    }

    [Fact]
    public void BundledConfigJson_TagillaIs600HpWithHead40()
    {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "config.json");
        var cfg = JsonSerializer.Deserialize<RealisticBotsConfig>(File.ReadAllText(path), JsonOpts);
        Assert.NotNull(cfg);

        var juggernaut = cfg!.Groups["boss_juggernaut_600"];
        Assert.Contains("bosstagilla", juggernaut.Roles);
        Assert.Contains("bosstagillaagro", juggernaut.Roles);
        Assert.DoesNotContain("bosstagilla", cfg.Groups["boss_elite_500"].Roles);
        Assert.DoesNotContain("bosstagillaagro", cfg.Groups["boss_elite_500"].Roles);

        var bp = juggernaut.BodyParts!;
        Assert.Equal(40, bp.Head);
        Assert.Equal(600, bp.Head + bp.Chest + bp.Stomach + bp.LeftArm + bp.RightArm + bp.LeftLeg + bp.RightLeg);
    }

    private static Location CreateTestLocation(params BossLocationSpawn[] spawns)
    {
        var loc = (Location)RuntimeHelpers.GetUninitializedObject(typeof(Location));
        var locBase = (LocationBase)RuntimeHelpers.GetUninitializedObject(typeof(LocationBase));
        locBase.BossLocationSpawn = [.. spawns];
        loc.Base = locBase;
        return loc;
    }

    [Fact]
    public void ApplyBossSpawnChanceOverrides_SetsMapBossesTo100AndLeavesPmcsRaidersAndZeroSpawnsUntouched()
    {
        var factory = CreateTestLocation(
            new BossLocationSpawn { BossName = "bossTagilla", BossChance = 50 },
            new BossLocationSpawn { BossName = "pmcBEAR", BossChance = 75 },
            new BossLocationSpawn { BossName = "sectantPriest", BossChance = 12 });
        var sandboxHigh = CreateTestLocation(
            new BossLocationSpawn { BossName = "bossKolontay", BossChance = 0 },
            new BossLocationSpawn { BossName = "bossKnight", BossChance = 25 },
            new BossLocationSpawn { BossName = "pmcBot", BossChance = 40 },
            new BossLocationSpawn { BossName = "infectedTagilla", BossChance = 75 });

        var locations = new Dictionary<string, Location>
        {
            ["factory4_day"] = factory,
            ["sandbox_high"] = sandboxHigh
        };

        var cfg = new BossSpawnChanceOverrideConfig
        {
            Enabled = true,
            DefaultChancePercent = 100,
            IncludeGoonsAndPartisan = true,
            IncludeCultists = false,
            IncludeZeroChanceSpawns = false,
            PerBossChancePercent = new Dictionary<string, double>
            {
                ["BOSSTAGILLA"] = 100
            }
        };

        var res = BossArchetypeEngine.ApplyBossSpawnChanceOverrides(locations, cfg);

        Assert.Equal(2, res.UpdatedEntries);
        Assert.Equal(2, res.TouchedMaps);
        Assert.Equal(100, factory.Base.BossLocationSpawn[0].BossChance);
        Assert.Equal(75, factory.Base.BossLocationSpawn[1].BossChance); // pmcBEAR untouched
        Assert.Equal(12, factory.Base.BossLocationSpawn[2].BossChance); // cultist untouched when IncludeCultists=false
        Assert.Equal(0, sandboxHigh.Base.BossLocationSpawn[0].BossChance); // 0% spawn untouched when IncludeZeroChanceSpawns=false
        Assert.Equal(100, sandboxHigh.Base.BossLocationSpawn[1].BossChance); // bossKnight updated
        Assert.Equal(40, sandboxHigh.Base.BossLocationSpawn[2].BossChance); // pmcBot untouched
        Assert.Equal(75, sandboxHigh.Base.BossLocationSpawn[3].BossChance); // infectedTagilla untouched
    }

    [Fact]
    public void SeedWeaponModsFromDonorBots_CopiesMultiLevelAttachmentsForBossWeapons()
    {
        var ak104 = new MongoId("5ac66d725acfc43b321d4b60");
        var handguard = new MongoId("5cf4e3f3d7f00c06595bc7f0");
        var foregrip = new MongoId("5c1bc5af2e221602b412949b");
        var dustCover = new MongoId("5d2c76ed48f03532f2136169");
        var optic = new MongoId("570fd79bd2720bc7458b4583");
        var unrelatedGun = new MongoId("5447a9cd4bdc2dbd208b4567");
        var unrelatedMod = new MongoId("55d4b9964bdc2d1d4e8b456e");

        var donor = CreateEmptyBossBotType();
        donor.BotInventory.Mods[ak104] = new Dictionary<string, HashSet<MongoId>>
        {
            ["mod_handguard"] = [handguard],
            ["mod_reciever"] = [dustCover]
        };
        donor.BotInventory.Mods[handguard] = new Dictionary<string, HashSet<MongoId>>
        {
            ["mod_foregrip"] = [foregrip]
        };
        donor.BotInventory.Mods[dustCover] = new Dictionary<string, HashSet<MongoId>>
        {
            ["mod_scope"] = [optic]
        };
        donor.BotInventory.Mods[unrelatedGun] = new Dictionary<string, HashSet<MongoId>>
        {
            ["mod_muzzle"] = [unrelatedMod]
        };

        var tagilla = CreateEmptyBossBotType();
        var added = BossArchetypeEngine.SeedWeaponModsFromDonorBots(tagilla, [ak104], [donor]);

        Assert.Equal(4, added);
        Assert.Contains(handguard, tagilla.BotInventory.Mods[ak104]["mod_handguard"]);
        Assert.Contains(dustCover, tagilla.BotInventory.Mods[ak104]["mod_reciever"]);
        Assert.Contains(foregrip, tagilla.BotInventory.Mods[handguard]["mod_foregrip"]);
        Assert.Contains(optic, tagilla.BotInventory.Mods[dustCover]["mod_scope"]);
        Assert.False(tagilla.BotInventory.Mods.ContainsKey(unrelatedGun));
    }

    [Fact]
    public void ApplyBossSpawnChanceOverrides_DisabledReturnsZero()
    {
        var factory = CreateTestLocation(
            new BossLocationSpawn { BossName = "bossTagilla", BossChance = 50 });

        var res = BossArchetypeEngine.ApplyBossSpawnChanceOverrides(
            new Dictionary<string, Location> { ["factory4_day"] = factory },
            new BossSpawnChanceOverrideConfig { Enabled = false, DefaultChancePercent = 100 });

        Assert.Equal(0, res.UpdatedEntries);
        Assert.Equal(50, factory.Base.BossLocationSpawn[0].BossChance);
    }
}
