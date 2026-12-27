using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Generators.Loot;
using SPTarkov.Server.Core.Helpers.InRaid;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Services.Bot;
using SPTarkov.Server.Core.Services.Profile;

namespace RealisticBots.Server;

public static class PmcArchetypeRuntime
{
    internal static PmcArchetypesConfig? Config { get; private set; }
    internal static bool DebugLogging { get; private set; }
    internal static ItemHelper? ItemHelper { get; private set; }
    internal static BotInventoryContainerService? ContainerService { get; private set; }
    internal static ProfileActivityService? ProfileActivityService { get; private set; }
    internal static WeatherHelper? WeatherHelper { get; private set; }
    internal static PmcModCatalog? ModCatalog { get; private set; }
    internal static IDictionary<MongoId, TemplateItem>? TemplateItems { get; private set; }
    internal static ISptLogger<RealisticBotsPatcher>? Logger { get; private set; }

    /// <summary>
    /// Thread-safe registry mapping generated PMC BotId -> Archetype key for future client behavior sync.
    /// </summary>
    public static ConcurrentDictionary<string, string> GeneratedBotArchetypes { get; } = new();

    [ThreadStatic]
    private static PmcRolledContext? _currentContext;

    internal static PmcRolledContext? CurrentContext
    {
        get => _currentContext;
        set => _currentContext = value;
    }

    private static bool _patchesEnabled;

    public static void Initialize(
        PmcArchetypesConfig config,
        bool debugLogging,
        ItemHelper itemHelper,
        BotInventoryContainerService containerService,
        ProfileActivityService profileActivityService,
        WeatherHelper weatherHelper,
        PmcModCatalog modCatalog,
        IDictionary<MongoId, TemplateItem> templateItems,
        ISptLogger<RealisticBotsPatcher> logger)
    {
        Config = config;
        DebugLogging = debugLogging;
        ItemHelper = itemHelper;
        ContainerService = containerService;
        ProfileActivityService = profileActivityService;
        WeatherHelper = weatherHelper;
        ModCatalog = modCatalog;
        TemplateItems = templateItems;
        Logger = logger;

        EnsureHarmonyPatchesEnabled();
    }

    internal static void EnsureHarmonyPatchesEnabled()
    {
        if (!_patchesEnabled)
        {
            new PmcEquipmentFilterSkipPatch().Enable();
            new PmcBotGeneratorPatch().Enable();
            new PmcGuaranteedKitLootPatch().Enable();
            _patchesEnabled = true;
        }
    }

    internal static bool IsCurrentRaidNight(string? mapId)
    {
        var cfg = Config;
        if (cfg is not null && PmcArchetypeEngine.IsNightMap(cfg, mapId))
        {
            return true;
        }

        try
        {
            var raidConfig = ProfileActivityService?.GetFirstProfileActivityRaidData()?.RaidConfiguration;
            if (raidConfig is not null)
            {
                if (raidConfig.IsNightRaid)
                {
                    return true;
                }

                if (WeatherHelper is not null)
                {
                    var loc = !string.IsNullOrWhiteSpace(mapId) ? mapId : (raidConfig.Location ?? string.Empty);
                    if (WeatherHelper.IsNightTime(raidConfig.TimeVariant, loc))
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
            // Fallback gracefully to day if raid configuration is unavailable.
        }

        return false;
    }
}

internal sealed class PmcEquipmentFilterSkipPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(BotEquipmentFilterService),
            nameof(BotEquipmentFilterService.FilterBotEquipment))!;
    }

    [PatchPrefix]
    public static bool Prefix(BotGenerationDetails botGenerationDetails)
    {
        if (botGenerationDetails.IsPmc)
        {
            var cfg = PmcArchetypeRuntime.Config;
            if (cfg is null || !cfg.Enabled || !cfg.DisableLevelBasedEquipmentScaling)
            {
                return true;
            }

            // Bypass SPT level-based PMC gear weighting/blacklists so archetypes are never level-gated.
            return false;
        }

        if (BossArchetypeEngine.TryResolveBossRole(BossArchetypeRuntime.Config, botGenerationDetails.Role, out _, out _))
        {
            return false;
        }

        return true;
    }
}

internal sealed class PmcBotGeneratorPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotGenerator), "GenerateBot")!;
    }

    [PatchPrefix]
    public static void Prefix(
        BotType botJsonTemplate,
        BotGenerationDetails botGenerationDetails)
    {
        PmcArchetypeRuntime.CurrentContext = null;
        BossArchetypeRuntime.CurrentContext = null;

        if (botGenerationDetails.IsPmc)
        {
            var cfg = PmcArchetypeRuntime.Config;
            if (cfg is null || !cfg.Enabled)
            {
                return;
            }

            try
            {
                var isNightRaid = PmcArchetypeRuntime.IsCurrentRaidNight(botGenerationDetails.Location);
                var ctx = PmcArchetypeEngine.ApplyArchetypeToBotTemplate(
                    botJsonTemplate,
                    cfg,
                    botGenerationDetails.Location,
                    botGenerationDetails.Side,
                    botGenerationDetails.Role,
                    Random.Shared,
                    isNightRaid,
                    PmcArchetypeRuntime.ModCatalog);

                PmcArchetypeRuntime.CurrentContext = ctx;
            }
            catch (Exception ex)
            {
                PmcArchetypeRuntime.Logger?.Error($"[RealisticBots] Failed to apply PMC archetype in GenerateBot Prefix: {ex.Message}");
            }

            return;
        }

        var bossCfg = BossArchetypeRuntime.Config;
        if (bossCfg is null || !bossCfg.Enabled)
        {
            return;
        }

        try
        {
            var bossCtx = BossArchetypeEngine.ApplyArchetypeToBotTemplate(
                botJsonTemplate,
                bossCfg,
                botGenerationDetails.Role,
                Random.Shared,
                BossArchetypeRuntime.ModCatalog);

            BossArchetypeRuntime.CurrentContext = bossCtx;
        }
        catch (Exception ex)
        {
            BossArchetypeRuntime.Logger?.Error($"[RealisticBots] Failed to apply boss archetype for '{botGenerationDetails.Role}': {ex.Message}");
        }
    }

    [PatchPostfix]
    public static void Postfix(BotBase bot, BotGenerationDetails botGenerationDetails)
    {
        var pmcCtx = PmcArchetypeRuntime.CurrentContext;
        PmcArchetypeRuntime.CurrentContext = null;

        var bossCtx = BossArchetypeRuntime.CurrentContext;
        BossArchetypeRuntime.CurrentContext = null;

        if (pmcCtx is not null && botGenerationDetails.IsPmc)
        {
            if (bot.Id.HasValue)
            {
                PmcArchetypeRuntime.GeneratedBotArchetypes[bot.Id.Value.ToString()] = pmcCtx.ArchetypeKey;
            }

            if (PmcArchetypeRuntime.TemplateItems is not null && PmcArchetypeRuntime.ModCatalog is not null)
            {
                try
                {
                    PmcModCatalog.EnsureNightAndCqbGearOnBot(
                        bot,
                        pmcCtx,
                        PmcArchetypeRuntime.TemplateItems,
                        PmcArchetypeRuntime.ModCatalog,
                        Random.Shared);
                }
                catch (Exception ex)
                {
                    PmcArchetypeRuntime.Logger?.Warning($"[RealisticBots] Night/CQB gear guarantor warning: {ex.Message}");
                }
            }

            if (PmcArchetypeRuntime.DebugLogging)
            {
                var envTag = pmcCtx.IsCqbMap ? "CQB" : "OPEN";
                var timeTag = pmcCtx.IsNightRaid ? "NIGHT" : "DAY";
                PmcArchetypeRuntime.Logger?.Info(
                    $"[RealisticBots] Generated PMC {bot.Info?.Nickname ?? "?"} [{pmcCtx.Faction} / {pmcCtx.ArchetypeKey} / {envTag}-{timeTag} nvg={pmcCtx.WantNvg} therm={pmcCtx.WantThermal} sup={pmcCtx.WantSuppressor}] on {botGenerationDetails.Location ?? "unknown"}.");
            }

            return;
        }

        if (bossCtx is not null)
        {
            if (bot.Id.HasValue)
            {
                BossArchetypeRuntime.GeneratedBossArchetypes[bot.Id.Value.ToString()] = bossCtx.ArchetypeKey;
            }

            if (BossArchetypeRuntime.DebugLogging)
            {
                BossArchetypeRuntime.Logger?.Info(
                    $"[RealisticBots] Generated Boss {bot.Info?.Nickname ?? "?"} [{bossCtx.RoleKey} / {bossCtx.ArchetypeKey}] on {botGenerationDetails.Location ?? "unknown"}.");
            }
        }
    }
}

internal sealed class PmcGuaranteedKitLootPatch : AbstractPatch
{
    private static readonly EquipmentSlots[] MedicalContainerOrder =
    [
        EquipmentSlots.TacticalVest,
        EquipmentSlots.Pockets,
        EquipmentSlots.Backpack
    ];

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotLootGenerator), nameof(BotLootGenerator.GenerateLoot))!;
    }

    [PatchPostfix]
    public static void Postfix(
        MongoId botId,
        BotGenerationDetails botGenerationDetails,
        BotBaseInventory botInventory)
    {
        var pmcCtx = PmcArchetypeRuntime.CurrentContext;
        var bossCtx = BossArchetypeRuntime.CurrentContext;

        ItemHelper? itemHelper = null;
        BotInventoryContainerService? containerService = null;
        List<string>? tpls = null;
        var isBoss = false;

        if (pmcCtx is not null && botGenerationDetails.IsPmc)
        {
            itemHelper = PmcArchetypeRuntime.ItemHelper;
            containerService = PmcArchetypeRuntime.ContainerService;
            tpls = PmcArchetypeEngine.RollGuaranteedKitTpls(pmcCtx, Random.Shared);
        }
        else if (bossCtx is not null && !botGenerationDetails.IsPmc)
        {
            itemHelper = BossArchetypeRuntime.ItemHelper;
            containerService = BossArchetypeRuntime.ContainerService;
            tpls = BossArchetypeEngine.RollGuaranteedKitTpls(bossCtx, Random.Shared);
            isBoss = true;
        }

        if (tpls is null || tpls.Count == 0 || itemHelper is null || containerService is null)
        {
            return;
        }

        try
        {
            foreach (var tpl in tpls)
            {
                if (!MongoId.IsValidMongoId(tpl))
                {
                    continue;
                }

                var mongoTpl = new MongoId(tpl);

                // Avoid stacking duplicate identical medkits/tourniquets if vanilla generation already spawned one.
                if (isBoss && botInventory.Items is not null && botInventory.Items.Any(i => i.Template == mongoTpl))
                {
                    continue;
                }

                var lookup = itemHelper.GetItem(mongoTpl);
                if (!lookup.Key || lookup.Value is null)
                {
                    continue;
                }

                var item = new Item
                {
                    Id = new MongoId(),
                    Template = mongoTpl,
                    Upd = itemHelper.GenerateUpdForItem(lookup.Value)
                };

                var itemList = new List<Item> { item };
                var size = itemHelper.GetItemSize(itemList, item.Id);
                if (size is null)
                {
                    continue;
                }

                var placed = TryPlaceInMedicalContainers(botId, containerService, botInventory, itemList, size.Width, size.Height);

                // If boss pockets/rig are completely packed with grenades/mags, evict one spare grenade so the boss NEVER spawns without meds.
                if (!placed && isBoss && TryEvictOneBossGrenade(botInventory, bossCtx!.Spec))
                {
                    TryPlaceInMedicalContainers(botId, containerService, botInventory, itemList, size.Width, size.Height);
                }
            }
        }
        catch (Exception ex)
        {
            PmcArchetypeRuntime.Logger?.Warning($"[RealisticBots] Guaranteed kit injection warning: {ex.Message}");
        }
    }

    private static bool TryPlaceInMedicalContainers(
        MongoId botId,
        BotInventoryContainerService containerService,
        BotBaseInventory botInventory,
        List<Item> itemList,
        int width,
        int height)
    {
        foreach (var containerSlot in MedicalContainerOrder)
        {
            var added = containerService.TryAddItemToBotContainer(
                botId,
                containerSlot,
                itemList,
                botInventory,
                width,
                height);

            if (added == ItemAddedResult.SUCCESS)
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryEvictOneBossGrenade(BotBaseInventory botInventory, BossArchetypeSpec spec)
    {
        if (botInventory.Items is null || spec.Grenades.Count == 0)
        {
            return false;
        }

        var grenadeTpls = new HashSet<MongoId>();
        foreach (var g in spec.Grenades)
        {
            if (MongoId.IsValidMongoId(g))
            {
                grenadeTpls.Add(new MongoId(g));
            }
        }

        var idx = botInventory.Items.FindLastIndex(i => grenadeTpls.Contains(i.Template));
        if (idx < 0)
        {
            return false;
        }

        botInventory.Items.RemoveAt(idx);
        return true;
    }
}
