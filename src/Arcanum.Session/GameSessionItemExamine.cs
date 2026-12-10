using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SCRIPT-1119 (ledger HK24, OH1): the examine script (attachment point 0) of an item the session made (<c>made:n</c>: made from a
    /// schematic, created by a script, added to an NPC or lying on the ground), which the original runs whenever it describes an object (0x57CD60,
    /// the call at 0x57CD93) through the script dispatcher with the hero as the triggerer, the item as the attachee, no extra object and line 0.
    /// A made item owns no object row in any map, so the viewer's row-based run (<c>AreaUseScriptHost.RunExamine</c>) has none to read: the item's slot
    /// is the session's kept one, else its prototype's element (<see cref="QueryItemScriptSlot"/>, ARC-DEV-097), and a run that changes the slot
    /// keeps it on the item as every item run does (the first write copies the prototype's array onto the item, SA3). The run is an item run under
    /// <see cref="SessionItemScripts.Admission"/>: global flags, script stores, the item's slots, printed lines and the item effects apply as
    /// one revision when the run changed anything; a run the session cannot apply (an effect or command outside the admitted set, an unreadable
    /// script, a question the host cannot answer) is refused with <see cref="GameSessionFailure.ItemScriptUnsupported"/> (or the failure of its
    /// effects) and, while it plans, applies nothing, as a transfer's run is; ARC-SCRIPT-4380 (IAT22): with a host that answers <see cref="ISessionItemScriptHost.BeginImmediateRun"/> every effect group applies at its line and stays whatever the run comes to (IAD4).
    /// The description follows only when the answer is not "skip default" (<see cref="InventoryMutationResult.DeclinedBy"/> is
    /// <see cref="SessionScriptPoint.Examine"/> then, <see cref="InventoryMutationResult.Item"/> null; the disposition is Changed only when that
    /// run wrote something). An item with no script at the point answers <see cref="GameSessionDisposition.NoChange"/> without a run (the
    /// original's dispatcher finds no attachment and answers run default). A script that runs past its last line ends as skip default.
    /// Refused before any run: an entity that is no valid id (<see cref="GameSessionFailure.InvalidItem"/>), a stale version, an entity
    /// that is no made item the session holds (<see cref="GameSessionFailure.ItemNotAvailable"/>: a map item's examine run is the viewer's), the
    /// revision budget. Not modelled (the run is refused): what an item move cannot apply,
    /// a conversation and a trap object to destroy among it (<see cref="SessionItemScripts.Admission"/> admits them, the move refuses them).
    /// </summary>
    public InventoryMutationResult RunItemExamine(GameSessionVersion expected, string entity, ISessionItemScriptHost scripts)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(scripts);
        if (!SessionValidation.Entity(entity)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (MadeKind(entity) is null) return RejectItem(GameSessionFailure.ItemNotAvailable);
        if (QueryItemScriptSlot(entity, SessionScriptPoint.Examine) is not { Script: > 0 })
            return new(GameSessionDisposition.NoChange, GameSessionFailure.None, entity, null, Version);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var (revision, map, flagVersion) = (_revision, _actor.Map, _flags.Version);
        var complexity = _inventory.Weights.TryGetValue(entity, out var weight) ? weight.Complexity : 0;
        var runs = new ItemScriptRuns(this, scripts, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = complexity }) { AtLine = true };
        var run = runs.Run(SessionScriptPoint.Examine, entity, SessionEventKinds.PlayerEntity, null);
        ThrowIfDisposed();
        // ARC-SCRIPT-4380 (IAT22, IAD4): what applied at its line moved the revision and the flags itself and stays whatever the run comes to; a plan made before it is not stale for that.
        if (_actor.Map != map || (!runs.AppliedAtLine && (_revision != revision || _flags.Version != flagVersion))) return RejectItem(GameSessionFailure.StaleVersion) with { Scripts = runs.Runs };
        // A run refused after lines applied keeps its own slot as a use run's finish does (the once-guard flags of what took effect), and the lines it printed.
        if (runs.Failure != GameSessionFailure.None)
        {
            if (runs.AppliedAtLine) { runs.KeepAppliedSlots(); Revise(); }
            return RejectItem(runs.Failure) with { Scripts = runs.Runs, Messages = runs.Messages };
        }
        if (run?.Outcome == ScrOutcome.SkipDefault) return Declined(SessionScriptPoint.Examine, runs);
        runs.Prepare();
        if (runs.Failure != GameSessionFailure.None)
        {
            if (runs.AppliedAtLine) { runs.KeepAppliedSlots(); Revise(); }
            return RejectItem(runs.Failure) with { Scripts = runs.Runs, Messages = runs.Messages };
        }
        if (!runs.Changes && !runs.AppliedAtLine)
            return new(GameSessionDisposition.NoChange, GameSessionFailure.None, entity, null, Version) { Scripts = runs.Runs, Messages = runs.Messages };
        runs.Commit();
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, entity, null, Version) { Scripts = runs.Runs, Messages = runs.Messages };
    }
}
