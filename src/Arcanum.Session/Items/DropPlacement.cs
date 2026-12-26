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

    // The insertion of the dropped item (0x466640): into the first stack of its prototype, else as the last item at its slot.
    private void Enter(SessionJunkPile pile, SessionJunkPileItem item, bool merges)
    {
        if (merges && _inventory.StackOf(item.Entity) is { } stack &&
            StackMergeRules.Target(pile.Items.Select(held => _inventory.StackOf(held.Entity)).ToArray(), stack) is >= 0 and var target)
            Merge(pile.Items[target].Entity, item.Entity, pile.Map, _session.DropDeadline(item.Entity));
        else if (_inventory.Objects.PileItems < SessionJunkPile.MaxItems) _inventory.JoinPile(pile, item);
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
