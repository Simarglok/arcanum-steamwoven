namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SCRIPT-4395 (ledger IAT23; exe 0x465530, as <see cref="PlanHeroRewield"/>): the rewield of the hero's worn items in the original's order, over a host that applies at a line (<see cref="ISessionItemScriptHost.AppliesAtLine"/>): the
    /// caller has stored what caused it (the setter's store, the sheet of a point write) and the hero reads that as it is, so the walk of the wear slots runs each worn item's wield off (25) and wield on (24) at their line, every effect group applied as
    /// its line runs, with the condition "items are being rewielded" true. What applied stays whatever a run comes to (IAD4). Runs is null when no worn item has a wield script; otherwise the runs (their lines and eye candy are the caller's to show)
    /// and the failure of a run the session could not finish. One revision when anything applied or was committed.
    /// </summary>
    internal (GameSessionFailure Failure, ItemScriptRuns? Runs) RewieldHeroAtLine(ISessionItemScriptHost host)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(host);
        if (_hero is null) return (GameSessionFailure.InvalidHero, null);
        var worn = _equipment.Worn.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray();
        var scripted = worn.Where(item => item.ScriptPoints.Contains(SessionScriptPoint.WieldOn) || item.ScriptPoints.Contains(SessionScriptPoint.WieldOff)).ToArray();
        if (scripted.Length == 0) return (GameSessionFailure.None, null);
        if (_revision > long.MaxValue - EquipmentMoveRevisions) return (GameSessionFailure.RevisionExhausted, null);
        var items = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in worn) items[item.Entity] = item.Item.MagickTechComplexity;
        var runs = new ItemScriptRuns(this, host, _actor.Map.RuntimeMap, items) { Rewielding = true, AtLine = true };
        foreach (var item in scripted)
        {
            if (item.ScriptPoints.Contains(SessionScriptPoint.WieldOff)) runs.Run(SessionScriptPoint.WieldOff, item.Entity, SessionEventKinds.PlayerEntity, null);
            if (item.ScriptPoints.Contains(SessionScriptPoint.WieldOn)) runs.Run(SessionScriptPoint.WieldOn, item.Entity, SessionEventKinds.PlayerEntity, null);
        }
        var changed = runs.Changes || runs.AppliedAtLine;
        var failure = runs.FinishAtLine();
        ThrowIfDisposed();
        if (changed && _revision != long.MaxValue) Revise();
        return (failure, runs);
    }
}
