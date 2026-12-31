using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>An item in a junk pile (ARC-WORLD-063): its entity, its slot in the pile's grid (row × 10 + column) and its size in cells.</summary>
public sealed record SessionJunkPileItem(string Entity, int Slot, int Width, int Height)
{
    internal InventoryGridItem Grid => new(Slot, Width, Height);
}

/// <summary>
/// A junk pile the session made (ARC-WORLD-063; the original's container of prototype 3043, description 3023): its entity
/// (<c>junk:n</c>), map and cell, and its items in the pile's order. An item in a pile still lies on the pile's cell in its own
/// ground record (a placed item, a dropped or spilled seed item, a seed item of that cell).
/// </summary>
public sealed record SessionJunkPile(string Entity, SessionMapId Map, CellCoord Cell, IReadOnlyList<SessionJunkPileItem> Items)
{
    /// <summary>The junk piles the session holds at once (project bound; the original has none).</summary>
    public const int MaxPiles = 4096;
    /// <summary>The items all junk piles hold together (project bound).</summary>
    public const int MaxItems = 8192;
    /// <summary>The entity prefix of a pile the session made.</summary>
    public const string EntityPrefix = "junk:";

    /// <summary>The pile's number in its entity, or null when the entity is not a pile's.</summary>
    public static int? Number(string? entity) =>
        entity is not null && entity.StartsWith(EntityPrefix, StringComparison.Ordinal) &&
        int.TryParse(entity.AsSpan(EntityPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) &&
        n >= 1 && entity == EntityPrefix + n.ToString(System.Globalization.CultureInfo.InvariantCulture) ? n : null;
}

/// <summary>A junk pile of one map as <see cref="SessionMapInventory.JunkPiles"/> lists it: its entity, cell and items.</summary>
public sealed record SessionJunkPileInventory(string Entity, CellCoord Cell, IReadOnlyList<SessionInventoryItem> Items);

public sealed partial class GameSessionOwner : IDropPort
{
    /// <inheritdoc cref="DropPlacement.Settle"/>
    internal void SettleDrop(string entity, SessionMapId map, CellCoord cell, IReadOnlySet<string>? notYetDropped = null) => _drops.Settle(entity, map, cell, notYetDropped, _passWorld?.ItemScriptHost);

    // A move between the hero and the pile the loot window shows: what its scripts destroy there does not dissolve the pile (JP5). Null: no pile, the move alone.
    private T WithLootedPile<T>(string? pile, Func<T> move)
    {
        var outer = _lootedPile;
        _lootedPile = pile ?? outer;
        try { return move(); }
        finally { _lootedPile = outer; }
    }

    // What the placement asks back (IDropPort).
    IReadOnlyList<string> IDropPort.LooseAt(SessionMapId map, CellCoord cell) => LooseAt(map, cell);
    (int Width, int Height) IDropPort.GridSize(string entity) => GridSize(entity);
    bool IDropPort.HasScript(string entity, int point) => Scripted(entity, point);
    // The last quarter of each record store is left to the caller: a body's or container's walk checked before its first drop that what it destroys and lays down fits.
    bool IDropPort.CanMerge(int stacks) => Spare(_durability.Count, _limits.MaxDurabilityRecords) >= stacks && Spare(GoldRecordCount, _limits.MaxGoldRecords) >= stacks && Spare(AmmoRecordCount, _limits.MaxAmmoRecords) >= stacks;
    private static int Spare(int count, int limit) => limit - limit / 4 - count;
    SessionJunkPile? IDropPort.CreatePile(SessionMapId map, CellCoord cell, IReadOnlyList<SessionJunkPileItem> items) => CreateJunkPile(map, cell, items);
    void IDropPort.Destroy(string entity) { CancelDecay(entity); if (!_durability.Destroyed.Contains(entity)) DestroyObject(entity); }
    void IDropPort.RunInsertItem(string entity, string pile, SessionMapId map, ISessionItemScriptHost? scripts) => RunInsertItem(entity, pile, map, scripts);
    private void RunInsertItem(string entity, string pile, SessionMapId map, ISessionItemScriptHost? scripts)
    {
        // The hosts answer for the shown map only, so a pile elsewhere runs nothing. No host, no script: the item just lies in the pile.
        if (map != _actor.Map || _revision >= long.MaxValue - TransferMoveRevisions || ResolveItemScripts(scripts, out _) is not { } host) return;
        var row = AttachedItemRow(entity);
        if (!WithMoveScripts(entity, InventoryDomain.MadeFacts(row?.Kind ?? default), host).HasScript(SessionScriptPoint.InsertItem)) return;
        var before = _revision;
        var runs = new ItemScriptRuns(this, host, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = _inventory.Weights.TryGetValue(entity, out var weight) ? weight.Complexity : row?.Complexity ?? 0 });
        runs.Run(SessionScriptPoint.InsertItem, entity, pile, null);
        var planned = runs.Changes;
        runs.FinishAtLine(); // the result is ignored: the placement stays (R5774-1)
        ThrowIfDisposed();
        if (_revision != before || planned) Revise();
        DeliverStanding(runs);
    }
    bool IDropPort.Lies(string entity) => Lies(entity);
    private bool Lies(string entity) => !_durability.Destroyed.Contains(entity) && HeldKind(entity) is null && _inventory.NpcOf(entity) is null;
    long? IDropPort.DropDeadline(string entity) => NoDecay(entity) ? null : _clock.QueryClockSnapshot().GameTimestampMs + Arcanum.Simulation.Items.ItemDecayRules.DelayMs;
    long? IDropPort.DecayDeadline(string entity) => _events.QueryPending(SessionEventKinds.ItemDecay).Where(e => e.Payload.Entities[0].Code == entity).Select(e => (long?)e.DeadlineMs).FirstOrDefault();
    void IDropPort.DecayAt(string entity, SessionMapId map, long? deadlineMs)
    {
        if (deadlineMs is { } at) ScheduleDecay(entity, map, Math.Max(0, at - _clock.QueryClockSnapshot().GameTimestampMs));
        else CancelDecay(entity);
    }

    /// <summary>
    /// ARC-WORLD-063: the check after an item left a junk pile (0x463540, ledger JP4): a pile left with no item is removed; one left
    /// with one item is removed and that item is dropped again on the pile's cell (<see cref="SettleDrop"/>, then its decay starts
    /// over, two days on); a pile with more stays. No revision of its own: the caller's change carries it.
    /// </summary>
    internal void DissolveJunkPile(SessionJunkPile pile, ISessionItemScriptHost? scripts = null)
    {
        var step = JunkPileRules.Dissolve(pile.Items.Count);
        if (step == JunkPileDissolve.Keep) return;
        if (_inventory.Objects.Pile(pile.Entity) is null) throw new InvalidOperationException("JUNK_PILE_GONE");
        // ARC-SCRIPT-2899: a caller that cannot refuse (a destroy, an event pass, a pickup) goes on without the script the session cannot run, as an event pass's removals do.
        var release = step == JunkPileDissolve.Release ? PlanPileRelease(pile.Items[0].Entity, pile.Map, pile.Entity, scripts ?? _passWorld?.ItemScriptHost) : default;
        DeliverStanding(ApplyDissolve(pile, step, release));
    }

    /// <summary>
    /// ARC-SCRIPT-2899 (ledger IE3, JP4, TQ20; exe read 0x463540 → 0x466E00 → 0x467860, 0x43CCA0, 0x466E50): the remove-item script (28) of the one item a dissolving junk pile releases. The dissolve removes that item from the pile first (0x466E00), so its
    /// point 28 runs with the pile as the triggerer and the item as the attachee, result ignored, before the pile is destroyed and the item dropped on the pile's cell. <see cref="Runs"/> is null for an item with no point 28; a scripted item with no host (given, the pass
    /// world's or the standing one), a pile off the shown map or a run the session cannot apply is a <see cref="Failure"/>: a caller that can refuse refuses the whole close, one that cannot goes on without the script.
    /// </summary>
    private readonly record struct PileRelease(GameSessionFailure Failure, ISessionItemScriptHost? LineHost = null);

    private PileRelease PlanPileRelease(string item, SessionMapId map, string pile, ISessionItemScriptHost? scripts)
    {
        var points = HeldItemPoints(item);
        if (!points.Contains(SessionScriptPoint.RemoveItem)) return default;
        if (map != _actor.Map) return new(GameSessionFailure.ItemScriptUnsupported);
        // ARC-SCRIPT-4501 (IAT41; 0x463540 → 0x467860), ARC-SCRIPT-4627: the item's 28 runs at its lines in ApplyDissolve, before the pile is destroyed and the item dropped.
        var (lineHost, _, failure) = EmptiedAtLineHost(item, pile, points, scripts);
        return new(failure, lineHost);
    }

    // The dissolve's changes (0x463540): the released item's removal script effects, the pile destroyed, the item dropped again with a decay two days on. The runs' lines go on by DeliverStanding once the caller's change is applied.
    private ItemScriptRuns? ApplyDissolve(SessionJunkPile pile, JunkPileDissolve step, PileRelease release)
    {
        ItemScriptRuns? runs = null;
        var item = step == JunkPileDissolve.Release ? pile.Items[0].Entity : null;
        if (item is not null && release.LineHost is { } lineHost)
        {
            runs = RunEmptiedAtLine(item, pile.Entity, lineHost, () => { }, keepAsk: true).Runs;
            // A line that destroyed the released item (its nested destroy ran nothing while 28 ran): it is deleted now and not dropped.
            if (DestroyAskedAtLine(item) && !IsItemDestroyed(item)) DestroyObject(item);
        }
        // A run that dissolved the pile itself (a line destroyed an item of it) leaves nothing more to do.
        if (_inventory.Objects.Pile(pile.Entity) is null) return runs;
        DestroyObject(pile.Entity);
        if (step == JunkPileDissolve.Release && !IsItemDestroyed(item!))
        {
            SettleDrop(pile.Items[0].Entity, pile.Map, pile.Cell);
            ScheduleDecay(pile.Items[0].Entity, pile.Map);
        }
        return runs;
    }

    /// <summary>ARC-WORLD-063: the junk piles the session made, on every map, in the order they were made.</summary>
    public IReadOnlyList<SessionJunkPile> QueryJunkPiles() { ThrowIfDisposed(); return Array.AsReadOnly(_inventory.Objects.Piles.ToArray()); }

    /// <summary>
    /// ARC-WORLD-063: the host's loot window closes on a junk pile of the actor's map (0x573440 → 0x4ED6C0 → 0x463540, ledger JP4,
    /// JP5): a pile left with no item is removed, one left with one item is removed and the item is dropped again on its cell with a
    /// new decay event. While the window shows the pile, taking items from it (<see cref="LootItem"/>) leaves it standing, as in the
    /// original. One revision when the pile went; an unknown pile or one on another map is <see cref="GameSessionFailure.UnknownHolder"/>.
    /// </summary>
    public GameSessionMutationResult CloseJunkPile(GameSessionVersion expected, string pile)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(pile)) return new(GameSessionDisposition.Rejected, GameSessionFailure.UnknownHolder, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        if (_inventory.Objects.Pile(pile) is not { } found || found.Map != _actor.Map) return new(GameSessionDisposition.Rejected, GameSessionFailure.UnknownHolder, Version);
        if (JunkPileRules.Dissolve(found.Items.Count) == JunkPileDissolve.Keep) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        if (_revision == long.MaxValue) return new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, Version);
        // ARC-SCRIPT-2899: the released item's remove-item script (28) runs through the standing item script host; one that cannot run refuses the close whole (the pile stays).
        var release = JunkPileRules.Dissolve(found.Items.Count) == JunkPileDissolve.Release ? PlanPileRelease(found.Items[0].Entity, found.Map, found.Entity, null) : default;
        if (release.Failure != GameSessionFailure.None) return new(GameSessionDisposition.Rejected, release.Failure, Version);
        var released = ApplyDissolve(found, JunkPileRules.Dissolve(found.Items.Count), release);
        Revise();
        DeliverStanding(released);
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>
    /// ARC-DEV-310 (B04; ledger JP4, JP5): the host's loot window closes on a junk pile that lies in the map's data (a standing container
    /// of prototype 3043, description 3023, <see cref="SessionObjectBaseline.JunkPile"/>), such as the pile of the Crash Site cave. The
    /// original's check does not ask where the pile came from: the same close (0x573440 → 0x4ED6C0 → 0x463540) removes a pile with no item
    /// and, for one item, removes it and drops the item again on the pile's cell through the placement, with a new decay event two days on
    /// (<see cref="DissolveJunkPile"/> does the same for a pile the session made). The pile is recorded as destroyed with its cell as the
    /// spill cell, as a broken container is (<see cref="ObjectConditionProperty"/>; the map changes the snapshot already carries, so no
    /// schema step), and the item lies on that cell like a spilled one. An item given to the pile counts and is dropped as any other. A pile with two items or more, one already gone and one
    /// whose last item no ground record holds (a made key, a summoned or undisplayed item, or a given item in a session without a hero) change nothing. One revision when the pile went; <see cref="GameSessionFailure.InvalidObject"/>
    /// for a target that is no junk pile and <see cref="GameSessionFailure.UnknownHolder"/> for one that is no container of the actor's map's seed.
    /// </summary>
    public GameSessionMutationResult CloseMapJunkPile(GameSessionVersion expected, SessionObjectTarget target)
    {
        ThrowIfDisposed();
        if (target is null || !ValidObject(target) || target.Baseline.Kind != DamageableObjectKind.Container || !target.Baseline.JunkPile)
            return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidObject, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        if (target.Map != _actor.Map || !_inventory.Seeds.TryGetValue(target.Map, out var seed) ||
            !seed.Holders.TryGetValue(target.Entity, out var holder) || holder.Kind != SessionHolderKind.Container)
            return new(GameSessionDisposition.Rejected, GameSessionFailure.UnknownHolder, Version);
        return DissolveMapJunkPile(expected, target, seed, holder, null, refuse: true);
    }

    // The check 0x463540 on a standing junk pile of the map's data (JP4, JP9): shared by the loot window's close and the removal of an item an NPC picked out of it or that decayed in it (0x467860 at 0x467C26, JP5).
    private GameSessionMutationResult DissolveMapJunkPile(GameSessionVersion expected, SessionObjectTarget target, InventoryDomain.Seed seed, SessionSeedHolder holder, ISessionItemScriptHost? scripts, bool refuse)
    {
        if (ObjectState(target).Condition != SessionObjectCondition.Whole) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        var items = _inventory.Current(seed, holder, entity => DroppedCell(target.Map, seed, entity)).Select(item => item.Entity).ToArray();
        if (JunkPileRules.Dissolve(items.Length) == JunkPileDissolve.Keep) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        // The one item left: a given one leaves the pile's list for a ground record of its own, one of the map's data lies on the pile's spill cell.
        BodyItem? last = items.Length == 0 ? null : _inventory.Lists.HolderOf(items[0]) == holder.Entity
            ? AddedBodyItem(_inventory.AddedTo(holder.Entity).First(item => item.Entity == items[0]), target.Map, target.Baseline.Cell) : new(items[0], null, true, false);
        if (last is { Destroy: true }) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        if (last is { Placed: { } lies } && (lies.Source == SessionPlacedSource.Created ? _inventory.Created >= _limits.MaxCreatedItems : _inventory.Held >= _limits.MaxPcItems))
            return new(GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded, Version);
        // ARC-SCRIPT-2899 (0x463540 → 0x466E00): the one item the pile releases runs its remove-item script (28) with the pile as the triggerer before the pile is destroyed. The loot window's close (refuse) refuses the whole close when the script cannot run
        // (the pile stays); an NPC's pickup, which cannot be taken back, goes on without it.
        // ARC-SCRIPT-4530 (IAT41; 0x463540 → 0x467860): the item's 28 runs at its lines first (the pile still stands and holds the item), then the pile is destroyed and the item dropped, as for a pile the session made (ApplyDissolve).
        var release = items.Length == 1 ? PlanPileRelease(items[0], target.Map, target.Entity, scripts ?? _passWorld?.ItemScriptHost) : default;
        if (release.Failure != GameSessionFailure.None && refuse) return new(GameSessionDisposition.Rejected, release.Failure, Version);
        var edit = new MapChangeEdit(target.Map, MapChangeKey.ForEntity(target.Entity, ObjectConditionProperty), (long)SessionObjectCondition.Destroyed | SpillValue(target.Baseline.Cell));
        if (release.LineHost is { } lineHost) return DissolveMapJunkPileAtLine(target, last!.Value, edit, lineHost);
        var applied = ApplyChanges(expected, null, [edit]);
        if (applied.Disposition != GameSessionDisposition.Changed) return applied;
        if (last is { } released) DropFromMapPile(released, target);
        return applied with { Version = Version };
    }

    // ARC-SCRIPT-4530 (IAT41): the at-line dissolve of a pile of the map's data. The lines of 28 apply while the pile stands, so the revision they take is the one the destroy change then builds on; a line that destroyed the pile itself leaves it as it is.
    private GameSessionMutationResult DissolveMapJunkPileAtLine(SessionObjectTarget target, BodyItem last, MapChangeEdit edit, ISessionItemScriptHost lineHost)
    {
        var item = last.Entity;
        // Refused before any line applies (the destroy change must fit once the lines ran).
        if (!ChangesFit(EffectiveChanges([edit]))) return new(GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded, Version);
        var (runs, failure) = RunEmptiedAtLine(item, target.Entity, lineHost, () => { }, keepAsk: true);
        // A line that destroyed the released item (its nested destroy ran nothing while 28 ran): it is deleted now and not dropped.
        if (DestroyAskedAtLine(item) && !IsItemDestroyed(item)) DestroyObject(item);
        // The lines changed the session, so the result is Changed from here on; a refusal after them is named in it (as the container walk's).
        // A line that destroyed the pile itself leaves the item in its list, off the ground: the original drops it (0x466E00 unlinked it before 28), a project limit (the item has no ground cell without the pile's spill).
        if (ObjectState(target).Condition == SessionObjectCondition.Whole)
        {
            var written = ApplyChanges(Version, null, [edit]);
            if (written.Disposition != GameSessionDisposition.Changed && failure == GameSessionFailure.None) failure = written.Failure;
            else if (written.Disposition == GameSessionDisposition.Changed && !IsItemDestroyed(item)) DropFromMapPile(last, target);
        }
        DeliverStanding(runs);
        return new(GameSessionDisposition.Changed, failure, Version);
    }

    // The item a dissolved pile of the map's data released lies on the pile's cell with a decay two days on, unless a line of its script took it elsewhere.
    private void DropFromMapPile(BodyItem last, SessionObjectTarget pile)
    {
        if (last.Placed is { } placed)
        {
            if (_inventory.Lists.HolderOf(last.Entity) != pile.Entity) return;
            _inventory.LayFromHolder(placed);
        }
        else if (_inventory.Taken.Contains(last.Entity)) return;
        SettleDrop(last.Entity, pile.Map, pile.Baseline.Cell);
        ScheduleDecay(last.Entity, pile.Map);
    }

    // Loot from a junk pile of the actor's map (0x461CA0 from a container, ledger JP6): the item leaves the pile for the PC's list as
    // a loot from a holder does (the recipient's transfer, the item's remove-item and insert-item scripts through the host), and its
    // decay ends; a placed item goes back to the list it came from. The pile stays while the host's loot window shows it
    // (CloseJunkPile).
    private InventoryMutationResult LootJunkPile(SessionJunkPile pile, string item, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts)
    {
        // The window shows the pile while it is looted, so a destroy inside the loot (an ammunition stack that merged) leaves it standing.
        return WithLootedPile(pile.Entity, () => LootJunkPileItem(pile, item, insertCheck, scripts));
    }

    private InventoryMutationResult LootJunkPileItem(SessionJunkPile pile, string item, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts)
    {
        if (pile.Items.FirstOrDefault(entry => entry.Entity == item) is not { } entry) return RejectItem(GameSessionFailure.ItemNotAvailable);
        InventoryMutationResult result;
        if (_inventory.PlacedItem(item) is { } placed)
        {
            if (placed.Map != pile.Map || placed.Cell != pile.Cell) return RejectItem(GameSessionFailure.ItemNotAvailable);
            result = TakePlaced(placed, insertCheck, scripts, pile.Entity);
        }
        else
        {
            if (!_inventory.Seeds.TryGetValue(_actor.Map, out var seed)) return RejectItem(GameSessionFailure.InventoryUnavailable);
            // The item must still lie on the pile's cell (a host's map change may have moved it).
            if (!seed.Items.TryGetValue(item, out var row) || _inventory.Taken.Contains(item) || LooseCell(_actor.Map, seed, item) != pile.Cell)
                return RejectItem(GameSessionFailure.ItemNotAvailable);
            // In the pile the item lies in its slot, not in the worn slot it may have been dropped from.
            result = Take(seed, new(item, _inventory.WithAmmo(item, row.Facts with { InventoryLocation = entry.Slot })), pile.Entity, insertCheck, scripts);
        }
        if (result.Disposition == GameSessionDisposition.Changed && result.Item is not null)
        {
            // An ammunition stack that merged was deleted, which already took it out of its pile.
            _inventory.LeavePile(item);
            CancelDecay(item);
        }
        return result;
    }

    // A junk pile of the session's, or a container a seed lists (a map's own pile among them): no critter.
    private bool IsContainerHolder(string entity) => _inventory.Objects.Pile(entity) is not null || ListedHolderKind(entity) == SessionHolderKind.Container;

    // The items lying loose on a cell, in ground order (the session's order; the original's object list order was not read): the
    // map's seed items, spilled and dropped items when its seed is attached, then the hero's placed items; none in a junk pile or in
    // flight.
    private IReadOnlyList<string> LooseAt(SessionMapId map, CellCoord cell)
    {
        IEnumerable<SessionGroundItem> ground = _inventory.Seeds.TryGetValue(map, out var seed)
            ? _inventory.WithPiled(map, seed, _life.Dead, holder => SpillCell(map, seed, holder), item => DroppedCell(map, seed, item), item => MovedCell(map, item)).Ground
            : _inventory.Placed.Where(item => item.Map == map).Select(item => new SessionGroundItem(new(item.Entity, InventoryDomain.MadeFacts(item.Kind)), item.Cell));
        // ARC-COMBAT-017: a thrown item in flight is hidden (object flag 0x2), which the tile's object list skips.
        return ground.Where(item => item.Cell == cell && _inventory.Objects.PileOf(item.Item.Entity) is null && !ItemInFlight(item.Item.Entity))
            .Select(item => item.Item.Entity).ToArray();
    }

    // An item's size in inventory cells (0x461780): the frame of its inventory art in 32-pixel cells when the attached art source answers
    // for it (ARC-UI-055, AttachItemArtSizes); else from the facts of the attached seed that lists it; else 1 × 1 (the original's size
    // when the art does not read).
    private (int Width, int Height) GridSize(string entity)
    {
        var row = SeedRow(entity);
        if (ArtCells(entity, row) is { } cells) return cells;
        return row is not null ? (row.Facts.InventoryWidth, row.Facts.InventoryHeight) : (1, 1);
    }

    // Whether the item's attached seed row shows the script point (unknown, so false, for a kit or made item).
    private bool Scripted(string entity, int point) => SeedRow(entity)?.Facts.HasScript(point) == true;

    private SessionSeedItem? SeedRow(string entity)
    {
        foreach (var seed in _inventory.Seeds.Values)
            if (seed.Items.TryGetValue(entity, out var row)) return row;
        return null;
    }
}
