using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-UI-025: the hero drops one of its items (its kit, a taken or a made item, listed or worn) on its own tile, as the inventory
    /// window's drop icon does (the transfer to no holder with flag 2 → 0x461A70, the drop 0x461AB0 with distance 0, ledger IW6, PI1):
    /// the item's drop script (point 5, the hero as triggerer), whose skip default keeps the item (<see cref="InventoryMutationResult.DeclinedBy"/>;
    /// what the run did still happens); the no-drop flag (item flag 0x20, the remove check 0x466DA0:
    /// <see cref="GameSessionFailure.ItemNotDroppable"/>); the tile (<see cref="GameSessionFailure.DropTileUnfit"/> outside the drop's
    /// bounds); then the removal (0x466E00 → 0x467860: a worn item's wield-off event 25, then remove item 28) and the placement on the
    /// actor's cell (0x466E50: a junk pile on the tile or a new one, then the decay timer). The item joins the hero's placed items and
    /// stays taken. No action points (IW8).
    /// Refused before any effect: an invalid input (<see cref="GameSessionFailure.InvalidItem"/>), the version, an item the hero does not
    /// hold (<see cref="GameSessionFailure.ItemNotAvailable"/>, also one it placed already), a kind other than the saved one
    /// (<see cref="GameSessionFailure.InventoryMismatch"/>), an item event script without <paramref name="scripts"/>
    /// (<see cref="GameSessionFailure.ItemScriptUnsupported"/>), an item that is the source of a spell run or a worn item with the item
    /// spells mark without <paramref name="triggers"/> (<see cref="GameSessionFailure.ItemEffectUnsupported"/>), the revision. A worn
    /// item's facts are the session's own worn record's (its no-drop flag and script points); <paramref name="item"/> gives a listed
    /// item's. With <paramref name="triggers"/>, after the move (not before the points, as the unwield's: [#4286]) a worn item's unwear executor runs (0x4CBFC0), then the removal's spell
    /// steps (<see cref="ISessionItemTriggers.Remove"/>: its runs ended, the drop withdrawal; ledger IU9). One revision for the move.
    /// The caller places the actor on the hero's current tile first.
    /// </summary>
    [Arcanum.Simulation.OriginalFunction(0x461A70, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    [OriginalFunction(0x461AB0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x466E00, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x467860, OriginalFunctionScope.Partial)]
    public InventoryMutationResult DropHeroItem(GameSessionVersion expected, string entity, SessionGridMoveItem item, ISessionItemScriptHost? scripts = null,
        ISessionItemTriggers? triggers = null)
    {
        var wornBefore = SessionValidation.Entity(entity) && _equipment.SlotOf(entity) is not null;
        var result = DropHero(expected, entity, item, scripts, triggers);
        if (triggers is null || result.Disposition != GameSessionDisposition.Changed || result.Item is null || _durability.Destroyed.Contains(entity)) return result;
        var spells = new List<SessionItemTriggerResult>();
        if (wornBefore) spells.Add(triggers.Withdraw(ItemSpellTriggerRules.Unwear, entity, SessionEventKinds.PlayerEntity));
        spells.Add(triggers.Remove(entity, SessionSpellCaster.Hero));
        return result with { ItemSpells = spells.AsReadOnly(), Version = Version };
    }

    private InventoryMutationResult DropHero(GameSessionVersion expected, string entity, SessionGridMoveItem item, ISessionItemScriptHost? scripts,
        ISessionItemTriggers? triggers)
    {
        var result = DropHeroMove(expected, entity, item, scripts, triggers, out var gate);
        // ARC-SCRIPT-4396 (IE1): a drop script that ran at its line keeps its effects when the drop is refused after it.
        return gate is not null && result.Disposition == GameSessionDisposition.Rejected ? GateKept(gate, result) : result;
    }

    private InventoryMutationResult DropHeroMove(GameSessionVersion expected, string entity, SessionGridMoveItem item, ISessionItemScriptHost? scripts,
        ISessionItemTriggers? triggers, out ItemScriptRuns? gateAtLine)
    {
        gateAtLine = null;
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(item);
        if (!SessionValidation.Entity(entity) || item.ScriptPoints is null || !Enum.IsDefined(item.Kind.Type) ||
            item.ScriptPoints.Any(point => point is < 0 or > SessionScriptPoint.Last)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (HeldKind(entity) is not { } kind) return RejectItem(GameSessionFailure.ItemNotAvailable);
        if (kind != item.Kind) return RejectItem(GameSessionFailure.InventoryMismatch);
        var slot = _equipment.SlotOf(entity);
        var worn = slot is { } wornIn ? _equipment.Worn[wornIn] : null;
        var points = (worn?.ScriptPoints ?? item.ScriptPoints).Where(point => point is SessionScriptPoint.Drop or SessionScriptPoint.RemoveItem ||
            worn is not null && point == SessionScriptPoint.WieldOff).ToHashSet();
        // A taken item's attached origin seed shows its drop script too (the critical drop's test).
        if (HeroItemDropScript(entity)) points.Add(SessionScriptPoint.Drop);
        // ARC-SCRIPT-4017: and the drop and removal points of a carried row the host reads.
        if (scripts?.CarriedRowPoints(entity) is { } carried)
            foreach (var point in (ReadOnlySpan<int>)[SessionScriptPoint.Drop, SessionScriptPoint.RemoveItem])
                if (HasLiveCarriedScript(entity, carried, point)) points.Add(point);
        if (scripts is null && points.Count > 0) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        if (triggers is null && (worn?.ItemSpells == true || HasItemRuns(entity))) return RejectItem(GameSessionFailure.ItemEffectUnsupported);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var (revision, map, flagVersion) = (_revision, _actor.Map, _flags.Version);
        bool Stale() => _revision != revision || _actor.Map != map || _flags.Version != flagVersion || HeldKind(entity) != kind;
        var complexity = worn?.Item.MagickTechComplexity ?? (_inventory.Weights.TryGetValue(entity, out var weight) ? weight.Complexity : 0);
        // ARC-SCRIPT-4396 (ledger IAT22): over the shown map's use host the drop script runs at its line and the move is made before the removal's scripts.
        var atLine = scripts is not null && points.Count > 0 && scripts.AppliesAtLine(map.RuntimeMap);
        if (atLine && _revision >= long.MaxValue - TransferMoveRevisions) return RejectItem(GameSessionFailure.RevisionExhausted);
        var runs = scripts is null || points.Count == 0 ? null
            : new ItemScriptRuns(this, scripts, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = complexity }) { AtLine = atLine };
        if (atLine) gateAtLine = runs;
        if (runs is not null && points.Contains(SessionScriptPoint.Drop))
        {
            var gate = runs.Run(SessionScriptPoint.Drop, entity, SessionEventKinds.PlayerEntity, null);
            ThrowIfDisposed();
            if (!atLine && Stale()) return RejectItem(GameSessionFailure.StaleVersion) with { Scripts = runs.Runs };
            if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure) with { Scripts = runs.Runs };
            if (gate?.Outcome == ScrOutcome.SkipDefault) return Declined(SessionScriptPoint.Drop, runs);
            // The gate's lines changed the session: what the later checks compare against starts from here. A gate that destroyed or handed the item away, or moved the hero to another map, ends the drop.
            if (atLine)
            {
                (revision, flagVersion) = (_revision, _flags.Version);
                if (Stale()) return RejectItem(GameSessionFailure.ItemNotAvailable) with { Scripts = runs.Runs };
            }
        }
        // Session policy, as the pickup's (IE1): a refusal after the drop script drops its writes (the original keeps them, PI1).
        if (item.NoDrop || worn?.Item.NoDrop == true) return RejectItem(GameSessionFailure.ItemNotDroppable) with { Scripts = runs?.Runs ?? [] };
        var cell = _actor.Cell;
        if (!DropCellFits(cell)) return RejectItem(GameSessionFailure.DropTileUnfit) with { Scripts = runs?.Runs ?? [] };
        if (atLine)
        {
            // The original's order (0x461AB0, 0x466E00 → 0x467860): the item leaves the hero and lies on the tile, then wield off 25 (a worn place) and remove item 28 run at their lines.
            // A script that picks the item up again or destroys it leaves the drop's result as the move made it.
            PlaceHeroItem(entity, cell);
            var moved = _revision;
            if (worn is not null && points.Contains(SessionScriptPoint.WieldOff)) runs!.Run(SessionScriptPoint.WieldOff, entity, SessionEventKinds.PlayerEntity, null);
            if (runs!.Failure == GameSessionFailure.None && points.Contains(SessionScriptPoint.RemoveItem) && !_durability.Destroyed.Contains(entity)) runs.Run(SessionScriptPoint.RemoveItem, entity, SessionEventKinds.PlayerEntity, null);
            ThrowIfDisposed();
            return AtLineEnded(runs, entity, null, null, moved);
        }
        if (runs is not null)
        {
            // The removal fires wield off for a worn place, then remove item (0x467860, IU9); the placement fires none.
            if (worn is not null && points.Contains(SessionScriptPoint.WieldOff)) runs.Run(SessionScriptPoint.WieldOff, entity, SessionEventKinds.PlayerEntity, null);
            if (points.Contains(SessionScriptPoint.RemoveItem)) runs.Run(SessionScriptPoint.RemoveItem, entity, SessionEventKinds.PlayerEntity, null);
            ThrowIfDisposed();
            if (Stale()) return RejectItem(GameSessionFailure.StaleVersion) with { Scripts = runs.Runs };
            runs.Prepare();
            if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure) with { Scripts = runs.Runs };
            runs.Commit();
        }
        PlaceHeroItem(entity, cell);
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, entity, null, Version)
            { Scripts = runs?.Runs ?? [], Messages = runs?.Messages ?? [] };
    }

    /// <summary>
    /// ARC-UI-029: the hero drops <paramref name="count"/> units of one of its ammunition stacks on its own tile, as the inventory
    /// window's drop does after the quantity window (ledger QW5, IW16): the unit use with no destination (0x4658E0) takes the units from
    /// the stack (the stack goes at exactly the count, a deletion that runs its remove-item script (28, ARC-SCRIPT-2900), else it keeps the rest), then a new object
    /// of <paramref name="newStackKind"/> carries them (0x465A40: the original creates the type's base prototype; the host names the kind)
    /// and the drop's placement lays it on the hero's tile (0x466E50: a junk pile, then the decay timer). It joins the hero's placed items
    /// as a made item. Unlike an ordinary item's drop (<see cref="DropHeroItem"/>) the stack's drop script and no-drop flag are not
    /// consulted: the original's gold and ammunition path never reaches 0x461A70. No insert check, no events, no action points (IW8).
    /// A count of 0 changes nothing (<see cref="GameSessionDisposition.NoChange"/>), as the original's request does (QW5).
    /// Refused before any effect: an invalid input (<see cref="GameSessionFailure.InvalidItem"/>), a negative count or a kind that is
    /// not ammunition (<see cref="GameSessionFailure.InvalidAmmo"/>), the version, a stack the hero does not hold
    /// (<see cref="GameSessionFailure.ItemNotAvailable"/>), fewer units than the count (<see cref="GameSessionFailure.AmmoShort"/>),
    /// the tile (<see cref="GameSessionFailure.DropTileUnfit"/>), a full list, record budget or no free made number
    /// (<see cref="GameSessionFailure.BudgetExceeded"/>), the revision. One revision. The caller places the actor on the hero's current
    /// tile first.
    /// </summary>
    [Arcanum.Simulation.OriginalFunction(0x465A40, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    public InventoryMutationResult DropHeroAmmo(GameSessionVersion expected, string stack, int count, SessionItemKind newStackKind, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(stack)) return RejectItem(GameSessionFailure.InvalidItem);
        if (count < 0 || newStackKind.Type != SessionItemType.Ammo) return RejectItem(GameSessionFailure.InvalidAmmo);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (!HeroHeld().Any(held => held.Entity == stack && held.Kind.Type == SessionItemType.Ammo)) return RejectItem(GameSessionFailure.ItemNotAvailable);
        var source = _inventory.Ammo[stack];
        if (count == 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, null, Version);
        if (source.Units < count) return RejectItem(GameSessionFailure.AmmoShort);
        var cell = _actor.Cell;
        if (!DropCellFits(cell)) return RejectItem(GameSessionFailure.DropTileUnfit);
        var emptied = source.Units == count;
        if (emptied && !_durability.Records.ContainsKey(source.Entity) && _durability.Count >= _limits.MaxDurabilityRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        // The new stack's record and item; an emptied source's go.
        var freed = emptied ? 1 : 0;
        if (_inventory.Ammo.Count - freed + 1 > _limits.MaxAmmoRecords || _inventory.Held - freed + 1 > _limits.MaxPcItems) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (NextObjectEntity(SessionObjectOrigin.Made) is not { } entity) return RejectItem(GameSessionFailure.BudgetExceeded);
        // ARC-SCRIPT-2900 (exe read 0x578EA0 → 0x4658E0 → 0x43CCA0 → 0x466E00 → 0x467860): a whole stack's drop destroys the source, which runs its remove-item script (28) with the hero as the triggerer; no drop script (point 5) runs for ammunition.
        // ARC-SCRIPT-4501 (IAT41): over a host that applies at a line 28 runs at its lines first (the stack still holds its units), then the source is deleted, then the new stack is made (0x578EA0).
        var lineStanding = false;
        var lineHost = emptied ? EmptiedAtLineHost(source.Entity, null, HeldItemPoints(source.Entity), scripts, out lineStanding) : null;
        ItemScriptRuns? runs; bool standing; var lineFailure = GameSessionFailure.None;
        if (lineHost is not null)
        {
            // ARC-SCRIPT-4518 (IAT41): the lines may have made items; when the new stack then no longer fits (the original has no such limit and loses no units), the source stays with its units instead of being deleted.
            var keptSource = false;
            (runs, lineFailure) = RunEmptiedAtLine(source.Entity, null, lineHost, () =>
            {
                if (NextObjectEntity(SessionObjectOrigin.Made) is null || _inventory.Ammo.Count > _limits.MaxAmmoRecords || _inventory.Held > _limits.MaxPcItems) keptSource = true;
                else DestroyObject(source.Entity);
            });
            standing = lineStanding;
            // A line that made items took the number peeked above: the new stack takes the next free one (the budgets were checked before the lines).
            if (keptSource || NextObjectEntity(SessionObjectOrigin.Made) is not { } next || _inventory.Ammo.Count + 1 > _limits.MaxAmmoRecords || _inventory.Held + 1 > _limits.MaxPcItems)
            {
                if (standing) DeliverStanding(runs);
                if (_revision != long.MaxValue) Revise();
                return new(GameSessionDisposition.Changed, GameSessionFailure.BudgetExceeded, null, null, Version) { Scripts = runs?.Runs ?? [], Messages = standing ? [] : runs?.Messages ?? [] };
            }
            entity = next;
        }
        else
        {
            GameSessionFailure removalFailure;
            (runs, standing, removalFailure) = emptied ? PlanEmptiedRemoval(source.Entity, HeldItemPoints(source.Entity), null, scripts) : (null, false, GameSessionFailure.None);
            if (removalFailure != GameSessionFailure.None) return RejectItem(removalFailure);
            if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
            runs?.Commit();
            if (emptied) DestroyObject(source.Entity);
            else _inventory.Ammo[source.Entity] = source with { Units = source.Units - count };
        }
        var item = CreateMadeItem(new(entity, newStackKind, SessionCreatePlace.HeroList, CreatedWeight(newStackKind.Prototype)));
        _inventory.Ammo[item.Entity] = new(item.Entity, source.AmmoType, count);
        // The placement is the drop's (junk pile, decay) and makes the one revision.
        PlaceHeroItem(item.Entity, cell);
        if (standing) DeliverStanding(runs);
        return new(GameSessionDisposition.Changed, lineFailure, item.Entity, null, Version) { Scripts = runs?.Runs ?? [], Messages = standing ? [] : runs?.Messages ?? [] };
    }

    /// <summary>
    /// ARC-UI-091: the hero drops <paramref name="count"/> coins on its own tile, as the inventory window's drop does after the quantity
    /// window (ledger QW1, QW5, IW16, HG1): the gold transfer with no destination (0x464830) takes the coins from the hero's pile (exactly
    /// the count destroys it, so the pile's grid cell frees; else it keeps the rest), then a new gold object of <paramref name="pileKind"/>
    /// carries them (0x464970: the original creates the base prototype 9056; the host names the kind) and the drop's placement lays it on the
    /// hero's tile (0x466E50: a junk pile when items lie there, then the decay timer). The new pile is a made item with a coin record
    /// on the ground, picked up with <see cref="PickUpItem"/> or looted from its junk pile,
    /// which merge its coins into the hero's again. No drop script, no no-drop flag, no insert check, no events, no action points
    /// (QW5, IW8). A count of 0 changes nothing (<see cref="GameSessionDisposition.NoChange"/>). Refused before any effect: a negative
    /// count or a kind that is not gold (<see cref="GameSessionFailure.InvalidItem"/>), the version, no hero
    /// (<see cref="GameSessionFailure.GoldUnavailable"/>), fewer coins than the count (<see cref="GameSessionFailure.GoldShort"/>), the tile
    /// (<see cref="GameSessionFailure.DropTileUnfit"/>), a full record budget or no free made number
    /// (<see cref="GameSessionFailure.BudgetExceeded"/>), the revision. One revision. The caller places the actor on the hero's current tile first.
    /// </summary>
    [OriginalFunction(0x464970, OriginalFunctionScope.Partial)]
    public InventoryMutationResult DropHeroGold(GameSessionVersion expected, int count, SessionItemKind pileKind, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (count < 0 || pileKind.Type != SessionItemType.Gold) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (_hero is null) return RejectItem(GameSessionFailure.GoldUnavailable);
        if (count == 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, null, Version);
        if (_inventory.Gold < count) return RejectItem(GameSessionFailure.GoldShort);
        var cell = _actor.Cell;
        if (!DropCellFits(cell)) return RejectItem(GameSessionFailure.DropTileUnfit);
        if (_inventory.Piles.Count >= _limits.MaxGoldRecords || _inventory.Held + 1 > _limits.MaxPcItems) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (NextObjectEntity(SessionObjectOrigin.Made) is not { } entity) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var weight = CreatedWeight(pileKind.Prototype); // the host callback runs before the first change
        // ARC-SCRIPT-2900: the whole pile's drop destroys it (0x464830 → 0x43CCA0 → 0x466E00 → 0x467860), which runs its remove-item script (28) with the hero as the triggerer; no drop script (point 5) runs for gold.
        // ARC-SCRIPT-4501 (IAT41): over a host that applies at a line 28 runs at its lines first (the pile still holds its coins), then the pile is gone, then the new pile is made.
        var (lineHost, lineStanding) = _inventory.Gold == count ? WithHeroGoldObject(() => { var host = EmptiedAtLineHost(SessionHeroGrid.GoldEntity, null, HeroGoldPoints(), scripts, out var isStanding); return (host, isStanding); }) : (null, false);
        ItemScriptRuns? runs; bool standing; var lineFailure = GameSessionFailure.None;
        if (lineHost is not null)
        {
            (runs, lineFailure) = WithHeroGoldObject(() => RunEmptiedAtLine(SessionHeroGrid.GoldEntity, null, lineHost, () => { }));
            standing = lineStanding;
            // ARC-SCRIPT-4518 (IAT41): when the lines left no room for the new pile (the original has no such limit and loses no coins), the coins stay in the hero's pile.
            if (NextObjectEntity(SessionObjectOrigin.Made) is not { } next || _inventory.Piles.Count >= _limits.MaxGoldRecords || _inventory.Held + 1 > _limits.MaxPcItems)
            {
                if (standing) DeliverStanding(runs);
                if (_revision != long.MaxValue) Revise();
                return new(GameSessionDisposition.Changed, GameSessionFailure.BudgetExceeded, null, null, Version) { Scripts = runs?.Runs ?? [], Messages = standing ? [] : runs?.Messages ?? [] };
            }
            _inventory.Gold = Math.Max(0, _inventory.Gold - count);
            ForgetHeroGoldSlots();
            entity = next;
        }
        else
        {
            GameSessionFailure removalFailure;
            (runs, standing, removalFailure) = _inventory.Gold == count ? WithHeroGoldObject(() => PlanEmptiedRemoval(SessionHeroGrid.GoldEntity, HeroGoldPoints(), null, scripts)) : (null, false, GameSessionFailure.None);
            if (removalFailure != GameSessionFailure.None) return RejectItem(removalFailure);
            if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
            CommitHeroGoldRuns(runs);
            _inventory.Gold -= count;
        }
        var map = _actor.Map;
        CreateMadeItem(new(entity, pileKind, SessionCreatePlace.Ground, weight, 0, null, map, cell, SessionPlacedSource.Made));
        _inventory.Piles[entity] = count;
        // The drop's placement (junk pile, decay) as the hero's other drops make it.
        SettleDrop(entity, map, cell);
        ScheduleDecay(entity, map);
        Revise();
        if (standing) DeliverStanding(runs);
        return new(GameSessionDisposition.Changed, lineFailure, entity, null, Version) { Scripts = runs?.Runs ?? [], Messages = standing ? [] : runs?.Messages ?? [] };
    }

    /// <summary>
    /// ARC-SCRIPT-4067 (ledger MSC9): the hero loses <paramref name="count"/> coins to nobody, as a script's adjust gold with a loss (0x447220 case 0x23, which calls the gold transfer 0x464830 without a destination): a pile with exactly that many
    /// is destroyed (its remove-item script, 28, runs through <paramref name="scripts"/> or the session's standing host), a larger one keeps the rest. No message or sound. Refused before
    /// any effect: a negative count, the version, no hero to hold gold, fewer coins (<see cref="GameSessionFailure.GoldShort"/>), a removal script the session cannot run, the revision.
    /// A count of 0 changes nothing. One revision.
    /// </summary>
    public InventoryMutationResult TakeHeroGold(GameSessionVersion expected, long count, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (count < 0) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (_hero is null) return RejectItem(GameSessionFailure.GoldUnavailable);
        if (count == 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, null, Version);
        if (_inventory.Gold < count) return RejectItem(GameSessionFailure.GoldShort);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var emptied = _inventory.Gold == count;
        // ARC-SCRIPT-4501 (IAT41): over a host that applies at a line 28 runs at its lines while the pile still holds its coins (0x464830 never sets the count to 0; the pile answers as the gold object it is), then the pile is gone.
        var (lineHost, lineStanding) = emptied ? WithHeroGoldObject(() => { var host = EmptiedAtLineHost(SessionHeroGrid.GoldEntity, null, HeroGoldPoints(), scripts, out var isStanding); return (host, isStanding); }) : (null, false);
        if (lineHost is not null)
        {
            var (lineRuns, lineFailure) = WithHeroGoldObject(() => RunEmptiedAtLine(SessionHeroGrid.GoldEntity, null, lineHost, () => { }));
            _inventory.Gold = Math.Max(0, _inventory.Gold - (int)count);
            ForgetHeroGoldSlots();
            if (_revision != long.MaxValue) Revise();
            if (lineStanding) DeliverStanding(lineRuns);
            return new(GameSessionDisposition.Changed, lineFailure, null, null, Version) { Scripts = lineRuns?.Runs ?? [], Messages = lineStanding ? [] : lineRuns?.Messages ?? [] };
        }
        var (runs, standing, removalFailure) = emptied ? WithHeroGoldObject(() => PlanEmptiedRemoval(SessionHeroGrid.GoldEntity, HeroGoldPoints(), null, scripts)) : (null, false, GameSessionFailure.None);
        if (removalFailure != GameSessionFailure.None) return RejectItem(removalFailure);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        CommitHeroGoldRuns(runs);
        _inventory.Gold -= (int)count;
        if (emptied) ForgetHeroGoldSlots();
        Revise();
        if (standing) DeliverStanding(runs);
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, null, null, Version) { Scripts = runs?.Runs ?? [], Messages = standing ? [] : runs?.Messages ?? [] };
    }
}
