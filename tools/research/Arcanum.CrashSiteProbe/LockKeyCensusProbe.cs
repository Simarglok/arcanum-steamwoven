using System.Buffers.Binary;
using System.Text.Json;
using Arcanum.Data;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;

namespace Arcanum.CrashSiteProbe;

// ARC-AI-4171 research only: how many placed portals of the installed module are always locked
// (portal flags bit 0x10, the instance's override else the prototype's default), how many of
// those name a key, and how many NPCs hold a fitting key in their own placed inventory (items
// resolved by object id among the same map's objects; key rings by their listed key ids).
// Keys reachable only through an inventory source (generated at run time) are counted apart.
// Only counts leave the probe: no names, text, coordinates or map names.
internal static partial class Program
{
    private const int LkPortalType = 1, LkKeyType = 11, LkKeyRingType = 12, LkNpcType = 16;
    private const int LkPortalFlagsSlot = 36, LkPortalKeySlot = 38, LkKeyIdSlot = 59, LkKeyRingListSlot = 60;
    private const int LkCritterListSlot = 56, LkCritterSourceSlot = 57, LkNpcLeaderSlot = 70;
    private const uint LkLockedBit = 0x1, LkNeverLockedBit = 0x8, LkAlwaysLockedBit = 0x10;

    // LockRules.KeyFits, restated: 0 never fits, lock 1 takes any key, key 1 opens any lock, else equal.
    internal static bool LkFits(int lockKey, int itemKey) => lockKey != 0 && itemKey != 0 && (lockKey == 1 || itemKey == 1 || lockKey == itemKey);

    // Elements of a present array in storage order: data begins after the presence byte and the size, count and spare words.
    private static List<byte[]> LkArrayElements(ReadOnlySpan<byte> bytes, ArraySpan array)
    {
        var elements = new List<byte[]>(array.Count);
        for (var i = 0; i < array.Count; i++) elements.Add(bytes.Slice(array.Start + 13 + i * array.Size, array.Size).ToArray());
        return elements;
    }

    // An object id element (24 bytes: form, padding, payload) as a comparable key.
    internal static string LkIdKey(short form, ReadOnlySpan<byte> payload) => form + ":" + Convert.ToHexString(payload);
    internal static string LkElementKey(byte[] element) => LkIdKey(BinaryPrimitives.ReadInt16LittleEndian(element), element.AsSpan(8, 16));

    private sealed record LkObject(string Map, string Source, InstanceInfo Instance, PrototypeInfo? Proto, byte[] Bytes);

    private static int ProbeLockKeyCensus(string[] args)
    {
        const string usage = "LOCK_KEY_USAGE --lock-key-census --game-root PATH [--module NAME]";
        if (args.Length is not (2 or 4) || args[0] != "--game-root" || args.Length == 4 && args[2] != "--module") throw new ArgumentException(usage);
        var discovery = ContentMountPlan.Discover(args[1], args.Length == 4 ? args[3] : ContentMountPlan.DefaultModule);
        if (discovery.Status != ContentMountStatus.Ready) throw new InvalidDataException("LOCK_KEY_MOUNT_" + discovery.Status);
        var opened = ContentStack.Open(discovery.Plan!);
        if (opened.Status != ContentStackStatus.Ready) throw new InvalidDataException("LOCK_KEY_STACK_" + opened.Status);
        using var stack = opened.Stack!;
        var keys = CensusKeys(stack);
        var t = new CensusTally();
        byte[]? Read(ContentCandidate candidate, string role)
        {
            var result = stack.Read(candidate);
            if (result.Status == ContentReadStatus.Read) return result.Bytes!;
            t.Add($"refusal|{role}|READ_{result.Status}");
            return null;
        }

        // Prototypes with their bytes (key ring lists live in arrays).
        var prototypes = new Dictionary<int, (PrototypeInfo Info, byte[] Bytes)>();
        foreach (var (key, winner) in keys.Where(k => k.Key.StartsWith("proto/", StringComparison.Ordinal) && k.Key.EndsWith(".pro", StringComparison.Ordinal)))
        {
            if (Read(winner, "prototype") is not { } bytes) continue;
            try { var p = ObjectWire.ParsePrototype(bytes); prototypes.TryAdd(p.Id.AidValue(), (p, bytes)); }
            catch (Exception e) when (e is InvalidDataException or OverflowException or ArgumentException) { t.Add("refusal|prototype|parse"); }
        }

        var all = new List<LkObject>();
        var source = "";
        void Add(string map, InstanceInfo instance, byte[] bytes)
        {
            PrototypeInfo? proto = instance.PrototypeId.Type == 1 && prototypes.TryGetValue(instance.PrototypeId.AidValue(), out var p) ? p.Info : null;
            if (proto is null) t.Add("refusal|object|prototype_unresolved");
            all.Add(new(map, source, instance, proto, bytes));
        }
        var mapKeys = keys.Where(k => k.Key.StartsWith("maps/", StringComparison.Ordinal) && k.Key.Count(c => c == '/') == 2).ToArray();
        var mapNames = mapKeys.Select(k => k.Key.Split('/')[1]).Distinct().ToArray();
        foreach (var (key, winner) in mapKeys)
        {
            var parts = key.Split('/'); var map = parts[1]; var file = parts[2];
            if (file.EndsWith(".sec", StringComparison.Ordinal) && Read(winner, "sector") is { } b)
            {
                t.Add("source|sectors"); source = "sector";
                if (b.Length > CensusMaxSectorBytes) { t.Add("refusal|sector|bytes"); continue; }
                try
                {
                    var slice = SectorSlice.Parse(b, false); var framing = SectorFraming.Parse(b, slice.LightCount);
                    var window = b.AsSpan(framing.ObjectStart, framing.ObjectBytes).ToArray();
                    foreach (var instance in ObjectWire.ParseWindow(window, slice.TrailingInt32)) Add(map, instance, window);
                }
                catch (Exception e) when (e is InvalidDataException or OverflowException or ArgumentException) { t.Add("refusal|sector|objects"); }
            }
            else if (file.EndsWith(".mob", StringComparison.Ordinal) && Read(winner, "mobile") is { } m)
            {
                t.Add("source|mobiles"); source = "mobile";
                try { Add(map, ObjectWire.ParseNext(m, out _), m); }
                catch (Exception e) when (e is InvalidDataException or OverflowException or ArgumentException) { t.Add("refusal|mobile|parse"); }
            }
        }
        foreach (var (key, winner) in keys.Where(k => k.Key.StartsWith("maps/", StringComparison.Ordinal) && k.Key.Count(c => c == '/') == 1))
        {
            if (Read(winner, "aggregate") is not { } bytes) continue;
            source = "aggregate";
            var owner = mapNames.FirstOrDefault(n => string.Equals(CaveAggregateSelector(n), key[5..], StringComparison.OrdinalIgnoreCase)) ?? "?";
            try
            {
                foreach (var record in FrameAggregate(bytes, CensusMaxAggregateBytes)) Add(owner, record.Instance, bytes.AsSpan(record.Offset, record.Length).ToArray());
                t.Add("source|aggregates");
            }
            catch (Exception e) when (e is InvalidDataException or OverflowException or ArgumentException) { t.Add("refusal|aggregate|parse"); }
        }

        int? Num(LkObject o, int slot) => o.Instance.NumericFields.TryGetValue(slot, out var v) ? v : o.Proto is not null && o.Proto.NumericFields.TryGetValue(slot, out var w) ? w : null;
        // The effective array: the instance's own when it overrides the slot, else the prototype's.
        List<byte[]>? Array(LkObject o, int slot)
        {
            if (o.Instance.OverrideSlots.Contains(slot))
                return o.Instance.Arrays.FirstOrDefault(a => a.Field == slot) is { } a ? LkArrayElements(o.Bytes, a) : [];
            if (o.Proto is null || !prototypes.TryGetValue(o.Instance.PrototypeId.AidValue(), out var p)) return null;
            return p.Info.Arrays.FirstOrDefault(a => a.Field == slot) is { } pa ? LkArrayElements(p.Bytes, pa) : [];
        }

        // Objects by own id within each map. A map's game-generated aggregate repeats its mobiles: one copy is kept,
        // the aggregate's unless LOCK_KEY_PREFER=mobile (a cross-check). Null own ids are never merged.
        var preferMobile = Environment.GetEnvironmentVariable("LOCK_KEY_PREFER") == "mobile";
        var byId = new Dictionary<(string Map, string Id), LkObject>();
        var objects = new List<LkObject>();
        foreach (var o in all) t.Add($"objects|by_source|{o.Source}|own_id_form_{o.Instance.OwnId.Type}");
        foreach (var o in all)
        {
            if (o.Instance.OwnId.Type == 0) { objects.Add(o); continue; }
            var id = (o.Map, LkIdKey(o.Instance.OwnId.Type, o.Instance.OwnId.Payload));
            if (!byId.TryGetValue(id, out var kept)) { byId[id] = o; continue; }
            t.Add($"objects|duplicate|{kept.Source}+{o.Source}");
            if (o.Instance.Type != kept.Instance.Type) t.Add("objects|duplicate|type_differs");
            var replace = preferMobile ? o.Source == "mobile" && kept.Source != "mobile" : o.Source == "aggregate" && kept.Source != "aggregate";
            if (replace) byId[id] = o;
        }
        objects.AddRange(byId.Values);
        t.Add("objects|total_raw", all.Count);
        t.Add("objects|total_deduplicated", objects.Count);
        t.Add(preferMobile ? "objects|kept_copy_mobile" : "objects|kept_copy_aggregate");
        t.Add("maps|total", mapNames.Length);

        // Portals.
        var lockedPortals = new List<(string Map, int Key)>();
        foreach (var o in objects.Where(o => o.Instance.Type == LkPortalType))
        {
            t.Add("portal|total");
            if (Num(o, LkPortalFlagsSlot) is not { } f) { t.Add("portal|flags_unknown"); continue; }
            var flags = (uint)f;
            if ((flags & LkLockedBit) != 0) t.Add("portal|locked_bit");
            if ((flags & LkNeverLockedBit) != 0) t.Add("portal|never_locked_bit");
            if ((flags & LkAlwaysLockedBit) == 0) continue;
            var key = Num(o, LkPortalKeySlot) ?? 0;
            t.Add("portal|always_locked");
            if (o.Instance.NumericFields.ContainsKey(LkPortalFlagsSlot)) t.Add("portal|always_locked|from_instance_override");
            if ((flags & LkLockedBit) != 0) t.Add("portal|always_locked|with_locked_bit");
            if (key != 0) t.Add("portal|always_locked|key_nonzero");
            if (key == 1) t.Add("portal|always_locked|key_is_1_any_key");
            lockedPortals.Add((o.Map, key));
        }
        t.Add("portal|always_locked|distinct_maps", lockedPortals.Select(p => p.Map).Distinct().Count());
        t.Add("portal|always_locked|key_nonzero|distinct_key_ids", lockedPortals.Where(p => p.Key != 0).Select(p => p.Key).Distinct().Count());

        // Key ids an item carries: a key its key id, a key ring its listed ids.
        List<int> ItemKeys(LkObject item)
        {
            if (item.Instance.Type == LkKeyType) return Num(item, LkKeyIdSlot) is { } k ? [k] : [];
            if (item.Instance.Type == LkKeyRingType)
                return Array(item, LkKeyRingListSlot) is { } list ? list.Select(e => BinaryPrimitives.ReadInt32LittleEndian(e)).ToList() : [];
            return [];
        }

        // NPCs and their placed inventories.
        var holders = new List<(string Map, bool Free, List<int> Keys)>();
        foreach (var o in objects.Where(o => o.Instance.Type == LkNpcType))
        {
            t.Add("npc|total");
            var free = !o.Instance.OverrideSlots.Contains(LkNpcLeaderSlot);
            if (!free) t.Add("npc|leader_slot_overridden");
            if ((Num(o, LkCritterSourceSlot) ?? 0) != 0) t.Add("npc|inventory_source_nonzero");
            var list = Array(o, LkCritterListSlot);
            if (list is null) { t.Add("refusal|npc|list_unknown_no_prototype"); continue; }
            if (!o.Instance.OverrideSlots.Contains(LkCritterListSlot) && list.Count > 0) t.Add("npc|list_from_prototype_nonempty");
            if (list.Count > 0) t.Add("npc|inventory_nonempty");
            var held = new List<int>(); var keyItems = 0;
            foreach (var element in list)
            {
                t.Add("npc|inventory_elements");
                if (!byId.TryGetValue((o.Map, LkElementKey(element)), out var item)) { t.Add("refusal|npc|inventory_element_unresolved"); continue; }
                if (item.Instance.Type is LkKeyType or LkKeyRingType) { keyItems++; t.Add(item.Instance.Type == LkKeyType ? "npc|held_key_items" : "npc|held_key_rings"); held.AddRange(ItemKeys(item)); }
            }
            if (keyItems > 0) { t.Add("npc|holding_any_key_item"); if (free) t.Add("npc|holding_any_key_item|free"); }
            if (held.Any(k => k != 0)) t.Add("npc|holding_nonzero_key_id");
            holders.Add((o.Map, free, held));
        }

        // Fits: per holder (any always-locked portal on the same map / any map), per portal (some holder on the same map / any map).
        foreach (var h in holders.Where(h => h.Keys.Count > 0))
        {
            if (lockedPortals.Any(p => p.Map == h.Map && h.Keys.Any(k => LkFits(p.Key, k))))
            { t.Add("npc|holds_key_fitting_always_locked_portal|same_map"); if (h.Free) t.Add("npc|holds_key_fitting_always_locked_portal|same_map|free"); }
            if (lockedPortals.Any(p => h.Keys.Any(k => LkFits(p.Key, k))))
            { t.Add("npc|holds_key_fitting_always_locked_portal|any_map"); if (h.Free) t.Add("npc|holds_key_fitting_always_locked_portal|any_map|free"); }
        }
        foreach (var p in lockedPortals.Where(p => p.Key != 0))
        {
            if (holders.Any(h => h.Map == p.Map && h.Keys.Any(k => LkFits(p.Key, k)))) t.Add("portal|always_locked|fitted_by_npc|same_map");
            if (holders.Any(h => h.Map == p.Map && h.Free && h.Keys.Any(k => LkFits(p.Key, k)))) t.Add("portal|always_locked|fitted_by_free_npc|same_map");
            if (holders.Any(h => h.Keys.Any(k => LkFits(p.Key, k)))) t.Add("portal|always_locked|fitted_by_npc|any_map");
            if (holders.Any(h => h.Free && h.Keys.Any(k => LkFits(p.Key, k)))) t.Add("portal|always_locked|fitted_by_free_npc|any_map");
            // Keys placed anywhere in the map (ground, containers, critters) with the exact id, for context.
            if (objects.Any(o => o.Map == p.Map && o.Instance.Type is LkKeyType or LkKeyRingType && ItemKeys(o).Any(k => LkFits(p.Key, k)))) t.Add("portal|always_locked|fitting_key_placed_anywhere|same_map");
        }

        // Keys that only an inventory source can give: sets that list a key prototype fitting an always-locked portal.
        MesFile? Mes(string path)
        {
            if (!keys.TryGetValue(path, out var c) || Read(c, "mes") is not { } b) return null;
            var parsed = MesFile.Parse(b);
            return parsed.File;
        }
        var sources = Mes("rules/invensource.mes"); var buy = Mes("rules/invensourcebuy.mes");
        if (sources is null) t.Add("refusal|invensource|missing");
        else
        {
            var setKeys = new Dictionary<int, List<int>?>();
            var setStatus = new Dictionary<int, InventorySourceStatus>();
            List<int>? SetKeys(int set)
            {
                if (setKeys.TryGetValue(set, out var cached)) return cached;
                var read = InventorySourceRules.Read(sources, buy, set, prototypes.ContainsKey);
                setStatus[set] = read.Status;
                List<int>? result = null;
                if (read.Status == InventorySourceStatus.Parsed && read.Set is { } s)
                    result = s.Items.Where(i => prototypes.TryGetValue(i.BasicPrototype, out var pp) && pp.Info.Type == LkKeyType)
                        .Select(i => prototypes[i.BasicPrototype].Info.NumericFields.GetValueOrDefault(LkKeyIdSlot)).ToList();
                return setKeys[set] = result;
            }
            foreach (var o in objects.Where(o => o.Instance.Type == LkNpcType))
            {
                if ((Num(o, LkCritterSourceSlot) ?? 0) is var set && set == 0) continue;
                // Cross-check without the emptying rules: any key prototype number written in the set's text.
                if (set >= 1 && sources.Find(set) is { } line)
                {
                    var numbers = System.Text.Encoding.ASCII.GetString(line.Bytes.Span).Split([' ', ',', ':'], StringSplitOptions.RemoveEmptyEntries)
                        .Select(w => int.TryParse(w, out var n) ? n : 0).Where(n => prototypes.TryGetValue(n, out var pp) && pp.Info.Type == LkKeyType).ToArray();
                    if (numbers.Length > 0) t.Add("invensource|npc_set_text_names_key_prototype_lenient");
                }
                if (SetKeys(set) is not { } ks) { t.Add("invensource|npc_set_not_parsed|" + setStatus[set]); continue; }
                if (ks.Count == 0) continue;
                t.Add("invensource|npc_set_lists_key_prototype");
                if (lockedPortals.Any(p => p.Map == o.Map && ks.Any(k => LkFits(p.Key, k)))) t.Add("invensource|npc_set_key_fits_always_locked_portal|same_map");
            }
        }

        var report = new { census = "lock-key", schema = 1, counts = t.Snapshot() };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static void LockKeyCensusSelfTest()
    {
        static void Check(bool condition, string label) { if (!condition) throw new InvalidOperationException("lock-key-census self-test failed: " + label); }
        Check(!LkFits(0, 1) && !LkFits(5, 0) && LkFits(1, 7) && LkFits(7, 1) && LkFits(7, 7) && !LkFits(7, 8), "key fits");
        var element = new byte[24]; BinaryPrimitives.WriteInt16LittleEndian(element, 2); element[8] = 0xAB;
        Check(LkElementKey(element) == LkIdKey(2, element.AsSpan(8, 16)) && LkElementKey(element).StartsWith("2:AB", StringComparison.Ordinal), "element key");
        var bytes = new byte[13 + 8]; BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(13), 41); BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(17), 42);
        var elements = LkArrayElements(bytes, new ArraySpan(60, 0, bytes.Length, 4, 2, 0, 1));
        Check(elements.Count == 2 && BinaryPrimitives.ReadInt32LittleEndian(elements[1]) == 42, "array elements");
        Console.WriteLine("lock-key-census self-test: PASS (key fits, element key, array elements)");
    }
}
