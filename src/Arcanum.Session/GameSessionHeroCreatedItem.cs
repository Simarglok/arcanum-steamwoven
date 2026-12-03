using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Items;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-SKILLS-1156 (ledger TT5): a new made item of <paramref name="kind"/> for the hero, as the disarm of a trap creates its device at the
    /// disarmer's location and gives it to the disarmer. The item is <c>made:n</c> with its prototype's weight facts
    /// (<see cref="AttachItemWeights"/>); it enters the hero's list when the hero can take it (the host's insert check, the weight, Technophobia and a
    /// free grid place, <see cref="HeroInsertVerdict"/>), else it stays where it was created, on the hero's tile (the answer's
    /// <see cref="InventoryMutationResult.Verdict"/> is then the refusal and the disposition still Changed, as a pick-up refused for room). Ammunition,
    /// gold, keys and key rings are not created here. One revision. Refused before any effect: no hero (<see cref="GameSessionFailure.InvalidItem"/>),
    /// the version, an item type the lists do not admit (<see cref="GameSessionFailure.ItemTypeUnsupported"/>), no free made
    /// number (<see cref="GameSessionFailure.BudgetExceeded"/>; a pack at its item limit counts as no room and leaves the item on the tile), a tile the ground cannot hold when the item must lie there
    /// (<see cref="GameSessionFailure.DropTileUnfit"/>), the revision.
    /// </summary>
    /// <remarks>
    /// ARC-SCRIPT-2910 (ledger TQ19; exe 0x4617F0 → 0x461810 → 0x466640): with <paramref name="scripts"/> the new item's prototype scripts run as for any created object moved into a list (<see cref="AddItemToNpc"/>): its get (4) script first, with the hero as the triggerer and
    /// the item as the attachee, before the insert check, and its insert-item (21) script at the end of an insert. A get script that skips the default refuses the insert as a verdict does: the item stays on the hero's tile
    /// (<see cref="InventoryMutationResult.DeclinedBy"/> is the get point, <see cref="InventoryMutationResult.Verdict"/> null, the disposition Changed); the run's effects are applied (the created item exists either way), no insert-item script runs for the item left
    /// on the ground. The runs and lines are in the result. A prototype with such a script and no host is refused (<see cref="GameSessionFailure.ItemScriptUnsupported"/>); a run the session cannot apply refuses the whole call, nothing made.
    /// </remarks>
    public InventoryMutationResult CreateItemForHero(GameSessionVersion expected, SessionItemKind kind, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(insertCheck);
        if (_hero is null || !Enum.IsDefined(kind.Type)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (kind.Type == SessionItemType.Ammo || !InventoryDomain.Admitted(kind.Type) || kind.Type == SessionItemType.Gold) return RejectItem(GameSessionFailure.ItemTypeUnsupported);
        if (NextObjectEntity(SessionObjectOrigin.Made) is not { } entity) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var (revision, seeds, map, flagVersion) = (_revision, _inventory.SeedGeneration, _actor.Map, _flags.Version);
        var weight = CreatedWeight(kind.Prototype);
        // The new item answers as the made item it will be while its scripts run (it is created after them).
        _pendingMade = (entity, kind);
        try
        {
            var hasGet = InheritedSlot(entity, SessionScriptPoint.Get) is not null;
            var hasInsert = InheritedSlot(entity, SessionScriptPoint.InsertItem) is not null;
            if ((hasGet || hasInsert) && scripts is null) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
            var runs = hasGet || hasInsert ? new ItemScriptRuns(this, scripts!, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = weight.Complexity }) : null;
            bool Stale() => _revision != revision || _inventory.SeedGeneration != seeds || _actor.Map != map || _flags.Version != flagVersion;
            ScrRunResult? gate = null;
            if (runs is not null && hasGet)
            {
                gate = runs.Run(SessionScriptPoint.Get, entity, SessionEventKinds.PlayerEntity, null);
                ThrowIfDisposed();
                if (Stale()) return RejectItem(GameSessionFailure.StaleVersion);
                if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure) with { Scripts = runs.Runs };
            }
            var declined = gate?.Outcome == ScrOutcome.SkipDefault;
            SessionInsertVerdict? verdict = null;
            if (!declined)
            {
                verdict = HeroInsertVerdict(insertCheck(new SessionInventoryItem(entity, InventoryDomain.MadeFacts(kind) with { Weight = weight.Weight, MagicWeight = weight.MagicWeight })),
                    weight.Complexity, new((int)kind.Type, weight.Weight, weight.MagicWeight, weight.Complexity), room: NewItemRoom(entity, kind));
                ThrowIfDisposed();
                // A seed attached from the callback moves no revision but may change what the hero is or how long a list is.
                if (Stale()) return RejectItem(GameSessionFailure.StaleVersion, verdict);
                if (verdict == SessionInsertVerdict.Accepted && _inventory.Held >= _limits.MaxPcItems) verdict = SessionInsertVerdict.NoRoom;
            }
            var taken = !declined && verdict == SessionInsertVerdict.Accepted;
            ScrRunResult? insertRun = null;
            if (runs is not null)
            {
                // The insert-item script runs at the end of an insert and cannot cancel it: it is run here, before the item is made, and applied with it; an item left on the ground has none.
                if (taken && hasInsert) insertRun = runs.Run(SessionScriptPoint.InsertItem, entity, SessionEventKinds.PlayerEntity, null);
                ThrowIfDisposed();
                if (Stale()) return RejectItem(GameSessionFailure.StaleVersion, verdict);
                runs.Prepare();
                if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure, verdict) with { Scripts = runs.Runs };
            }
            if (taken) CreateMadeItem(new(entity, kind, SessionCreatePlace.HeroList, weight, weight.Complexity));
            else
            {
                var (mapNow, cell) = (_actor.Map, _actor.Cell);
                if (!DropCellFits(cell)) return RejectItem(GameSessionFailure.DropTileUnfit, verdict) with { Scripts = runs?.Runs ?? [] };
                CreateMadeItem(new(entity, kind, SessionCreatePlace.Ground, weight, weight.Complexity, Map: mapNow, Cell: cell, Source: SessionPlacedSource.Made));
            }
            runs?.Commit();
            Revise();
            // ARC-SCRIPT-3957 (CIM2): only the insert check's refusal has a message; a declining get script never reaches the check (verdict null).
            if (verdict is { } refused) NoteItemRefused(refused);
            return new(GameSessionDisposition.Changed, GameSessionFailure.None, entity, verdict, Version)
                { DeclinedBy = declined ? SessionScriptPoint.Get : null, InsertScript = insertRun, Scripts = runs?.Runs ?? [], Messages = runs?.Messages ?? [] };
        }
        finally { _pendingMade = null; }
    }

    /// <summary>
    /// ARC-SCRIPT-3942 (ledger TZ59; 0x447220 case 0x28 → 0x43CCA0): why the script transform of the item <paramref name="entity"/> the hero holds into a new made item of
    /// <paramref name="kind"/> would be refused, or null when <see cref="DestroyTransformedItem"/> and then <see cref="CreateItemForHero"/> can both go through; changes nothing.
    /// Modelled for a generic item into a generic item: refused for no hero or a new item of another type (<see cref="GameSessionFailure.ItemTypeUnsupported"/>), an item the hero
    /// does not hold or wears (<see cref="GameSessionFailure.ItemNotAvailable"/>) or of another type (<see cref="GameSessionFailure.InventoryMismatch"/>), an item with a destroy script
    /// (<see cref="GameSessionFailure.ItemScriptUnsupported"/>), one that is the source of a running spell (<see cref="GameSessionFailure.ItemEffectUnsupported"/>), a remove-item
    /// script the session cannot apply, the durability or made-number budget, a hero's tile that could not hold the new item if it were refused (<see cref="GameSessionFailure.DropTileUnfit"/>)
    /// and an exhausted revision counter.
    /// </summary>
    public GameSessionFailure? ItemTransformRefusal(string entity, SessionItemKind kind, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (TransformedItemRefusalCore(entity) is { } refusal) return refusal;
        if (_hero is null || kind.Type != SessionItemType.Generic) return GameSessionFailure.ItemTypeUnsupported;
        if (NextObjectEntity(SessionObjectOrigin.Made) is null) return GameSessionFailure.BudgetExceeded;
        if (!DropCellFits(_actor.Cell)) return GameSessionFailure.DropTileUnfit;
        if (_revision >= long.MaxValue - 1) return GameSessionFailure.RevisionExhausted;
        if (scripts is null && HeroItemPoints(entity).Contains(SessionScriptPoint.RemoveItem)) return GameSessionFailure.ItemScriptUnsupported;
        if (scripts is not null && RunRemovalScript(entity, null, HeroItemPoints(entity), scripts).Done is { } dry) return dry.Failure;
        return null;
    }

    /// <summary>
    /// ARC-SCRIPT-3942 (ledger TZ58, TZ59): the destroy step of a script transform of the generic item the hero holds (0x43CCA0 on an item in an inventory: out of the list
    /// through 0x467860 with its remove-item script, then destroyed). The new item is created by <see cref="CreateItemForHero"/> afterwards, so the old one's grid place is free
    /// when the new one is placed. Refused as <see cref="ItemTransformRefusal"/> refuses the old item, and for a stale version. One revision; the removal's lines are in the result.
    /// </summary>
    public InventoryMutationResult DestroyTransformedItem(GameSessionVersion expected, string entity, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (TransformedItemRefusalCore(entity) is { } refusal) return RejectItem(refusal);
        if (scripts is null && HeroItemPoints(entity).Contains(SessionScriptPoint.RemoveItem)) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var removal = scripts is null ? new RemovalScripted(null, null) : RunRemovalScript(entity, null, HeroItemPoints(entity), scripts);
        if (removal.Done is { } refused) return refused;
        removal.Runs?.Commit();
        DestroyObject(entity);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, entity, null, Version) { Scripts = removal.Runs?.Runs ?? [], Messages = removal.Runs?.Messages ?? [] };
    }

    // The refusals of the old item that no script run decides.
    private GameSessionFailure? TransformedItemRefusalCore(string entity)
    {
        if (!SessionValidation.Entity(entity)) return GameSessionFailure.InvalidItem;
        if (IsItemDestroyed(entity) || HeldKind(entity) is not { } kind || _equipment.SlotOf(entity) is not null) return GameSessionFailure.ItemNotAvailable;
        if (kind.Type != SessionItemType.Generic) return GameSessionFailure.InventoryMismatch;
        if (HeroItemPoints(entity).Contains(ScrPoint.Destroy)) return GameSessionFailure.ItemScriptUnsupported;
        if (HasItemRuns(entity)) return GameSessionFailure.ItemEffectUnsupported;
        if (NewDurabilityRecord(entity, destroyed: true) && _durability.Count >= _limits.MaxDurabilityRecords) return GameSessionFailure.BudgetExceeded;
        return null;
    }
}
