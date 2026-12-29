using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace RealisticBots.Server;

/// <summary>
/// Pre-classified lookup of EFT item template categories (1x optics, magnified scopes,
/// silencers, silencer adapters, flashlights/lasers, thermals, NVGs, and NVG-compatible helmets)
/// built once at server startup from TemplateTable.Items.
/// Also provides deterministic Postfix guarantees so night/CQB PMCs never spawn with bare NVG mounts,
/// missing thermals, or missing flashlights.
/// </summary>
public sealed class PmcModCatalog
{
    // Verified EFT base class MongoIds from SPT 5.0 items.json
    public static readonly MongoId SilencerParent = new("550aa4cd4bdc2dd8348b456c");
    public static readonly MongoId CollimatorParent = new("55818ad54bdc2ddc698b4569");
    public static readonly MongoId CompactCollimatorParent = new("55818acf4bdc2dde698b456b");
    public static readonly MongoId AssaultScopeParent = new("55818add4bdc2d5b648b456f");
    public static readonly MongoId OpticScopeParent = new("55818ae44bdc2dde698b456c");
    public static readonly MongoId SpecialScopeParent = new("55818aeb4bdc2ddc698b456a");
    public static readonly MongoId FlashlightParent = new("55818b084bdc2d5b648b4571");
    public static readonly MongoId TacticalComboParent = new("55818b164bdc2ddc698b456c");
    public static readonly MongoId HeadwearParent = new("5a341c4086f77401f2541505");
    public static readonly MongoId NightVisionParent = new("5a2c3a9486f774688b05e574");

    // Verified thermal scope & mount IDs
    public static readonly MongoId Echo1Scope = new("6478641c19d732620e045e17");
    public static readonly MongoId T12WScope = new("609bab8b455afd752b2e6138");
    public static readonly MongoId ReapIrMount = new("5a1ead28fcdbcb001912fa9f");
    public static readonly MongoId ReapIrScope = new("5a1eaa87fcdbcb001865f75e");
    public static readonly MongoId FlirScope = new("5d1b5e94d7ad1a2b865a96b0");
    public static readonly MongoId ZeusProScope = new("63fc44e2429a8a166c7f61e6");
    public static readonly MongoId ShakhinScope = new("67641b461c2eb66ade05dba6");

    // Verified thermal scope template IDs (excluding MP-155 Ultima camera & T-7 goggles)
    public static readonly HashSet<MongoId> DefaultAllThermalScopes =
    [
        Echo1Scope,
        T12WScope,
        ReapIrScope,
        FlirScope,
        ZeusProScope,
        ShakhinScope
    ];

    public static readonly HashSet<MongoId> DefaultCqbThermalScopes =
    [
        Echo1Scope,
        T12WScope,
        ReapIrScope
    ];

    // Verified flashlight + laser combo and tactical light IDs (excludes rangefinder & pure IR-only)
    public static readonly MongoId Klesch2P = new("560d657b4bdc2da74d8b4572");
    public static readonly MongoId Klesch2U = new("5b3a337e5acfc4704b4a19a0");
    public static readonly MongoId Zenit2D = new("646f62fee779812413011ab7");
    public static readonly MongoId Perst3 = new("5c5952732e2216398b5abda2");
    public static readonly MongoId SureFireX400U = new("56def37dd2720bec348b456a");
    public static readonly MongoId SureFireM600U = new("689c887cd18a3665b8045743");
    public static readonly MongoId BaldrPro = new("6272370ee4013c5d7e31f418");
    public static readonly MongoId BaldrProTan = new("6272379924e29f06af4d5ecb");
    public static readonly MongoId DbalPl = new("5d2369418abbc306c62e0c80");
    public static readonly MongoId La5BPeq = new("5c06595c0db834001a66af6c");
    public static readonly MongoId AnPeq15 = new("544909bb4bdc2d6f028b4577");
    public static readonly MongoId AnPeq15Black = new("68bedc0365e7dcf94f0cb0fc");
    public static readonly MongoId Ls321 = new("57fd23e32459772d0805bcf1");

    public static readonly HashSet<MongoId> DefaultFlashlightCombos =
    [
        Klesch2P,
        Klesch2U,
        Zenit2D,
        Perst3,
        SureFireX400U,
        SureFireM600U,
        new("5a7b483fe899ef0016170d15"), // SureFire XC1
        BaldrPro,
        BaldrProTan,
        new("5a800961159bd4315e3a1657"), // Glock GTL 21
        DbalPl,
        new("5b07dd285acfc4001754240d"), // Steiner LAS/TAC 2
        La5BPeq,
        AnPeq15,
        AnPeq15Black,
        Ls321,
        new("626becf9582c3e319310b837"), // Insight WMX200
        new("59d790f486f77403cb06aec6")  // Armytek Predator Pro XHP35
    ];

    public static readonly MongoId[] BearPreferredLights = [Klesch2P, Klesch2U, Perst3, Zenit2D, SureFireX400U, BaldrPro, Ls321];
    public static readonly MongoId[] UsecPreferredLights = [SureFireX400U, BaldrPro, BaldrProTan, SureFireM600U, DbalPl, La5BPeq, AnPeq15Black, AnPeq15, Ls321];

    // Verified NVG mount chain IDs (explicitly excludes T-7 thermal goggles / W-PVS7 adapter)
    public static readonly MongoId NvgMountTatm = new("5a16b8a9fcdbcb00165aa6ca");
    public static readonly MongoId NvgMountL4G24Black = new("689dbded6c7e684817080c29");
    public static readonly MongoId NvgMountL4G24Coyote = new("689b8883b49f27df1c0873f8");
    public static readonly MongoId NvgAdapter10T = new("5c0695860db834001b735461");
    public static readonly MongoId NvgAdapterPvs14 = new("5a16b93dfcdbcbcae6687261");
    public static readonly MongoId NvgAdapterN15 = new("68d159d46c606e46b605094d");
    public static readonly MongoId NvgGpnvg18 = new("5c0558060db834001b735271");
    public static readonly MongoId NvgPvs31A = new("689b889473ebd6871805edd6");
    public static readonly MongoId NvgPnv10T = new("5c0696830db834001d23f5da");
    public static readonly MongoId NvgPvs14 = new("57235b6f24597759bf5a30f1");
    public static readonly MongoId NvgN15 = new("5c066e3a0db834001b7353f0");
    public static readonly MongoId HeadMountNvgStrap = new("5c066ef40db834001966a595");
    public static readonly MongoId HeadMountSkullLock = new("5a16bb52fcdbcb001a3b00dc");

    public HashSet<MongoId> Silencers { get; } = [];
    public HashSet<MongoId> SilencerAdapters { get; } = [];
    public HashSet<MongoId> OneXOptics { get; } = [];
    public HashSet<MongoId> MagnifiedOptics { get; } = [];
    public HashSet<MongoId> AllThermalScopes { get; } = [];
    public HashSet<MongoId> CqbThermalScopes { get; } = [];
    public HashSet<MongoId> FlashlightAndLaserDevices { get; } = [];
    public HashSet<MongoId> NvgCapableHelmets { get; } = [];
    public HashSet<MongoId> NvgGoggles { get; } = [];

    public static PmcModCatalog BuildFromItems(IDictionary<MongoId, TemplateItem> items)
    {
        var catalog = new PmcModCatalog();

        // Pass 1: classify direct item types by parent
        foreach (var (id, item) in items)
        {
            if (item is null) continue;
            var parent = item.Parent;

            if (parent == SilencerParent)
            {
                catalog.Silencers.Add(id);
            }
            else if (parent == CollimatorParent || parent == CompactCollimatorParent)
            {
                catalog.OneXOptics.Add(id);
            }
            else if (parent == AssaultScopeParent || parent == OpticScopeParent)
            {
                catalog.MagnifiedOptics.Add(id);
            }
            else if (parent == FlashlightParent || parent == TacticalComboParent)
            {
                if (DefaultFlashlightCombos.Contains(id) || parent == FlashlightParent)
                {
                    catalog.FlashlightAndLaserDevices.Add(id);
                }
            }
            else if (parent == HeadwearParent && HasSlot(item, "mod_nvg"))
            {
                catalog.NvgCapableHelmets.Add(id);
            }
            else if (parent == NightVisionParent)
            {
                catalog.NvgGoggles.Add(id);
            }
        }

        foreach (var id in DefaultAllThermalScopes)
        {
            if (items.ContainsKey(id)) catalog.AllThermalScopes.Add(id);
        }

        foreach (var id in DefaultCqbThermalScopes)
        {
            if (items.ContainsKey(id)) catalog.CqbThermalScopes.Add(id);
        }

        // Pass 2: find muzzle adapters/brakes whose slots accept at least one silencer
        foreach (var (id, item) in items)
        {
            var slots = item?.Properties?.Slots;
            if (slots is null) continue;

            foreach (var slot in slots)
            {
                var filters = slot.Properties?.Filters;
                if (filters is null) continue;

                var acceptsSilencer = false;
                foreach (var filter in filters)
                {
                    if (filter.Filter is null) continue;
                    foreach (var allowed in filter.Filter)
                    {
                        if (catalog.Silencers.Contains(allowed))
                        {
                            acceptsSilencer = true;
                            break;
                        }
                    }

                    if (acceptsSilencer) break;
                }

                if (acceptsSilencer)
                {
                    catalog.SilencerAdapters.Add(id);
                    break;
                }
            }
        }

        return catalog;
    }

    /// <summary>
    /// Seeds NVG mount chains, tactical flashlights (including rail mounts), and thermal optics
    /// (including REAP-IR mount -> REAP-IR) into a PMC BotType's root BotInventory.Mods and all
    /// SPT 5.0 DifficultyVariants (easy/hard/impossible).
    /// </summary>
    public int SeedNightAndTacticalModsIntoBotType(
        BotType botType,
        IDictionary<MongoId, TemplateItem> items,
        bool isBear)
    {
        var added = SeedNightAndTacticalModsIntoModPool(botType.BotInventory.Mods, items, isBear);

        if (botType.DifficultyVariants is { Count: > 0 })
        {
            foreach (var variant in botType.DifficultyVariants.Values)
            {
                if (variant?.BotInventory?.Mods is { } variantMods)
                {
                    added += SeedNightAndTacticalModsIntoModPool(variantMods, items, isBear);
                }
            }
        }

        return added;
    }

    private int SeedNightAndTacticalModsIntoModPool(
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        IDictionary<MongoId, TemplateItem> items,
        bool isBear)
    {
        var added = 0;

        // 1. Seed NVG mount chains on all NVG-capable helmets + head mounts
        var helmetNvgChildren = isBear
            ? new[] { NvgMountTatm, NvgMountL4G24Coyote, NvgGpnvg18 }
            : new[] { NvgMountTatm, NvgMountL4G24Black, NvgMountL4G24Coyote, NvgGpnvg18 };

        foreach (var helmetId in NvgCapableHelmets)
        {
            if (!items.TryGetValue(helmetId, out var helmetItem)) continue;
            var allowedInSlot = GetSlotFilterSet(helmetItem, "mod_nvg");
            if (allowedInSlot.Count == 0) continue;

            foreach (var candidate in helmetNvgChildren)
            {
                if (allowedInSlot.Contains(candidate) && items.ContainsKey(candidate))
                {
                    if (AddModLink(mods, helmetId, "mod_nvg", candidate)) added++;
                }
            }
        }

        if (items.ContainsKey(HeadMountNvgStrap) && items.ContainsKey(NvgN15))
        {
            if (AddModLink(mods, HeadMountNvgStrap, "mod_nvg", NvgN15)) added++;
        }
        if (items.ContainsKey(HeadMountSkullLock))
        {
            foreach (var mount in new[] { NvgMountTatm, NvgMountL4G24Coyote, NvgMountL4G24Black })
            {
                if (items.ContainsKey(mount) && AddModLink(mods, HeadMountSkullLock, "mod_nvg", mount)) added++;
            }
        }

        var tatmChildren = isBear
            ? new[] { NvgAdapter10T, NvgAdapterN15, NvgAdapterPvs14 }
            : new[] { NvgAdapterPvs14, NvgAdapterN15, NvgPvs31A, NvgAdapter10T };

        foreach (var mount in new[] { NvgMountTatm, NvgMountL4G24Coyote })
        {
            if (!items.TryGetValue(mount, out var mountItem)) continue;
            var slotFilter = GetSlotFilterSet(mountItem, "mod_nvg");
            foreach (var child in tatmChildren)
            {
                if (slotFilter.Contains(child) && items.ContainsKey(child))
                {
                    if (AddModLink(mods, mount, "mod_nvg", child)) added++;
                }
            }
        }

        if (items.ContainsKey(NvgMountL4G24Black) && items.ContainsKey(NvgPvs31A))
        {
            if (AddModLink(mods, NvgMountL4G24Black, "mod_nvg", NvgPvs31A)) added++;
        }
        if (items.ContainsKey(NvgAdapter10T) && items.ContainsKey(NvgPnv10T))
        {
            if (AddModLink(mods, NvgAdapter10T, "mod_nvg", NvgPnv10T)) added++;
        }
        if (items.ContainsKey(NvgAdapterPvs14) && items.ContainsKey(NvgPvs14))
        {
            if (AddModLink(mods, NvgAdapterPvs14, "mod_nvg", NvgPvs14)) added++;
        }
        if (items.ContainsKey(NvgAdapterN15) && items.ContainsKey(NvgN15))
        {
            if (AddModLink(mods, NvgAdapterN15, "mod_nvg", NvgN15)) added++;
        }

        // Seed REAP-IR mount -> REAP-IR link
        if (items.ContainsKey(ReapIrMount) && items.ContainsKey(ReapIrScope))
        {
            if (AddModLink(mods, ReapIrMount, "mod_scope", ReapIrScope)) added++;
        }

        // 2. For every item already present in BotInventory.Mods (plus any rail mounts they reference),
        //    seed compatible thermal scopes/mounts and flashlight+laser combos.
        var parentsToScan = new HashSet<MongoId>(mods.Keys);
        foreach (var slotMap in mods.Values)
        {
            foreach (var (slotName, allowed) in slotMap)
            {
                if (slotName.StartsWith("mod_mount", StringComparison.OrdinalIgnoreCase) && allowed is not null)
                {
                    foreach (var railId in allowed)
                    {
                        parentsToScan.Add(railId);
                    }
                }
            }
        }

        foreach (var parentId in parentsToScan)
        {
            if (!items.TryGetValue(parentId, out var parentItem)) continue;
            var slots = parentItem.Properties?.Slots;
            if (slots is null) continue;

            foreach (var slot in slots)
            {
                var slotName = slot.Name;
                if (string.IsNullOrEmpty(slotName)) continue;

                if (slotName.StartsWith("mod_scope", StringComparison.OrdinalIgnoreCase))
                {
                    var filterSet = GetSlotFilterSet(slot);
                    foreach (var thermal in AllThermalScopes)
                    {
                        if (filterSet.Contains(thermal))
                        {
                            if (AddModLink(mods, parentId, slotName, thermal)) added++;
                        }
                    }

                    if (items.ContainsKey(ReapIrMount) && filterSet.Contains(ReapIrMount))
                    {
                        if (AddModLink(mods, parentId, slotName, ReapIrMount)) added++;
                    }
                }
                else if (slotName.StartsWith("mod_tactical", StringComparison.OrdinalIgnoreCase))
                {
                    var filterSet = GetSlotFilterSet(slot);
                    foreach (var tac in FlashlightAndLaserDevices)
                    {
                        if (filterSet.Contains(tac))
                        {
                            if (AddModLink(mods, parentId, slotName, tac)) added++;
                        }
                    }
                }
            }
        }

        return added;
    }

    /// <summary>
    /// Deterministic Postfix guarantee on a freshly generated PMC's inventory items:
    /// 1) Ensures thermal scope when WantThermal (or falls back to NVG + flashlight if gun can't mount thermal).
    /// 2) Ensures complete NVG goggles chain (never a bare mount!) with Togglable.On=true when WantNvg.
    /// 3) Ensures an active flashlight/laser combo on CQB/Night weapons without thermal (attaching side rail if needed).
    /// </summary>
    public static void EnsureNightAndCqbGearOnBot(
        BotBase bot,
        PmcRolledContext ctx,
        IDictionary<MongoId, TemplateItem> items,
        PmcModCatalog catalog,
        Random rng)
    {
        var botItems = bot.Inventory?.Items;
        if (botItems is null || botItems.Count == 0) return;

        var equipmentRoot = botItems.FirstOrDefault(i => i.Id == bot.Inventory!.Equipment);
        if (equipmentRoot is null) return;
        var eqId = equipmentRoot.Id.ToString();

        var primaryWeapon = botItems.FirstOrDefault(i =>
            i.ParentId == eqId && string.Equals(i.SlotId, "FirstPrimaryWeapon", StringComparison.OrdinalIgnoreCase));
        var headwear = botItems.FirstOrDefault(i =>
            i.ParentId == eqId && string.Equals(i.SlotId, "Headwear", StringComparison.OrdinalIgnoreCase));

        var hasThermal = false;
        var needNvgFallback = false;
        var needFlashlightFallback = false;

        // 1. Thermal scope guarantee on night raids
        if (primaryWeapon is not null && ctx.IsNightRaid && ctx.WantThermal)
        {
            var weaponTree = CollectSubtree(botItems, primaryWeapon.Id.ToString());
            hasThermal = weaponTree.Any(i => catalog.AllThermalScopes.Contains(i.Template));

            if (!hasThermal)
            {
                hasThermal = TryAttachThermalToWeapon(botItems, weaponTree, items, catalog, ctx.IsCqbMap, rng);
            }

            if (!hasThermal)
            {
                // Weapon couldn't take a thermal (e.g. dovetail-only/no Picatinny rail) -> guarantee NVG + light instead!
                needNvgFallback = true;
                needFlashlightFallback = true;
            }
        }

        // 2. NVG goggles guarantee on night raids (never leave a bare TATM/L4G24 mount!)
        if (headwear is not null && ctx.IsNightRaid && (ctx.WantNvg || needNvgFallback))
        {
            EnsureNvgGogglesOnHeadwear(botItems, headwear, items, catalog, ctx.Faction, ctx.ArchetypeKey, rng);
        }

        // 3. Flashlight / laser combo guarantee on CQB & Night raids when not using thermal
        if (primaryWeapon is not null && !hasThermal && (ctx.WantFlashlight || needFlashlightFallback))
        {
            EnsureFlashlightOnWeapon(botItems, primaryWeapon, items, catalog, ctx.Faction, ctx.IsNightRaid, rng);
        }

        // 4. Sanitize accidental duplicate primary optics (e.g. AS VAL/VSS rolling both dovetail optic + rail mount optic).
        if (primaryWeapon is not null)
        {
            RemoveDuplicatePrimaryOptics(botItems, primaryWeapon, items, catalog);
        }
    }

    private static void RemoveDuplicatePrimaryOptics(
        List<Item> botItems,
        Item primaryWeapon,
        IDictionary<MongoId, TemplateItem> items,
        PmcModCatalog catalog)
    {
        var weaponTree = CollectSubtree(botItems, primaryWeapon.Id.ToString());
        var primaryOptics = new List<Item>(3);
        var byId = new Dictionary<string, Item>(weaponTree.Count, StringComparer.Ordinal);
        foreach (var it in weaponTree)
        {
            byId[it.Id.ToString()] = it;
        }

        foreach (var it in weaponTree)
        {
            if (it.Id == primaryWeapon.Id) continue;
            var isOptic = catalog.OneXOptics.Contains(it.Template)
                || catalog.MagnifiedOptics.Contains(it.Template)
                || catalog.AllThermalScopes.Contains(it.Template);
            if (!isOptic) continue;

            // Keep legitimate backup/piggyback/canted optics (e.g. RMR on top of ACOG/Bravo4 or MPR45 canted mount).
            if (!string.IsNullOrEmpty(it.ParentId) && byId.TryGetValue(it.ParentId, out var parent))
            {
                var parentIsOptic = catalog.OneXOptics.Contains(parent.Template)
                    || catalog.MagnifiedOptics.Contains(parent.Template)
                    || catalog.AllThermalScopes.Contains(parent.Template);
                if (parentIsOptic) continue;

                if (items.TryGetValue(parent.Template, out var pTpl)
                    && pTpl.Name is not null
                    && pTpl.Name.Contains("mpr45", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            primaryOptics.Add(it);
        }

        if (primaryOptics.Count <= 1) return;

        // Keep the highest-value optic (thermal > magnified > 1x) and remove extra overlapping primary optics.
        var keep = primaryOptics
            .OrderByDescending(o => catalog.AllThermalScopes.Contains(o.Template) ? 3
                : (catalog.MagnifiedOptics.Contains(o.Template) ? 2 : 1))
            .First();

        foreach (var dup in primaryOptics)
        {
            if (dup.Id == keep.Id) continue;
            foreach (var s in CollectSubtree(botItems, dup.Id.ToString()))
            {
                botItems.Remove(s);
            }
        }
    }

    private static bool TryAttachThermalToWeapon(
        List<Item> botItems,
        List<Item> weaponTree,
        IDictionary<MongoId, TemplateItem> items,
        PmcModCatalog catalog,
        bool isCqbMap,
        Random rng)
    {
        // Preferred thermal options: each entry is a chain [mount?, scope]
        var chains = isCqbMap
            ? new List<MongoId[]>
            {
                new[] { Echo1Scope },
                new[] { ReapIrMount, ReapIrScope },
                new[] { T12WScope }
            }
            : new List<MongoId[]>
            {
                new[] { ReapIrMount, ReapIrScope },
                new[] { FlirScope },
                new[] { Echo1Scope },
                new[] { ShakhinScope },
                new[] { ZeusProScope }
            };

        // Shuffle chains for variety
        for (var i = chains.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (chains[i], chains[j]) = (chains[j], chains[i]);
        }

        // Search weapon tree for a mod_scope* slot that accepts one of the thermal chains
        foreach (var host in weaponTree)
        {
            if (!items.TryGetValue(host.Template, out var hostTpl)) continue;
            var slots = hostTpl.Properties?.Slots;
            if (slots is null) continue;

            foreach (var slot in slots)
            {
                if (string.IsNullOrEmpty(slot.Name)
                    || !slot.Name.StartsWith("mod_scope", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var filter = GetSlotFilterSet(slot);
                foreach (var chain in chains)
                {
                    if (!chain.All(id => items.ContainsKey(id))) continue;
                    if (!filter.Contains(chain[0])) continue;

                    // Remove any existing optic currently occupying this slot
                    RemoveChildrenInSlot(botItems, host.Id.ToString(), slot.Name);

                    var parentId = host.Id.ToString();
                    for (var idx = 0; idx < chain.Length; idx++)
                    {
                        var newId = new MongoId();
                        botItems.Add(new Item
                        {
                            Id = newId,
                            Template = chain[idx],
                            ParentId = parentId,
                            SlotId = idx == 0 ? slot.Name : "mod_scope"
                        });
                        parentId = newId.ToString();
                    }

                    return true;
                }
            }
        }

        return false;
    }

    private static void EnsureNvgGogglesOnHeadwear(
        List<Item> botItems,
        Item headwear,
        IDictionary<MongoId, TemplateItem> items,
        PmcModCatalog catalog,
        string faction,
        string archetypeKey,
        Random rng)
    {
        var headTree = CollectSubtree(botItems, headwear.Id.ToString());
        var existingGoggles = headTree.FirstOrDefault(i => catalog.NvgGoggles.Contains(i.Template));
        if (existingGoggles is not null)
        {
            existingGoggles.Upd ??= new Upd();
            existingGoggles.Upd.Togglable ??= new UpdTogglable();
            existingGoggles.Upd.Togglable.On = true;
            return;
        }

        if (!items.TryGetValue(headwear.Template, out var headTpl)) return;
        var nvgFilter = GetSlotFilterSet(headTpl, "mod_nvg");
        if (nvgFilter.Count == 0) return;

        // Build faction-authentic NVG chains
        var isBear = string.Equals(faction, "BEAR", StringComparison.OrdinalIgnoreCase);
        var isPro = string.Equals(archetypeKey, "LonePro", StringComparison.OrdinalIgnoreCase);

        var candidateChains = new List<MongoId[]>();
        if (headwear.Template == HeadMountNvgStrap)
        {
            candidateChains.Add([NvgN15]);
        }
        else if (isBear)
        {
            candidateChains.Add([NvgMountTatm, NvgAdapter10T, NvgPnv10T]);
            candidateChains.Add([NvgMountTatm, NvgAdapterN15, NvgN15]);
            candidateChains.Add([NvgMountTatm, NvgAdapterPvs14, NvgPvs14]);
            if (isPro)
            {
                candidateChains.Add([NvgGpnvg18]);
            }
        }
        else
        {
            candidateChains.Add([NvgGpnvg18]);
            candidateChains.Add([NvgMountL4G24Black, NvgPvs31A]);
            candidateChains.Add([NvgMountTatm, NvgAdapterPvs14, NvgPvs14]);
            candidateChains.Add([NvgMountTatm, NvgAdapterN15, NvgN15]);
        }

        // Filter to valid chains accepted by this helmet's mod_nvg slot
        var validChains = candidateChains
            .Where(c => c.All(id => items.ContainsKey(id)) && nvgFilter.Contains(c[0]))
            .ToList();
        if (validChains.Count == 0) return;

        var chosen = validChains[rng.Next(validChains.Count)];

        // Clear any bare mount already in mod_nvg + any conflicting helmet visor/ear attachment
        RemoveChildrenInSlot(botItems, headwear.Id.ToString(), "mod_nvg");
        RemoveConflictingChildren(botItems, headwear.Id.ToString(), chosen, items);

        var parentId = headwear.Id.ToString();
        for (var i = 0; i < chosen.Length; i++)
        {
            var isGoggles = i == chosen.Length - 1;
            var newId = new MongoId();
            botItems.Add(new Item
            {
                Id = newId,
                Template = chosen[i],
                ParentId = parentId,
                SlotId = "mod_nvg",
                Upd = isGoggles ? new Upd { Togglable = new UpdTogglable { On = true } } : null
            });
            parentId = newId.ToString();
        }
    }

    private static void EnsureFlashlightOnWeapon(
        List<Item> botItems,
        Item primaryWeapon,
        IDictionary<MongoId, TemplateItem> items,
        PmcModCatalog catalog,
        string faction,
        bool isNightRaid,
        Random rng)
    {
        var weaponTree = CollectSubtree(botItems, primaryWeapon.Id.ToString());
        var existingLight = weaponTree.FirstOrDefault(i => catalog.FlashlightAndLaserDevices.Contains(i.Template));
        if (existingLight is not null)
        {
            if (isNightRaid)
            {
                existingLight.Upd ??= new Upd();
                existingLight.Upd.Light ??= new UpdLight();
                existingLight.Upd.Light.IsActive = true;
            }

            return;
        }

        var preferred = string.Equals(faction, "BEAR", StringComparison.OrdinalIgnoreCase)
            ? BearPreferredLights
            : UsecPreferredLights;

        // Pass 1: find an open mod_tactical* slot directly on any item in the weapon subtree
        foreach (var host in weaponTree)
        {
            if (!items.TryGetValue(host.Template, out var hostTpl)) continue;
            var slots = hostTpl.Properties?.Slots;
            if (slots is null) continue;

            foreach (var slot in slots)
            {
                if (string.IsNullOrEmpty(slot.Name)
                    || !slot.Name.StartsWith("mod_tactical", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (HasChildInSlot(botItems, host.Id.ToString(), slot.Name)) continue;

                var filter = GetSlotFilterSet(slot);
                var picked = PickMatchingLight(filter, preferred, catalog, items, rng);
                if (picked.HasValue && !ConflictsWithSubtree(weaponTree, [picked.Value], items))
                {
                    botItems.Add(new Item
                    {
                        Id = new MongoId(),
                        Template = picked.Value,
                        ParentId = host.Id.ToString(),
                        SlotId = slot.Name,
                        Upd = new Upd { Light = new UpdLight { IsActive = isNightRaid, SelectedMode = 0 } }
                    });
                    return;
                }
            }
        }

        // Pass 2: if no direct mod_tactical slot fits, attach a side rail mount (e.g. AK-12 mod_mount_001 -> rail -> flashlight)
        foreach (var host in weaponTree)
        {
            if (!items.TryGetValue(host.Template, out var hostTpl)) continue;
            var slots = hostTpl.Properties?.Slots;
            if (slots is null) continue;

            foreach (var slot in slots)
            {
                if (string.IsNullOrEmpty(slot.Name)
                    || !slot.Name.StartsWith("mod_mount", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (HasChildInSlot(botItems, host.Id.ToString(), slot.Name)) continue;

                var railCandidates = GetSlotFilterSet(slot);
                foreach (var railTplId in railCandidates)
                {
                    if (!items.TryGetValue(railTplId, out var railTpl)) continue;
                    var railSlots = railTpl.Properties?.Slots;
                    if (railSlots is null) continue;

                    foreach (var rSlot in railSlots)
                    {
                        if (string.IsNullOrEmpty(rSlot.Name)
                            || !rSlot.Name.StartsWith("mod_tactical", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var lightFilter = GetSlotFilterSet(rSlot);
                        var picked = PickMatchingLight(lightFilter, preferred, catalog, items, rng);
                        if (!picked.HasValue || ConflictsWithSubtree(weaponTree, [railTplId, picked.Value], items)) continue;

                        var railItemId = new MongoId();
                        botItems.Add(new Item
                        {
                            Id = railItemId,
                            Template = railTplId,
                            ParentId = host.Id.ToString(),
                            SlotId = slot.Name
                        });
                        botItems.Add(new Item
                        {
                            Id = new MongoId(),
                            Template = picked.Value,
                            ParentId = railItemId.ToString(),
                            SlotId = rSlot.Name,
                            Upd = new Upd { Light = new UpdLight { IsActive = isNightRaid, SelectedMode = 0 } }
                        });
                        return;
                    }
                }
            }
        }
    }

    private static MongoId? PickMatchingLight(
        HashSet<MongoId> slotFilter,
        MongoId[] preferred,
        PmcModCatalog catalog,
        IDictionary<MongoId, TemplateItem> items,
        Random rng)
    {
        var prefMatches = preferred
            .Where(id => slotFilter.Contains(id) && items.ContainsKey(id))
            .ToList();
        if (prefMatches.Count > 0)
        {
            return prefMatches[rng.Next(prefMatches.Count)];
        }

        var anyMatches = catalog.FlashlightAndLaserDevices
            .Where(id => slotFilter.Contains(id) && items.ContainsKey(id))
            .ToList();
        if (anyMatches.Count > 0)
        {
            return anyMatches[rng.Next(anyMatches.Count)];
        }

        return null;
    }

    private static List<Item> CollectSubtree(List<Item> allItems, string rootId)
    {
        var result = new List<Item>();
        var queue = new Queue<string>();
        queue.Enqueue(rootId);
        var seen = new HashSet<string>(StringComparer.Ordinal) { rootId };

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            foreach (var item in allItems)
            {
                var idStr = item.Id.ToString();
                if (idStr == cur)
                {
                    if (!result.Contains(item)) result.Add(item);
                }
                else if (item.ParentId == cur && seen.Add(idStr))
                {
                    result.Add(item);
                    queue.Enqueue(idStr);
                }
            }
        }

        return result;
    }

    private static bool HasChildInSlot(List<Item> allItems, string parentId, string slotName)
    {
        return allItems.Any(i =>
            i.ParentId == parentId && string.Equals(i.SlotId, slotName, StringComparison.OrdinalIgnoreCase));
    }

    private static void RemoveChildrenInSlot(List<Item> allItems, string parentId, string slotName)
    {
        var direct = allItems
            .Where(i => i.ParentId == parentId && string.Equals(i.SlotId, slotName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var child in direct)
        {
            var sub = CollectSubtree(allItems, child.Id.ToString());
            foreach (var s in sub)
            {
                allItems.Remove(s);
            }
        }
    }

    private static bool ConflictsWithSubtree(
        List<Item> subtree,
        MongoId[] newChain,
        IDictionary<MongoId, TemplateItem> items)
    {
        var newSet = new HashSet<MongoId>(newChain);
        var newConflicts = new HashSet<MongoId>();
        foreach (var id in newChain)
        {
            if (items.TryGetValue(id, out var tpl) && tpl.Properties?.ConflictingItems is not null)
            {
                foreach (var c in tpl.Properties.ConflictingItems)
                {
                    newConflicts.Add(c);
                }
            }
        }

        foreach (var existing in subtree)
        {
            if (newConflicts.Contains(existing.Template))
            {
                return true;
            }

            if (items.TryGetValue(existing.Template, out var exTpl) && exTpl.Properties?.ConflictingItems is not null)
            {
                foreach (var c in exTpl.Properties.ConflictingItems)
                {
                    if (newSet.Contains(c))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static void RemoveConflictingChildren(
        List<Item> allItems,
        string rootId,
        MongoId[] newChain,
        IDictionary<MongoId, TemplateItem> items)
    {
        var newSet = new HashSet<MongoId>(newChain);
        var conflicts = new HashSet<MongoId>();
        foreach (var id in newChain)
        {
            if (items.TryGetValue(id, out var tpl) && tpl.Properties?.ConflictingItems is not null)
            {
                foreach (var c in tpl.Properties.ConflictingItems)
                {
                    conflicts.Add(c);
                }
            }
        }

        var sub = CollectSubtree(allItems, rootId);
        var toRemove = new List<Item>();
        foreach (var existing in sub)
        {
            if (existing.Id.ToString() == rootId) continue;
            var isConflict = conflicts.Contains(existing.Template);
            if (!isConflict
                && items.TryGetValue(existing.Template, out var exTpl)
                && exTpl.Properties?.ConflictingItems is not null)
            {
                foreach (var c in exTpl.Properties.ConflictingItems)
                {
                    if (newSet.Contains(c))
                    {
                        isConflict = true;
                        break;
                    }
                }
            }

            if (isConflict)
            {
                toRemove.Add(existing);
            }
        }

        foreach (var item in toRemove)
        {
            foreach (var s in CollectSubtree(allItems, item.Id.ToString()))
            {
                allItems.Remove(s);
            }
        }
    }

    private static bool AddModLink(
        Dictionary<MongoId, Dictionary<string, HashSet<MongoId>>> mods,
        MongoId parent,
        string slotName,
        MongoId child)
    {
        if (!mods.TryGetValue(parent, out var slotMap))
        {
            slotMap = new Dictionary<string, HashSet<MongoId>>();
            mods[parent] = slotMap;
        }

        if (!slotMap.TryGetValue(slotName, out var allowed))
        {
            allowed = [];
            slotMap[slotName] = allowed;
        }

        return allowed.Add(child);
    }

    private static bool HasSlot(TemplateItem item, string slotName)
    {
        var slots = item.Properties?.Slots;
        if (slots is null) return false;
        foreach (var s in slots)
        {
            if (string.Equals(s.Name, slotName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<MongoId> GetSlotFilterSet(TemplateItem item, string slotName)
    {
        var slots = item.Properties?.Slots;
        if (slots is null) return [];
        foreach (var s in slots)
        {
            if (string.Equals(s.Name, slotName, StringComparison.OrdinalIgnoreCase))
            {
                return GetSlotFilterSet(s);
            }
        }

        return [];
    }

    private static HashSet<MongoId> GetSlotFilterSet(Slot slot)
    {
        var set = new HashSet<MongoId>();
        var filters = slot.Properties?.Filters;
        if (filters is null) return set;

        foreach (var f in filters)
        {
            if (f.Filter is null) continue;
            foreach (var id in f.Filter)
            {
                set.Add(id);
            }
        }

        return set;
    }
}
