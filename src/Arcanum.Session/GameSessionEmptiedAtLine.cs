namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4501 (ledger IAT41; exe 0x464830 / 0x4658E0 / 0x578EA0 → 0x43CCA0 → 0x466E00 → 0x467860): the remove-item run (28) of a gold pile or ammunition stack an operation empties out of a holder, over a host that applies at a line. The operation
/// applies its own change first (the units or coins gone), then 28 runs with every effect group applied at its line, then the item is deleted (unless a line destroyed it). Contract: docs/research/ledger/scripts.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>
    /// The host that runs the removal of an emptied pile or stack (<paramref name="entity"/> out of <paramref name="holder"/>, null: the hero) at its lines: the host the call was given, else the standing one, whatever map is shown (ARC-SCRIPT-4627). Both are
    /// null and <c>Failure</c> is None when the item has no point 28; a failure refuses the operation whole before any effect (no host, or <see cref="RemovalAtLine"/>'s). <c>Standing</c> says the runs' lines go to the standing sink
    /// (<see cref="DeliverStanding"/>), not to the call's result.
    /// </summary>
    private (ISessionItemScriptHost? Host, bool Standing, GameSessionFailure Failure) EmptiedAtLineHost(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost? given)
    {
        if (!points.Contains(SessionScriptPoint.RemoveItem)) return default;
        var host = ResolveItemScripts(given, out var standing);
        if (host is null) return (null, false, GameSessionFailure.ItemScriptUnsupported);
        var failure = RemovalAtLine(entity, holder, points, host).Failure;
        return failure == GameSessionFailure.None ? (host, standing, failure) : (null, false, failure);
    }

    /// <summary>
    /// Runs 28 of an emptied pile or stack at its lines after the caller applied its move, then <paramref name="leave"/> (the deletion, unless a line destroyed the item) and the end of the run. The item stays in its list while 28 runs (the session has no off-list
    /// state); a nested destroy of the same item runs nothing (the outer one deletes it). The caller revises once. A run refused after lines applied keeps them and the deletion: the failure is named in the result.
    /// </summary>
    private (ItemScriptRuns? Runs, GameSessionFailure Failure) RunEmptiedAtLine(string entity, string? holder, ISessionItemScriptHost host, Action leave, bool keepAsk = false)
    {
        if (!_removingAtLine.Add(entity)) { if (!IsItemDestroyed(entity)) leave(); return (null, GameSessionFailure.None); }
        try
        {
            var complexity = _inventory.Weights.TryGetValue(entity, out var weight) ? weight.Complexity : 0;
            var runs = new ItemScriptRuns(this, host, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = complexity })
            { NpcTriggerer = holder is not null && KnownNpc(holder), AtLine = true, ItemInNpcList = holder is not null && KnownNpc(holder) ? holder : null };
            runs.Run(SessionScriptPoint.RemoveItem, entity, holder ?? SessionEventKinds.PlayerEntity, null);
            ThrowIfDisposed();
            if (!IsItemDestroyed(entity)) leave();
            var failure = runs.FinishAtLine();
            ThrowIfDisposed();
            return (runs, failure);
        }
        finally { _removingAtLine.Remove(entity); if (!keepAsk) _destroyAskedAtLine.Remove(entity); }
    }

    // Whether a line of the item's own removal asked to destroy it (kept by <c>keepAsk</c>; the caller then deletes it itself).
    private bool DestroyAskedAtLine(string entity) => _destroyAskedAtLine.Remove(entity);
}
