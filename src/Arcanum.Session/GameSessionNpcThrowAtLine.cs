using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4451 (ledger IAT31): the item scripts of an NPC's throw, applied at their lines in the original's order. Contract: docs/world/ai-host.md (Session throw), docs/research/ledger/scripts.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    // The item an NPC's throw that ran its scripts at their lines lifted (it lies on the thrower's tile, worn no more): the throw's wear checks that refuse an NPC's dropped item (ValidSideItems) accept it, as the attack's snapshot still names it in the weapon slot.
    private string? _liftedNpcThrow;

    /// <summary>
    /// ARC-SCRIPT-4451 (ledger IAT31; exe read 0x42AB90 → 0x4B3C00 → 0x466E00 → 0x467860, 0x467CB0, 0x441980, 0x4415C0, 0x4617F0 → 0x461810 → 0x466640): the original takes the item out of the NPC's list and its worn place first, then runs the wield-off
    /// script (25, only for a worn item), the remove-item script (28), each with the NPC as the triggerer and the item as the attachee after the item left, then the throw script (6, 0x441980); only then the item is placed on the thrower's tile (0x4415C0) and the
    /// shot starts. Here the lift is made as the throw lands the item on the thrower's tile (<see cref="LandNpcItem"/>: worn no more, no decay), and every effect group of each script applies at its line, in action order (<see cref="ItemScriptRuns.AtLine"/>); a later
    /// script reads what the earlier ones did, and no script undoes the lift (IAD4). A run that fails after lines applied, an item a script destroyed, or a thrower a script moved to another map ends the throw with the lift made and the failure named. A throw
    /// script that answers skip default throws nothing: the item lies on the thrower's tile and is taken back as an NPC takes an item from the ground (0x4617F0 → 0x461810: the get script 4, the insert check, the insertion, the insert-item script 21 after it,
    /// <see cref="PickUpItemByNpc"/>); a refusal of the get script leaves the item on the tile. Not run (the project's limit, ledger #2759): the destroy script. Limits: the lift places the item on the tile before the scripts (the original places it after the throw
    /// script), the source's remove-item run sees the item lying there, and the give-back's room check accepts.
    /// </summary>
    private NpcThrowScripted RunNpcThrowScripts(GameSessionVersion expected, SessionNpcThrow request, SessionItemFacts facts, bool worn, bool generic, bool struck)
    {
        SessionNpcThrowResult Refused(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, null, Version);
        NpcThrowScripted Stop(SessionNpcThrowResult done) => new(done, null, false);
        if (request.Scripts is not { } scripts || request.Thrower.Entity is not { } npc) return Stop(Refused(GameSessionFailure.ItemScriptUnsupported));
        var resolved = Resolve(request.Thrower.Target, out var record, out var lifeFacts, out _);
        if (resolved != GameSessionFailure.None) return Stop(Refused(resolved));
        // An inactive thrower throws nothing, as the throw itself answers: no script runs for it.
        if (!LifeRules.Evaluate(record.State, lifeFacts!).IsActive) return Stop(new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, null, Version));
        if (!IsCurrent(expected)) return Stop(Refused(GameSessionFailure.StaleVersion));
        // The lift, the scripts' revision and the landing's and the fate's.
        if (_revision >= long.MaxValue - 6 - TransferMoveRevisions) return Stop(Refused(GameSessionFailure.RevisionExhausted));
        // A refusal of the throw itself that no script can change is made before anything is lifted, so a refused throw leaves nothing applied and the AI's next try does not run the scripts again.
        var preflight = NpcThrowPreflight(request, generic, struck);
        if (preflight != GameSessionFailure.None) return Stop(Refused(preflight));
        // ARC-MAGIC-5723: the row of an item brought from another map no host reads: its scripts are refused, never skipped.
        if (RowUnread(request.Item, _actor.Map, scripts.Host)) return Stop(Refused(GameSessionFailure.ItemScriptUnsupported));
        // A declined throw's give-back adds the item to the NPC's list again: a full list would leave it on the tile, so it is refused before anything is lifted.
        if (facts.HasScript(SessionScriptPoint.Throw) && _inventory.NpcHeld >= _limits.MaxNpcItems) return Stop(Refused(GameSessionFailure.BudgetExceeded));
        var item = request.Item;
        var map = _actor.Map;
        var failure = LandNpcItem(npc, item, request.ThrowerCell);
        if (failure != GameSessionFailure.None) return Stop(Refused(failure));
        _liftedNpcThrow = item;
        var moved = _revision;
        var runs = new ItemScriptRuns(this, scripts.Host, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [item] = facts.Complexity }) { NpcTriggerer = true };
        bool Over() => IsItemDestroyed(item) || !(Dropped(item) || _inventory.PlacedItem(item) is not null) || _actor.Map != map;
        if (worn && facts.HasScript(SessionScriptPoint.WieldOff)) runs.Run(SessionScriptPoint.WieldOff, item, npc, null);
        if (runs.Failure == GameSessionFailure.None && facts.HasScript(SessionScriptPoint.RemoveItem) && !Over()) runs.Run(SessionScriptPoint.RemoveItem, item, npc, null);
        ScrRunResult? answer = null;
        if (runs.Failure == GameSessionFailure.None && facts.HasScript(SessionScriptPoint.Throw) && !Over()) answer = runs.Run(SessionScriptPoint.Throw, item, npc, null);
        ThrowIfDisposed();
        var planned = runs.Changes;
        var finished = runs.FinishAtLine();
        ThrowIfDisposed();
        if ((_revision != moved || planned) && _revision != long.MaxValue) Revise();
        var ended = finished != GameSessionFailure.None || Over();
        if (ended)
        {
            // What applied stays and the lift is made: the throw ends here with the failure named.
            return Stop(new(GameSessionDisposition.Changed, finished != GameSessionFailure.None ? finished : GameSessionFailure.ItemNotAvailable, null, null, Version)
                { Messages = runs.Messages, EyeCandies = runs.EyeCandies, Scripts = runs.Runs });
        }
        if (answer?.Outcome != ScrOutcome.SkipDefault) return new(null, runs, true);
        // The throw script refused: the item is taken back from the tile (0x4617F0), which sets the NPC's re-wield bit and runs its get (4) and insert-item (21) scripts at their lines.
        var back = PickUpItemByNpc(Version, npc, item, _ => SessionInsertVerdict.Accepted, null, scripts.Host);
        return Stop(new(GameSessionDisposition.Changed, back is { Disposition: GameSessionDisposition.Rejected, Failure: not GameSessionFailure.None and var refused } ? refused : GameSessionFailure.None, null, null, Version)
            { ScriptDeclined = true, Messages = [.. runs.Messages, .. back.Messages], EyeCandies = runs.EyeCandies, Scripts = [.. runs.Runs, .. back.Scripts] });
    }
}
