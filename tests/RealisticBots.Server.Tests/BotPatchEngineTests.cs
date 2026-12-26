using System.Text.Json;
using RealisticBots.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Bot.GlobalSettings;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using Xunit;

namespace RealisticBots.Server.Tests;

public class BotPatchEngineTests
{
    private static BotType MakeBot(
        double head = 70,
        double chest = 210,
        double stomach = 170,
        double limb = 110,
        double energy = 100,
        double hydration = 100,
        float visibleDistance = 137,
        float visibleAngle = 180,
        float hearingSense = 3.95f,
        float scattering = 0.002f,
        float accuracySpeed = 0.2f,
        float firstContactSec = 0.05f,
        float farDist = 700,
        float middleDist = 500,
        float lightDist = 200,
        bool lookThroughGrass = true,
        bool includeBotReload = true)
    {
        var commonSkills = new Dictionary<string, MinMax<double>>();
        if (includeBotReload)
        {
            commonSkills[BotPatchEngine.BotReloadSkillName] = new MinMax<double>(3500, 3500);
        }

        return new BotType
        {
            BotHealth = new BotTypeHealth
            {
                BodyParts =
                [
                    new BodyPart
                    {
                        Head = new MinMax<double>(head, head),
                        Chest = new MinMax<double>(chest, chest),
                        Stomach = new MinMax<double>(stomach, stomach),
                        LeftArm = new MinMax<double>(limb, limb),
                        RightArm = new MinMax<double>(limb, limb),
                        LeftLeg = new MinMax<double>(limb, limb),
                        RightLeg = new MinMax<double>(limb, limb)
                    }
                ],
                Energy = new MinMax<double>(energy, energy),
                Hydration = new MinMax<double>(hydration, hydration),
                Temperature = new MinMax<double>(36, 40)
            },
            BotSkills = new BotDbSkills
            {
                Common = commonSkills
            },
            BotDifficulty = new Dictionary<string, DifficultyCategories>
            {
                ["normal"] = new DifficultyCategories
                {
                    Core = new BotGlobalCoreSettings
                    {
                        VisibleDistance = visibleDistance,
                        VisibleAngle = visibleAngle,
                        HearingSense = hearingSense,
                        ScatteringPerMeter = scattering,
                        AccuratySpeed = accuracySpeed
                    },
                    Aiming = new BotGlobalAimingSettings
                    {
                        FirstContactAddSec = firstContactSec
                    },
                    Look = new BotGlobalLookData
                    {
                        FarDistance = farDist,
                        MiddleDist = middleDist,
                        VisibleDisnaceWithLight = lightDist,
                        LookThroughGrass = lookThroughGrass
                    },
                    Boss = new BotGlobalsBossSettings(),
                    Change = new BotGlobalsChangeSettings(),
                    Cover = new BotGlobalsCoverSettings(),
                    Grenade = new BotGlobalsGrenadeSettings(),
                    Hearing = new BotGlobalsHearingSettings(),
                    Lay = new BotGlobalLayData(),
                    Mind = new BotGlobalsMindSettings(),
                    Move = new BotGlobalsMoveSettings(),
                    Patrol = new BotGlobalPatrolSettings(),
                    Scattering = new BotGlobalsScatteringSettings(),
                    Shoot = new BotGlobalShootData()
                }
            }
        };
    }

    [Fact]
    public void CapOnly_NeverBuffsWeakerBots()
    {
        var bots = new Dictionary<string, BotType?>
        {
            ["bosskilla"] = MakeBot(head: 25, chest: 60, stomach: 50, limb: 40, energy: 30, hydration: 25)
        };
        var cfg = new RealisticBotsConfig
        {
            CapOnly = true,
            Groups = new(StringComparer.OrdinalIgnoreCase)
            {
                ["elite"] = new GroupConfig
                {
                    Roles = ["bosskilla"],
                    BodyParts = new BodyPartsConfig { Head = 35, Chest = 95, Stomach = 80, LeftArm = 70, RightArm = 70, LeftLeg = 75, RightLeg = 75 },
                    Energy = new RangeConfig { Min = 85, Max = 100 },
                    Hydration = new RangeConfig { Min = 85, Max = 100 }
                }
            }
        };

        var report = BotPatchEngine.Apply(bots, cfg);
        var part = bots["bosskilla"]!.BotHealth.BodyParts.First();
        Assert.Equal(25, part.Head.Max);
        Assert.Equal(60, part.Chest.Max);
        Assert.Equal(30, bots["bosskilla"]!.BotHealth.Energy.Max);
        Assert.Equal(25, bots["bosskilla"]!.BotHealth.Hydration.Max);
        Assert.Equal(0, report.HealthUpdated);
    }

    [Fact]
    public void DryRun_ReportsChangesWithoutMutatingDatabase()
    {
        var bots = new Dictionary<string, BotType?>
        {
            ["bosszryachiy"] = MakeBot(head: 175, chest: 450, visibleDistance: 392, visibleAngle: 188)
        };
        var cfg = new RealisticBotsConfig
        {
            DryRun = true,
            Groups = new(StringComparer.OrdinalIgnoreCase)
            {
                ["zryachiy"] = new GroupConfig
                {
                    Roles = ["bosszryachiy"],
                    BodyParts = new BodyPartsConfig { Head = 35, Chest = 80, Stomach = 69, LeftArm = 54, RightArm = 54, LeftLeg = 54, RightLeg = 54 },
                    NormalizeReloadSkill = true,
                    Difficulty = new DifficultyLimitsConfig
                    {
                        MaxVisibleDistance = 220,
                        MaxVisibleAngle = 125,
                        MinScatteringPerMeter = 0.035f,
                        MinAccuracySpeed = 0.35f,
                        MinFirstContactAddSec = 0.45f,
                        MaxFarDistance = 260,
                        DisableLookThroughGrass = true
                    }
                }
            }
        };

        var report = BotPatchEngine.Apply(bots, cfg);

        Assert.Equal(1, report.HealthUpdated);
        Assert.Equal(1, report.DifficultyUpdated);
        Assert.Equal(1, report.ReloadSkillUpdated);
        Assert.Equal(175, bots["bosszryachiy"]!.BotHealth.BodyParts.First().Head.Max);
        Assert.Equal(392, bots["bosszryachiy"]!.BotDifficulty["normal"].Core.VisibleDistance);
        Assert.True(bots["bosszryachiy"]!.BotSkills.Common.ContainsKey(BotPatchEngine.BotReloadSkillName));
    }

    [Fact]
    public void Apply_CapsLightAndMiddleDistanceWithVisibleDistance()
    {
        var bots = new Dictionary<string, BotType?>
        {
            ["bosskilla"] = MakeBot(visibleDistance: 137, visibleAngle: 180, farDist: 250, middleDist: 160, lightDist: 200, lookThroughGrass: true)
        };
        var cfg = new RealisticBotsConfig
        {
            Groups = new(StringComparer.OrdinalIgnoreCase)
            {
                ["killa_group"] = new GroupConfig
                {
                    Roles = ["bosskilla"],
                    NormalizeReloadSkill = true,
                    Difficulty = new DifficultyLimitsConfig
                    {
                        MaxVisibleDistance = 75,
                        MaxVisibleAngle = 95,
                        MaxHearingSense = 2.4f,
                        DisableLookThroughGrass = true
                    }
                }
            }
        };

        BotPatchEngine.Apply(bots, cfg);
        var diff = bots["bosskilla"]!.BotDifficulty["normal"];
        Assert.Equal(75, diff.Core.VisibleDistance);
        Assert.Equal(95, diff.Core.VisibleAngle);
        Assert.Equal(2.4f, diff.Core.HearingSense);
        Assert.Equal(75, diff.Look.MiddleDist);
        Assert.Equal(75, diff.Look.VisibleDisnaceWithLight);
        Assert.False(diff.Look.LookThroughGrass);
        Assert.False(bots["bosskilla"]!.BotSkills.Common.ContainsKey(BotPatchEngine.BotReloadSkillName));
    }

    [Fact]
    public void DuplicateGroupAndExcludedRole_ProducesWarningsAndSkipsExcluded()
    {
        var bots = new Dictionary<string, BotType?>
        {
            ["assault"] = MakeBot(head: 40, chest: 90),
            ["shooterbtr"] = MakeBot(head: 35, chest: 85)
        };
        var cfg = new RealisticBotsConfig
        {
            ExcludedRoles = ["shooterbtr"],
            Groups = new(StringComparer.OrdinalIgnoreCase)
            {
                ["g1"] = new GroupConfig { Roles = ["assault", "shooterbtr"], BodyParts = new BodyPartsConfig { Head = 30 } },
                ["g2"] = new GroupConfig { Roles = ["assault"], BodyParts = new BodyPartsConfig { Head = 20 } }
            }
        };

        var report = BotPatchEngine.Apply(bots, cfg);
        Assert.Equal(2, report.Warnings.Count);
        Assert.Equal(30, bots["assault"]!.BotHealth.BodyParts.First().Head.Max);
        Assert.Equal(35, bots["shooterbtr"]!.BotHealth.BodyParts.First().Head.Max);
    }

    [Fact]
    public void Apply_PatchesAllBodyPartVariants()
    {
        var bot = MakeBot(head: 30, chest: 80, stomach: 70, limb: 60);
        bot.BotHealth.BodyParts =
        [
            bot.BotHealth.BodyParts.First(),
            new BodyPart
            {
                Head = new MinMax<double>(30, 30),
                Chest = new MinMax<double>(100, 100),
                Stomach = new MinMax<double>(80, 80),
                LeftArm = new MinMax<double>(70, 70),
                RightArm = new MinMax<double>(70, 70),
                LeftLeg = new MinMax<double>(90, 90),
                RightLeg = new MinMax<double>(90, 90)
            }
        ];

        var bots = new Dictionary<string, BotType?> { ["assault"] = bot };
        var cfg = new RealisticBotsConfig
        {
            Groups = new(StringComparer.OrdinalIgnoreCase)
            {
                ["scavs"] = new GroupConfig
                {
                    Roles = ["assault"],
                    BodyParts = new BodyPartsConfig { Head = 30, Chest = 65, Stomach = 55, LeftArm = 45, RightArm = 45, LeftLeg = 40, RightLeg = 40 }
                }
            }
        };

        BotPatchEngine.Apply(bots, cfg);
        foreach (var variant in bots["assault"]!.BotHealth.BodyParts)
        {
            Assert.Equal(65, variant.Chest.Max);
            Assert.Equal(40, variant.LeftLeg.Max);
        }
    }

    [Fact]
    public void ValidateConfig_WarnsOnOutOfBoundsValues()
    {
        var bots = new Dictionary<string, BotType?> { ["assault"] = MakeBot(head: 35) };
        var cfg = new RealisticBotsConfig
        {
            Groups = new(StringComparer.OrdinalIgnoreCase)
            {
                ["bad"] = new GroupConfig
                {
                    Roles = ["assault"],
                    BodyParts = new BodyPartsConfig { Head = 0 },
                    Energy = new RangeConfig { Min = 90, Max = 40 },
                    Difficulty = new DifficultyLimitsConfig { MaxVisibleAngle = 400 }
                }
            }
        };

        var report = BotPatchEngine.Apply(bots, cfg);
        Assert.True(report.Warnings.Count >= 3);
        Assert.Equal(1, bots["assault"]!.BotHealth.BodyParts.First().Head.Max);
    }

    [Fact]
    public void BundledConfigJson_DeserializesWithoutDuplicates()
    {
        var configPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../../src/RealisticBots.Server/config.json"));
        Assert.True(File.Exists(configPath), $"Config not found at {configPath}");

        var json = File.ReadAllText(configPath);
        var cfg = JsonSerializer.Deserialize<RealisticBotsConfig>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(cfg);
        Assert.True(cfg.Enabled);
        Assert.True(cfg.CapOnly);
        Assert.True(cfg.DisableRandomItemDrop);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in cfg.Groups.Values)
        {
            foreach (var role in group.Roles)
            {
                Assert.True(seen.Add(role), $"Duplicate role '{role}' in config.json");
            }
        }
    }

    [Fact]
    public void DisableRandomItemDrop_ClearsPatrolRandomDropFlag()
    {
        var bot = MakeBot();
        bot.BotDifficulty["normal"].Patrol.DoRandomDropItem = true;

        var bots = new Dictionary<string, BotType?> { ["bear"] = bot };
        var cfg = new RealisticBotsConfig
        {
            DisableRandomItemDrop = true,
            Groups = new(StringComparer.OrdinalIgnoreCase)
            {
                ["pmc"] = new GroupConfig { Roles = ["bear"] }
            }
        };

        var report = BotPatchEngine.Apply(bots, cfg);
        Assert.Equal(1, report.RandomDropDisabled);
        Assert.False(bots["bear"]!.BotDifficulty["normal"].Patrol.DoRandomDropItem);
    }

    [Fact]
    public void ApplySecureAmmoStacks_ClampsSpt5PerRoleSecureAmmoStacksAndRespectsExclusions()
    {
        var pmc = MakeBot();
        pmc.BotGeneration = new Generation
        {
            Items = new GenerationWeightingItems
            {
                SecureAmmoStacks = new Dictionary<string, GenerationData>
                {
                    ["FirstPrimaryWeapon"] = new GenerationData
                    {
                        Weights = new Dictionary<double, double> { [25] = 36786, [27] = 633 }
                    },
                    ["Holster"] = new GenerationData
                    {
                        Weights = new Dictionary<double, double> { [10] = 500 }
                    }
                }
            }
        };

        var excluded = MakeBot();
        excluded.BotGeneration = new Generation
        {
            Items = new GenerationWeightingItems
            {
                SecureAmmoStacks = new Dictionary<string, GenerationData>
                {
                    ["FirstPrimaryWeapon"] = new GenerationData
                    {
                        Weights = new Dictionary<double, double> { [20] = 100 }
                    }
                }
            }
        };

        var bots = new Dictionary<string, BotType?>
        {
            ["pmcbear"] = pmc,
            ["shooterbtr"] = excluded
        };

        var dryCount = BotPatchEngine.ApplySecureAmmoStacks(bots, targetStacks: 0, capOnly: true, dryRun: true, excludedRoles: ["shooterbtr"]);
        Assert.Equal(1, dryCount);
        Assert.True(pmc.BotGeneration.Items.SecureAmmoStacks["FirstPrimaryWeapon"].Weights.ContainsKey(25));

        var appliedCount = BotPatchEngine.ApplySecureAmmoStacks(bots, targetStacks: 0, capOnly: true, dryRun: false, excludedRoles: ["shooterbtr"]);
        Assert.Equal(1, appliedCount);

        var primaryWeights = pmc.BotGeneration.Items.SecureAmmoStacks["FirstPrimaryWeapon"].Weights;
        Assert.Single(primaryWeights);
        Assert.Equal(37419, primaryWeights[0]);
        Assert.Single(pmc.BotGeneration.Items.SecureAmmoStacks["Holster"].Weights);
        Assert.Equal(500, pmc.BotGeneration.Items.SecureAmmoStacks["Holster"].Weights[0]);

        // Excluded role untouched.
        Assert.True(excluded.BotGeneration.Items.SecureAmmoStacks["FirstPrimaryWeapon"].Weights.ContainsKey(20));

        // CapOnly never buffs lower stack counts upward.
        var capOnlyNoBuff = BotPatchEngine.ApplySecureAmmoStacks(bots, targetStacks: 3, capOnly: true, dryRun: false, excludedRoles: ["shooterbtr"]);
        Assert.Equal(0, capOnlyNoBuff);
        Assert.True(pmc.BotGeneration.Items.SecureAmmoStacks["FirstPrimaryWeapon"].Weights.ContainsKey(0));
    }

    [Fact]
    public void DisableLookThroughGrassGlobally_DisablesGrassVisionForRolesWithoutDifficultyBlock()
    {
        var bots = new Dictionary<string, BotType?>
        {
            ["pmcbear"] = MakeBot(lookThroughGrass: true),
            ["assault"] = MakeBot(lookThroughGrass: true)
        };
        var cfg = new RealisticBotsConfig
        {
            EnableDifficultyTweaks = true,
            DisableLookThroughGrassGlobally = true,
            Groups = new(StringComparer.OrdinalIgnoreCase)
            {
                ["pmc"] = new GroupConfig { Roles = ["pmcbear"] },
                ["scavs"] = new GroupConfig
                {
                    Roles = ["assault"],
                    Difficulty = new DifficultyLimitsConfig { DisableLookThroughGrass = false }
                }
            }
        };

        var report = BotPatchEngine.Apply(bots, cfg);
        Assert.Equal(1, report.DifficultyUpdated);
        Assert.False(bots["pmcbear"]!.BotDifficulty["normal"].Look.LookThroughGrass);
        Assert.True(bots["assault"]!.BotDifficulty["normal"].Look.LookThroughGrass);
    }
}
