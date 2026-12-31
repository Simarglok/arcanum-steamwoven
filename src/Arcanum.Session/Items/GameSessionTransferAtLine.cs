using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4396 (ledger IAT22; exe 0x461CA0, 0x466640, 0x467860, 0x467CB0): the hero's item transfers. The original makes the move and only then runs the item's
/// scripts (wield off 25, remove item 28, insert item 21), and a script never undoes a move; so the move is made first and every effect group of
/// each script applies at its line, in action order. The recipient's transfer script (point 32) and the item's get script (point 4) run
/// before the move and keep their effects when the move is refused (IE1).
/// </summary>
public sealed partial class GameSessionOwner
{
    // The revisions the steps of a transfer take at their lines (the gate, the move, the scripts' finish), kept free before the gate runs.
    private const long TransferMoveRevisions = 16;

    /// <summary>
    /// ARC-SCRIPT-4396 (IE1): a move refused after its gate script ran at its line leaves what the gate did (its lines, slots and the effects it collected): they end whole and the session takes a revision, the refusal stays the result's.
    /// </summary>
    private InventoryMutationResult GateKept(ItemScriptRuns gate, InventoryMutationResult refusal)
    {
        var planned = gate.Changes;
        var failure = gate.FinishAtLine();
        ThrowIfDisposed();
        if ((gate.AppliedAtLine || failure == GameSessionFailure.None && planned) && _revision != long.MaxValue) Revise();
        return refusal with { Version = Version, Scripts = gate.Runs, Messages = gate.Messages };
    }

    // Whether the ammunition stack a move was going to merge into is no longer as the checks saw it (a gate script that ran at its line destroyed it or changed its units).
    private bool StackChanged(SessionAmmoRecord? stack) => stack is { } held && (!_inventory.Ammo.TryGetValue(held.Entity, out var now) || now != held);

    // A refusal of the move's own checks that follows an applied line is reported by the caller; this is the end of a move whose steps were all made.
    // moveRevision is the revision the move itself took: when nothing applied after it the move's revision is the move's only one (a take is one revision, as without scripts).
    private InventoryMutationResult AtLineEnded(ItemScriptRuns runs, string? item, SessionInsertVerdict? verdict, ScrRunResult? insertRun, long moveRevision)
    {
        var planned = runs.Changes;
        var failure = runs.FinishAtLine();
        ThrowIfDisposed();
        if ((_revision != moveRevision || planned) && _revision != long.MaxValue) Revise();
        return new(GameSessionDisposition.Changed, failure, item, verdict, Version) { InsertScript = insertRun, Scripts = runs.Runs, Messages = runs.Messages };
    }

    /// <summary>The give or sale of the hero's item into an NPC's or a container's list in the original's order: the move first (the item leaves the hero and its slot, joins the recipient's list or its ammunition stack), then wield off 25
    /// (only a worn item) and remove item 28 with the hero as the triggerer, then insert item 21 with the recipient as the triggerer, each at its line. A script that destroys the item in the recipient's list does so at its line
    /// (the nested destroy runs its own scripts); a script's refusal after lines applied keeps them and the move.</summary>
    private InventoryMutationResult GiveAtLine(string npc, SessionHolderKind kind, string item, (SessionItemKind Kind, SessionPlacedSource Source, SessionMapId? Origin, int Complexity) held, int complexity,
        SessionAmmoRecord? into, bool identify, (bool WieldOff, bool RemoveOwn, bool WieldOn, bool InsertOwn) points, SessionInsertVerdict verdict, ItemScriptRuns? gate, ISessionItemScriptHost scripts, NpcWearer? slotWearer, NpcTakeSpells? spells, int? cell)
    {
        // The move (0x467860 out of the hero, 0x466640 into the recipient).
        if (into is { } target)
        {
            // The merged item is destroyed after its scripts (the original's merge deletes the incoming object last).
            _inventory.JoinUnits(target, _inventory.Ammo[item].Units);
        }
        else
        {
            _equipment.TakeOff(item);
            if (kind == SessionHolderKind.Container)
            {
                _inventory.GiveFromHero(npc, new SessionMadeItem(item, held.Kind, held.Complexity), container: true);
                StoreInsertPlace(npc, item, container: true, cell);
            }
            else
            {
                _inventory.GiveFromHero(npc, new SessionMadeItem(item, held.Kind, held.Complexity), container: false);
                StoreInsertPlace(npc, item, wanted: cell);
                // ARC-WORLD-1284 (VPG1): the insert sets NPC flag 0x40 on the receiver.
                MarkCheckWield(npc);
            }
            if (held.Source != SessionPlacedSource.Made) _inventory.RememberOrigin(item, held.Origin);
            if (identify) _inventory.Identify(item);
        }
        Revise();
        var moved = _revision;
        var items = new Dictionary<string, int>(StringComparer.Ordinal) { [item] = complexity };
        var runs = gate ?? new ItemScriptRuns(this, scripts, _actor.Map.RuntimeMap, items) { WearerOnly = slotWearer is not null };
        if (points.WieldOff) runs.Run(SessionScriptPoint.WieldOff, item, SessionEventKinds.PlayerEntity, null);
        spells?.AfterWieldOff(IsItemDestroyed(item));
        if (runs.Failure == GameSessionFailure.None && points.RemoveOwn && !IsItemDestroyed(item)) runs.Run(SessionScriptPoint.RemoveItem, item, SessionEventKinds.PlayerEntity, null);
        // ARC-UI-2159, ARC-SCRIPT-4094 (IE4): an item sold onto a slot of the merchant's doll is wielded by the merchant (wield on 24, then insert item 21): those runs are the merchant's (its effect list the runs change, its stats they read). The hero's runs end
        // first, so the merchant's read what they left.
        ItemScriptRuns? removal = null;
        if (slotWearer is not null && runs.Failure == GameSessionFailure.None && (points.WieldOn || points.InsertOwn))
        {
            var kept = runs.Changes;
            var failure = runs.FinishAtLine();
            ThrowIfDisposed();
            if (kept && _revision != long.MaxValue) Revise();
            if (failure != GameSessionFailure.None)
            {
                if (into is not null && !IsItemDestroyed(item)) DestroyObject(item);
                return new(GameSessionDisposition.Changed, failure, into?.Entity ?? item, verdict, Version) { Scripts = runs.Runs, Messages = runs.Messages };
            }
            (removal, runs) = (runs, new ItemScriptRuns(this, scripts, _actor.Map.RuntimeMap, items, slotWearer));
            if (points.WieldOn && !IsItemDestroyed(item))
            {
                runs.NpcTriggerer = true;
                runs.Run(SessionScriptPoint.WieldOn, item, npc, null);
            }
        }
        // The insertion's triggerer is the recipient: an NPC reads its own printed line variant; a container is no critter, so its run keeps the hero's reading.
        runs.NpcTriggerer = kind == SessionHolderKind.Npc;
        runs.ItemInNpcList = kind == SessionHolderKind.Npc && into is null ? npc : null;
        ScrRunResult? insertRun = null;
        if (runs.Failure == GameSessionFailure.None && points.InsertOwn && !IsItemDestroyed(item)) insertRun = runs.Run(SessionScriptPoint.InsertItem, item, npc, null);
        ThrowIfDisposed();
        if (into is not null && !IsItemDestroyed(item)) DestroyObject(item);
        if (kind == SessionHolderKind.Npc && FoldKeys(npc, item)) Revise();
        var ended = AtLineEnded(runs, into?.Entity ?? item, verdict, insertRun, moved);
        return removal is null ? ended : ended with { Scripts = [.. removal.Runs, .. ended.Scripts], Messages = [.. removal.Messages, .. ended.Messages] };
    }
}
