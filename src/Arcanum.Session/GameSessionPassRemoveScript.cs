namespace Arcanum.Session;

/// <summary>What the remove-item scripts (point 28) an event pass's removals ran came to (ARC-SCRIPT-2879): the runs and their printed lines in the order made, and how many removals had a point 28 the session did not run.</summary>
public sealed record SessionPassRemovals(IReadOnlyList<SessionItemScriptRun> Scripts, IReadOnlyList<SessionScriptMessage> Messages, int Skipped)
{
    public static readonly SessionPassRemovals None = new([], [], 0);

    /// <summary>ARC-SCRIPT-4521: the first failure a removal's runs applied at their lines ended in (the lines and the removal stay, IAD4); none when they all finished.</summary>
    public GameSessionFailure Failure { get; init; }
}

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SCRIPT-2879 (ledger IE3, TQ20; exe read 0x467860, 0x463B30, 0x463860): the remove-item scripts of an event pass that deletes or drops a holder's items out of its list on its own: the restock's clear (0x463B30, the container or NPC as
    /// the triggerer) and a dead body's inventory walk (0x463860, the corpse). Each removal runs point 28 with the holder as the triggerer and the item as the attachee, result ignored, at the item's own place in the walk (after its unlink, before its
    /// destroy or drop), so the caller calls <see cref="Run"/> item by item, right before it applies the item. A run is made, prepared and committed on its own (one revision comes from the pass). An event pass cannot refuse a removal, so a run the session
    /// cannot apply (a host callback, a row of another map, an effect the session does not model) or no script host in the world is counted in <see cref="SessionPassRemovals.Skipped"/> and the removal goes on without it, as before the scripts were run.
    ///
    /// ARC-SCRIPT-2885 (0x467860 → 0x467CB0): a removal of an item the NPC holder wears runs its wield-off script (25) first, then 28, the NPC as the wearer (<paramref name="wearerOf"/>: the pass world's context for it, else <see cref="NpcWearerScripts"/>);
    /// no context for it counts the removal as skipped (its 28 still runs alone), as no script host does.
    /// </summary>
    private sealed class PassRemovals(GameSessionOwner owner, ISessionItemScriptHost? host, SessionMapId map, Func<string, SessionNpcWieldScripts?>? wearerOf = null)
    {
        private readonly List<SessionItemScriptRun> _scripts = [];
        private readonly List<SessionScriptMessage> _messages = [];
        private int _skipped;
        private GameSessionFailure _failure;

        internal void Run(string holder, string item, IReadOnlyList<int> points)
        {
            if (!points.Contains(SessionScriptPoint.RemoveItem) && !(points.Contains(SessionScriptPoint.WieldOff) && owner.WornByNpc(holder, item))) return;
            if (host is null || map != owner._actor.Map) { _skipped++; return; }
            // No wearer context for a worn item's wield-off run: that run is counted skipped and the remove-item script still runs alone, as before point 25 was run.
            Func<string, SessionNpcWieldScripts?> context = npc => wearerOf?.Invoke(npc) ?? owner.NpcWearerScripts?.Invoke(npc);
            if (points.Contains(SessionScriptPoint.WieldOff) && owner.WornByNpc(holder, item) && !HasContext(context, holder))
            {
                _skipped++;
                if (!points.Contains(SessionScriptPoint.RemoveItem)) return;
                points = [.. points.Where(point => point != SessionScriptPoint.WieldOff)];
            }
            // ARC-SCRIPT-4501 (IAT41; 0x467860 per item in the walk of 0x463B30 / 0x463860): over a host that applies at a line the item's scripts run at their lines after its unlink (an NPC's worn item is taken off first), before the walk destroys or drops it.
            if (owner.PassRemovalAtLine(item, holder, points, host, context))
            {
                var (lineRuns, lineFailure) = owner.RunPassRemovalAtLine(item, holder, points, host);
                if (lineRuns is not null) { _scripts.AddRange(lineRuns.Runs); _messages.AddRange(lineRuns.Messages); }
                if (lineFailure != GameSessionFailure.None) { _skipped++; if (_failure == GameSessionFailure.None) _failure = lineFailure; }
                return;
            }
            var removal = owner.RunRemovalScript(item, holder, points, host, context);
            if (removal.Runs is not { } runs) { _skipped++; return; }
            runs.Commit();
            _scripts.AddRange(runs.Runs);
            _messages.AddRange(runs.Messages);
        }

        private static bool HasContext(Func<string, SessionNpcWieldScripts?> context, string holder)
        {
            try { return context(holder) is not null; }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { return false; }
        }

        internal SessionPassRemovals Result => _scripts.Count == 0 && _messages.Count == 0 && _skipped == 0 ? SessionPassRemovals.None : new(_scripts.AsReadOnly(), _messages.AsReadOnly(), _skipped) { Failure = _failure };
    }

    // ARC-SCRIPT-4501 (IAT41): whether a pass removal runs at its lines: the host answers, the item has the points the removal runs, a worn item has its wearer's context and a record to be taken off in.
    private bool PassRemovalAtLine(string item, string holder, IReadOnlyList<int> points, ISessionItemScriptHost host, Func<string, SessionNpcWieldScripts?> context)
    {
        var worn = WornRemoval(item, holder, points);
        if (!(points.Contains(SessionScriptPoint.RemoveItem) || worn) || !host.AppliesAtLine(_actor.Map.RuntimeMap) || _revision >= long.MaxValue - 4 - TransferMoveRevisions || ItemRowOfOtherMap(item, host)) return false;
        if (!worn) return true;
        if (!_inventory.NpcWorn.ContainsKey(holder) && _inventory.NpcWorn.Count >= SessionInventoryState.MaxNpcWorn) return false;
        try { return context(holder) is not null; }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { return false; }
    }

    // The removal's scripts of one pass item at their lines: wield off (25) of a worn place after the item left it, then remove item (28) unless a line destroyed the item. The pass revises once.
    private (ItemScriptRuns? Runs, GameSessionFailure Failure) RunPassRemovalAtLine(string item, string holder, IReadOnlyList<int> points, ISessionItemScriptHost host)
    {
        var worn = WornRemoval(item, holder, points);
        if (worn) { UnwearNpcItem(holder, item); MarkCheckWield(holder); }
        var complexity = _inventory.Weights.TryGetValue(item, out var weight) ? weight.Complexity : 0;
        var runs = new ItemScriptRuns(this, host, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [item] = complexity }) { NpcTriggerer = KnownNpc(holder), AtLine = true };
        if (worn) runs.Run(SessionScriptPoint.WieldOff, item, holder, null);
        if (runs.Failure == GameSessionFailure.None && points.Contains(SessionScriptPoint.RemoveItem) && !IsItemDestroyed(item)) runs.Run(SessionScriptPoint.RemoveItem, item, holder, null);
        ThrowIfDisposed();
        var failure = runs.FinishAtLine();
        ThrowIfDisposed();
        return (runs, failure);
    }

    // ARC-SCRIPT-2885: whether the holder is an NPC wearing the item (the pass's pre-check of a worn wield-off point).
    private bool WornByNpc(string holder, string item) => KnownNpc(holder) && NpcItemWorn(holder, item);

    // The attachment points of an item as the session knows them: the points of its row in the map's seed (when the map's seed lists it), and the slots the session kept or a made item inherits.
    private IReadOnlyList<int> PassItemPoints(SessionMapId map, string item) =>
        KnownScriptPoints(item, _inventory.Seeds.TryGetValue(map, out var seed) && seed.Items.TryGetValue(item, out var row) ? row.Facts : null);
}
