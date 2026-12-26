using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace RealisticBots.Server;

/// <summary>
/// Pre-classified lookup of EFT item template categories (1x optics, magnified scopes,
/// silencers, silencer adapters, flashlights/lasers, thermals, and NVG-compatible helmets)
/// built once at server startup from TemplateTable.Items.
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

    // Verified thermal scope template IDs (excluding MP-155 Ultima camera & T-7 goggles)
    public static readonly HashSet<MongoId> DefaultAllThermalScopes =
    [
        new("6478641c19d732620e045e17"), // SIG Sauer ECHO1 1-2x
        new("609bab8b455afd752b2e6138"), // Torrey Pines T12W 1x
        new("5a1eaa87fcdbcb001865f75e"), // Trijicon REAP-IR
        new("5d1b5e94d7ad1a2b865a96b0"), // FLIR RS-32 2.25-9x
        new("63fc44e2429a8a166c7f61e6"), // Armasight Zeus-Pro 640
        new("67641b461c2eb66ade05dba6")  // Cyclone Shakhin 3.7x
    ];

    public static readonly HashSet<MongoId> DefaultCqbThermalScopes =
    [
        new("6478641c19d732620e045e17"), // SIG Sauer ECHO1 1-2x
        new("609bab8b455afd752b2e6138"), // Torrey Pines T12W 1x
        new("5a1eaa87fcdbcb001865f75e")  // Trijicon REAP-IR
    ];

    // Verified flashlight + laser combo and tactical light IDs (excludes rangefinder & pure IR-only)
    public static readonly HashSet<MongoId> DefaultFlashlightCombos =
    [
        new("560d657b4bdc2da74d8b4572"), // Zenit Klesch-2P flashlight + laser
        new("5b3a337e5acfc4704b4a19a0"), // Zenit Klesch-2U flashlight
        new("646f62fee779812413011ab7"), // Zenit 2D flashlight
        new("5c5952732e2216398b5abda2"), // Zenit Perst-3
        new("56def37dd2720bec348b456a"), // SureFire X400U flashlight + laser
        new("689c887cd18a3665b8045743"), // SureFire M600U Scout Light
        new("5a7b483fe899ef0016170d15"), // SureFire XC1
        new("6272370ee4013c5d7e31f418"), // Olight Baldr Pro flashlight + laser
        new("6272379924e29f06af4d5ecb"), // Olight Baldr Pro Tan
        new("5a800961159bd4315e3a1657"), // Glock GTL 21 flashlight + laser
        new("5d2369418abbc306c62e0c80"), // Steiner DBAL-PL
        new("5b07dd285acfc4001754240d"), // Steiner LAS/TAC 2
        new("5c06595c0db834001a66af6c"), // LA-5B/PEQ
        new("544909bb4bdc2d6f028b4577"), // AN/PEQ-15
        new("68bedc0365e7dcf94f0cb0fc"), // AN/PEQ-15 Black
        new("57fd23e32459772d0805bcf1"), // Holosun LS321
        new("626becf9582c3e319310b837"), // Insight WMX200
        new("59d790f486f77403cb06aec6")  // Armytek Predator Pro XHP35
    ];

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
    /// Seeds NVG mount chains, tactical flashlights, and thermal optics into a PMC BotType's
    /// BotInventory.Mods so night & CQB attachment filters always have valid compatible items.
    /// </summary>
    public int SeedNightAndTacticalModsIntoBotType(
        BotType botType,
        IDictionary<MongoId, TemplateItem> items,
        bool isBear)
    {
        var mods = botType.BotInventory.Mods;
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

        // Head mounts for Recon / Stranded on night raids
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

        // Mount -> Adapter -> NVG links (explicitly NO T-7 adapter!)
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

        // 2. For every item already present in BotInventory.Mods, seed compatible thermal scopes and
        //    flashlight+laser combos into any mod_scope* / mod_tactical* slot that accepts them.
        var existingParents = mods.Keys.ToList();
        foreach (var parentId in existingParents)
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
