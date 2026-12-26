using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

// What the session records about a single item beside its place and weight: the identified mark, the fields scripts wrote on it and the script slots their runs changed.
internal sealed partial class InventoryDomain
{
    private readonly SortedSet<string> _identified = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, SessionItemFieldWrites> _itemFields = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Entity, int Point), ScrSlot> _scriptSlots = [];

    /// <summary>The items the session marked identified (item flag 0x1).</summary>
    internal IReadOnlySet<string> Identified => _identified;

    /// <summary>The fields scripts wrote on items, by entity; a row never holds an empty change.</summary>
    internal IReadOnlyDictionary<string, SessionItemFieldWrites> ItemFields => _itemFields;

    /// <summary>The script slots runs changed, by item entity and attachment point.</summary>
    internal IReadOnlyDictionary<(string Entity, int Point), ScrSlot> ScriptSlots => _scriptSlots;

    /// <summary>The item is identified from now on.</summary>
    internal void Identify(string item) => _identified.Add(item);

    /// <summary>The items are identified from now on.</summary>
    internal void Identify(IReadOnlyList<string> items) => _identified.UnionWith(items);

    /// <summary>A script set the first line of the item's text (a schematic document's schematic number).</summary>
    internal void WriteStart(string item, int start) => _itemFields[item] = _itemFields.GetValueOrDefault(item) with { WrittenStart = start };

    /// <summary>A script turned the item's display in the inventory window over; two turns leave nothing.</summary>
    internal void FlipDisplay(string item)
    {
        var old = _itemFields.GetValueOrDefault(item);
        var now = old with { DisplayFlipped = !old.DisplayFlipped };
        if (now.IsEmpty) _itemFields.Remove(item); else _itemFields[item] = now;
    }

    /// <summary>The slots script runs left on items are kept. The caller checked that they fit <see cref="SessionItemScripts.MaxStoredSlots"/>.</summary>
    internal void KeepScriptSlots(IReadOnlyDictionary<(string Entity, int Point), ScrSlot> left)
    {
        foreach (var (key, slot) in left) _scriptSlots[key] = slot;
    }

    /// <summary>The item keeps no script slot of its own.</summary>
    internal void ForgetScriptSlots(string item)
    {
        foreach (var key in _scriptSlots.Keys.Where(key => key.Entity == item).ToArray()) _scriptSlots.Remove(key);
    }

    /// <summary>A copy of an item carries its marks: identified, the written fields, the script slots. Each only while a save has room for one more of its kind.</summary>
    internal void CopyMarks(string from, string to)
    {
        if (_identified.Contains(from) && _identified.Count < SessionInventoryState.MaxIdentified) _identified.Add(to);
        if (_itemFields.TryGetValue(from, out var written) && _itemFields.Count < SessionInventoryState.MaxItemFields) _itemFields[to] = written;
        foreach (var (key, slot) in _scriptSlots.Where(pair => pair.Key.Entity == from).OrderBy(pair => pair.Key.Point).ToArray())
            if (_scriptSlots.Count < SessionItemScripts.MaxStoredSlots) _scriptSlots[(to, key.Point)] = slot;
    }

    /// <summary>The item is gone, with its identified mark, the fields scripts wrote on it and its slot in a holder's list (a save refuses them of a deleted item).
    /// Its script slots go later (<see cref="ForgetScriptsAndWeight"/>): its last script still reads them.</summary>
    internal void ForgetMarks(string item)
    {
        _identified.Remove(item);
        _itemFields.Remove(item);
        ForgetSlot(item);
    }

    internal SessionItemScriptSlot[] CaptureScriptSlots() => [.. _scriptSlots.OrderBy(pair => pair.Key.Entity, StringComparer.Ordinal).ThenBy(pair => pair.Key.Point)
        .Select(pair => new SessionItemScriptSlot(pair.Key.Entity, pair.Key.Point, pair.Value.Script, pair.Value.LocalFlags, pair.Value.Counters))];

    // ---- restore ----

    private GameSessionFailure RestoreIdentified(IReadOnlyList<string> saved, IReadOnlySet<string> destroyed)
    {
        // ARC-WORLD-090: the identified items by entity in ordinal order, within the bound, none deleted.
        if (saved.Count > SessionInventoryState.MaxIdentified) return GameSessionFailure.BudgetExceeded;
        string? lastIdentified = null;
        foreach (var entity in saved)
        {
            if (!SessionValidation.Entity(entity) || lastIdentified is not null && string.CompareOrdinal(lastIdentified, entity) >= 0 || destroyed.Contains(entity))
                return GameSessionFailure.InvalidSnapshot;
            lastIdentified = entity;
            _identified.Add(entity);
        }
        return GameSessionFailure.None;
    }

    private GameSessionFailure RestoreItemFields(IReadOnlyList<SessionItemFieldRecord> saved, IReadOnlySet<string> destroyed)
    {
        // ARC-SCRIPT-1279: the item fields by entity in ordinal order, within the bound, none empty, none of a deleted item.
        if (saved.Count > SessionInventoryState.MaxItemFields) return GameSessionFailure.BudgetExceeded;
        string? lastFielded = null;
        foreach (var row in saved)
        {
            if (row is null || !SessionValidation.Entity(row.Entity) || row.Writes.IsEmpty || lastFielded is not null && string.CompareOrdinal(lastFielded, row.Entity) >= 0 || destroyed.Contains(row.Entity))
                return GameSessionFailure.InvalidSnapshot;
            lastFielded = row.Entity;
            _itemFields.Add(row.Entity, row.Writes);
        }
        return GameSessionFailure.None;
    }

    private GameSessionFailure RestoreScriptSlots(IReadOnlyList<SessionItemScriptSlot> saved, IReadOnlySet<string> destroyed)
    {
        // ARC-SCRIPT-042: the kept item script slots by entity in ordinal order and then by point, within the bound; a slot of an object
        // point (not the dialog-override one) of an item that was not deleted, with a script number 0..99999.
        if (saved.Count > SessionItemScripts.MaxStoredSlots) return GameSessionFailure.BudgetExceeded;
        SessionItemScriptSlot? lastSlot = null;
        foreach (var slot in saved)
        {
            if (slot is null || !SessionValidation.Entity(slot.Entity) || slot.Point is < 0 or >= ScrPoint.Count || slot.Point == ScrPoint.DialogOverride ||
                slot.Script is < 0 or > Arcanum.Data.Scripts.ScrCatalogue.MaxScriptNumber || destroyed.Contains(slot.Entity) || lastSlot is not null &&
                (string.CompareOrdinal(lastSlot.Entity, slot.Entity) is var order && (order > 0 || order == 0 && lastSlot.Point >= slot.Point)))
                return GameSessionFailure.InvalidSnapshot;
            lastSlot = slot;
            _scriptSlots[(slot.Entity, slot.Point)] = new(slot.Script, slot.LocalFlags, slot.Counters);
        }
        return GameSessionFailure.None;
    }
}
