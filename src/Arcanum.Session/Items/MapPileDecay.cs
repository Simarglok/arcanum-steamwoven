using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>
/// The decay of what the session put into a junk pile of the map's data (<see cref="SessionSeedHolder.JunkPile"/>, such as the pile of the Crash Site cave). The session holds such a pile as a
/// container, but the original's item transfer (0x461CA0 → 0x468110, 0x468090) asks only whether the new holder is described as 3023 (0x468010, ledger ID2, ID4), so an item given to it goes two
/// days on, as in a pile the session made, and an item that leaves it loses the event. What the map's data put into the pile has no event: no transfer brought it there. It holds no state of its own.
/// </summary>
internal sealed class MapPileDecay
{
    private readonly SessionCore _core;
    private readonly InventoryDomain _inventory;
    private readonly IDropPort _session;

    internal MapPileDecay(SessionCore core, InventoryDomain inventory, IDropPort session)
    {
        (_core, _inventory, _session) = (core, inventory, session);
        inventory.WatchContainers(entity => session.DecayAt(entity, core.Actor.Map, null));
    }

    /// <summary>An item came into a holder's list on the actor's map by a transfer: in a junk pile its two days start.</summary>
    internal void Entered(string holder, string entity)
    {
        var map = _core.Actor.Map;
        if (Pile(map, holder) is not null) _session.DecayAt(entity, map, _session.DropDeadline(entity));
    }

    /// <summary>
    /// The end of a give into a holder. <paramref name="item"/> is the whole item that was given, null for coins or units. A stack that was there already (<paramref name="grown"/>) keeps its event or,
    /// in Steamwoven, takes the later time if it has one (R5774-2); a new stack of coins or units, in the pile or beside a full one, has none in Original
    /// (<see cref="ItemRuleProfile.StackGivenToPileStays"/>). Returns the result as it came.
    /// </summary>
    internal InventoryMutationResult Given(string holder, InventoryMutationResult result, string? item = null, bool grown = false)
    {
        if (result.Disposition != GameSessionDisposition.Changed || result.DeclinedBy is not null || result.Item is not { } entity) return result;
        var rules = _core.Rules.Items;
        if (grown || item is not null && item != entity ? rules.MergedStackKeepsOldDecay || _session.DecayDeadline(entity) is null : item is null && rules.StackGivenToPileStays) return result;
        // A script of the move may have taken it elsewhere.
        if (_inventory.Lists.HolderOf(entity) == holder || grown || item is null && _inventory.PlacedItem(entity) is not null) Entered(holder, entity);
        return result;
    }

    /// <summary>
    /// Whether an item of a container's list lies in a junk pile of <paramref name="map"/>, for its decay event. Null when that is not known yet: the map's inventory is not attached, or it covers a
    /// window of the map without the container. False for an item no container holds.
    /// </summary>
    internal bool? Lies(SessionMapId map, string entity)
    {
        if (!Holds(entity)) return false;
        if (!_inventory.Seeds.TryGetValue(map, out var seed)) return null;
        return seed.Holders.TryGetValue(_inventory.Lists.HolderOf(entity)!, out var holder) ? holder.JunkPile : seed.Source.Window ? null : false;
    }

    /// <summary>
    /// The junk pile of <paramref name="map"/> an item was given to, for the dissolve check when the item is destroyed in it (ledger JP5); null for an item that lies in none, or when the
    /// pile's cell is not known.
    /// </summary>
    internal StandingPile? PileOf(SessionMapId map, string entity) =>
        _inventory.Lists.HolderOf(entity) is { } holder && Pile(map, holder) is { Holder.PileCell: { } cell } pile
            ? new(new(map, holder, new() { Kind = Arcanum.Simulation.Combat.DamageableObjectKind.Container, JunkPile = true, Cell = cell }), pile.Seed, pile.Holder) : null;

    /// <summary>A junk pile of the map's data with the seed that lists it.</summary>
    internal sealed record StandingPile(SessionObjectTarget Target, InventoryDomain.Seed Seed, SessionSeedHolder Holder);

    /// <summary>Whether the item is in the list the session keeps of a container.</summary>
    internal bool Holds(string entity) => _inventory.Lists.HolderOf(entity) is { } holder && _inventory.Lists.IsContainer(holder);

    private (InventoryDomain.Seed Seed, SessionSeedHolder Holder)? Pile(SessionMapId map, string holder) =>
        _inventory.Seeds.TryGetValue(map, out var seed) && seed.Holders.TryGetValue(holder, out var row) && row.JunkPile ? (seed, row) : null;
}
