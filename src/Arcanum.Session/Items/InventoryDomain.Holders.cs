using Arcanum.Simulation.Items;

namespace Arcanum.Session;

// What the session keeps about the NPCs and containers that hold items: where the items lie in their lists, and which containers were filled once.
internal sealed partial class InventoryDomain
{
    // The slots of the items by holder and item: the ones the arrangement at the open of a loot, steal or See Contents window gave them, and the place an insert found. The worn and quick-slot items stay out of it.
    // The original writes them into the items' inventory locations (0x4670A0), which are saved; here the holder's list answers with them in place of the map data's, and they are saved with the inventory section, so a
    // restored session draws the same slots. An item's slot is dropped when it enters a list again (ForgetSlot). A junk pile the session made keeps its slots in its own record instead. (ARC-RES-1410, ledger XR16 (g), IW39; ARC-RES-1441.)
    private readonly SortedDictionary<string, SortedDictionary<string, int>> _holderSlots = new(StringComparer.Ordinal);
    private readonly HashSet<SessionGeneratedContainer> _generated = [];

    // Counts the changes of what a list shows of an item beside its place in it: the slot it lies in, what an NPC wears, the units of a stack, the coins of a pile, a key's number and the numbers on a ring.
    private long _listedFactWrites;

    /// <summary>
    /// Moves after every change of the attached seeds and of what the session records about the lists of the NPCs and containers: which items are taken from a map's list or added to a holder's, the origin of an
    /// item the hero gave away (its complexity), worn items, slots, units, coins and keys. While two values are equal, <see cref="HolderView"/> answers as before, but for what it asks its caller (who is dead, which
    /// container spilled, which item was dropped). A new store that <see cref="HolderView"/> reads counts its writes here.
    /// </summary>
    internal long HolderWrites => SeedGeneration + Taken.Writes + Lists.Writes + Hero.GivenWrites + _listedFactWrites;

    /// <summary>The slots of a holder's items by item entity, or null when it has none.</summary>
    internal IReadOnlyDictionary<string, int>? SlotsOf(string holder) => _holderSlots.GetValueOrDefault(holder);

    /// <summary>Whether a save has room for the slots of this holder's items: it has some, or one more holder fits.</summary>
    internal bool CanLayIn(string holder) => _holderSlots.ContainsKey(holder) || _holderSlots.Count < SessionInventoryState.MaxHolderSlots;

    /// <summary>The holder's list was laid out anew: its items lie in these slots and in no earlier ones. The caller asked <see cref="CanLayIn"/>.</summary>
    internal void ArrangeHolder(string holder, IReadOnlyList<InventoryArrangePlacement> placements)
    {
        var slots = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var placement in placements) slots.Add(placement.Key, placement.Slot);
        _holderSlots[holder] = slots;
        _listedFactWrites++;
    }

    /// <summary>An item that entered the holder's list lies in this slot. The caller asked <see cref="CanLayIn"/>.</summary>
    internal void LayInHolder(string holder, string item, int slot)
    {
        if (!_holderSlots.TryGetValue(holder, out var slots)) _holderSlots[holder] = slots = new(StringComparer.Ordinal);
        slots[item] = slot;
        _listedFactWrites++;
    }

    /// <summary>An item that enters a list takes no slot the arrangement of an earlier list gave it (ARC-RES-1410).</summary>
    internal void ForgetSlot(string entity)
    {
        List<string>? emptied = null;
        foreach (var (holder, slots) in _holderSlots)
        {
            if (!slots.Remove(entity)) continue;
            _listedFactWrites++;
            if (slots.Count == 0) (emptied ??= []).Add(holder);
        }
        foreach (var holder in emptied ?? []) _holderSlots.Remove(holder);
    }

    /// <summary>A holder the session made is gone, with what it wore and the slots of its items.</summary>
    internal void ForgetHolder(string entity)
    {
        if (_npcWorn.Remove(entity) | _holderSlots.Remove(entity)) _listedFactWrites++;
        _npcBodyArt.Remove(entity);
        _npcWornLight.Remove(entity);
    }

    /// <summary>The containers that got the goods they get once (<see cref="SessionInventoryState.Generated"/>).</summary>
    internal IReadOnlySet<SessionGeneratedContainer> Generated => _generated;

    /// <summary>The container got its goods; it gets none again.</summary>
    internal void FillOnce(SessionMapId map, string container) => _generated.Add(new(map, container));

    private SessionHolderSlots[] CaptureHolderSlots() => _holderSlots.Where(pair => pair.Value.Count > 0)
        .Select(pair => new SessionHolderSlots(pair.Key, Array.AsReadOnly(pair.Value.Select(slot => new SessionHolderSlot(slot.Key, slot.Value)).ToArray()))).ToArray();

    private SessionGeneratedContainer[] CaptureGenerated() => _generated.OrderBy(row => row.Map.RuntimeMap).ThenBy(row => row.Entity, StringComparer.Ordinal).ToArray();

    // ---- restore ----

    private GameSessionFailure RestoreHolderSlots(IReadOnlyList<SessionHolderSlots> saved, IReadOnlySet<string> destroyed)
    {
        // ARC-RES-1441 (schema 95): the arranged slots of seed holders by holder entity in ordinal order, within the bound, none empty: a holder (a container or an NPC of a map),
        // its items in strictly ascending ordinal order, none deleted, each in a cell of the largest grid.
        if (saved.Count > SessionInventoryState.MaxHolderSlots) return GameSessionFailure.BudgetExceeded;
        string? lastArranged = null;
        foreach (var row in saved)
        {
            if (row?.Slots is null || row.Slots.Count == 0 || row.Slots.Count > InventoryGridRules.Columns * InventoryGridRules.ContainerRows || !SessionEventKinds.RestockHolder(row.Holder) ||
                lastArranged is not null && string.CompareOrdinal(lastArranged, row.Holder) >= 0) return GameSessionFailure.InvalidSnapshot;
            lastArranged = row.Holder;
            var slots = new SortedDictionary<string, int>(StringComparer.Ordinal);
            string? lastItem = null;
            foreach (var slot in row.Slots)
            {
                if (!SessionValidation.Entity(slot.Item) || slot.Slot is < 0 or >= InventoryGridRules.Columns * InventoryGridRules.ContainerRows || destroyed.Contains(slot.Item) ||
                    lastItem is not null && string.CompareOrdinal(lastItem, slot.Item) >= 0) return GameSessionFailure.InvalidSnapshot;
                lastItem = slot.Item;
                slots.Add(slot.Item, slot.Slot);
            }
            _holderSlots.Add(row.Holder, slots);
        }
        return GameSessionFailure.None;
    }

    private GameSessionFailure RestoreGenerated(IReadOnlyList<SessionGeneratedContainer> saved)
    {
        // ARC-WORLD-100: the generated-once containers by map and then entity in ordinal order, within the bound.
        if (saved.Count > SessionInventoryState.MaxGenerated) return GameSessionFailure.BudgetExceeded;
        SessionGeneratedContainer? lastGenerated = null;
        foreach (var row in saved)
        {
            if (row.Map.RuntimeMap < 1 || !SessionEventKinds.RestockHolder(row.Entity) || lastGenerated is { } before &&
                (before.Map.RuntimeMap > row.Map.RuntimeMap || before.Map == row.Map && string.CompareOrdinal(before.Entity, row.Entity) >= 0))
                return GameSessionFailure.InvalidSnapshot;
            lastGenerated = row;
            _generated.Add(row);
        }
        return GameSessionFailure.None;
    }
}
