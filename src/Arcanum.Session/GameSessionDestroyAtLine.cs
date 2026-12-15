namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4442 (ledger IAT39; exe 0x43CCA0 → 0x466E00 → 0x467860 → 0x467CB0): the removal run of an item a script or a use destroys out of a holder's list, run at its lines (ARC-SCRIPT-4627: whatever map is shown). The original takes the item out of the list, runs the
/// remove-item script (28, the holder as the triggerer, the answer unused) and only then places and flags the item destroyed; a script never undoes the destroy. Contract: docs/research/ledger/scripts.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SCRIPT-4627: what the removal of <paramref name="entity"/> out of <paramref name="holder"/> (null: the hero) has to run at its lines, whatever map is shown: <c>Runs</c> when it has the remove-item script (28) or is worn by an NPC with a wield-off script
    /// (25), a carried row's points counted (ARC-SCRIPT-4017). <c>Failure</c> names why those scripts cannot run, so the caller refuses before any effect: the revisions are spent, the item's row is another map's that the host does not read, or a worn item's
    /// NPC has no wearer context or no room for its worn record (ARC-SCRIPT-4501, IAT41). None with nothing to run.
    /// </summary>
    private (bool Runs, GameSessionFailure Failure) RemovalAtLine(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost scripts)
    {
        var carried = WithCarriedRemovalPoints(entity, points, scripts);
        var worn = WornRemoval(entity, holder, carried);
        if (!carried.Contains(SessionScriptPoint.RemoveItem) && !worn) return default;
        if (_revision >= long.MaxValue - 4 - TransferMoveRevisions) return (true, GameSessionFailure.RevisionExhausted);
        if (ItemRowOfOtherMap(entity, scripts)) return (true, GameSessionFailure.ItemScriptUnsupported);
        if (!worn) return (true, GameSessionFailure.None);
        if (!WornRecordFits(holder!)) return (true, GameSessionFailure.BudgetExceeded);
        try { return (true, NpcWearerScripts?.Invoke(holder!) is null ? GameSessionFailure.ItemScriptUnsupported : GameSessionFailure.None); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { return (true, GameSessionFailure.ItemScriptUnsupported); }
    }

    // The refusal of a removal that has scripts to run and cannot (None: nothing to run, no host to ask, or it runs at its lines).
    private GameSessionFailure RemovalRefusal(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost? scripts) =>
        scripts is null ? GameSessionFailure.None : RemovalAtLine(entity, holder, points, scripts).Failure;

    // ARC-SCRIPT-4501 (IAT41): the removal takes an item an NPC wears off it first (its wield-off 25 follows with the wearer's context), as the worn drop and the worn destroy do.
    private bool WornRemoval(string entity, string? holder, IReadOnlyList<int> points) =>
        holder is not null && points.Contains(SessionScriptPoint.WieldOff) && KnownNpc(holder) && NpcItemWorn(holder, entity);

    // The NPC as the wearer of a worn item's removal runs (its stats and effect list), so a change no line applied is planned on its own list; null without a context.
    private NpcWearer? RemovalWearer(string npc, Func<string, SessionNpcWieldScripts?>? contexts)
    {
        SessionNpcWieldScripts? context;
        try { context = contexts?.Invoke(npc); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { context = null; }
        return context is null ? null : new NpcWearer(npc, context.Target, NpcStatsOverSheet(npc, context.Stored));
    }

    // The unwear writes the NPC's worn record: it must fit the saved budget.
    private bool WornRecordFits(string npc) => _inventory.NpcWorn.ContainsKey(npc) || _inventory.NpcWorn.Count < SessionInventoryState.MaxNpcWorn;

    /// <summary>
    /// The destroy of an item whose removal runs at its line (<see cref="RemovalAtLine"/>): remove item (28) applies every effect group at its line, then the item is deleted (unless a line destroyed it), one revision for the destroy. The item stays in the
    /// holder's list while 28 runs (the session has no off-list state), and its destroy script (2) is not run here. A run refused after lines applied keeps them and the destroy (the result is Changed with the failure named).
    /// </summary>
    private InventoryMutationResult DestroyAtLine(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost scripts)
    {
        // The item stays in its list while 28 runs, so a line that destroys its own item reaches this destroy again: the nested one is the outer destroy's (it deletes the item when 28 ended), and runs nothing.
        if (!_removingAtLine.Add(entity)) { _destroyAskedAtLine.Add(entity); return new(GameSessionDisposition.NoChange, GameSessionFailure.None, entity, null, Version); }
        try { return DestroyAtLineCore(entity, holder, points, scripts); }
        finally { _removingAtLine.Remove(entity); _destroyAskedAtLine.Remove(entity); }
    }

    private readonly HashSet<string> _removingAtLine = new(StringComparer.Ordinal);

    // Items a nested destroy asked for while their own removal ran at its lines (ARC-SCRIPT-4501: a caller whose removal does not delete the item itself, the junk pile's release, deletes it when this says so).
    private readonly HashSet<string> _destroyAskedAtLine = new(StringComparer.Ordinal);

    private InventoryMutationResult DestroyAtLineCore(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost scripts)
    {
        var complexity = _inventory.Weights.TryGetValue(entity, out var weight) ? weight.Complexity : 0;
        // The points are the caller's (a worn item's wield-off point is the wear record's, not the list row's), a carried row's counted as RemovalAtLine counted them.
        var carried = WithCarriedRemovalPoints(entity, points, scripts);
        var wornOff = WornRemoval(entity, holder, carried);
        var runs = new ItemScriptRuns(this, scripts, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = complexity }, wornOff ? RemovalWearer(holder!, NpcWearerScripts) : null)
        { NpcTriggerer = holder is not null && KnownNpc(holder), AtLine = true, ItemInNpcList = holder is not null && KnownNpc(holder) ? holder : null };
        var triggerer = holder ?? SessionEventKinds.PlayerEntity;
        // ARC-SCRIPT-4501 (IAT41; 0x467860 → 0x467CB0): the unlink first (an NPC's worn item leaves its place), then wield-off 25 and remove-item 28 at their lines.
        if (wornOff) { UnwearNpcItem(holder!, entity); MarkCheckWield(holder); }
        if (wornOff) runs.Run(SessionScriptPoint.WieldOff, entity, triggerer, null);
        if (runs.Failure == GameSessionFailure.None && carried.Contains(SessionScriptPoint.RemoveItem) && !IsItemDestroyed(entity)) runs.Run(SessionScriptPoint.RemoveItem, entity, triggerer, null);
        ThrowIfDisposed();
        if (!IsItemDestroyed(entity)) DestroyObject(entity);
        var failure = runs.FinishAtLine();
        ThrowIfDisposed();
        if (_revision != long.MaxValue) Revise();
        return new(GameSessionDisposition.Changed, failure, entity, null, Version) { Scripts = runs.Runs, Messages = runs.Messages };
    }
}
