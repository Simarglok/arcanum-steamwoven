using Arcanum.Simulation;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>What the placement of a dropped item asks the rest of the session.</summary>
internal interface IDropPort
{
    /// <summary>The items lying loose on a cell, in ground order.</summary>
    IReadOnlyList<string> LooseAt(SessionMapId map, CellCoord cell);

    /// <summary>An item's size in inventory cells.</summary>
    (int Width, int Height) GridSize(string entity);

    /// <summary>Whether the item's attached map row shows the script point.</summary>
    bool HasScript(string entity, int point);

    /// <summary>Whether the session's records have room for this many merges (the mark of each destroyed stack and the count of each grown one) and for what the caller of a drop still has to write.</summary>
    bool CanMerge(int stacks);

    /// <summary>A new junk pile with these items; null, and nothing written, beyond the project's bounds.</summary>
    SessionJunkPile? CreatePile(SessionMapId map, CellCoord cell, IReadOnlyList<SessionJunkPileItem> items);

    /// <summary>The item is destroyed and its decay event goes.</summary>
    void Destroy(string entity);

    /// <summary>When an item dropped now decays: two days on; null for one that never does.</summary>
    long? DropDeadline(string entity);

    /// <summary>When the item decays; null when it does not.</summary>
    long? DecayDeadline(string entity);

    /// <summary>The item decays at this time from now on; null: it does not.</summary>
    void DecayAt(string entity, SessionMapId map, long? deadlineMs);
}

/// <summary>Where an item that was dropped comes to lie: in a junk pile, in a stack of its kind there, or loose. It holds no state of its own.</summary>
internal sealed class DropPlacement(SessionCore core, InventoryDomain inventory, IDropPort session)
{
    private readonly SessionCore _core = core;
    private readonly InventoryDomain _inventory = inventory;
    private readonly IDropPort _session = session;

    /// <summary>
    /// ARC-WORLD-063: the drop's placement (0x466E50 → 0x466EF0, ledger JP1–JP3): an item the session laid on the ground at
    /// <paramref name="cell"/> of <paramref name="map"/> joins the first of the cell's junk piles with room for it, or, when loose items
    /// lie there, a new pile is made from them (each that fits, in ground order; a loose item whose get or insert-item script the
    /// session would have to run stays on the ground) and the item joins it when it fits; else it stays loose. Gold and ammunition join the
    /// stack of their prototype in the pile and are destroyed (R5774-1), so <paramref name="entity"/> may be gone after the call. The drop's caller then
    /// schedules its decay. <paramref name="notYetDropped"/> are items the caller lays on the ground after this one (a spill drops
    /// its items one by one). The session runs no script here: an item with an insert-item script stays loose and makes no pile
    /// (Not ready). Beyond <see cref="SessionJunkPile.MaxPiles"/> or <see cref="SessionJunkPile.MaxItems"/> nothing is piled (project bound).
    /// </summary>
    [OriginalFunction(0x466E50, OriginalFunctionScope.Partial)]
    internal void Settle(string entity, SessionMapId map, CellCoord cell, IReadOnlySet<string>? notYetDropped)
    {
        if (_inventory.Objects.PileOf(entity) is not null || _session.HasScript(entity, SessionScriptPoint.InsertItem)) return;
        var (width, height) = _session.GridSize(entity);
        var piles = _inventory.Objects.Piles.Where(pile => pile.Map == map && pile.Cell == cell).ToArray();
        var loose = _session.LooseAt(map, cell).Where(item => item != entity && notYetDropped?.Contains(item) != true).ToArray();
        // At the bound of the session's records every stack stays an item of its own: no coin is lost.
        var merges = _session.CanMerge(loose.Length + 1);
        var placement = JunkPileRules.Place(
            piles.Select(pile => (IReadOnlyList<bool>)InventoryGridRules.Occupied(pile.Items.Select(item => item.Grid), InventoryGridRules.ContainerRows)).ToArray(),
            loose.Select(item => Loose(item, merges)).ToArray(), width, height);
        if (placement.Kind == JunkPilePlacementKind.Loose) return;
        var pile = placement.Kind == JunkPilePlacementKind.JoinPile ? piles[placement.Pile] : Gather(map, cell, loose, placement);
        if (pile is not null && placement.Slot >= 0) Enter(pile, new(entity, placement.Slot, width, height), merges);
    }

    /// <summary>Where the hero's item goes: the hero's own cell, or the cell of the pile it is given to; false when that is no pile of the hero's map.</summary>
    internal bool CellFor(string? into, out CellCoord cell)
    {
        var pile = into is null ? null : _inventory.Objects.Pile(into);
        cell = pile?.Cell ?? _core.Actor.Cell;
        return into is null || pile is not null && pile.Map == _core.Actor.Map;
    }

    /// <summary>The hero's item, laid on the cell, is dropped there and decays two days on, or enters the pile it is given to in the loot window. A pile that is gone by then (a script of the move destroyed it) leaves an ordinary drop.</summary>
    internal void Lay(string entity, SessionMapId map, CellCoord cell, string? into)
    {
        if (into is not null && _inventory.Objects.Pile(into) is { } pile) { Give(entity, pile); return; }
        Settle(entity, map, cell, null);
        _session.DecayAt(entity, map, _session.DropDeadline(entity));
    }

    /// <summary>Whether the pile has a free place for an item the hero gives it (R5773-3: a container asks no weight).</summary>
    internal bool HasRoom(string entity, string into) =>
        _inventory.Objects.PileItems < SessionJunkPile.MaxItems && _inventory.Objects.Pile(into) is { } pile && FreeSlot(pile, _session.GridSize(entity)) >= 0;

    /// <summary><see cref="HasRoom"/> for any item, gold and ammunition too: those join the pile's stack of their prototype, which needs no place.</summary>
    internal bool HasRoomFor(SessionInventoryItem item, string into) => HasRoom(item.Entity, into) ||
        item.Facts.Kind is { Type: SessionItemType.Gold or SessionItemType.Ammo } kind && _inventory.Objects.Pile(into)?.Items.Any(held => _inventory.StackOf(held.Entity)?.Prototype == kind.Prototype) == true;

    /// <summary>
    /// The hero's item, already laid on the pile's cell, enters this pile, which the loot window shows (R5773-2, R5773-3): coins and ammunition join the first stack of their
    /// prototype, which needs no place; anything else takes the first free place, or lies loose beside the pile without one. An item then decays two days on, as anything else in a junk pile;
    /// a new stack has no decay event in Original (<see cref="ItemRuleProfile.StackGivenToPileStays"/>).
    /// </summary>
    private void Give(string entity, SessionJunkPile pile)
    {
        var stack = _inventory.StackOf(entity) is not null;
        var (width, height) = _session.GridSize(entity);
        Enter(pile, new(entity, FreeSlot(pile, (width, height)), width, height), _session.CanMerge(1));
        if (!stack || !_core.Rules.Items.StackGivenToPileStays) _session.DecayAt(entity, pile.Map, _session.DropDeadline(entity));
    }

    /// <summary>Whether what the hero gave to the pile lies on the ground instead: the pile was full or gone. A stack that joined another is no more.</summary>
    internal bool LiesBeside(string entity, string? into) => into is not null && _inventory.PlacedItem(entity) is not null && _inventory.Objects.PileOf(entity)?.Entity != into;

    private static int FreeSlot(SessionJunkPile pile, (int Width, int Height) size) =>
        InventoryGridRules.FindSlot(InventoryGridRules.Occupied(pile.Items.Select(item => item.Grid), InventoryGridRules.ContainerRows), size.Width, size.Height);

    private JunkPileLooseItem Loose(string item, bool merges)
    {
        var (width, height) = _session.GridSize(item);
        return new(width, height, !_session.HasScript(item, SessionScriptPoint.Get) && !_session.HasScript(item, SessionScriptPoint.InsertItem), merges ? _inventory.StackOf(item) : null);
    }

    // The new pile with what it takes of the loose items (the original leaves a new pile that took nothing standing; so does the session). The swept items keep their decay
    // events: in a junk pile an item still decays, so the pickup's cancel leaves them (ID4).
    private SessionJunkPile? Gather(SessionMapId map, CellCoord cell, string[] loose, JunkPilePlacement placement)
    {
        var items = new List<SessionJunkPileItem>();
        for (var i = 0; i < loose.Length; i++)
            if (placement.Swept[i] >= 0) { var (width, height) = _session.GridSize(loose[i]); items.Add(new(loose[i], placement.Swept[i], width, height)); }
        if (_session.CreatePile(map, cell, items) is not { } pile) return null;
        for (var i = 0; i < loose.Length; i++)
            if (placement.Joins[i] >= 0) Merge(loose[placement.Joins[i]], loose[i], map, _session.DecayDeadline(loose[i]));
        return pile;
    }

    // The insertion of the dropped item (0x466640): into the first stack of its prototype, else as the last item at its slot; without a slot (-1) it stays loose.
    private void Enter(SessionJunkPile pile, SessionJunkPileItem item, bool merges)
    {
        if (merges && _inventory.StackOf(item.Entity) is { } stack &&
            StackMergeRules.Target(pile.Items.Select(held => _inventory.StackOf(held.Entity)).ToArray(), stack) is >= 0 and var target)
            Merge(pile.Items[target].Entity, item.Entity, pile.Map, _session.DropDeadline(item.Entity));
        else if (item.Slot >= 0 && _inventory.Objects.PileItems < SessionJunkPile.MaxItems) _inventory.JoinPile(pile, item);
    }

    // One stack goes into another: the grown one keeps its decay event (R5774-2), or in Steamwoven takes the later of the two times. `decaysAt` is when the added stack would go; null: never.
    private void Merge(string into, string from, SessionMapId map, long? decaysAt)
    {
        _inventory.MergeStack(into, from);
        _session.Destroy(from);
        if (_core.Rules.Items.MergedStackKeepsOldDecay || _session.DecayDeadline(into) is not { } deadline) return;
        if (decaysAt is not { } later || later > deadline) _session.DecayAt(into, map, decaysAt);
    }
}
