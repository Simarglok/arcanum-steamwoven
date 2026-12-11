using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4450 (ledger IAT29): the item scripts of the hero's throw over a host that applies at a line, in the original's order. Contract: docs/world/hero-attack-runtime.md (Throw script), docs/research/ledger/scripts.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    // The lift of a throw that ran its scripts at their lines: the source item (the stack or the gold pile for a split) and the item that is thrown (the made stack of a split, else the source). The throw that follows finds the lift made (SplitForThrow, Throw).
    private (string Source, string Entity)? _liftedThrow;

    /// <summary>
    /// ARC-SCRIPT-4450 (ledger IAT29; exe read 0x573740 → 0x5788C0 → 0x578B80 → 0x578EA0, 0x466E00 → 0x467860, 0x467CB0, 0x43CCA0, 0x4B3C00 → 0x441980, 0x4617F0 → 0x461810 → 0x466640): the original lifts the item first, then the throw runs its script. The lift
    /// takes the item out of its list and its worn place (wield off 25 of a worn place, then remove item 28, the hero as the triggerer, each after the item left), a part of a stack or pile lowers the source (no script of the source) and makes the new object
    /// (no get, no insert), the whole stack or pile destroys the source (its remove item 28 runs, then the new object is made) and the throw script (6) of the lifted item runs last. Here the lift is made as the throw places the item on the hero's tile (the original
    /// holds it on the cursor), the model changes at each step and each script applies every effect group at its line, in action order (<see cref="ItemScriptRuns.AtLine"/>); a later script reads what the earlier ones did. A script never undoes the lift (IAD4): a
    /// run that fails after lines applied, an item a script destroyed or took away, or a hero a script moved to another map ends the throw with the lift made and the failure named. A throw script that answers skip default gives the lifted item back through the pickup's
    /// path (0x4617F0 → 0x461810: the get script 4, the insert check, the insertion at the first cell that fits or into the stack, the insert-item script 21 after it, <see cref="TakePlaced"/>): nothing is thrown, the item is not worn again, and a refusal of the
    /// give-back leaves it on the hero's tile. Not run (the project's limit, ledger #2759): the destroy script (point 2) of a source the lift destroys. Limit: the source's remove item runs while the source is still listed (the original unlinks it first).
    /// </summary>
    private HeroThrowScripted ThrowScriptsAtLine(SessionHeroThrow request, SessionWornItem? worn, IReadOnlyList<int> points, bool split, bool wholeGold, string? splitEntity, bool throwScript, ISessionItemScriptHost scripts)
    {
        var item = request.Item;
        if (_revision >= long.MaxValue - 6 - TransferMoveRevisions) return new(new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, null, Version), null, false);
        var map = _actor.Map;
        var start = _revision;
        var complexity = worn?.Item.MagickTechComplexity ?? (!split && _inventory.Weights.TryGetValue(item, out var weight) ? weight.Complexity : 0);
        var items = new Dictionary<string, int>(StringComparer.Ordinal) { [item] = complexity };
        if (splitEntity is not null) items[splitEntity] = complexity;
        var runs = new ItemScriptRuns(this, scripts, map.RuntimeMap, items) { AtLine = true };
        // The throw's end when a script of the lift or the throw ended it: what applied stays, the lift is made.
        HeroThrowScripted Ended(string thrown, long moveRevision, GameSessionFailure failure, ScrRunResult? answer)
        {
            var planned = runs.Changes;
            var finished = runs.FinishAtLine();
            ThrowIfDisposed();
            if (wholeGold) ForgetHeroGoldSlots();
            if ((_revision != moveRevision || planned) && _revision != long.MaxValue) Revise();
            if (failure == GameSessionFailure.None) failure = finished;
            var gone = IsItemDestroyed(thrown) || _inventory.PlacedItem(thrown) is null || _actor.Map != map;
            if (failure == GameSessionFailure.None && gone) failure = GameSessionFailure.ItemNotAvailable;
            return new(new SessionHeroThrowResult(GameSessionDisposition.Changed, failure, null, Version) { Messages = runs.Messages, EyeCandies = runs.EyeCandies, Scripts = runs.Runs }, null, true);
        }

        string thrown;
        if (split)
        {
            // The whole stack's or pile's lift destroys the source: its remove item (28) runs for it, then the new object is made. A part of it lowers the count and runs none (QW5).
            var wholeStack = wholeGold || item != SessionHeroGrid.GoldEntity && _inventory.Ammo.TryGetValue(item, out var heldStack) && heldStack.Units == request.Count;
            if (wholeStack && StackRemovesOnLift(item, points))
            {
                if (item == SessionHeroGrid.GoldEntity) WithHeroGoldObject(() => runs.Run(SessionScriptPoint.RemoveItem, item, SessionEventKinds.PlayerEntity, null));
                else runs.Run(SessionScriptPoint.RemoveItem, item, SessionEventKinds.PlayerEntity, null);
                                // A source the script took away, or a hero it moved, ends the lift before the new object exists.
                var failed = runs.Failure != GameSessionFailure.None || ThrowSourceGone(item, request, wholeGold) || _actor.Map != map;
                if (failed) return new(EndedWithoutLift(runs, wholeGold, start), null, true);
            }
            thrown = SplitForThrow(item, request.Count!.Value, request.SplitKind!.Value);
            items[thrown] = complexity;
        }
        else thrown = item;
        _liftedThrow = (item, thrown);
        var oldCell = !split && _inventory.Grid.TryGetValue(item, out var cell) ? cell : null;
        // The lift: the item leaves its list or place and lies on the hero's tile (the thrown item's placement, 0x4415C0, no decay).
        PlaceHeroItem(thrown, _actor.Cell, decays: false);
        var moved = _revision;
        if (!split)
        {
            if (worn is not null && points.Contains(SessionScriptPoint.WieldOff)) runs.Run(SessionScriptPoint.WieldOff, thrown, SessionEventKinds.PlayerEntity, null);
            if (runs.Failure == GameSessionFailure.None && points.Contains(SessionScriptPoint.RemoveItem) && !IsItemDestroyed(thrown)) runs.Run(SessionScriptPoint.RemoveItem, thrown, SessionEventKinds.PlayerEntity, null);
        }
        ScrRunResult? answer = null;
        if (runs.Failure == GameSessionFailure.None && throwScript && !IsItemDestroyed(thrown) && (split || (request.ObjectPress ? !HeroDeadNow() : !HeroDownNow())) && _inventory.PlacedItem(thrown) is not null && _actor.Map == map)
            answer = runs.Run(SessionScriptPoint.Throw, thrown, SessionEventKinds.PlayerEntity, null);
        var over = runs.Failure != GameSessionFailure.None || IsItemDestroyed(thrown) || _inventory.PlacedItem(thrown) is null || _actor.Map != map;
        if (over) return Ended(thrown, moved, GameSessionFailure.None, answer);
        // ARC-SCRIPT-4483 (ledger IAT42; 0x54ED30 → 0x54F25B, 0x44D730, 0x424070, 0x435080): a press on an object clears the cursor and pushes the throw goal 37, but a hero the lift killed already runs the dying goal 31 (priority 5), which the
        // push's interrupt cannot end, so the goal is not pushed: no script 6, no throw. The original loses the item then (in no list, off the cursor: a technical bug, fixed in both modes); here it stays on the tile.
        // A knocked-out hero runs a knock-down goal 62 (priority 3) the interrupt ends, so the goal is pushed and the hero throws.
        if (!split && request.ObjectPress && HeroDeadNow()) return Ended(thrown, moved, GameSessionFailure.None, null);
        // ARC-SCRIPT-4478 (ledger IAT34; 0x54DE50, 0x575770 → 0x575930): the press on a location checks the hero after the lift (0x45D790); a hero the wield off or remove item left inactive puts the item back at the click and the throw ends, script 6 never runs.
        // A press on an object checked the hero before the lift and goes on (nothing puts the item back).
        if (!split && !request.ObjectPress && HeroDownNow()) return new(PutBackLifted(request, worn, points, thrown, oldCell, runs, moved, scripts), null, true);
        if (answer?.Outcome != ScrOutcome.SkipDefault)
        {
            // The throw goes on: the scripts' own revision is taken here and the throw runs from the new version.
            var planned = runs.Changes;
            var finished = runs.FinishAtLine();
            ThrowIfDisposed();
            if (wholeGold) ForgetHeroGoldSlots();
            if ((_revision != moved || planned) && _revision != long.MaxValue) Revise();
            if (finished != GameSessionFailure.None) return new(new SessionHeroThrowResult(GameSessionDisposition.Changed, finished, null, Version) { Messages = runs.Messages, EyeCandies = runs.EyeCandies, Scripts = runs.Runs }, null, true);
            return new(null, runs, true);
        }
        // ARC-COMBAT-2183: the throw script refused. The runs end whole, then the lifted item is given back (0x4617F0 → 0x461810 → 0x466640); a get script (4) of it runs first, the insert-item script (21) after the insertion.
        var plannedBack = runs.Changes;
        var finishedBack = runs.FinishAtLine();
        ThrowIfDisposed();
        if (wholeGold) ForgetHeroGoldSlots();
        if ((_revision != moved || plannedBack) && _revision != long.MaxValue) Revise();
        var back = _inventory.PlacedItem(thrown) is { } placed && finishedBack == GameSessionFailure.None
            ? item == SessionHeroGrid.GoldEntity ? GiveBackGoldAtLine(placed, scripts) : TakePlaced(placed, _ => SessionInsertVerdict.Accepted, scripts)
            : (InventoryMutationResult?)null;
        var failure = finishedBack != GameSessionFailure.None ? finishedBack
            : back is { Disposition: GameSessionDisposition.Rejected, Failure: not GameSessionFailure.None } refused ? refused.Failure : GameSessionFailure.None;
        return new(new SessionHeroThrowResult(GameSessionDisposition.Changed, failure, null, Version)
            { ScriptDeclined = true, Messages = [.. runs.Messages, .. back?.Messages ?? []], EyeCandies = runs.EyeCandies, Scripts = [.. runs.Runs, .. back?.Scripts ?? []] }, null, true);
    }

    // The hero as the click's check sees it (0x45D790): dead (hit points below 1) or knocked out (fatigue below 1); the other inactive states (stunned, paralysed) are not part of that check.
    private bool HeroDeadNow() { var life = _life.Hero!.Value.State; return LifeRules.Evaluate(life, HeroLifeFacts(life)).IsDead; }

    private bool HeroDownNow() { var life = _life.Hero!.Value.State; var status = LifeRules.Evaluate(life, HeroLifeFacts(life)); return status.IsDead || status.IsUnconscious; }

    /// <summary>
    /// ARC-SCRIPT-4478 (ledger IAT34; exe 0x54DE50 → 0x575770 → 0x575930 → 0x466640, 0x4649C0, 0x466510, 0x4677B0, 0x575BE0 → 0x466E50): the lifted item of a press on a location whose lift left the hero inactive goes back at the click. A worn item whose slot is empty is worn again
    /// there (wield on 24, then insert item 21: the lift's own wield off and remove item do not run again); else the item goes into its old pack cell when it is free or the first cell that fits (insert item 21 only); else it stays on the tile (the drop's junk pile and decay, no script).
    /// No get 4, no insert-check script, no throw script 6; the dead hero's 24 and 21 run as well (the original has no check there). Limits: the old location of a hotkey-bar item (2000+) is not modelled, and the original's carry-weight refusal of the first-fit insert check (0x466510) is not modelled.
    /// </summary>
    private SessionHeroThrowResult PutBackLifted(SessionHeroThrow request, SessionWornItem? worn, IReadOnlyList<int> points, string thrown, SessionHeroGridItem? oldCell, ItemScriptRuns lift, long moved, ISessionItemScriptHost scripts)
    {
        var planned = lift.Changes;
        var finished = lift.FinishAtLine();
        ThrowIfDisposed();
        if ((_revision != moved || planned) && _revision != long.MaxValue) Revise();
        var failure = finished;
        ItemScriptRuns? back = null;
        if (failure == GameSessionFailure.None && !IsItemDestroyed(thrown) && _inventory.PlacedItem(thrown) is { } placed && placed.Map == _actor.Map && _revision < long.MaxValue - EquipmentMoveRevisions)
        {
            var complexity = worn?.Item.MagickTechComplexity ?? _inventory.PlacedComplexity(placed);
            back = new ItemScriptRuns(this, scripts, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [thrown] = complexity }) { AtLine = true };
            if (worn is not null && !_equipment.Worn.ContainsKey(worn.Slot))
            {
                _inventory.Return(placed);
                _equipment.Worn[worn.Slot] = worn;
                Revise();
                InsertionRuns(back, thrown, worn.ScriptPoints, wield: true);
            }
            else if (oldCell is not null && GridCellsFree(oldCell.Cells, thrown) || HeroGridRoom(thrown, null))
            {
                _inventory.Return(placed);
                if (oldCell is not null && GridCellsFree(oldCell.Cells, thrown)) _inventory.Grid[thrown] = oldCell;
                else PlaceInGrid(thrown, null);
                Revise();
                InsertionRuns(back, thrown, worn?.ScriptPoints ?? points, wield: false);
            }
            else
            {
                SettleDrop(thrown, placed.Map, placed.Cell);
                ScheduleDecay(thrown, placed.Map);
                Revise();
            }
            var end = back.FinishAtLine();
            ThrowIfDisposed();
            if (_revision != long.MaxValue) Revise();
            failure = end;
        }
        return new SessionHeroThrowResult(GameSessionDisposition.Changed, failure, null, Version)
            { ScriptDeclined = true, Messages = [.. lift.Messages, .. back?.Messages ?? []], EyeCandies = lift.EyeCandies, Scripts = [.. lift.Runs, .. back?.Runs ?? []] };
    }

    // Whether the source of a whole split is no longer in the hero's hands after its remove-item script ran at its line (the script destroyed it or gave it away).
    private bool ThrowSourceGone(string item, SessionHeroThrow request, bool wholeGold) =>
        wholeGold ? _inventory.Gold < request.Count : IsItemDestroyed(item) || !_inventory.Ammo.TryGetValue(item, out var stack) || stack.Units < request.Count;

    // The end of a lift whose source's remove-item run failed or took the source away: nothing was made, what applied stays.
    private SessionHeroThrowResult EndedWithoutLift(ItemScriptRuns runs, bool wholeGold, long moveRevision)
    {
        var planned = runs.Changes;
        var finished = runs.FinishAtLine();
        ThrowIfDisposed();
        if (wholeGold) ForgetHeroGoldSlots();
        if ((_revision != moveRevision || planned) && _revision != long.MaxValue) Revise();
        var changed = _revision != moveRevision;
        return new SessionHeroThrowResult(changed ? GameSessionDisposition.Changed : GameSessionDisposition.Rejected, finished != GameSessionFailure.None ? finished : GameSessionFailure.ItemNotAvailable, null, Version)
            { Messages = runs.Messages, EyeCandies = runs.EyeCandies, Scripts = runs.Runs };
    }

    /// <summary>
    /// ARC-SCRIPT-4450 (0x461810 → 0x466640): the give-back of a lifted gold pile. The pickup's gold path (<see cref="TakePlacedGold"/>) runs no script, but the original's insertion runs the lifted object's insert-item script (21) after the coins joined; the object then stays
    /// as the hero's pile (nothing to merge into) or is destroyed after the merge. Here the coins are the session's counter, so the lifted pile joins the hero's list first and answers its insert-item run, then its coins merge into the counter and it is destroyed (a limit
    /// of the counter model: the run reads the hero's other coins without the lifted ones). A hero with no pile and no free grid place refuses it (the pile stays on the tile).
    /// </summary>
    private InventoryMutationResult GiveBackGoldAtLine(SessionPlacedItem placed, ISessionItemScriptHost scripts)
    {
        if (_hero is null || !_inventory.Piles.TryGetValue(placed.Entity, out var coins)) return RejectItem(GameSessionFailure.ItemNotAvailable);
        if ((long)_inventory.Gold + coins > int.MaxValue || !_durability.Records.ContainsKey(placed.Entity) && _durability.Count >= _limits.MaxDurabilityRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (HeroGoldNeedsGround()) return RejectItem(GameSessionFailure.InsertRefused, SessionInsertVerdict.NoRoom);
        var runs = PileHasAt(placed.Entity, SessionScriptPoint.InsertItem)
            ? new ItemScriptRuns(this, scripts, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [placed.Entity] = 0 }) { AtLine = true } : null;
        _inventory.Return(placed);
        Revise();
        var moved = _revision;
        ScrRunResult? insertRun = runs?.Run(SessionScriptPoint.InsertItem, placed.Entity, SessionEventKinds.PlayerEntity, null);
        ThrowIfDisposed();
        if (!IsItemDestroyed(placed.Entity) && _inventory.Piles.TryGetValue(placed.Entity, out var left))
        {
            _inventory.Gold += left;
            DestroyObject(placed.Entity);
        }
        if (runs is null) { Revise(); return new(GameSessionDisposition.Changed, GameSessionFailure.None, placed.Entity, null, Version); }
        return AtLineEnded(runs, placed.Entity, null, insertRun, moved);
    }
}
