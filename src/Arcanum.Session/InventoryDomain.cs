using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// The items of one session: the attached map seeds, the hero's gold and lists, what was added to NPCs and containers, and what is recorded about single items. One class in parts by topic:
/// <c>InventoryDomain.Stacks.cs</c> (gold, coin piles, ammunition), <c>InventoryDomain.Grid.cs</c> (the hero's grid), <c>InventoryDomain.Weights.cs</c>, <c>InventoryDomain.Restore.cs</c> (the state of a save), and here the rest.
/// The parts named are changed only by the methods that stand in them: the session asks for a change and reads the rest. None of them takes a revision, runs a script or refuses for a full budget: the session's
/// call that asks does, at its place in the move.
/// </summary>
internal sealed partial class InventoryDomain
{
    internal sealed class Seed(SessionMapInventorySeed source, Dictionary<string, SessionSeedItem> items,
        Dictionary<string, SessionSeedHolder> holders, Dictionary<string, string> holderOf)
    {
        internal SessionMapInventorySeed Source { get; private set; } = source;
        internal Dictionary<string, SessionSeedItem> Items { get; } = items;
        internal Dictionary<string, SessionSeedHolder> Holders { get; } = holders;
        /// <summary>Item entity to its T0 holder entity.</summary>
        internal Dictionary<string, string> HolderOf { get; } = holderOf;

        /// <summary>
        /// ARC-DEV-386 (E1-c4, OM16): a holder the host's map data does not list: a critter the session created on this map. It has no seed items (its list is what the session adds to it), no
        /// script points (the session reads no game data) and is alive; it joins <see cref="Source"/> after the map's own holders, so a view lists it last. False when the entity is already a holder
        /// or an item of the seed (an entity is never given twice).
        /// </summary>
        internal bool AddCreatedHolder(string entity)
        {
            if (Holders.ContainsKey(entity) || Items.ContainsKey(entity)) return false;
            var holder = new SessionSeedHolder(entity, SessionHolderKind.Npc, false, false, [], []);
            Holders.Add(entity, holder);
            Source = Source with { Holders = Array.AsReadOnly([.. Source.Holders, holder]) };
            return true;
        }

        /// <summary>ARC-DEV-386: takes a created holder out again (its critter was destroyed); false for an entity that is no holder of this seed.</summary>
        internal bool RemoveCreatedHolder(string entity)
        {
            if (!Holders.Remove(entity)) return false;
            Source = Source with { Holders = Array.AsReadOnly(Source.Holders.Where(holder => holder.Entity != entity).ToArray()) };
            return true;
        }
    }

    internal Dictionary<SessionMapId, Seed> Seeds { get; } = [];
    /// <summary>ARC-SCRIPT-042: the item script slots runs changed, by item entity and attachment point.</summary>
    internal Dictionary<(string Entity, int Point), ScrSlot> ScriptSlots { get; } = [];

    internal SessionItemScriptSlot[] CaptureScriptSlots() => [.. ScriptSlots.OrderBy(pair => pair.Key.Entity, StringComparer.Ordinal).ThenBy(pair => pair.Key.Point)
        .Select(pair => new SessionItemScriptSlot(pair.Key.Entity, pair.Key.Point, pair.Value.Script, pair.Value.LocalFlags, pair.Value.Counters))];
    /// <summary>Moves on every seed attach; a seed is not state, so it moves no revision, but a transfer that called the host must
    /// see that the seeds it read are still the same.</summary>
    internal long SeedGeneration { get; set; }
    /// <summary>ARC-DEV-090 (MIG6d-2): the hero's kit, taken, made and placed items and the given records, as directory entries found by
    /// entity (<see cref="HeroLists"/>); the only owner of those lists.</summary>
    internal HeroLists Hero { get; } = new();
    internal IReadOnlyList<SessionKitItem> Kit => Hero.Kit;
    internal IReadOnlyList<SessionPcItem> Pc => Hero.Pc;
    internal IReadOnlyList<SessionMadeItem> Made => Hero.Made;
    internal TakenItems Taken { get; } = new();
    /// <summary>ARC-WORLD-055: the made items added to each NPC, by NPC entity; a list is never empty. ARC-WORLD-090: and to each
    /// container a barter window filled. ARC-DEV-088 (MIG6d): the lists are directory entries, an item's holder found by its entity.</summary>
    internal HolderLists Lists { get; } = new();

    /// <summary>ARC-WORLD-090: the items the session marked identified (item flag 0x1).</summary>
    internal SortedSet<string> Identified { get; } = new(StringComparer.Ordinal);

    /// <summary>ARC-SCRIPT-1279: the item fields scripts wrote (<see cref="SessionItemFieldWrites"/>), by entity; a row never holds an empty change.</summary>
    internal SortedDictionary<string, SessionItemFieldWrites> ItemFields { get; } = new(StringComparer.Ordinal);

    /// <summary>ARC-WORLD-094: the highest made number a regeneration discarded (<see cref="SessionInventoryState.LastDiscardedMade"/>).</summary>
    internal int LastDiscardedMade { get; set; }

    /// <summary>ARC-DEV-091 (MIG6d-3): the junk piles and pools of blood, as directory records found by entity (<see cref="ObjectRecords"/>);
    /// the only owner of those records and of their number marks.</summary>
    internal ObjectRecords Objects { get; } = new();

    /// <summary>ARC-WORLD-100: the generated-once containers (<see cref="SessionInventoryState.Generated"/>).</summary>
    internal HashSet<SessionGeneratedContainer> Generated { get; } = [];

    /// <summary>ARC-WORLD-103: the worn items of each NPC the session dressed, by NPC entity and slot (an empty record: it wears
    /// nothing). For such an NPC an item is worn only in the slot its record names, whatever its map data's inventory location.</summary>
    internal SortedDictionary<string, SortedDictionary<EquipmentSlot, string>> NpcWorn { get; } = new(StringComparer.Ordinal);

    /// <summary>ARC-RENDER-4176: the NPCs whose body-armour slot a record changed (<see cref="SessionInventoryState.NpcBodyArt"/>).</summary>
    internal SortedSet<string> NpcBodyArt { get; } = new(StringComparer.Ordinal);

    /// <summary>ARC-RES-1410 (ledger XR16 (g), IW39): the slots the arrangement at the open of a loot, steal or See Contents window gave the items of a
    /// map holder's list (a container or an NPC of the map's seed), by holder entity and item entity (the arranged items only: the worn and quick-slot
    /// items stay out of it). The original writes them into the items' inventory locations (0x4670A0), which are saved; here the holder's list answers with
    /// them in place of the map data's, and they are saved with the inventory section (ARC-RES-1441, schema 95), so a restored session draws the same
    /// slots (the barter window, a list that no longer fits after an add). An entry is dropped when its item enters a list
    /// again (<see cref="ForgetSlot"/>). A junk pile the session made keeps its slots in its record instead.</summary>
    internal SortedDictionary<string, SortedDictionary<string, int>> HolderSlots { get; } = new(StringComparer.Ordinal);

    /// <summary>ARC-WORLD-103: an item that leaves an NPC's list (to the hero, the ground, deletion) is worn no more; an item that comes
    /// back to the list later is not worn either.</summary>
    internal void Unwear(string entity)
    {
        foreach (var worn in NpcWorn.Values)
            if (worn.FirstOrDefault(pair => pair.Value == entity) is { Value: not null } pair) { worn.Remove(pair.Key); return; }
    }

    /// <summary>ARC-WORLD-103: the inventory location of an item in an NPC's list: for an NPC the session dressed, the slot its record
    /// names, or -1 (in the pack) for an item its map data had worn; the map data's location otherwise.</summary>
    internal SessionItemFacts Worn(string holder, string entity, SessionItemFacts facts) =>
        !NpcWorn.TryGetValue(holder, out var worn) ? facts
            : worn.FirstOrDefault(pair => pair.Value == entity) is { Value: not null } pair ? facts with { InventoryLocation = (int)pair.Key }
            : facts.Worn ? facts with { InventoryLocation = -1 } : facts;

    /// <summary>The made items added to NPCs and containers (the bound of <see cref="GameSessionLimits.MaxNpcItems"/>).</summary>
    internal int NpcHeld => Lists.Count;

    /// <summary>The NPC (or container) that holds the added made item, or null.</summary>
    internal string? NpcOf(string entity) => Lists.HolderOf(entity);

    /// <summary>The made items added to an NPC, in order (empty when none).</summary>
    internal IReadOnlyList<SessionMadeItem> AddedTo(string npc) => Lists.Of(npc);

    internal void AddToNpc(string npc, SessionMadeItem item) { NpcListChanging?.Invoke(npc); ForgetSlot(item.Entity); Lists.Add(npc, item, container: false); }

    /// <summary>ARC-COMBAT-5707: told the NPC whose added list gains or loses an item, before it does (the session's encumbrance recalculation, 0x466640 and 0x467860). A map item's entry or exit is <see cref="TakenItems.Changing"/>'s.</summary>
    internal Action<string>? NpcListChanging { get; set; }

    /// <summary>ARC-RES-1410: an item that enters a list takes no slot the arrangement of an earlier list gave it.</summary>
    internal void ForgetSlot(string entity)
    {
        foreach (var holder in HolderSlots.Where(pair => pair.Value.Remove(entity) && pair.Value.Count == 0).Select(pair => pair.Key).ToArray()) HolderSlots.Remove(holder);
    }

    /// <summary>ARC-WORLD-090: an item at the end of a container's added list.</summary>
    internal void AddToContainer(string container, SessionMadeItem item) { ForgetSlot(item.Entity); Lists.Add(container, item, container: true); }

    /// <summary>Removes an added made item from whichever NPC holds it; an emptied list is dropped.</summary>
    internal bool RemoveFromNpc(string entity)
    {
        if (Lists.HolderOf(entity) is { } holder && !Lists.IsContainer(holder)) NpcListChanging?.Invoke(holder);
        if (!Lists.Remove(entity)) return false;
        Unwear(entity);
        // ARC-AI-1698: the place the insert gave the item leaves with it, so the list's other items keep theirs and the save holds no slot of an item that is no longer there.
        ForgetSlot(entity);
        return true;
    }

    /// <summary>ARC-WORLD-059: the hero's items the session placed on the ground, in the order they were placed; each is also in
    /// <see cref="Taken"/>.</summary>
    internal IReadOnlyList<SessionPlacedItem> Placed => Hero.Placed;

    /// <summary>Items the PC owns: the kit, the taken and the made items, and (ARC-WORLD-059) those it placed on the ground, which
    /// can come back (the bound of <see cref="GameSessionLimits.MaxPcItems"/>).</summary>
    internal int Held => Hero.Held;

    /// <summary>ARC-WORLD-081: the items scripts created on the ground that lie there still.</summary>
    internal int Created => Hero.Created;

    /// <summary>The placed item with this entity, or null.</summary>
    internal SessionPlacedItem? PlacedItem(string entity) => Hero.PlacedItem(entity);

    /// <summary>Puts a placed item back into the list it came from: a kit item at its kit number's place (the kit stays in number
    /// order), a taken or made item at the end of its list.</summary>
    internal void Return(SessionPlacedItem item)
    {
        Hero.Remove(item.Entity);
        switch (item.Source)
        {
            case SessionPlacedSource.Kit:
                if (HeroDomain.KitNumber(item.Entity) is null) throw new InvalidOperationException("PLACED_KIT_ENTITY");
                Hero.InsertKit(new(item.Entity, item.Kind));
                break;
            case SessionPlacedSource.Pc: Hero.AddPc(new(item.Entity, item.Origin!.Value, item.Kind)); break;
            default: Hero.AddMade(new(item.Entity, item.Kind, item.Complexity)); break;
        }
    }

    /// <summary>ARC-WORLD-071: an item leaving an NPC for the hero: a given kit item back at its kit number's place, a given taken item at
    /// the end of the taken items with its origin, any other at the end of the made items with its complexity. It stays taken.</summary>
    internal void ReturnGiven(string entity, SessionItemKind kind, int complexity)
    {
        Unwear(entity);
        if (Hero.TakeGiven(entity) is not { } given) { Add(new SessionMadeItem(entity, kind, complexity)); return; }
        if (given.Origin is { } origin) { Hero.AddPc(new(entity, origin, kind)); return; }
        if (HeroDomain.KitNumber(entity) is null) throw new InvalidOperationException("GIVEN_KIT_ENTITY");
        Hero.InsertKit(new(entity, kind));
    }

    /// <summary>A made item is also recorded as taken, so no seed can list it.</summary>
    internal void Add(SessionMadeItem item)
    {
        Unwear(item.Entity);
        Hero.AddMade(item);
        Taken.Add(item.Entity);
    }

    internal void Add(SessionPcItem item)
    {
        Unwear(item.Entity);
        Hero.AddPc(item);
        Taken.Add(item.Entity);
    }

    /// <summary>A kit entity is also recorded as taken, so no seed can list it.</summary>
    internal void Add(SessionKitItem item)
    {
        Hero.AddKit(item);
        Taken.Add(item.Entity);
    }

    internal SessionInventoryState Capture() => new(Gold, Kit.ToArray(), Pc.ToArray(), Made.ToArray(),
        Lists.Capture(),
        Placed.ToArray(), Ammo.Values.ToArray(), Hero.GivenAll.ToArray(), Piles.Select(pair => new SessionGoldRecord(pair.Key, pair.Value)).ToArray(),
        CaptureScriptSlots(), Weights.Select(pair => new SessionItemWeightRecord(pair.Key, pair.Value)).ToArray(), Identified.ToArray(),
        LastDiscardedMade, Grid.Values.OrderBy(item => item.Slot).ToArray(),
        Generated.OrderBy(row => row.Map.RuntimeMap).ThenBy(row => row.Entity, StringComparer.Ordinal).ToArray(),
        NpcWorn.Select(pair => new SessionNpcWear(pair.Key, Array.AsReadOnly(pair.Value.Select(worn => new SessionNpcWornItem(worn.Key, worn.Value)).ToArray()))).ToArray())
        {
            ItemFields = ItemFields.Select(pair => new SessionItemFieldRecord(pair.Key, pair.Value)).ToArray(),
            LastDrops = Hero.LastDrops.Select(pair => new SessionItemDrop(pair.Key, pair.Value)).ToArray(),
            NpcBodyArt = NpcBodyArt.ToArray(),
            HolderSlots = HolderSlots.Where(pair => pair.Value.Count > 0)
                .Select(pair => new SessionHolderSlots(pair.Key, Array.AsReadOnly(pair.Value.Select(slot => new SessionHolderSlot(slot.Key, slot.Value)).ToArray()))).ToArray(),
        };

    /// <summary>The facts of a made item: its kind, no weight, location (-1, in the bag) or scripts; the host knows the prototype's
    /// weight. ARC-WORLD-083: the complexity the session keeps for it (0 when it keeps none).</summary>
    internal static SessionItemFacts MadeFacts(SessionItemKind kind, int complexity = 0) => new(kind, 0, complexity, -1, null, []);

    /// <summary>ARC-WORLD-083: an item's complexity in an NPC's added list: a given taken item's from its origin seed (0 while that seed
    /// is not attached), any other its own.</summary>
    internal int AddedComplexity(SessionMadeItem item) =>
        Hero.GivenOf(item.Entity) is { Origin: { } origin } ? SeedComplexity(origin, item.Entity) : item.Complexity;

    /// <summary>ARC-WORLD-083: a placed item's complexity: a taken item's from its origin seed (0 while that seed is not attached), a
    /// made item's its own, a kit item's 0.</summary>
    internal int PlacedComplexity(SessionPlacedItem item) => item.Origin is { } origin ? SeedComplexity(origin, item.Entity) : item.Complexity;

    /// <summary>ARC-WORLD-083: the facts of an item in an NPC's added list, with its complexity and tracked units.</summary>
    internal SessionItemFacts AddedFacts(SessionMadeItem item) => WithAmmo(item.Entity, MadeFacts(item.Kind, AddedComplexity(item)));

    private int SeedComplexity(SessionMapId map, string entity) =>
        Seeds.TryGetValue(map, out var seed) && seed.Items.TryGetValue(entity, out var row) ? row.Facts.Complexity : 0;

    /// <summary>The map's current inventory; an NPC holder is dead when its seed says so or <paramref name="killed"/> (the session's
    /// life records, ARC-COMBAT-005) does. Ground items in seed order, then each spilled container's items at its cell (a container
    /// an attack broke holds nothing, ARC-COMBAT-008), then the NPC items a critical dropped at their cells (ARC-COMBAT-009,
    /// <paramref name="dropped"/>), which leave their holder's list, then the hero's items placed on this map (ARC-WORLD-059) in
    /// placing order.</summary>
    internal SessionMapInventory View(SessionMapId map, Seed seed, Func<string, bool> killed, Func<string, CellCoord?> spilled,
        Func<string, CellCoord?> dropped, Func<string, CellCoord?>? moved = null)
    {
        // ARC-WORLD-063: an item in a junk pile lies in the pile, not on the ground.
        var inPile = Objects.Piles.Where(pile => pile.Map == map).SelectMany(pile => pile.Items).Select(item => item.Entity).ToHashSet(StringComparer.Ordinal);
        var inventory = WithPiled(map, seed, killed, spilled, dropped, moved);
        var ground = inventory.Ground.ToDictionary(item => item.Item.Entity, StringComparer.Ordinal);
        return new(map, inventory.Ground.Where(item => !inPile.Contains(item.Item.Entity)).ToArray(), inventory.Holders.ToArray(),
            Objects.Piles.Where(pile => pile.Map == map).Select(pile => new SessionJunkPileInventory(pile.Entity, pile.Cell,
                Array.AsReadOnly(pile.Items.Where(item => ground.TryGetValue(item.Entity, out var lying) && lying.Cell == pile.Cell)
                    .Select(item => ground[item.Entity].Item).ToArray()))).ToArray());
    }

    /// <summary>The map's inventory with every item on its ground, those in junk piles included (ARC-WORLD-063).</summary>
    internal SessionMapInventory WithPiled(SessionMapId map, Seed seed, Func<string, bool> killed, Func<string, CellCoord?> spilled,
        Func<string, CellCoord?> dropped, Func<string, CellCoord?>? moved = null) => new(map,
        // ARC-MAGIC-1230: a pushed item of the map's data lies on the cell the push left it on (the session's record), wherever its data puts it.
        seed.Source.Items.Where(item => item.Cell is not null && !Taken.Contains(item.Entity))
            .Select(item => new SessionGroundItem(new(item.Entity, WithAmmo(item.Entity, item.Facts)), moved?.Invoke(item.Entity) ?? item.Cell!.Value))
            // ARC-WORLD-1306: the items a barter window sold into a container leave its list at the break and lie on the ground as placed items
            // (Placed below); only a save made before that fix can still hold some in a spilled container's list, and they stay hidden.
            .Concat(seed.Source.Holders.Where(holder => holder.Kind == SessionHolderKind.Container).SelectMany(holder =>
                spilled(holder.Entity) is { } cell ? Current(seed, holder, dropped, added: false).Select(item => new SessionGroundItem(item, moved?.Invoke(item.Entity) ?? cell)) : []))
            // ARC-WORLD-2502: a container's seed items the script destroy of the container took out (0x4639E0) lie where they dropped, as an NPC's do.
            .Concat(seed.Source.Holders.Where(holder => holder.Kind is SessionHolderKind.Npc or SessionHolderKind.Container).SelectMany(holder => holder.Items
                .Where(entity => !Taken.Contains(entity) && dropped(entity) is not null)
                .Select(entity => new SessionGroundItem(new(entity, WithAmmo(entity, seed.Items[entity].Facts)), moved?.Invoke(entity) ?? dropped(entity)!.Value))))
            .Concat(Placed.Where(item => item.Map == map).Select(item => new SessionGroundItem(new(item.Entity, WithAmmo(item.Entity, MadeFacts(item.Kind, PlacedComplexity(item)))), item.Cell)))
            .ToArray(),
        seed.Source.Holders.Select(holder => HolderView(seed, holder, killed, spilled, dropped)).ToArray());

    /// <summary>One holder as the map's inventory lists it.</summary>
    internal SessionHolderInventory HolderView(Seed seed, SessionSeedHolder holder, Func<string, bool> killed, Func<string, CellCoord?> spilled,
        Func<string, CellCoord?> dropped) => new(holder.Entity, holder.Kind,
            holder.Dead || holder.Kind == SessionHolderKind.Npc && killed(holder.Entity),
            holder.Kind == SessionHolderKind.Container && spilled(holder.Entity) is not null ? Array.Empty<SessionInventoryItem>()
                : Array.AsReadOnly(Current(seed, holder, dropped).ToArray()));

    /// <summary>The holder's list in its order without the taken and deleted items and the items a critical dropped
    /// (<paramref name="dropped"/>); an NPC's list is followed by the made items the session added to it (ARC-WORLD-055), a container's
    /// by the items a barter window sold into it (ARC-WORLD-090) unless <paramref name="added"/> is false.</summary>
    internal IEnumerable<SessionInventoryItem> Current(Seed seed, SessionSeedHolder holder, Func<string, CellCoord?> dropped, bool added = true)
    {
        // ARC-WORLD-103: an NPC the session dressed wears what its record names.
        // ARC-RES-1410: an item the arrangement of the holder's list placed lies in the slot it gave.
        var slots = HolderSlots.GetValueOrDefault(holder.Entity);
        SessionInventoryItem Item(string entity, SessionItemFacts facts)
        {
            var shown = holder.Kind == SessionHolderKind.Npc ? Worn(holder.Entity, entity, facts) : facts;
            return new(entity, !shown.Worn && slots is not null && slots.TryGetValue(entity, out var slot) ? shown with { InventoryLocation = slot } : shown);
        }
        return holder.Items
            .Where(entity => !Taken.Contains(entity) && dropped(entity) is null).Select(entity => Item(entity, WithAmmo(entity, seed.Items[entity].Facts)))
            .Concat(added && (holder.Kind == SessionHolderKind.Npc) != Lists.IsContainer(holder.Entity)
                ? AddedTo(holder.Entity).Select(item => Item(item.Entity, AddedFacts(item)))
                : []);
    }

    /// <summary>Checks a seed's structure and copies it, so later changes to the caller's lists cannot reach the
    /// session; null when it is not admissible.</summary>
    internal static Seed? Validate(SessionMapInventorySeed? source)
    {
        if (source?.Holders is null || source.Items is null) return null;
        if (source.Items.Count > SessionMapInventorySeed.MaxItems || source.Holders.Count > SessionMapInventorySeed.MaxHolders) return null;
        var items = new Dictionary<string, SessionSeedItem>(StringComparer.Ordinal);
        var itemOrder = new List<SessionSeedItem>(source.Items.Count);
        foreach (var raw in source.Items)
        {
            if (raw is null || !SessionValidation.Entity(raw.Entity) || !Facts(raw.Facts)) return null;
            if (raw.Cell is { } cell && (cell.X < 0 || cell.Y < 0)) return null;
            var item = raw with { Facts = raw.Facts with { ScriptPoints = Array.AsReadOnly(raw.Facts.ScriptPoints.ToArray()) } };
            if (!items.TryAdd(item.Entity, item)) return null;
            itemOrder.Add(item);
        }
        var holders = new Dictionary<string, SessionSeedHolder>(StringComparer.Ordinal);
        var holderOrder = new List<SessionSeedHolder>(source.Holders.Count);
        var holderOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in source.Holders)
        {
            if (raw?.Items is null || raw.ScriptPoints is null || !SessionValidation.Entity(raw.Entity) ||
                !Enum.IsDefined(raw.Kind) || !Points(raw.ScriptPoints) || raw.Items.Count > SessionMapInventorySeed.MaxListLength) return null;
            // A container has no life and no substitute inventory.
            if (raw.Kind == SessionHolderKind.Container && (raw.Dead || raw.HasSubstituteInventory)) return null;
            var holder = raw with { ScriptPoints = Array.AsReadOnly(raw.ScriptPoints.ToArray()), Items = Array.AsReadOnly(raw.Items.ToArray()) };
            if (items.ContainsKey(holder.Entity) || !holders.TryAdd(holder.Entity, holder)) return null;
            foreach (var entity in holder.Items)
                if (entity is null || !items.TryGetValue(entity, out var listed) || listed.Cell is not null || !holderOf.TryAdd(entity, holder.Entity))
                    return null;
            holderOrder.Add(holder);
        }
        // Every item is either listed once or on the ground.
        if (items.Values.Any(item => item.Cell is null && !holderOf.ContainsKey(item.Entity))) return null;
        return new(new(Array.AsReadOnly(holderOrder.ToArray()), Array.AsReadOnly(itemOrder.ToArray())) { Window = source.Window }, items, holders, holderOf);
    }

    // ARC-WORLD-066: an ammunition item carries its type in the original's range (a type out of it indexes past the original's tables,
    // crash class: refused in both settings); a negative count is refused too (the original lets it grow the source of a use).
    private static bool Facts(SessionItemFacts? facts) => facts?.ScriptPoints is not null && Enum.IsDefined(facts.Kind.Type) &&
        Points(facts.ScriptPoints) && (facts.Quantity is null) == (facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo)) &&
        facts.Quantity is null or >= 0 && (facts.AmmoType is null) == (facts.Kind.Type != SessionItemType.Ammo) &&
        facts.AmmoType is null or >= 0 and < SessionAmmoRecord.AmmoTypes && (facts.KeyId is null || facts.Kind.Type == SessionItemType.Key) && facts.WeightFacts.IsValid &&
        // ARC-WORLD-063: a size in cells as the original's art read gives it (at least one cell a side, at most 2^27).
        facts.InventoryWidth is >= 1 and <= SessionItemFacts.MaxInventoryCells && facts.InventoryHeight is >= 1 and <= SessionItemFacts.MaxInventoryCells;

    private static bool Points(IReadOnlyList<int> points) =>
        points.All(point => point is >= 0 and <= SessionScriptPoint.Last) && points.Distinct().Count() == points.Count;

    /// <summary>Gold merges into the PC's gold and a key goes onto the PC's key ring when it has one; neither is modelled. Since
    /// ARC-WORLD-066 ammunition is admitted: it merges into a held stack of the same prototype (<see cref="SessionAmmoRecord"/>).</summary>
    internal static bool Admitted(SessionItemType type) => type is not (SessionItemType.Gold or SessionItemType.Key or SessionItemType.KeyRing);

    /// <summary>A starting kit or a save's kit holds no ammunition: a kit item carries no unit count (no pre-made hero starts with
    /// ammunition).</summary>
    internal static bool KitAdmitted(SessionItemType type) => Admitted(type) && type != SessionItemType.Ammo;
}
