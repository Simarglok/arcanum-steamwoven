namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4442 (ledger IAT39; exe 0x43CCA0 → 0x466E00 → 0x467860 → 0x467CB0): the removal run of an item a script or a use destroys out of a holder's list, run at its lines (ARC-SCRIPT-4627: whatever map is shown). The original takes the item out of the list, runs the
/// remove-item script (28, the holder as the triggerer, the answer unused) and only then places and flags the item destroyed; a script never undoes the destroy. Contract: docs/research/ledger/scripts.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SCRIPT-4627: what the removal of <paramref name="entity"/> out of <paramref name="holder"/> (null: the hero) has to run at its lines, whatever map is shown: <c>Runs</c> when it has the remove-item script (28) or is worn by an NPC with a wield-off script
    /// (25), a carried row's points counted (ARC-SCRIPT-4017). <c>Failure</c> names why those scripts cannot run, so the caller refuses before any effect: the revisions are spent, the item's row is another map's that the host does not read, or a worn item's
    /// NPC has no wearer context or no room for its worn record (ARC-SCRIPT-4501, IAT41). None with nothing to run.
    /// </summary>
    private (bool Runs, GameSessionFailure Failure) RemovalAtLine(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost scripts)
    {
        var carried = WithCarriedRemovalPoints(entity, points, scripts);
        var worn = WornRemoval(entity, holder, carried);
        if (!carried.Contains(SessionScriptPoint.RemoveItem) && !worn) return default;
        if (_revision >= long.MaxValue - 4 - TransferMoveRevisions) return (true, GameSessionFailure.RevisionExhausted);
        if (ItemRowOfOtherMap(entity, scripts)) return (true, GameSessionFailure.ItemScriptUnsupported);
        if (!worn) return (true, GameSessionFailure.None);
        if (!WornRecordFits(holder!)) return (true, GameSessionFailure.BudgetExceeded);
        try { return (true, NpcWearerScripts?.Invoke(holder!) is null ? GameSessionFailure.ItemScriptUnsupported : GameSessionFailure.None); }
        catch (Exception error) when (SessionHostErrors.Caught(error, nameof(NpcWearerScripts))) { return (true, GameSessionFailure.ItemScriptUnsupported); }
    }

    // The refusal of a removal that has scripts to run and cannot (None: nothing to run, no host to ask, or it runs at its lines).
    private GameSessionFailure RemovalRefusal(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost? scripts) =>
        scripts is null ? GameSessionFailure.None : RemovalAtLine(entity, holder, points, scripts).Failure;

    // ARC-SCRIPT-4501 (IAT41): the removal takes an item an NPC wears off it first (its wield-off 25 follows with the wearer's context), as the worn drop and the worn destroy do.
    private bool WornRemoval(string entity, string? holder, IReadOnlyList<int> points) =>
        holder is not null && points.Contains(SessionScriptPoint.WieldOff) && KnownNpc(holder) && NpcItemWorn(holder, entity);

    // The NPC a worn item's removal takes it off (ItemScriptRuns.RemovedFrom); null without a context.
    private NpcWearer? RemovalWearer(string npc, Func<string, SessionNpcWieldScripts?>? contexts, string hook)
    {
        SessionNpcWieldScripts? context;
        try { context = contexts?.Invoke(npc); }
        catch (Exception error) when (SessionHostErrors.Caught(error, hook)) { context = null; }
        return context is null ? null : new NpcWearer(npc, context.Target, NpcStatsOverSheet(npc, context.Stored));
    }

    // The unwear writes the NPC's worn record: it must fit the saved budget.
    private bool WornRecordFits(string npc) => _inventory.CanDress(npc);

    /// <summary>
    /// The destroy of an item whose removal runs at its line (<see cref="RemovalAtLine"/>): remove item (28) applies every effect group at its line, then the item is deleted (unless a line destroyed it), one revision for the destroy. The item stays in the
    /// holder's list while 28 runs (the session has no off-list state), and its destroy script (2) is not run here. A run refused after lines applied keeps them and the destroy (the result is Changed with the failure named).
    /// </summary>
    private InventoryMutationResult DestroyAtLine(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost scripts)
    {
        // The item stays in its list while 28 runs, so a line that destroys its own item reaches this destroy again: the nested one is the outer destroy's (it deletes the item when 28 ended), and runs nothing.
        if (!_removingAtLine.Add(entity)) { _destroyAskedAtLine.Add(entity); return new(GameSessionDisposition.NoChange, GameSessionFailure.None, entity, null, Version); }
        try { return DestroyAtLineCore(entity, holder, points, scripts); }
        finally { _removingAtLine.Remove(entity); _destroyAskedAtLine.Remove(entity); }
    }

    private readonly HashSet<string> _removingAtLine = new(StringComparer.Ordinal);

    // Items a nested destroy asked for while their own removal ran at its lines (ARC-SCRIPT-4501: a caller whose removal does not delete the item itself, the junk pile's release, deletes it when this says so).
    private readonly HashSet<string> _destroyAskedAtLine = new(StringComparer.Ordinal);

    private InventoryMutationResult DestroyAtLineCore(string entity, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost scripts)
    {
        var complexity = _inventory.Weights.TryGetValue(entity, out var weight) ? weight.Complexity : 0;
        // The points are the caller's (a worn item's wield-off point is the wear record's, not the list row's), a carried row's counted as RemovalAtLine counted them.
        var carried = WithCarriedRemovalPoints(entity, points, scripts);
        var wornOff = WornRemoval(entity, holder, carried);
        var runs = new ItemScriptRuns(this, scripts, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = complexity })
        { RemovedFrom = wornOff ? RemovalWearer(holder!, NpcWearerScripts, nameof(NpcWearerScripts)) : null, NpcTriggerer = holder is not null && KnownNpc(holder), ItemInNpcList = holder is not null && KnownNpc(holder) ? holder : null };
        var triggerer = holder ?? SessionEventKinds.PlayerEntity;
        // ARC-SCRIPT-4501 (IAT41; 0x467860 → 0x467CB0): the unlink first (an NPC's worn item leaves its place), then wield-off 25 and remove-item 28 at their lines.
        if (wornOff) { UnwearNpcItem(holder!, entity); MarkCheckWield(holder); }
        if (wornOff) runs.Run(SessionScriptPoint.WieldOff, entity, triggerer, null);
        if (runs.Failure == GameSessionFailure.None && carried.Contains(SessionScriptPoint.RemoveItem) && !IsItemDestroyed(entity)) runs.Run(SessionScriptPoint.RemoveItem, entity, triggerer, null);
        ThrowIfDisposed();
        if (!IsItemDestroyed(entity)) DestroyObject(entity);
        var failure = runs.FinishAtLine();
        ThrowIfDisposed();
        if (_revision != long.MaxValue) Revise();
        return new(GameSessionDisposition.Changed, failure, entity, null, Version) { Scripts = runs.Runs, Messages = runs.Messages };
    }

    /// <summary>
    /// ARC-MAGIC-022: the destruction of a food or scroll the hero used (0x462CC0's tail, 0x43CCA0; the cast host clears the runs'
    /// sources, 0x4574D0): the item leaves the hero's lists and is deleted, as a destroying break deletes an item. Refused for an
    /// invalid entity (<see cref="GameSessionFailure.InvalidItem"/>), a stale version, an item the hero does not hold or wears
    /// (<see cref="GameSessionFailure.ItemNotAvailable"/>), an item that is not food or a scroll (<see cref="GameSessionFailure.InventoryMismatch"/>)
    /// and a full durability budget (the deletion's record). The item's destroy script (point 2) is the host's; the session does not
    /// run it. One revision.
    /// ARC-SCRIPT-2881: the result carries the lines the removal's remove-item script (28) printed (<see cref="InventoryMutationResult.Messages"/>, in order, with the run summaries in
    /// <see cref="InventoryMutationResult.Scripts"/>) for the host to post as it posts any script's printed line; the result's <see cref="InventoryMutationResult.Item"/> is the destroyed entity.
    /// </summary>
    public InventoryMutationResult DestroyUsedItemWithLines(GameSessionVersion expected, string entity, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (UsedItemDestructionRefusalCore(entity) is { } refusal) return RejectItem(refusal);
        if (scripts is null && HeroItemPoints(entity).Contains(SessionScriptPoint.RemoveItem)) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        // ARC-SCRIPT-4442 (IAT39), ARC-SCRIPT-4627: with a script host the item is deleted after its remove-item script (28, the hero as the triggerer) ran at its line.
        if (scripts is not null)
        {
            var (runs, failure) = RemovalAtLine(entity, null, HeroItemPoints(entity), scripts);
            if (failure != GameSessionFailure.None) return RejectItem(failure);
            if (runs) return DestroyAtLine(entity, null, HeroItemPoints(entity), scripts);
        }
        DestroyObject(entity);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, entity, null, Version);
    }

    // The script points the session knows of an item the hero holds (its seed row's, the slots kept or inherited).
    private IReadOnlyList<int> HeroItemPoints(string entity) => HeldKind(entity) is { } kind ? HeroNamedItem(entity, kind).ScriptPoints : [];

    /// <summary>ARC-SCRIPT-1481: why <see cref="DestroyUsedItemWithLines"/> would refuse the item (not held or worn: <see cref="GameSessionFailure.ItemNotAvailable"/>; not food or a scroll: <see cref="GameSessionFailure.InventoryMismatch"/>;
    /// full durability budget: <see cref="GameSessionFailure.BudgetExceeded"/>), or null when it would destroy it; changes nothing. A use script run checks it before it applies any effect.</summary>
    public GameSessionFailure? UsedItemDestructionRefusal(string entity, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (UsedItemDestructionRefusalCore(entity) is { } refusal) return refusal;
        // ARC-SCRIPT-2854: with a script host the dry run of the removal's remove-item script finds a run the session cannot apply before the calling script applies anything.
        // Without one an item with a remove-item script is refused, never deleted with the script skipped (the spell path's spent scroll or food: #2881).
        if (scripts is null && HeroItemPoints(entity).Contains(SessionScriptPoint.RemoveItem)) return GameSessionFailure.ItemScriptUnsupported;
        if (RemovalRefusal(entity, null, HeroItemPoints(entity), scripts) is var removal and not GameSessionFailure.None) return removal;
        return null;
    }

    // The refusals of the destruction that no script decides.
    private GameSessionFailure? UsedItemDestructionRefusalCore(string entity)
    {
        if (!SessionValidation.Entity(entity)) return GameSessionFailure.InvalidItem;
        if (HeldKind(entity) is not { } kind || _equipment.SlotOf(entity) is not null) return GameSessionFailure.ItemNotAvailable;
        if (kind.Type is not (SessionItemType.Food or SessionItemType.Scroll)) return GameSessionFailure.InventoryMismatch;
        if (NewDurabilityRecord(entity, destroyed: true) && _durability.Count >= _limits.MaxDurabilityRecords) return GameSessionFailure.BudgetExceeded;
        return null;
    }

    /// <summary>ARC-SCRIPT-4077: the budget refusal of <see cref="DestroyLyingItem"/> asked before it runs, for a run that destroys a lying or thrown item: <see cref="GameSessionFailure.BudgetExceeded"/> when the destroy would need
    /// a new durability record and the budget is full, else null; an item already destroyed is left as it is (null). Changes nothing; a use script run checks it before it applies any effect. The other refusals of the destroy
    /// (the item not on the ground yet, as a thrown item in flight) are the destroy's own.</summary>
    public GameSessionFailure? LyingItemDestructionRefusal(string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return GameSessionFailure.InvalidItem;
        if (_durability.Destroyed.Contains(entity)) return null;
        return NewDurabilityRecord(entity, destroyed: true) && _durability.Count >= _limits.MaxDurabilityRecords ? GameSessionFailure.BudgetExceeded : null;
    }

    /// <summary>
    /// ARC-DEV-259 (B14): the destruction of an item lying on the ground, which the hero placed (thrown, dropped, made, kit) or an NPC's seed item
    /// lying where it was dropped or thrown (ARC-DEV-262, <see cref="QueryDroppedItem"/>), or since ARC-MAGIC-5821 any item the map's data or a
    /// broken container's spill laid there, by a spell's
    /// Destroy component (0x451AF0 → 0x43CCA0): a thrown grenade destroys itself this way after its explosion. The item leaves the ground and is
    /// deleted, as a destroying break deletes an item. Refused for an invalid entity (<see cref="GameSessionFailure.InvalidItem"/>), a stale
    /// version, an item that is not on the ground (<see cref="GameSessionFailure.ItemNotAvailable"/>: a held, worn or already destroyed one is
    /// left as it is, as the original leaves a destroyed object) and a full durability budget. The item's destroy script (point 2) and the
    /// spell runs that name the item (<see cref="SessionSpellRunActionKind.ObjectGone"/>) are the host's. One revision.
    /// </summary>
    public GameSessionMutationResult DestroyLyingItem(GameSessionVersion expected, string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        // ARC-DEV-262: an NPC's seed item lying where a critical dropped it or its NPC threw it is on the ground too.
        // ARC-MAGIC-5821: so is an item the map's data lays on the ground and one a broken container spilled.
        if (_inventory.PlacedItem(entity) is null && DroppedItemOf(entity) is null && !LiesInASeed(entity) || _durability.Destroyed.Contains(entity))
            return new(GameSessionDisposition.Rejected, GameSessionFailure.ItemNotAvailable, Version);
        if (NewDurabilityRecord(entity, destroyed: true) && _durability.Count >= _limits.MaxDurabilityRecords)
            return new(GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded, Version);
        if (_revision == long.MaxValue) return new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, Version);
        DestroyObject(entity);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>ARC-MAGIC-5821 (AC4): whether the item lies on the ground of <paramref name="map"/>, whatever laid it there: placed by the session (the hero's drop, a made or a kit item), the map's data, a broken container's spill or an NPC's drop.
    /// False for a held, taken, thrown (in flight) or destroyed item and for a map whose inventory is not attached.</summary>
    public bool QueryItemLies(SessionMapId map, string entity)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        return !ItemInFlight(entity) && LiesLoose(map, entity) == true;
    }

    private bool LiesInASeed(string entity) =>
        !_inventory.Taken.Contains(entity) && !ItemInFlight(entity) && _inventory.Seeds.Any(pair => LooseCell(pair.Key, pair.Value, entity) is not null);
}
