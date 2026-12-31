using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SCRIPT-5456 (ledger TK5; exe 0x4617F0 → 0x461CA0, 0x467860, 0x466640): an NPC's item goes to another NPC, as the dialog's non-negative <c>IN</c> moves the item of the first follower that holds it: the one transfer of the original
    /// with an NPC at both ends. In its order: the recipient's transfer script (32: the giver triggers, the recipient is the attachee, the item the extra; skip default is <see cref="InventoryMutationResult.DeclinedBy"/>), the no-drop
    /// check (<see cref="GameSessionFailure.ItemNotDroppable"/>, with no message: neither end is the PC), the host's insert check (<see cref="GameSessionFailure.InsertRefused"/>), the whole item out of the giver's list, off its slot when
    /// it is worn, and to the end of the recipient's, unworn, both marked to re-wield (flag 0x40), then the item's scripts at their lines: wield off 25 (a worn item) and remove item 28 with the giver as the triggerer, insert item 21 with
    /// the recipient. The item's spell steps go through <see cref="StandingItemTriggers"/>: the unwear of a worn item before it leaves, the removal after the move.
    /// Refused before any effect: an invalid input or the same NPC twice (<see cref="GameSessionFailure.InvalidItem"/>), the version, an NPC the session does not know (<see cref="GameSessionFailure.UnknownHolder"/>), an item not in the giver's list
    /// (<see cref="GameSessionFailure.ItemNotAvailable"/>), gold or ammunition, which merges in the recipient's list and which no installed reply takes (<see cref="GameSessionFailure.ItemTypeUnsupported"/>), a script without a host
    /// that runs it, an item with spell runs and no trigger host, a full list or store, the revision. One revision when no script runs.
    /// </summary>
    /// <param name="npcWearer">The giver as the wearer of a worn item's wield-off script (<see cref="TakeItemFromNpc"/>'s).</param>
    public InventoryMutationResult HandItemBetweenNpcs(GameSessionVersion expected, string from, string to, string item, SessionInsertCheck insertCheck,
        ISessionItemScriptHost? scripts = null, SessionNpcWieldScripts? npcWearer = null)
    {
        var result = HandOver(expected, from, to, item, insertCheck, scripts, npcWearer, out var gate);
        // ARC-SCRIPT-4396 (IE1): a gate script that ran at its line keeps its effects when the move is refused after it.
        return gate is not null && result.Disposition == GameSessionDisposition.Rejected ? GateKept(gate, result) : result;
    }

    private InventoryMutationResult HandOver(GameSessionVersion expected, string from, string to, string item, SessionInsertCheck insertCheck,
        ISessionItemScriptHost? scripts, SessionNpcWieldScripts? npcWearer, out ItemScriptRuns? gate)
    {
        gate = null;
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(insertCheck);
        if (!SessionValidation.Entity(from) || !SessionValidation.Entity(to) || !SessionValidation.Entity(item) || from == to) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (!KnownNpc(to) || !NpcHolderSeed(from, out _, out var seed, out _)) return RejectItem(GameSessionFailure.UnknownHolder);
        SessionInventoryItem? Held() => QueryHolderItems(from)?.FirstOrDefault(listed => listed.Entity == item) is { Entity: not null } listed ? listed : null;
        if (Held() is not { } held) return RejectItem(GameSessionFailure.ItemNotAvailable);
        if (held.Facts.Kind.Type is SessionItemType.Gold or SessionItemType.Ammo) return RejectItem(GameSessionFailure.ItemTypeUnsupported);
        var transfer = HolderHasScript(to, SessionHolderKind.Npc, SessionScriptPoint.Transfer);
        if (transfer && (scripts is null || !HostAnswersHolderScript(scripts, to, SessionHolderKind.Npc, SessionScriptPoint.Transfer))) return RejectItem(GameSessionFailure.HolderScriptUnsupported);
        var worn = held.Facts.Worn;
        var facts = WithMoveScripts(item, held.Facts, scripts);
        if (worn) facts = WithWieldScripts(item, facts, scripts) with { InventoryLocation = -1 };
        var (wieldOff, removeOwn, insertOwn) = (worn && facts.HasScript(SessionScriptPoint.WieldOff), facts.HasScript(SessionScriptPoint.RemoveItem), facts.HasScript(SessionScriptPoint.InsertItem));
        var scripted = wieldOff || removeOwn || insertOwn;
        // The script host answers for the shown map's rows and the carried ones it reads; a script it cannot reach is never skipped.
        if (scripted && (scripts is null || RowUnread(item, _actor.Map, scripts))) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        var triggers = Asked(StandingItemTriggers, nameof(StandingItemTriggers));
        if (triggers is null && HasItemRuns(item)) return RejectItem(GameSessionFailure.ItemEffectUnsupported);
        if (HolderMoveBudget(from, to, SessionHolderKind.Npc, item, held.Facts.Kind.Type, worn) is { } full) return RejectItem(full);
        // The revisions of the item's spell steps and scripts stay free, so the move never ends half made.
        if (_revision >= long.MaxValue - (scripted || transfer || triggers is not null ? 64 + TransferMoveRevisions : 1)) return RejectItem(GameSessionFailure.RevisionExhausted);
        var map = _actor.Map;
        ItemScriptRuns? runs = null;
        if (transfer || scripted)
        {
            // The giver is the wearer of a worn item's wield-off run when the host gives its context, as in Take.
            var wearer = wieldOff && npcWearer is not null ? new NpcWearer(from, npcWearer.Target, NpcStatsOverSheet(from, npcWearer.Stored)) : null;
            runs = new ItemScriptRuns(this, scripts!, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [item] = facts.Complexity }, wearer) { NpcTriggerer = true };
        }
        if (transfer)
        {
            gate = runs;
            var answer = runs!.Run(SessionScriptPoint.Transfer, to, from, item);
            ThrowIfDisposed();
            if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure) with { Scripts = runs.Runs };
            if (answer?.Outcome == ScrOutcome.SkipDefault) return Declined(SessionScriptPoint.Transfer, runs);
            // A gate that took the item away or moved the hero to another map ends the move.
            if (Held() is not { } still || still.Facts.Worn != worn || _actor.Map != map || HolderMoveBudget(from, to, SessionHolderKind.Npc, item, held.Facts.Kind.Type, worn) is not null) return RejectItem(GameSessionFailure.ItemNotAvailable) with { Scripts = runs.Runs };
        }
        InventoryMutationResult Refuse(GameSessionFailure failure, SessionInsertVerdict? verdict = null) => RejectItem(failure, verdict) with { Scripts = runs?.Runs ?? [] };
        if (HolderItemNoDrop(ItemRows(item, seed), held)) return Refuse(GameSessionFailure.ItemNotDroppable);
        var (revision, seeds) = (_revision, _inventory.SeedGeneration);
        var verdict = insertCheck(new SessionInventoryItem(item, facts));
        ThrowIfDisposed();
        if (_revision != revision || _inventory.SeedGeneration != seeds) return Refuse(GameSessionFailure.StaleVersion, verdict);
        if (verdict != SessionInsertVerdict.Accepted) return Refuse(GameSessionFailure.InsertRefused, verdict);
        if (worn && triggers is not null)
        {
            // The unwear executor (0x4CBFC0) comes before the scripts and while the item is still the giver's, as in the take-off.
            triggers.Withdraw(Arcanum.Simulation.Magic.ItemSpellTriggerRules.Unwear, item, from);
            ThrowIfDisposed();
            if (Held() is not { Facts.Worn: true } || _actor.Map != map) return Refuse(GameSessionFailure.StaleVersion, verdict);
        }
        ApplyHolderMove(from, to, SessionHolderKind.Npc, item, held.Facts, worn);
        Revise();
        var moved = _revision;
        InventoryMutationResult ended;
        if (runs is null) ended = new(GameSessionDisposition.Changed, GameSessionFailure.None, item, verdict, Version);
        else
        {
            ScrRunResult? insertRun = null;
            if (wieldOff) runs.Run(SessionScriptPoint.WieldOff, item, from, null);
            if (runs.Failure == GameSessionFailure.None && removeOwn && !IsItemDestroyed(item)) runs.Run(SessionScriptPoint.RemoveItem, item, from, null);
            runs.ItemInNpcList = to;
            if (runs.Failure == GameSessionFailure.None && insertOwn && !IsItemDestroyed(item)) insertRun = runs.Run(SessionScriptPoint.InsertItem, item, to, null);
            ThrowIfDisposed();
            ended = AtLineEnded(runs, item, verdict, insertRun, moved);
        }
        if (triggers is null) return ended;
        var spells = triggers.Remove(item, from);
        ThrowIfDisposed();
        return ended with { ItemSpells = [spells], Version = Version };
    }

    /// <summary>
    /// ARC-SCRIPT-5456 (ledger TK2, TK5: the fallback never looks at who gave the item): <see cref="SettleRefusedHandover"/> for the item of a follower whose hand-over did not end with the NPC: laid on <paramref name="placeAt"/> on the
    /// actor's map, or destroyed (null). Refused before any effect: an invalid input, the version, an item not in the follower's list, one whose removal has a script <paramref name="scripts"/> cannot run (<see cref="GameSessionFailure.ItemScriptUnsupported"/>)
    /// or that is the source of a spell run without the standing executors (<see cref="GameSessionFailure.ItemEffectUnsupported"/>), a kind the ground does not hold, a cell it cannot hold, a full store, the revision. The removal's steps are the hero's, with the follower as the holder
    /// and the triggerer, and mark it to re-wield (flag 0x40) whether it wore the item or not. One revision, and those of the spell steps and scripts.
    /// </summary>
    internal InventoryMutationResult SettleRefusedHandoverOf(GameSessionVersion expected, string from, string item, Arcanum.Simulation.Movement.CellCoord? placeAt, ISessionItemScriptHost? scripts, SessionNpcWieldScripts? npcWearer = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(from) || !SessionValidation.Entity(item)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        SessionInventoryItem? Held() => QueryHolderItems(from)?.FirstOrDefault(listed => listed.Entity == item) is { Entity: not null } listed ? listed : null;
        if (!NpcHolderSeed(from, out _, out _, out _) || Held() is not { } held) return RejectItem(GameSessionFailure.ItemNotAvailable);
        var worn = held.Facts.Worn;
        var facts = WithMoveScripts(item, held.Facts, scripts);
        if (worn) facts = WithWieldScripts(item, facts, scripts);
        if (worn && !_inventory.CanDress(from)) return RejectItem(GameSessionFailure.BudgetExceeded);
        SessionPlacedItem? ground = null;
        if (placeAt is null && !_durability.Records.ContainsKey(item) && _durability.Count >= _limits.MaxDurabilityRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (placeAt is { } cell && !DropCellFits(cell)) return RejectItem(GameSessionFailure.DropTileUnfit);
        if (placeAt is { } at && GroundRecordOf(from, item, held.Facts, at, out ground) is { } full) return RejectItem(full);
        var wieldOff = worn && facts.HasScript(SessionScriptPoint.WieldOff);
        var removal = new RefusedRemoval(item, from, from, worn, wieldOff, facts.HasScript(SessionScriptPoint.RemoveItem), facts.Complexity)
        {
            Gone = () => Held() is null,
            TakeOff = () => UnwearNpcItem(from, item),
            Unlisted = () => MarkCheckWield(from),
        };
        return SettleRemoved(removal, scripts, wieldOff && npcWearer is not null ? new(from, npcWearer.Target, NpcStatsOverSheet(from, npcWearer.Stored)) : null, () =>
        {
            if (ground is null) DestroyObject(item);
            else
            {
                LayNpcItem(from, Held()!.Facts, ground);
                SettleDrop(item, _actor.Map, ground.Cell);
                ScheduleDecay(item, _actor.Map);
            }
            Revise();
        });
    }

    // The ground record an item of an NPC's list gets when it leaves the list for a cell of the actor's map without a map change of its own seed (a hand-over's fallback, ARC-MAGIC-5723 a throw), or why it cannot have one. A later pickup and a save
    // read it: a map item or one the hero gave returns to the hero's lists it came from, a made one is a created item.
    private GameSessionFailure? GroundRecordOf(string from, string item, SessionItemFacts facts, Arcanum.Simulation.Movement.CellCoord cell, out SessionPlacedItem? ground)
    {
        ground = null;
        if (!NpcHolderSeed(from, out var origin, out _, out _)) return GameSessionFailure.ItemNotAvailable;
        var added = _inventory.AddedTo(from).FirstOrDefault(entry => entry.Entity == item);
        var (source, came) = added.Entity is null ? (SessionPlacedSource.Pc, origin) : _inventory.Hero.GivenOf(item) is { } given
            ? (given.Origin is null ? SessionPlacedSource.Kit : SessionPlacedSource.Pc, given.Origin) : (SessionPlacedSource.Created, (SessionMapId?)null);
        if (_hero is null || !InventoryDomain.Admitted(facts.Kind.Type) || facts.Kind.Type is SessionItemType.Gold or SessionItemType.Ammo || source == SessionPlacedSource.Created && SessionMadeItem.Number(item) is null)
            return GameSessionFailure.ItemTypeUnsupported;
        if (source == SessionPlacedSource.Created ? _inventory.Created >= _limits.MaxCreatedItems : _inventory.Held >= _limits.MaxPcItems) return GameSessionFailure.BudgetExceeded;
        ground = new(item, facts.Kind, source, came, _actor.Map, cell, source == SessionPlacedSource.Created ? added.Complexity : 0);
        return null;
    }

    // The item leaves the NPC's list (and its slot) and lies where the record says; no revision, no junk pile and no decay of its own.
    private void LayNpcItem(string from, SessionItemFacts facts, SessionPlacedItem ground)
    {
        var item = ground.Entity;
        if (facts.Worn) UnwearNpcItem(from, item);
        if (_inventory.NpcOf(item) is null) _inventory.LayFromMap(ground, facts.WeightFacts);
        else _inventory.LayFromHolder(ground);
    }

    // The seed whose row holds an item's own flags: for an item the hero gave or a hand-over moved, the map's it came from; else the holder's.
    private InventoryDomain.Seed ItemRows(string item, InventoryDomain.Seed seed) =>
        _inventory.NpcOf(item) is not null && _inventory.Hero.GivenOf(item)?.Origin is { } origin && _inventory.Seeds.TryGetValue(origin, out var came) ? came : seed;

    // The budgets of a move between two holders neither of which is the hero: the new holder's list, the store of added items (a seed item takes a new entry, an added one moves its own) and, for a worn item of an NPC the session never
    // dressed, the worn record its take-off needs.
    private GameSessionFailure? HolderMoveBudget(string from, string to, SessionHolderKind kind, string item, SessionItemType type, bool worn) =>
        kind == SessionHolderKind.Npc && KeyFoldRefusal(to, item, type) is not GameSessionFailure.None and var unfolded ? unfolded :
        _inventory.AddedTo(to).Count + SeedItemCount(to, kind) >= SessionMapInventorySeed.MaxListLength
        || _inventory.NpcOf(item) is null && _inventory.NpcHeld >= _limits.MaxNpcItems
        || worn && !_inventory.CanDress(from)
            ? GameSessionFailure.BudgetExceeded : null;

    // The removal from an NPC's list (0x467860) and the insertion at the end of another holder's (0x466640), without a revision: the caller checked everything. facts are the item's as the giver's list shows them.
    private void ApplyHolderMove(string from, string to, SessionHolderKind kind, string item, SessionItemFacts facts, bool worn)
    {
        if (worn) UnwearNpcItem(from, item);
        var added = _inventory.AddedTo(from).FirstOrDefault(entry => entry.Entity == item);
        if (added.Entity is null)
        {
            // A seed item stays taken (no seed shows it), keeps its weight facts and remembers the map it came from, as an NPC's pickup records it.
            if (!NpcHolderSeed(from, out var map, out _, out _)) throw new InvalidOperationException("HOLDER_MOVE_GIVER_UNSEEDED");
            _inventory.TakeFromMapForHolder(item, map, facts.WeightFacts);
            added = new SessionMadeItem(item, facts.Kind, 0);
        }
        else _inventory.RemoveFromNpc(item);
        if (kind == SessionHolderKind.Container) _inventory.AddToContainer(to, added);
        else _inventory.AddToNpc(to, added);
        StoreInsertPlace(to, item, container: kind == SessionHolderKind.Container);
        _mapPiles.Entered(to, item);
        MarkCheckWield(from);
        if (kind != SessionHolderKind.Npc) return;
        MarkCheckWield(to);
        // Bound: the original folds a key after the item's scripts; no installed key that is handed over has a remove-item or insert-item script.
        FoldKeys(to, item);
    }
}
