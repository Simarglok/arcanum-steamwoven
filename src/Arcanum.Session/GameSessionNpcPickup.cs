using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>
/// ARC-AI-1309: an NPC's ground pickup (the pickup goal's end 0x42A9B0 → 0x42AA70 → the transfer 0x4617F0 with the NPC as the new parent). Contract:
/// docs/world/ai-support.md, docs/world/inventory-runtime.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-AI-1309 (0x4617F0 with an NPC as the new parent, ledger NP1–NP4): moves an item lying on the shown map to the end of the NPC's list: a map seed's loose item (its own cell, a spilled container's,
    /// a critical's drop, a push's cell), one of the hero's placed items or a script-made one, or an item of a junk pile of the map (the pile's own item leaves it and its decay ends). The item keeps its
    /// entity: a seed item stays taken from its seed and joins the NPC's added items, it and the hero's kit or taken item are recorded as given (<see cref="QueryGivenItems"/>; a seed item with the shown map as its origin, the
    /// record a saved NPC list needs for an item that is no made one) so the hero's loot of it returns it to the list it came from, as <see cref="GiveItemToNpc"/> does. Ammunition merges into the NPC's first stack of its prototype (its units added, the item deleted, AM1). The insert sets the NPC's re-wield bit
    /// (NPC flag 0x40, <see cref="Arcanum.Simulation.Ai.DangerFlags.CheckWield"/>) unless it merged. One revision. Refused before any effect: an invalid input
    /// (<see cref="GameSessionFailure.InvalidItem"/>), the version, an NPC the session does not know (<see cref="GameSessionFailure.UnknownHolder"/>), an item that is not on the ground or in a pile of the shown map,
    /// in flight or destroyed (<see cref="GameSessionFailure.ItemNotAvailable"/>), gold or keys (<see cref="GameSessionFailure.ItemTypeUnsupported"/>: the lists do not admit them), an item with a get or insert-item
    /// script, which the session does not run for an NPC (<see cref="GameSessionFailure.ItemScriptUnsupported"/>), a full list, store or ammunition budget or a sum past 32 bits
    /// (<see cref="GameSessionFailure.BudgetExceeded"/>), the revision, the host's verdict (<see cref="GameSessionFailure.InsertRefused"/>; a call back into the owner from it is
    /// <see cref="GameSessionFailure.StaleVersion"/>). ARC-AI-1486: <paramref name="mapPile"/> names a standing junk pile of the map's data (a container holder of the actor's map's seed, <see cref="SessionObjectBaseline.JunkPile"/>)
    /// the item lies in, a seed item of its list that is still there (<see cref="GameSessionFailure.InvalidObject"/> for a target that is no junk pile, <see cref="GameSessionFailure.UnknownHolder"/> for a container the seed
    /// does not have, <see cref="GameSessionFailure.ItemNotAvailable"/> for an item that is not in its list or a pile that is gone); the item then leaves that list like a loose seed item leaves the ground. A junk pile the item
    /// leaves, the session's or the map's, is checked as the removal does (0x467860 at 0x467C26, JP5): left with one item or none it dissolves at once (the last item is dropped again with a new decay event); the host has
    /// tested that no container's loot window is open (the goal's end 0x42AA70 reads the switch), so the check is never held back here. A pile of the map's data goes as a map change, which takes a revision of its own.
    /// ARC-AI-1655 (0x461810, 0x466640 end, ledger NL5/NL6): an item with a get (4) or insert-item (21) script needs <paramref name="scripts"/> (the shown map's item script host); without one it is refused as above. With one the original's order is
    /// kept: the get script runs first with the NPC as the triggerer and the item as the attachee, before the insert check, and a skip-default answer leaves the item where it lies (<see cref="InventoryMutationResult.DeclinedBy"/>, nothing moved,
    /// what the run did kept as in <see cref="Declined"/>); after the insertion the insert-item script runs (<see cref="InventoryMutationResult.InsertScript"/>, its result ignored, an ammunition item merged into a stack included) and a
    /// line it prints is in <see cref="InventoryMutationResult.Messages"/> (the original posts it to the message window whoever picks the item up). The runs are under <see cref="SessionItemScripts.Admission"/>; a run the session cannot apply
    /// (a script outside the set, an effect or an object other than the hero's and the move's items, a line that differs by gender, whose NPC's gender is not read) refuses the pickup before any effect
    /// (<see cref="GameSessionFailure.ItemScriptUnsupported"/> or the run's own failure), the way the hero's pickup refuses it. The script host answers for the shown map's rows, so an item whose script row is another map's seed row is refused.
    /// The room test of the NPC's grid is the host's verdict (ARC-AI-1654, <see cref="QueryHolderRoom"/>). NOT READY: the item's pickup spell executor (0x4CBAA0, not run for an NPC) and the item sound of a local picker. ARC-SCRIPT-4002: the get and insert-item points a made or kit item kept or inherits run as a map item's do.
    /// </summary>
    public InventoryMutationResult PickUpItemByNpc(GameSessionVersion expected, string npc, string item, SessionInsertCheck insertCheck, SessionObjectTarget? mapPile = null, ISessionItemScriptHost? scripts = null)
    {
        var result = PickUpByNpcMove(expected, npc, item, insertCheck, mapPile, scripts, out var gate);
        // ARC-SCRIPT-4396 (IE1): a get script that ran at its line keeps its effects when the pickup is refused after it.
        return gate is not null && result.Disposition == GameSessionDisposition.Rejected ? GateKept(gate, result) : result;
    }

    private InventoryMutationResult PickUpByNpcMove(GameSessionVersion expected, string npc, string item, SessionInsertCheck insertCheck, SessionObjectTarget? mapPile, ISessionItemScriptHost? scripts,
        out ItemScriptRuns? gateAtLine)
    {
        gateAtLine = null;
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(insertCheck);
        if (!SessionValidation.Entity(npc) || npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) || !SessionValidation.Entity(item))
            return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (!KnownNpc(npc)) return RejectItem(GameSessionFailure.UnknownHolder);
        if (_durability.Destroyed.Contains(item) || ItemInFlight(item)) return RejectItem(GameSessionFailure.ItemNotAvailable);
        // ARC-AI-1486: an item of a junk pile of the map's data (a standing container of prototype 3043 the host names by its target) leaves that container's list; its seed holder is read here.
        SessionSeedHolder? mapPileHolder = null;
        if (mapPile is not null)
        {
            if (!ValidObject(mapPile) || mapPile.Baseline.Kind != DamageableObjectKind.Container || !mapPile.Baseline.JunkPile) return RejectItem(GameSessionFailure.InvalidObject);
            if (mapPile.Map != _actor.Map || !_inventory.Seeds.TryGetValue(mapPile.Map, out var pileSeed) || !pileSeed.Holders.TryGetValue(mapPile.Entity, out mapPileHolder) ||
                mapPileHolder.Kind != SessionHolderKind.Container)
                return RejectItem(GameSessionFailure.UnknownHolder);
            if (ObjectState(mapPile).Condition != SessionObjectCondition.Whole || !mapPileHolder.Items.Contains(item, StringComparer.Ordinal) || _inventory.Taken.Contains(item) || Dropped(item))
                return RejectItem(GameSessionFailure.ItemNotAvailable);
        }
        var pile = _inventory.Objects.PileOf(item);
        if (pile is not null && pile.Map != _actor.Map) return RejectItem(GameSessionFailure.ItemNotAvailable);
        // What lies there: the hero's or a script's placed item, or a seed item that is loose and not taken.
        SessionItemFacts facts;
        SessionItemFacts? scriptFacts = null;
        var placed = _inventory.PlacedItem(item);
        if (placed is not null)
        {
            if (placed.Map != _actor.Map) return RejectItem(GameSessionFailure.ItemNotAvailable);
            facts = _inventory.WithAmmo(item, InventoryDomain.MadeFacts(placed.Kind, _inventory.PlacedComplexity(placed)));
            // The scripts of a placed item are its origin seed row's (and, below, the slots a kit or made item kept or inherits).
            if (placed.Origin is { } origin && _inventory.Seeds.TryGetValue(origin, out var originSeed) && originSeed.Items.TryGetValue(item, out var listed))
            {
                // The script host answers for the shown map's rows (ARC-DEV-087): an item whose script row is another map's is not run, so it is refused.
                if (origin != _actor.Map && !ReadsCarriedRow(item, scripts))
                {
                    if (HasLiveScript(item, listed.Facts, SessionScriptPoint.Get) || HasLiveScript(item, listed.Facts, SessionScriptPoint.InsertItem))
                        return RejectItem(GameSessionFailure.ItemScriptUnsupported);
                }
                // The row's live points: out of a junk pile its remove-item script keeps the earlier handling (#4013), as a map pile's item does below.
                else scriptFacts = listed.Facts with { ScriptPoints = [.. listed.Facts.ScriptPoints.Where(point => HasLiveScript(item, listed.Facts, point))] };
            }
        }
        else
        {
            if (!_inventory.Seeds.TryGetValue(_actor.Map, out var seed)) return RejectItem(GameSessionFailure.InventoryUnavailable);
            if (!seed.Items.TryGetValue(item, out var row) || _inventory.Taken.Contains(item) || mapPile is null && LooseCell(_actor.Map, seed, item) is null)
                return RejectItem(GameSessionFailure.ItemNotAvailable);
            facts = _inventory.WithAmmo(item, row.Facts);
            scriptFacts = row.Facts;
            if (pile is not null && LooseCell(_actor.Map, seed, item) != pile.Cell) return RejectItem(GameSessionFailure.ItemNotAvailable);
        }
        if (pile is not null && !pile.Items.Any(entry => entry.Entity == item)) return RejectItem(GameSessionFailure.ItemNotAvailable);
        if (!InventoryDomain.Admitted(facts.Kind.Type)) return RejectItem(GameSessionFailure.ItemTypeUnsupported);
        // ARC-SCRIPT-4002: and the points a made or kit item kept or inherits, run unless the item's row is another map's. Out of a junk pile the take is a transfer from a holder (0x461CA0): the removal's
        // remove-item script with the pile as the triggerer instead of a known get script (a map row's points keep their earlier handling, #4013).
        var pileEntity = pile?.Entity ?? mapPile?.Entity;
        var scripted = WithMoveScripts(item, scriptFacts ?? facts, scripts);
        var hasGet = (pileEntity is null ? scripted : scriptFacts)?.HasScript(SessionScriptPoint.Get) == true;
        // ARC-SCRIPT-4017: a carried row the host reads is a map row too, also while its seed is not attached.
        var mapRemove = scriptFacts?.HasScript(SessionScriptPoint.RemoveItem) == true || pileEntity is not null && scripts?.CarriedRowPoints(item)?.Contains(SessionScriptPoint.RemoveItem) == true;
        var hasRemove = pileEntity is not null && scripted.HasScript(SessionScriptPoint.RemoveItem) && !mapRemove;
        var hasInsert = scripted.HasScript(SessionScriptPoint.InsertItem);
        var any = hasGet || hasRemove || hasInsert;
        if (any && ItemRowOfOtherMap(item, scripts)) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        if (any && scripts is null) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        // Ammunition merges into the NPC's stack of the prototype (AM1), else it enters the list as a stack of its own.
        SessionAmmoRecord? ammo = null, into = null;
        if (facts.Kind.Type == SessionItemType.Ammo)
        {
            if (AmmoOf(item, facts) is not { } brought) return RejectItem(GameSessionFailure.InvalidItem);
            ammo = brought;
            into = NpcStacks(npc).Where(pair => pair.Prototype == facts.Kind.Prototype).Select(pair => pair.Stack).Cast<SessionAmmoRecord?>().FirstOrDefault();
            if (into is { } target)
            {
                if ((long)target.Units + brought.Units > int.MaxValue) return RejectItem(GameSessionFailure.BudgetExceeded);
                if (!_inventory.Ammo.ContainsKey(target.Entity) && _inventory.Ammo.Count >= _limits.MaxAmmoRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
                if (!_durability.Records.ContainsKey(item) && _durability.Count >= _limits.MaxDurabilityRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
            }
            else if (!_inventory.Ammo.ContainsKey(item) && _inventory.Ammo.Count >= _limits.MaxAmmoRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        }
        if (into is null && (_inventory.AddedTo(npc).Count + SeedItemCount(npc) >= SessionMapInventorySeed.MaxListLength || _inventory.NpcHeld >= _limits.MaxNpcItems))
            return RejectItem(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var (revision, seeds, map, flagVersion) = (_revision, _inventory.SeedGeneration, _actor.Map, _flags.Version);
        bool Stale() => _revision != revision || _inventory.SeedGeneration != seeds || _actor.Map != map || _flags.Version != flagVersion || _inventory.PlacedItem(item) != placed ||
            !ReferenceEquals(_inventory.Objects.PileOf(item), pile) || !KnownNpc(npc) || _durability.Destroyed.Contains(item) || _inventory.Taken.Contains(item) && placed is null;
        // ARC-AI-1655 (0x461810): the item's get script runs before the insert check, with the NPC as the triggerer; skip default leaves the item where it lies.
        // ARC-SCRIPT-4396 (ledger IAT22): over the shown map's use host the get script runs at its line and the move is made before the other scripts.
        var atLine = any && scripts!.AppliesAtLine(map.RuntimeMap);
        if (atLine && _revision >= long.MaxValue - TransferMoveRevisions) return RejectItem(GameSessionFailure.RevisionExhausted);
        var runs = any ? new ItemScriptRuns(this, scripts!, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [item] = facts.Complexity }) { NpcTriggerer = true, AtLine = atLine } : null;
        if (atLine) gateAtLine = runs;
        if (runs is not null && hasGet)
        {
            var gate = runs.Run(SessionScriptPoint.Get, item, npc, null);
            ThrowIfDisposed();
            if (!atLine && Stale()) return RejectItem(GameSessionFailure.StaleVersion) with { Scripts = runs.Runs };
            if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure) with { Scripts = runs.Runs };
            if (gate?.Outcome == ScrOutcome.SkipDefault) return Declined(SessionScriptPoint.Get, runs);
            // The gate's lines changed the session: what the later checks compare against starts from here.
            if (atLine)
            {
                (revision, seeds, flagVersion) = (_revision, _inventory.SeedGeneration, _flags.Version);
                if (Stale() || StackChanged(into)) return RejectItem(GameSessionFailure.StaleVersion) with { Scripts = runs.Runs };
            }
        }
        var verdict = insertCheck(new SessionInventoryItem(item, facts));
        ThrowIfDisposed();
        // The callback changed nothing the move rests on: the revision, the attached seeds, the shown map, the item's place (and, for a script run, the flags it read).
        if (Stale()) return RejectItem(GameSessionFailure.StaleVersion, verdict) with { Scripts = runs?.Runs ?? [] };
        if (verdict != SessionInsertVerdict.Accepted) return RejectItem(GameSessionFailure.InsertRefused, verdict) with { Scripts = runs?.Runs ?? [] };
        void Move(bool destroy)
        {
            if (into is { } stack)
            {
                // The inserted stack's units join the held one and the inserted item is deleted (from a pile too, DestroyObject takes it out).
                if (destroy) DestroyObject(item);
                _inventory.Ammo[stack.Entity] = stack with { Units = stack.Units + ammo!.Value.Units };
            }
            else
            {
                if (placed is not null)
                {
                    _inventory.Hero.Remove(item);
                    // A kit or taken item remembers where it came from, so the hero's loot of it from the NPC returns it there.
                    if (placed.Source is SessionPlacedSource.Kit or SessionPlacedSource.Pc) _inventory.Hero.SetGiven(new(item, placed.Origin));
                }
                else
                {
                    // A seed item stays taken (no seed shows it) and keeps its seed's weight facts wherever it goes. It is recorded as given from the shown map, the record a saved NPC list needs for an item that is
                    // no made one, so the hero's loot of it from the NPC returns it to the taken items with that origin.
                    _inventory.Taken.Add(item);
                    _inventory.SetWeight(item, facts.WeightFacts);
                    _inventory.Hero.SetGiven(new(item, _actor.Map));
                }
                // A given entry keeps no complexity of its own (a saved NPC list refuses one; its seed answers), a made or created item keeps its.
                var given = placed is null || placed.Source is SessionPlacedSource.Kit or SessionPlacedSource.Pc;
                _inventory.AddToNpc(npc, new SessionMadeItem(item, facts.Kind, given ? 0 : facts.Complexity));
                if (ammo is { } added) _inventory.Ammo[item] = added;
                StoreInsertPlace(npc, item);
                MarkCheckWield(npc);
            }
        }
        void Leave()
        {
            if (pile is not null) _inventory.Objects.LeaveItem(item);
            CancelDecay(item);
            // ARC-AI-1486 (JP5, 0x467860 at 0x467C26): the removal checks a container it took an item from while no container's loot window is open (the switch 0x5E8800 above 0, which the goal's end 0x42AA70 tested before it
            // got here): a pile left with one item or none dissolves at once (the last item is dropped again with a decay two days on). A pile the session made goes in this revision; one of the map's data is a map change that
            // takes a revision of its own.
            if (pile is not null && _inventory.Objects.Pile(pile.Entity) is { } left) DissolveJunkPile(left, scripts);
        }
        void LeaveMap()
        {
            if (mapPile is not null && mapPileHolder is not null && _inventory.Seeds.TryGetValue(mapPile.Map, out var standing)) DissolveMapJunkPile(Version, mapPile, standing, mapPileHolder, scripts, refuse: false);
        }
        if (atLine)
        {
            // The original's order (0x4617F0 → 0x461810, 0x466640): the move is made, then remove item 28 (from a pile; the pile is checked after it, 0x467860) and insert item 21 run at their lines; a merge into a stack deletes the item after them.
            Move(false);
            ScrRunResult? lineInsert = null;
            if (hasRemove) runs!.Run(SessionScriptPoint.RemoveItem, item, pileEntity!, null);
            Leave();
            Revise();
            LeaveMap();
            var moved = _revision;
            if (runs!.Failure == GameSessionFailure.None && hasInsert && !_durability.Destroyed.Contains(item)) lineInsert = runs.Run(SessionScriptPoint.InsertItem, item, npc, null);
            ThrowIfDisposed();
            if (into is not null && !_durability.Destroyed.Contains(item)) DestroyObject(item);
            return AtLineEnded(runs, into?.Entity ?? item, verdict, lineInsert, moved);
        }
        // The insert-item script runs after the insertion and cannot cancel it (IF10); its admitted commands read nothing the move changes, so it runs here and is applied with the move, or the whole pickup is refused.
        ScrRunResult? insertRun = null;
        if (runs is not null)
        {
            if (hasRemove) runs.Run(SessionScriptPoint.RemoveItem, item, pileEntity!, null);
            if (runs.Failure == GameSessionFailure.None && hasInsert) insertRun = runs.Run(SessionScriptPoint.InsertItem, item, npc, null);
            ThrowIfDisposed();
            if (Stale()) return RejectItem(GameSessionFailure.StaleVersion, verdict) with { InsertScript = insertRun, Scripts = runs.Runs };
            runs.Prepare();
            if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure, verdict) with { InsertScript = insertRun, Scripts = runs.Runs };
        }
        // The runs' changes (flags, kept slots) apply before the move, so a merged item's deletion drops the slots its own run kept.
        runs?.Commit();
        Move(true);
        if (pile is not null) _inventory.Objects.LeaveItem(item);
        CancelDecay(item);
        // ARC-AI-1486 (JP5, 0x467860 at 0x467C26): the removal checks a container it took an item from while no container's loot window is open (the switch 0x5E8800 above 0, which the goal's end 0x42AA70 tested before it
        // got here): a pile left with one item or none dissolves at once (the last item is dropped again with a decay two days on). A pile the session made goes in this revision; one of the map's data is a map change that
        // takes a revision of its own.
        if (pile is not null && _inventory.Objects.Pile(pile.Entity) is { } left) DissolveJunkPile(left, scripts);
        Revise();
        if (mapPile is not null && mapPileHolder is not null && _inventory.Seeds.TryGetValue(mapPile.Map, out var standing)) DissolveMapJunkPile(Version, mapPile, standing, mapPileHolder, scripts, refuse: false);
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, into?.Entity ?? item, verdict, Version) { InsertScript = insertRun, Scripts = runs?.Runs ?? [], Messages = runs?.Messages ?? [] };
    }
}
