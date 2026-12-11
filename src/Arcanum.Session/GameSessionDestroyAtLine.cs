namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4442 (ledger IAT39; exe 0x43CCA0 → 0x466E00 → 0x467860 → 0x467CB0): the removal run of an item a script or a use destroys out of a holder's list, over a host that applies at a line. The original takes the item out of the list, runs the
/// remove-item script (28, the holder as the triggerer, the answer unused) and only then places and flags the item destroyed; a script never undoes the destroy. Contract: docs/research/ledger/scripts.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>
    /// Whether the removal of <paramref name="entity"/> out of <paramref name="holder"/> (null: the hero) runs its remove-item script at its line: a host that answers <see cref="ISessionItemScriptHost.AppliesAtLine"/> for the shown map, an item with
    /// point 28, a row the host reads, revisions to spare. A worn item of an NPC (ARC-SCRIPT-4501, IAT41) is taken off first and runs its wield-off 25 before 28 when the wearer's context exists; without it the planned run keeps the refusal.
    /// </summary>
    private bool RemovalAtLine(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost? scripts)
    {
        var worn = WornRemoval(entity, holder, points);
        return scripts is not null && (points.Contains(SessionScriptPoint.RemoveItem) || worn) && scripts.AppliesAtLine(_actor.Map.RuntimeMap)
            && _revision < long.MaxValue - 4 - TransferMoveRevisions
            && (!worn || WornRemovalReady(holder!))
            && !ItemRowOfOtherMap(entity, scripts);
    }

    // ARC-SCRIPT-4501 (IAT41): the removal takes an item an NPC wears off it first (its wield-off 25 follows with the wearer's context), as the worn drop and the worn destroy do.
    private bool WornRemoval(string entity, string? holder, IReadOnlyList<int> points) =>
        holder is not null && points.Contains(SessionScriptPoint.WieldOff) && KnownNpc(holder) && NpcItemWorn(holder, entity);

    // The wearer's context must exist (a worn 25 without it keeps the planned path's refusal) and the NPC's worn record must fit the saved budget (the unwear writes it).
    private bool WornRemovalReady(string npc)
    {
        if (!_inventory.NpcWorn.ContainsKey(npc) && _inventory.NpcWorn.Count >= SessionInventoryState.MaxNpcWorn) return false;
        try { return NpcWearerScripts?.Invoke(npc) is not null; }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { return false; }
    }

    /// <summary>
    /// The destroy of an item whose removal runs at its line (<see cref="RemovalAtLine"/>): remove item (28) applies every effect group at its line, then the item is deleted (unless a line destroyed it), one revision for the destroy. The item stays in the
    /// holder's list while 28 runs (the session has no off-list state), and its destroy script (2) is not run here. A run refused after lines applied keeps them and the destroy (the result is Changed with the failure named).
    /// </summary>
    private InventoryMutationResult DestroyAtLine(string entity, string? holder, ISessionItemScriptHost scripts)
    {
        // The item stays in its list while 28 runs, so a line that destroys its own item reaches this destroy again: the nested one is the outer destroy's (it deletes the item when 28 ended), and runs nothing.
        if (!_removingAtLine.Add(entity)) { _destroyAskedAtLine.Add(entity); return new(GameSessionDisposition.NoChange, GameSessionFailure.None, entity, null, Version); }
        try { return DestroyAtLineCore(entity, holder, scripts); }
        finally { _removingAtLine.Remove(entity); _destroyAskedAtLine.Remove(entity); }
    }

    private readonly HashSet<string> _removingAtLine = new(StringComparer.Ordinal);

    // Items a nested destroy asked for while their own removal ran at its lines (ARC-SCRIPT-4501: a caller whose removal does not delete the item itself, the junk pile's release, deletes it when this says so).
    private readonly HashSet<string> _destroyAskedAtLine = new(StringComparer.Ordinal);

    private InventoryMutationResult DestroyAtLineCore(string entity, string? holder, ISessionItemScriptHost scripts)
    {
        var complexity = _inventory.Weights.TryGetValue(entity, out var weight) ? weight.Complexity : 0;
        var runs = new ItemScriptRuns(this, scripts, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = complexity }) { NpcTriggerer = holder is not null && KnownNpc(holder), AtLine = true, ItemInNpcList = holder is not null && KnownNpc(holder) ? holder : null };
        var triggerer = holder ?? SessionEventKinds.PlayerEntity;
        var points = holder is not null && KnownNpc(holder) ? NpcItemPoints(holder, entity) : null;
        // ARC-SCRIPT-4501 (IAT41; 0x467860 → 0x467CB0): the unlink first (an NPC's worn item leaves its place), then wield-off 25 and remove-item 28 at their lines.
        var wornOff = points is not null && WornRemoval(entity, holder, points);
        if (wornOff) { UnwearNpcItem(holder!, entity); MarkCheckWield(holder); }
        if (wornOff) runs.Run(SessionScriptPoint.WieldOff, entity, triggerer, null);
        if (runs.Failure == GameSessionFailure.None && (points is null || points.Contains(SessionScriptPoint.RemoveItem)) && !IsItemDestroyed(entity)) runs.Run(SessionScriptPoint.RemoveItem, entity, triggerer, null);
        ThrowIfDisposed();
        if (!IsItemDestroyed(entity)) DestroyObject(entity);
        var failure = runs.FinishAtLine();
        ThrowIfDisposed();
        if (_revision != long.MaxValue) Revise();
        return new(GameSessionDisposition.Changed, failure, entity, null, Version) { Scripts = runs.Runs, Messages = runs.Messages };
    }
}
