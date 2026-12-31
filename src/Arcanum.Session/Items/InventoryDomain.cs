using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// The items of one session: the attached map seeds, the hero's gold and lists, what was added to NPCs and containers, and what is recorded about single items. One class in parts by topic:
/// <c>InventoryDomain.Stacks.cs</c> (gold, coin piles, ammunition), <c>InventoryDomain.Grid.cs</c> (the hero's grid), <c>InventoryDomain.Weights.cs</c>, <c>InventoryDomain.NpcWear.cs</c> (what NPCs wear),
/// <c>InventoryDomain.Holders.cs</c> (places in the lists of NPCs and containers, containers filled once), <c>InventoryDomain.ItemRecords.cs</c> (identified marks, item fields, item scripts),
/// <c>InventoryDomain.Seeds.cs</c> (the lists each map begins with), <c>InventoryDomain.Moves.cs</c> (items that change hands, are made or destroyed), <c>InventoryDomain.Objects.cs</c> (junk piles, pools of blood,
/// created objects and their numbers), <c>InventoryDomain.Restore.cs</c> (the state of a save), and here the lists themselves and what a map shows of them.
/// All of it is changed only by the methods of this class: the session asks for a change and reads the rest. None of them takes a revision, runs a script or refuses for a full budget: the session's
/// call that asks does, at its place in the move.
/// </summary>
internal sealed partial class InventoryDomain
{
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

    /// <summary>ARC-WORLD-094: the highest made number a regeneration discarded (<see cref="SessionInventoryState.LastDiscardedMade"/>).</summary>
    internal int LastDiscardedMade { get; private set; }

    /// <summary>ARC-DEV-091 (MIG6d-3): the junk piles and pools of blood, as directory records found by entity (<see cref="ObjectRecords"/>);
    /// the only owner of those records and of their number marks.</summary>
    internal ObjectRecords Objects { get; } = new();

    /// <summary>The made items added to NPCs and containers (the bound of <see cref="GameSessionLimits.MaxNpcItems"/>).</summary>
    internal int NpcHeld => Lists.Count;

    /// <summary>The NPC (or container) that holds the added made item, or null.</summary>
    internal string? NpcOf(string entity) => Lists.HolderOf(entity);

    /// <summary>The made items added to an NPC, in order (empty when none).</summary>
    internal IReadOnlyList<SessionMadeItem> AddedTo(string npc) => Lists.Of(npc);

    internal void AddToNpc(string npc, SessionMadeItem item) { NpcListChanging?.Invoke(npc); ForgetSlot(item.Entity); Lists.Add(npc, item, container: false); }

    /// <summary>ARC-COMBAT-5707: told the NPC whose added list gains or loses an item, before it does (the session's encumbrance recalculation, 0x466640 and 0x467860). A map item's entry or exit is <see cref="TakenItems.Changing"/>'s.</summary>
    internal Action<string>? NpcListChanging { get; private set; }

    /// <summary>ARC-WORLD-090: an item at the end of a container's added list.</summary>
    internal void AddToContainer(string container, SessionMadeItem item) { ForgetSlot(item.Entity); Lists.Add(container, item, container: true); }

    /// <summary>Removes an added made item from whichever NPC holds it; an emptied list is dropped.</summary>
    internal bool RemoveFromNpc(string entity)
    {
        if (Lists.HolderOf(entity) is { } holder) { if (Lists.IsContainer(holder)) _leavesContainer?.Invoke(entity); else NpcListChanging?.Invoke(holder); }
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

    /// <summary>Whether the session placed the item on the ground (a kit or made item, one taken from a map and dropped) and it is in no junk pile: no seed lists it as lying.</summary>
    internal bool LiesPlaced(string entity) => PlacedItem(entity) is not null && Objects.PileOf(entity) is null;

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
        CaptureScriptSlots(), Weights.Select(pair => new SessionItemWeightRecord(pair.Key, pair.Value)).ToArray(), _identified.ToArray(),
        LastDiscardedMade, Grid.Values.OrderBy(item => item.Slot).ToArray(),
        CaptureGenerated(), CaptureNpcWear())
        {
            ItemFields = _itemFields.Select(pair => new SessionItemFieldRecord(pair.Key, pair.Value)).ToArray(),
            LastDrops = Hero.LastDrops.Select(pair => new SessionItemDrop(pair.Key, pair.Value)).ToArray(),
            NpcBodyArt = _npcBodyArt.ToArray(),
            NpcWornLight = _npcWornLight.ToArray(),
            KeyRings = CaptureKeyRings(),
            HolderSlots = CaptureHolderSlots(),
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
        var slots = SlotsOf(holder.Entity);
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

    /// <summary>Gold merges into the PC's gold. Since ARC-WORLD-066 ammunition is admitted: it merges into a held stack of the same prototype
    /// (<see cref="SessionAmmoRecord"/>); keys and key rings are items like any other, which fold when a critter gets them (<c>GameSessionOwner.FoldKeys</c>).</summary>
    internal static bool Admitted(SessionItemType type) => type is not SessionItemType.Gold;

    /// <summary>What a starting kit holds: no key and no key ring either (no pre-made hero starts with one, ledger KY5).</summary>
    internal static bool StartAdmitted(SessionItemType type) => KitAdmitted(type) && type is not (SessionItemType.Key or SessionItemType.KeyRing);

    /// <summary>What the session makes from a prototype alone: no key, whose number only a placed one has (no installed script, inventory source or schematic makes a key).</summary>
    internal static bool MadeAdmitted(SessionItemType type) => Admitted(type) && type != SessionItemType.Key;

    /// <summary>A starting kit or a save's kit holds no ammunition: a kit item carries no unit count (no pre-made hero starts with
    /// ammunition).</summary>
    internal static bool KitAdmitted(SessionItemType type) => Admitted(type) && type != SessionItemType.Ammo;
}
