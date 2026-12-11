using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4500 (ledger IAT40; exe 0x43CCA0 → 0x45E180 → 0x4639E0 → 0x467860 → 0x467CB0, 0x466E50): the inventory-on-destroy walk of an NPC or created critter over a host that applies at a line. Contract: docs/research/ledger/scripts.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    // One item of the walk with what its removal runs: the wield-off script (25) of an item the holder wore, the remove-item script (28), the host that answers them (the NPC wearer's context host for 25).
    private sealed record WalkLine(BodyItem Item, bool WieldOff, bool Remove, ISessionItemScriptHost? Host, bool NpcTriggerer, int Complexity);

    private readonly HashSet<string> _walkingHolders = new(StringComparer.Ordinal);

    /// <summary>
    /// The walk's per-item plan when its removal scripts run at their lines (null: the planned run stays). Over a host that answers <see cref="ISessionItemScriptHost.AppliesAtLine"/> for the shown map, with at least one item that has a script to run,
    /// rows the host reads, a wearer's context for a worn item's 25, revisions and map changes to spare. Nothing here changes the session.
    /// </summary>
    private List<WalkLine>? WalkAtLinePlan(IReadOnlyList<BodyItem> walk, SessionMapId map, string holder, CellCoord cell, ISessionItemScriptHost? scripts, bool destroyEdit, out bool scripted, bool container = false)
    {
        scripted = false;
        if (scripts is null || walk.Count == 0 || !scripts.AppliesAtLine(_actor.Map.RuntimeMap)) return null;
        if (_revision >= long.MaxValue - 4 - TransferMoveRevisions - 3L * walk.Count) return null;
        var npc = KnownNpc(holder);
        var items = RemovalItems(walk, map, holder);
        var plan = new List<WalkLine>(walk.Count);
        for (var i = 0; i < walk.Count; i++)
        {
            var points = WithCarriedRemovalPoints(walk[i].Entity, items[i].Points, scripts);
            var wieldOff = npc && points.Contains(SessionScriptPoint.WieldOff) && NpcItemWorn(holder, walk[i].Entity);
            var remove = points.Contains(SessionScriptPoint.RemoveItem);
            if (!wieldOff && !remove) { plan.Add(new(walk[i], false, false, null, npc, 0)); continue; }
            if (ItemRowOfOtherMap(walk[i].Entity, scripts)) return null;
            var host = scripts;
            if (wieldOff)
            {
                SessionNpcWieldScripts? context;
                try { context = NpcWearerScripts?.Invoke(holder); }
                catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { context = null; }
                if (context is null || !context.Host.AppliesAtLine(_actor.Map.RuntimeMap)) return null;
                host = context.Host;
            }
            scripted = true;
            plan.Add(new(walk[i], wieldOff, remove, host, npc, _inventory.Weights.TryGetValue(walk[i].Entity, out var weight) ? weight.Complexity : 0));
        }
        var edits = walk.Where(item => item.Seed && item.Placed is null).Select(item => new MapChangeEdit(map, MapChangeKey.ForEntity(item.Entity, ItemDroppedProperty), DroppedValue(cell))).ToList();
        if (destroyEdit) edits.Add(container ? new(map, MapChangeKey.ForEntity(holder, ObjectConditionProperty), (long)SessionObjectCondition.Destroyed) : new(map, MapChangeKey.ForEntity(holder, ObjectDestroyedProperty), 1));
        return ChangesFit(EffectiveChanges(edits)) ? plan : null;
    }

    private List<WalkLine>? WalkAtLinePlan(IReadOnlyList<BodyItem> walk, SessionMapId map, string holder, CellCoord cell, ISessionItemScriptHost? scripts, bool destroyEdit, bool container = false) =>
        WalkAtLinePlan(walk, map, holder, cell, scripts, destroyEdit, out var scripted, container) is { } plan && scripted ? plan : null;

    // The created critters' drops as per-item plans when any item's removal runs at its line (null: the planned run stays). The runs act on the shown map, so a critter of another map keeps the planned run (which refuses).
    private List<(WalkLine[] Plan, SessionMapId Map, CellCoord Cell, string Holder)>? CreatedWalkAtLinePlans(List<(SessionMapId Map, CellCoord Cell, List<BodyItem> Walk, string Holder)> drops, ISessionItemScriptHost? scripts)
    {
        var plans = new List<(WalkLine[] Plan, SessionMapId Map, CellCoord Cell, string Holder)>();
        var any = false;
        foreach (var (map, cell, walk, holder) in drops)
        {
            if (map != _actor.Map || WalkAtLinePlan(walk, map, holder, cell, scripts, false, out var scripted) is not { } plan) return null;
            any |= scripted;
            plans.Add(([.. plan], map, cell, holder));
        }
        return any ? plans : null;
    }

    // The party and leader links of the dying holder go before the walk (0x43CCA0 → 0x45E180, 0x45E040: the items' scripts see the holder out of the party). True when anything changed.
    private bool DisbandBeforeWalk(string holder, bool leaveLeaders)
    {
        var unlinked = false;
        if (leaveLeaders && (_party.NpcLed.ContainsKey(holder) || _party.NpcArrays.ContainsKey(holder))) { DisbandNpcLinks(holder); unlinked = true; }
        return DisbandHeroFollower(holder) || unlinked;
    }

    /// <summary>
    /// The original's inventory-on-destroy walk per item (the list read last item first, as planned): the item leaves the holder's list and its worn place (the session keeps it in the list's records, lying on the cell), its wield-off 25 (a worn place) and remove-item 28
    /// run with the holder as the triggerer and every effect group applied at its line, and the item is dropped at once (<see cref="SettleDrop"/>, its decay) unless a line took it off the ground or destroyed it, before the next item is taken. So item k's
    /// scripts see the items before it already on the ground. A run the session cannot finish keeps what applied and the walk goes on (the original ignores the answers); the first such failure is returned, with every line the runs printed.
    /// </summary>
    private (GameSessionFailure Failure, List<SessionScriptMessage> Messages) WalkAtLine(IReadOnlyList<WalkLine> plan, SessionMapId map, string holder, SessionMapId dropMap, CellCoord cell)
    {
        var later = plan.Select(line => line.Item.Entity).ToHashSet(StringComparer.Ordinal);
        var failure = GameSessionFailure.None;
        var messages = new List<SessionScriptMessage>();
        foreach (var line in plan)
        {
            var (item, placed, seed, _) = line.Item;
            later.Remove(item);
            // The original reads the live list per index: an item an earlier line gave away, moved or destroyed is not this holder's to take out and drop.
            if (IsItemDestroyed(item) || QueryHolderItems(holder)?.Any(listed => listed.Entity == item) != true) continue;
            // ARC-SCRIPT-4540: an item of a broken container that no ground record admits is destroyed with the container (a recorded limit: no script of it runs, the plan keeps the planned run for one that has one).
            if (line.Item.Destroy) { DestroyObject(item); continue; }
            if (placed is not null)
            {
                // ARC-SCRIPT-4119: a seed item laid on another map than its holder's leaves the holder's list as a taken item does.
                if (seed) { _inventory.Unwear(item); _inventory.ForgetSlot(item); _inventory.Taken.Add(item); }
                _inventory.RemoveFromNpc(item);
                _inventory.Hero.TakeGiven(item);
                _inventory.Hero.AddPlaced(placed);
            }
            else if (seed)
            {
                var lifted = ApplyChanges(Version, null, [new(map, MapChangeKey.ForEntity(item, ItemDroppedProperty), DroppedValue(cell))]);
                if (lifted.Disposition == GameSessionDisposition.Rejected)
                {
                    // Not laid down (the budget a line used up): the item stays in the destroyed holder's list.
                    if (failure == GameSessionFailure.None) failure = lifted.Failure;
                    continue;
                }
                _inventory.Unwear(item);
            }
            else _inventory.Unwear(item);
            if (line.Host is not null)
            {
                var runs = new ItemScriptRuns(this, line.Host, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [item] = line.Complexity }) { NpcTriggerer = line.NpcTriggerer, AtLine = true };
                var finished = RunDropRemovalAtLine(runs, item, holder, line.WieldOff, line.Remove);
                if (finished != GameSessionFailure.None && failure == GameSessionFailure.None) failure = finished;
                messages.AddRange(runs.Messages);
            }
            if (IsItemDestroyed(item) || !(placed is not null ? _inventory.Placed.Any(lying => lying.Entity == item) : Dropped(item))) continue;
            SettleDrop(item, dropMap, cell, later);
            ScheduleDecay(item, dropMap);
        }
        return (failure, messages);
    }

    // DestroyMapNpc over a host that applies at a line: party links first, then the walk item by item, the destroyed flag last (0x43CCA0 sets it after the walk). One re-entry guard: a line that destroys the holder again reaches this destroy with the walk running, which does nothing.
    private GameSessionMutationResult DestroyMapNpcAtLine(IReadOnlyList<WalkLine> plan, SessionMapId map, string entity, CellCoord cell, bool leaveLeaders, SessionMapId? dropMap)
    {
        if (!_walkingHolders.Add(entity)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        try
        {
            if (DisbandBeforeWalk(entity, leaveLeaders)) Revise();
            var (failure, messages) = WalkAtLine(plan, map, entity, dropMap ?? map, cell);
            ThrowIfDisposed();
            if (_maps.Get(map, MapChangeKey.ForEntity(entity, ObjectDestroyedProperty)) != 1)
            {
                var written = ApplyChanges(Version, null, [new(map, MapChangeKey.ForEntity(entity, ObjectDestroyedProperty), 1)]);
                if (written.Disposition == GameSessionDisposition.Changed) EndGoalsOfDestroyed(entity);
                else if (failure == GameSessionFailure.None) failure = written.Failure;
            }
            if (_revision != long.MaxValue) Revise();
            return new(GameSessionDisposition.Changed, failure, Version) { Messages = messages };
        }
        finally { _walkingHolders.Remove(entity); }
    }

    // ARC-SCRIPT-4508 (IAT43; exe 0x43CCA0 → 0x4639E0): DestroyMapContainer over a host that applies at a line: the regeneration of a never generated 0x200 container first (0x463B30, a revision of its own), then the walk item by item, the destroyed condition last.
    // The same re-entry guard as the NPC's: a line that destroys the container again reaches this destroy with the walk running, which does nothing.
    private GameSessionMutationResult DestroyMapContainerAtLine(IReadOnlyList<WalkLine> plan, BreakGeneration? generation, SessionMapId map, string entity, CellCoord cell)
    {
        if (!_walkingHolders.Add(entity)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        try
        {
            // ARC-SCRIPT-4521: the regeneration's lines and failure come first in the result, the walk's after them.
            var regenerated = SessionRestockRegeneration.None;
            if (generation is not null)
            {
                regenerated = Regenerate(generation.World, map, generation.Plan);
                Revise();
            }
            var (walked, walkLines) = WalkAtLine(plan, map, entity, map, cell);
            var failure = regenerated.FirstFailure != GameSessionFailure.None ? regenerated.FirstFailure : walked;
            var messages = regenerated.PrintedLines.Count == 0 ? walkLines : [.. regenerated.PrintedLines, .. walkLines];
            ThrowIfDisposed();
            if (!ContainerDestroyed(map, entity))
            {
                var written = ApplyChanges(Version, null, [new(map, MapChangeKey.ForEntity(entity, ObjectConditionProperty), (long)SessionObjectCondition.Destroyed)]);
                if (written.Disposition != GameSessionDisposition.Changed && failure == GameSessionFailure.None) failure = written.Failure;
            }
            if (_revision != long.MaxValue) Revise();
            return new(GameSessionDisposition.Changed, failure, Version) { Messages = messages };
        }
        finally { _walkingHolders.Remove(entity); }
    }

    private Func<ISessionItemScriptHost?>? _objectBreakScripts;

    /// <summary>
    /// ARC-SCRIPT-4540 (ledger IAT44): attaches the host that answers the remove-item scripts (28) of a broken container's items (the shown map's item script host, null when none is ready). A break of a container (0x43F1C0 → 0x463730 mode 1) walks its whole list last to
    /// first and runs each item's 28 with the container as the triggerer before the destroy; over a host that applies at a line the session runs them per item at their lines. Not state: never saved, the host attaches it again after a restore; null detaches it,
    /// and without one a broken container spills its items with no script run, as before.
    /// </summary>
    public void AttachObjectBreakScripts(Func<ISessionItemScriptHost?>? scripts)
    {
        ThrowIfDisposed();
        _objectBreakScripts = scripts;
    }

    // The break's walk as per-item plans when any item's removal runs at its line (null: the planned spill stays). Only for a container of the shown map; an item that is destroyed with the container (no ground record admits it) must have no script to run.
    private List<WalkLine>? BreakWalkAtLinePlan(SpillStep[] walk, SessionObjectTarget target)
    {
        if (walk.Length == 0 || target.Map != _actor.Map || _objectBreakScripts?.Invoke() is not { } scripts) return null;
        var items = walk.Select(step => new BodyItem(step.Entity, step.Placed, step.Fate == SpillFate.Seed, step.Fate == SpillFate.Destroyed)).ToList();
        if (WalkAtLinePlan(items, target.Map, target.Entity, target.Baseline.Cell, scripts, true, out var scripted, true) is not { } plan || !scripted) return null;
        return plan.Any(line => line.Item.Destroy && line.Host is not null) ? null : plan;
    }

    // ARC-SCRIPT-4540: the break's walk item by item at its lines under the re-entry guard (a script destroy of the container from a line does nothing; a nested break walks what is still listed). Lines and the first failure come back.
    private (GameSessionFailure Failure, List<SessionScriptMessage> Messages) BreakWalkAtLine(IReadOnlyList<WalkLine> plan, SessionObjectTarget target)
    {
        // A nested break of the same container (a line that breaks it again) walks what is still listed, as the original's does: it does not own the guard.
        var owns = _walkingHolders.Add(target.Entity);
        try
        {
            var result = WalkAtLine(plan, target.Map, target.Entity, target.Map, target.Baseline.Cell);
            ThrowIfDisposed();
            return result;
        }
        finally { if (owns) _walkingHolders.Remove(target.Entity); }
    }

    // The destroy of created critters over a host that applies at a line: for each critter its party links first, then its walk item by item (the critter's own destroy follows, as the original frees the object after the walk).
    private (GameSessionFailure Failure, List<SessionScriptMessage> Messages) CreatedWalksAtLine(List<(WalkLine[] Plan, SessionMapId Map, CellCoord Cell, string Holder)> plans)
    {
        var failure = GameSessionFailure.None;
        var messages = new List<SessionScriptMessage>();
        foreach (var (plan, map, cell, holder) in plans)
        {
            if (!_walkingHolders.Add(holder)) continue;
            try
            {
                DisbandBeforeWalk(holder, true);
                var (walked, printed) = WalkAtLine(plan, map, holder, map, cell);
                if (failure == GameSessionFailure.None) failure = walked;
                messages.AddRange(printed);
            }
            finally { _walkingHolders.Remove(holder); }
        }
        ThrowIfDisposed();
        return (failure, messages);
    }
}
