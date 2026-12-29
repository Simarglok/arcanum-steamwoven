using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>What the reading of a holder's list asks the rest of the session: which of its items lie loose on the ground.</summary>
internal interface IHolderStocksPort
{
    /// <summary>The cell where a spilled container's items lie; null when it did not spill.</summary>
    CellCoord? SpillCell(SessionMapId map, InventoryDomain.Seed seed, string holder);
    /// <summary>The cell where an item of a holder's list lies after it was dropped; null when it was not.</summary>
    CellCoord? DroppedCell(SessionMapId map, InventoryDomain.Seed seed, string item);
    /// <summary>Whether the item left its holder's list for the ground and nobody took it up since.</summary>
    bool Dropped(string item);
}

/// <summary>
/// What an NPC or a container holds as the session's lists show it now: whether it is known, its items, gold piles and ammunition stacks. It changes nothing.
/// </summary>
internal sealed class HolderStocks(SessionCore core, InventoryDomain inventory, PartyDomain party, StaleGoldHandles staleGold, IHolderStocksPort session)
{
    private readonly SessionCore _core = core;
    private readonly InventoryDomain _inventory = inventory;
    private readonly PartyDomain _party = party;
    private readonly StaleGoldHandles _staleGold = staleGold;
    private readonly IHolderStocksPort _session = session;

    /// <summary>An NPC holder of an attached seed, a party record, or an NPC holding added items (ARC-WORLD-090: not a container).</summary>
    internal bool KnownNpc(string npc) => _inventory.Lists.HasList(npc) && !_inventory.Lists.IsContainer(npc) || _party.Records.ContainsKey(npc) ||
        _inventory.Seeds.Values.Any(seed => seed.Holders.TryGetValue(npc, out var holder) && holder.Kind == SessionHolderKind.Npc);

    /// <summary>A container of an attached seed (not spilled: a spilled container's items lie on the ground).</summary>
    internal bool KnownContainer(string container) => _inventory.Seeds.Any(pair => pair.Value.Holders.TryGetValue(container, out var holder) &&
        holder.Kind == SessionHolderKind.Container && _session.SpillCell(pair.Key, pair.Value, container) is null);

    // ARC-WORLD-090: a container of the actor's map seed that is not spilled, the shown side of a barter window.
    internal bool ShownContainer(string container) => _inventory.Seeds.TryGetValue(_core.Actor.Map, out var seed) &&
        seed.Holders.TryGetValue(container, out var row) && row.Kind == SessionHolderKind.Container && _session.SpillCell(_core.Actor.Map, seed, container) is null;

    /// <summary>
    /// ARC-DEV-194: the current list of an NPC or container holder (the list its inventory window shows: the seed items still in it, then the made or sold-in items), found on the
    /// actor's map first, else on the other attached maps in runtime-map order (a companion carried here lists on its home map). Null when no attached seed lists the holder.
    /// Throws for an invalid entity id.
    /// </summary>
    internal IReadOnlyList<SessionInventoryItem>? QueryHolderItems(string holder)
    {
        _core.ThrowIfDisposed();
        if (!SessionValidation.Entity(holder)) throw new ArgumentException("Invalid entity id.", nameof(holder));
        foreach (var (map, seed) in _inventory.Seeds.OrderBy(pair => pair.Key == _core.Actor.Map ? 0 : 1).ThenBy(pair => pair.Key.RuntimeMap))
            if (seed.Holders.TryGetValue(holder, out var row))
                return Array.AsReadOnly(_inventory.Current(seed, row, entry => _session.DroppedCell(map, seed, entry)).ToArray());
        return null;
    }

    /// <summary>The NPC's seed items still in its list, in every attached seed that lists it as an NPC (ARC-WORLD-090: or the
    /// container's, as a container).</summary>
    internal int SeedItemCount(string npc, SessionHolderKind kind = SessionHolderKind.Npc) => _inventory.Seeds.Values
        .Sum(seed => seed.Holders.TryGetValue(npc, out var holder) && holder.Kind == kind
            ? holder.Items.Count(entity => !_inventory.Taken.Contains(entity) && !_session.Dropped(entity)) : 0);

    /// <summary>The seed item of an attached seed that lists <paramref name="item"/> in the NPC's list and still holds it, or null.</summary>
    internal SessionSeedItem? SeedListing(string npc, string item)
    {
        if (_inventory.Taken.Contains(item) || _session.Dropped(item)) return null;
        foreach (var seed in _inventory.Seeds.Values)
            if (seed.Holders.TryGetValue(npc, out var holder) && holder.Kind == SessionHolderKind.Npc &&
                seed.HolderOf.TryGetValue(item, out var of) && of == npc) return seed.Items[item];
        return null;
    }

    // The NPC's first gold pile in its list order: its seed piles still in its list (in every attached seed that lists it), then the
    // piles the session added to it; with the tracked or seed coins and a seed pile's facts.
    internal (string Entity, int Quantity, SessionItemFacts? Facts)? NpcPile(string npc, SessionHolderKind kind = SessionHolderKind.Npc) =>
        HolderPiles(npc, kind).Select(found => ((string Entity, int Quantity, SessionItemFacts? Facts)?)found).FirstOrDefault();

    // The holder's gold piles in its list order (ARC-WORLD-101: a container's too, when it did not spill, with the piles a barter or a
    // regeneration added to it).
    internal IEnumerable<(string Entity, int Quantity, SessionItemFacts? Facts)> HolderPiles(string holder, SessionHolderKind kind, bool ownList = false)
    {
        // ARC-DEV-4901 (ledger GH1..GH4, Original): the critter's gold is the stack its handle names, whoever lists it; its own list is not looked at.
        if (!ownList && kind == SessionHolderKind.Npc && _staleGold.Pile(holder) is { } named) { yield return named.Pile; yield break; }
        if (!ownList && kind == SessionHolderKind.Npc && _staleGold.Active(holder, out _)) yield break;
        foreach (var (map, seed) in _inventory.Seeds)
            if (seed.Holders.TryGetValue(holder, out var row) && row.Kind == kind && (kind == SessionHolderKind.Npc || _session.SpillCell(map, seed, holder) is null))
                foreach (var entity in row.Items)
                    if (!_inventory.Taken.Contains(entity) && !_session.Dropped(entity) && seed.Items[entity].Facts is { Kind.Type: SessionItemType.Gold } facts)
                        yield return (entity, _inventory.Piles.TryGetValue(entity, out var tracked) ? tracked : facts.Quantity ?? 0, facts);
        if (kind == SessionHolderKind.Npc || _inventory.Lists.IsContainer(holder))
            foreach (var item in _inventory.AddedTo(holder))
                if (item.Kind.Type == SessionItemType.Gold) yield return (item.Entity, _inventory.Piles[item.Entity], null);
    }

    /// <summary>An NPC's current ammunition stacks in its list order: its seed items still in its list (in every attached seed
    /// that lists it), then the items the session added to it, each with its tracked or seed units.</summary>
    internal IEnumerable<(SessionAmmoRecord Stack, int Prototype)> NpcStacks(string npc)
    {
        foreach (var seed in _inventory.Seeds.Values)
            if (seed.Holders.TryGetValue(npc, out var holder) && holder.Kind == SessionHolderKind.Npc)
                foreach (var entity in holder.Items)
                    if (!_inventory.Taken.Contains(entity) && !_session.Dropped(entity) && seed.Items[entity].Facts is { AmmoType: { } type, Quantity: { } units } facts)
                        yield return (_inventory.Ammo.TryGetValue(entity, out var tracked) ? tracked : new(entity, type, units), facts.Kind.Prototype);
        foreach (var item in _inventory.AddedTo(npc))
            if (item.Kind.Type == SessionItemType.Ammo) yield return (_inventory.Ammo[item.Entity], item.Kind.Prototype);
    }

    internal SessionAmmoRecord? NpcStackOfType(string npc, int ammoType) =>
        NpcStacks(npc).Select(pair => pair.Stack).Cast<SessionAmmoRecord?>().FirstOrDefault(stack => stack!.Value.AmmoType == ammoType);

    /// <summary>
    /// ARC-TECHNOLOGY-009: a container's first stack of an ammunition type in its list order (its seed items still in it, with their
    /// tracked or seed units, then since ARC-WORLD-090 the stacks a barter window sold into it), or null. The original's lookup by type (0x465870, its container branch; marked on
    /// <see cref="GameSessionOwner.HeroStackOfType"/>) passes the raw prototype number where a handle is compared and never finds one (ledger AM6); under
    /// <see cref="Arcanum.Simulation.Items.ItemRuleProfile.ContainerStackLookupFails"/> this answers null as there (AMA5).
    /// </summary>
    internal SessionAmmoRecord? ContainerStackOfType(string container, int ammoType) => _core.Rules.Items.ContainerStackLookupFails ? null
        : ContainerStacks(container).Select(pair => pair.Stack).Cast<SessionAmmoRecord?>().FirstOrDefault(stack => stack!.Value.AmmoType == ammoType);

    // The stack of a container that units moved into it join: the original makes a new object and its insertion merges it by prototype (0x462930, 0x466640), so the failing lookup by type (AMA5) plays no part.
    internal SessionAmmoRecord? ContainerStackOf(string container, int prototype) =>
        ContainerStacks(container).Where(pair => pair.Prototype == prototype).Select(pair => pair.Stack).Cast<SessionAmmoRecord?>().FirstOrDefault();

    /// <summary>A container's current ammunition stacks in its list order (not spilled): its seed items still in it, then (ARC-WORLD-090)
    /// the stacks a barter window sold into it, each with its tracked or seed units. Found by entity, not through the type lookup.</summary>
    internal IEnumerable<(SessionAmmoRecord Stack, int Prototype)> ContainerStacks(string container)
    {
        foreach (var (map, seed) in _inventory.Seeds)
            if (seed.Holders.TryGetValue(container, out var holder) && holder.Kind == SessionHolderKind.Container && _session.SpillCell(map, seed, container) is null)
            {
                foreach (var entity in holder.Items)
                    if (!_inventory.Taken.Contains(entity) && !_session.Dropped(entity) && seed.Items[entity].Facts is { AmmoType: { } type, Quantity: { } units } facts)
                        yield return (_inventory.Ammo.TryGetValue(entity, out var tracked) ? tracked : new(entity, type, units), facts.Kind.Prototype);
                if (_inventory.Lists.IsContainer(container))
                    foreach (var item in _inventory.AddedTo(container))
                        if (item.Kind.Type == SessionItemType.Ammo) yield return (_inventory.Ammo[item.Entity], item.Kind.Prototype);
                yield break;
            }
    }
}
