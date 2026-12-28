using Arcanum.Simulation;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// ARC-WORLD-2493 (ledger DD1–DD8): the original's inventory-on-destroy (0x4639E0, the one caller object destroy 0x43CCA0 with mode 1) for a map NPC the script destroy removes.
/// </summary>
public sealed partial class GameSessionOwner
{
    // The walk of 0x4639E0 over the holder's list (an NPC's or a container's: the added items, then the seed's, so reversed it runs last item first), the items with object flag 0x400000 only, and the budget refusal of laying them down.
    // ARC-WORLD-2502: <paramref name="survivors"/> are the items a regeneration of the container keeps (0x463B30, RK5): the walk runs after it, over those only.
    // ARC-SCRIPT-4119: <paramref name="dropMap"/> is the map the holder stands on when it is not the one that keeps its record (a companion carried from its home map): the seed's items become placed items there with their origin, which only the
    // hero's ground record holds (no hero, a gold pile, a key or a key ring refuses the whole destroy).
    private (List<BodyItem> Walk, GameSessionFailure Refusal) PlanHolderDestroyDrop(SessionMapId map, string entity, CellCoord cell, SessionHolderKind kind, IReadOnlySet<string>? survivors = null,
        SessionMapId? dropMap = null)
    {
        var where = dropMap ?? map;
        if (where != map && !_inventory.Seeds.ContainsKey(map)) return ([], GameSessionFailure.InventoryUnavailable);
        var unheld = false;
        var walk = new List<BodyItem>();
        var listed = _inventory.Seeds.TryGetValue(map, out var seed) && seed.Holders.TryGetValue(entity, out var holder) && holder.Kind == kind;
        if (listed)
        {
            var own = seed!.Holders[entity];
            foreach (var item in _inventory.Current(seed, own, row => DroppedCell(map, seed, row), added: false))
            {
                if (survivors?.Contains(item.Entity) == false || seed.Items[item.Entity].Facts is not { Invulnerable: true } facts) continue;
                if (where == map) walk.Add(new(item.Entity, null, true, false));
                else if (_hero is null || !InventoryDomain.Admitted(facts.Kind.Type)) unheld = true;
                else walk.Add(new(item.Entity, new(item.Entity, facts.Kind, SessionPlacedSource.Pc, map, where, cell), true, false));
            }
        }
        // ARC-SCRIPT-4119: what the session gave an NPC needs no seed row, so it drops even where the attached seed lists no holder of it (a companion of another window of the map).
        if (listed || kind == SessionHolderKind.Npc && !_inventory.Lists.IsContainer(entity))
        {
            foreach (var made in _inventory.AddedTo(entity))
                if (survivors?.Contains(made.Entity) != false && AddedItemFacts(made) is { Invulnerable: true } && AddedBodyItem(made, where, cell) is { Destroy: false } placed) walk.Add(placed);
        }
        walk.Reverse();
        var droppedCreated = walk.Count(item => item.Placed is { Source: SessionPlacedSource.Created });
        var droppedHeld = walk.Count(item => item.Placed is { } placed && placed.Source != SessionPlacedSource.Created);
        var refusal = unheld ? GameSessionFailure.ItemTypeUnsupported
            : walk.Count > 0 && !DropCellFits(cell) ? GameSessionFailure.DropTileUnfit
            : (long)_inventory.Created + droppedCreated > _limits.MaxCreatedItems || (long)_inventory.Held + droppedHeld > _limits.MaxPcItems ? GameSessionFailure.BudgetExceeded
            : GameSessionFailure.None;
        return (walk, refusal);
    }

    // The walk's items with the script points they carry: the seed row's, or the slots the session kept or the made item inherits.
    private (string Entity, IReadOnlyList<int> Points)[] RemovalItems(IReadOnlyList<BodyItem> walk, SessionMapId map, string holder)
    {
        var added = walk.Any(item => !item.Seed) ? _inventory.AddedTo(holder).ToDictionary(made => made.Entity, StringComparer.Ordinal) : [];
        return walk.Select(item => (item.Entity, Points: item.Seed
            ? KnownScriptPoints(item.Entity, _inventory.Seeds.TryGetValue(map, out var seed) && seed.Items.TryGetValue(item.Entity, out var row) ? row.Facts : null)
            : KnownScriptPoints(item.Entity, added.TryGetValue(item.Entity, out var made) ? AddedItemFacts(made) : null))).ToArray();
    }

    /// <summary>ARC-WORLD-2493: why <see cref="DestroyMapNpc"/> would refuse the NPC (<see cref="GameSessionFailure.DropTileUnfit"/>, <see cref="GameSessionFailure.BudgetExceeded"/>), or null when it would destroy it (also for a destroyed NPC, which is left as it is); changes nothing. A script run checks it before it applies any effect; with <paramref name="scripts"/> also the dry run of the remove-item scripts of the items taken out (ARC-SCRIPT-2880), without it an item with one refuses (<see cref="GameSessionFailure.ItemScriptUnsupported"/>).</summary>
    public GameSessionFailure? DestroyMapNpcRefusal(SessionMapId map, string entity, CellCoord cell, ISessionItemScriptHost? scripts = null, SessionMapId? dropMap = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return GameSessionFailure.InvalidObject;
        if (_revision >= long.MaxValue - 2) return GameSessionFailure.RevisionExhausted;
        if (_maps.Get(map, MapChangeKey.ForEntity(entity, ObjectDestroyedProperty)) == 1 || _walkingHolders.Contains(entity)) return null;
        var (walk, refusal) = PlanHolderDestroyDrop(map, entity, cell, SessionHolderKind.Npc, dropMap: dropMap);
        if (refusal != GameSessionFailure.None) return refusal;
        // ARC-SCRIPT-2880, ARC-SCRIPT-4627: a removal script that cannot run is found before the calling script applies anything.
        return WalkAtLinePlan(walk, map, entity, cell, scripts, true).Failure is var failure and not GameSessionFailure.None ? failure : null;
    }

    /// <summary>
    /// ARC-WORLD-2493 (0x43CCA0 → 0x4639E0 with mode 1, DD1–DD8): the script destroy of a map NPC, alive or dead (the destroy does not test death). The NPC is destroyed (the map change <see cref="ObjectDestroyedProperty"/>) and
    /// every item of its list whose object flag 0x400000 is set (the data's, <see cref="SessionItemFacts.Invulnerable"/>; the script toggle writes none on an item) is taken out and dropped on the NPC's cell by the drop rule
    /// (<see cref="SettleDrop"/>: a junk pile with room, else loose) with its decay event two game days on (0x466E50, 0x468090), the list walked from its last item to its first. No other item is touched: an item without the
    /// flag stays in the destroyed NPC's list, destroyed neither flagged (DD6), and a worn invulnerable item is unequipped as every take-out does (0x467860). The take-out runs no remove check (a no-drop item goes too)
    /// and no drop script. An NPC with no inventory record, or no invulnerable item, only gets the destroy. The budgets come first (<see cref="DestroyMapNpcRefusal"/>), so the destroy does all of it or is refused whole.
    /// A destroyed NPC is left as it is (TD2: <see cref="GameSessionDisposition.NoChange"/>). One revision for the destroy and one for the drops. ARC-SCRIPT-2880 (IE3): each item taken out goes through the removal (0x467860), so its remove-item script (point 28) runs with the NPC as the triggerer and the item as the attachee, the result ignored, the runs made before anything applies and committed with the destroy (the lines they print are the result's <see cref="GameSessionMutationResult.Messages"/>); without a script host an item with the point refuses the destroy (<see cref="GameSessionFailure.ItemScriptUnsupported"/>), a run the session cannot apply refuses it too. Limits: a made item's
    /// flags read as clear (its prototype is the host's), a given kit item's too, an added item whose ground record only a hero's drop makes stays out of the walk in a session with no hero, and an added item the body walk
    /// would destroy (no-display or summoned flag of its origin seed) is not dropped either; a follower or waiting companion of the hero leaves the party here (ARC-SCRIPT-4119, 0x45E180), the NPC's leave of an NPC leader (with <paramref name="leaveLeaders"/> the session unlinks it, ARC-SCRIPT-2506), its destroy script and the host's runs of it are the caller's (the script host refuses such a destroy).
    /// </summary>
    /// <param name="dropMap">ARC-SCRIPT-4119: the map the NPC stands on when it is not <paramref name="map"/>, which keeps its record (a carried companion).</param>
    [OriginalFunction(0x4639E0, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult DestroyMapNpc(GameSessionVersion expected, SessionMapId map, string entity, CellCoord cell, bool leaveLeaders = false, ISessionItemScriptHost? scripts = null,
        SessionMapId? dropMap = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidObject, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        if (_revision >= long.MaxValue - 2) return new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, Version);
        // ARC-SCRIPT-4500: a line of the walk that destroys its holder again reaches this destroy with the walk running: it does nothing (the outer walk finishes the destroy).
        if (_maps.Get(map, MapChangeKey.ForEntity(entity, ObjectDestroyedProperty)) == 1 || _walkingHolders.Contains(entity)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);

        var (walk, refusal) = PlanHolderDestroyDrop(map, entity, cell, SessionHolderKind.Npc, dropMap: dropMap);
        if (refusal != GameSessionFailure.None) return new(GameSessionDisposition.Rejected, refusal, Version);
        // ARC-SCRIPT-4500 (IAT40), ARC-SCRIPT-4627: with removal scripts to run the party links go first and the walk runs per item at its lines, the destroyed flag last (0x43CCA0, 0x4639E0).
        var (linePlan, scriptFailure) = WalkAtLinePlan(walk, map, entity, cell, scripts, true);
        if (scriptFailure != GameSessionFailure.None) return new(GameSessionDisposition.Rejected, scriptFailure, Version);
        if (linePlan is not null) return DestroyMapNpcAtLine(linePlan, map, entity, cell, leaveLeaders, dropMap);

        // The seed's items lie where they dropped (the item.dropped map change), written with the destroy: one change, all refusals before the commit.
        var edits = new List<MapChangeEdit> { new(map, MapChangeKey.ForEntity(entity, ObjectDestroyedProperty), 1) };
        foreach (var item in walk.Where(item => item.Seed && item.Placed is null)) edits.Add(new(map, MapChangeKey.ForEntity(item.Entity, ItemDroppedProperty), DroppedValue(cell)));
        var written = ApplyChanges(Version, null, edits);
        if (written.Disposition != GameSessionDisposition.Changed) return written;
        EndGoalsOfDestroyed(entity);
        // ARC-SCRIPT-2506 (0x45E180, 0x45E040): a destroy that goes through the object's own destroy (a transform's) takes the NPC out of its NPC leader's array and frees the followers it led.
        var unlinked = leaveLeaders && (_party.NpcLed.ContainsKey(entity) || _party.NpcFollowersOf(entity) is not null);
        if (unlinked) DisbandNpcLinks(entity);
        // ARC-SCRIPT-4119 (0x43CCA0 → 0x45E180, before the inventory drop): a destroyed follower of the hero, or one that waits for the hero, leaves the party.
        unlinked |= DisbandHeroFollower(entity);
        if (walk.Count == 0)
        {
            if (!unlinked) return written;
            Revise();
            return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
        }

        DropWalk(walk, dropMap ?? map, cell, worn: true);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>
    /// ARC-WORLD-2503 (the inventory-on-destroy, DD1–DD8): the destroy of created critters (a summon's expiry or dispel, a script's undo) as planned before anything changes: for each critter of <paramref name="critters"/> the walk of
    /// <see cref="PlanHolderDestroyDrop"/> over its list on its map at <paramref name="cell"/> (the live cell the caller knows, used when there is one critter; else the cell it was created on), and the first refusal of the drops
    /// (<see cref="GameSessionFailure.DropTileUnfit"/>, <see cref="GameSessionFailure.BudgetExceeded"/>), the budgets counted over all the critters' drops together.
    /// </summary>
    private (List<(SessionMapId Map, CellCoord Cell, List<BodyItem> Walk, string Holder)> Drops, GameSessionFailure Refusal) PlanCreatedCritterDrops(IReadOnlyList<SessionCreatedObject> critters, CellCoord? cell)
    {
        var drops = new List<(SessionMapId Map, CellCoord Cell, List<BodyItem> Walk, string Holder)>();
        foreach (var critter in critters)
        {
            if (critter.Kind != SessionCreatedKind.Critter) continue;
            var at = critters.Count == 1 && cell is { } live ? live : critter.Cell;
            var (walk, refusal) = PlanHolderDestroyDrop(critter.Map, critter.Entity, at, SessionHolderKind.Npc);
            if (refusal != GameSessionFailure.None) return (drops, refusal);
            // ARC-SCRIPT-2948 (0x43CCA0 at 0x43CE11, 0x459740 → 0x463860): a critter with spell flag 0x4000 then runs the whole body walk over what the invulnerable walk left.
            if ((critter.SpellFlags & SessionCreatedObject.SummonedFlag) != 0)
            {
                var rest = FullBodyWalk(critter.Map, critter.Entity, at).Where(item => walk.All(done => done.Entity != item.Entity)).ToList();
                if (rest.Any(item => !item.Destroy) && !DropCellFits(at)) return (drops, GameSessionFailure.DropTileUnfit);
                walk.AddRange(rest);
            }
            if (walk.Count > 0) drops.Add((critter.Map, at, walk, critter.Entity));
        }
        var created = drops.Sum(drop => drop.Walk.Count(item => item.Placed is { Source: SessionPlacedSource.Created }));
        var held = drops.Sum(drop => drop.Walk.Count(item => item.Placed is { } placed && placed.Source != SessionPlacedSource.Created));
        var destroyed = drops.Sum(drop => drop.Walk.Count(item => item.Destroy));
        return (drops, (long)_inventory.Created + created > _limits.MaxCreatedItems || (long)_inventory.Held + held > _limits.MaxPcItems || _durability.Count + destroyed > _limits.MaxDurabilityRecords
            ? GameSessionFailure.BudgetExceeded : GameSessionFailure.None);
    }

    // ARC-SCRIPT-2948: a created critter that carries spell flag 0x4000 (a summoned one).
    private bool SummonedCreated(string holder) => _inventory.Objects.CreatedObject(holder) is { } made && (made.SpellFlags & SessionCreatedObject.SummonedFlag) != 0;

    // The planned drops laid down, each critter's walk in its order (the critter's destroy follows and discards what is left of its list).
    private void DropCreatedCritterItems((List<(SessionMapId Map, CellCoord Cell, List<BodyItem> Walk, string Holder)> Drops, GameSessionFailure Refusal) plan)
    {
        foreach (var (map, cell, walk, _) in plan.Drops) DropWalk(walk, map, cell, worn: true);
    }

    // Tells of the items of a walk that begins now which a pile's script has destroyed or given to somebody since: nothing is left of them to lay down.
    private Func<string, bool> TakenAwaySince(IEnumerable<string> items)
    {
        var holders = items.ToDictionary(item => item, _inventory.NpcOf, StringComparer.Ordinal);
        return item => _durability.Destroyed.Contains(item) || HeldKind(item) is not null || _inventory.NpcOf(item) != holders[item];
    }

    // Each item leaves its holder in the walk's order; each placement sees the items still to come as not yet dropped (as a container's spill does), and a drop schedules the item's decay (0x468090). A worn item (an NPC's) is unequipped first.
    private void DropWalk(List<BodyItem> walk, SessionMapId map, CellCoord cell, bool worn)
    {
        var later = walk.Select(item => item.Entity).ToHashSet(StringComparer.Ordinal);
        var gone = TakenAwaySince(later);
        foreach (var entry in walk)
        {
            var (item, placed, _, destroy) = entry;
            later.Remove(item);
            if (gone(item)) continue;
            if (destroy) { DestroyObject(item); continue; }
            if (placed is not null) LayWalkItem(entry, placed);
            else if (worn) _inventory.Unwear(item);
            SettleDrop(item, map, cell, later);
            ScheduleDecay(item, map);
        }
    }

    /// <summary>
    /// ARC-WORLD-2502: why <see cref="DestroyMapContainer"/> would refuse the container (<see cref="GameSessionFailure.DropTileUnfit"/>, <see cref="GameSessionFailure.BudgetExceeded"/>, <see cref="GameSessionFailure.RevisionExhausted"/>), or null when it would destroy it
    /// (also for a destroyed container, which is left as it is). A junk pile has no walk, so only the revision can refuse it. ARC-SCRIPT-2880: <paramref name="scripts"/> as for <see cref="DestroyMapNpcRefusal"/>.
    /// </summary>
    public GameSessionFailure? DestroyMapContainerRefusal(SessionMapId map, string entity, CellCoord cell, bool junkPile, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return GameSessionFailure.InvalidObject;
        if (_revision >= long.MaxValue - 3) return GameSessionFailure.RevisionExhausted;
        if (ContainerDestroyed(map, entity) || junkPile || _walkingHolders.Contains(entity)) return null;
        var (_, walk, refusal) = PlanContainerDestroy(map, entity, cell);
        if (refusal != GameSessionFailure.None) return refusal;
        // ARC-SCRIPT-2880: the refusal of the taken-out items' removal scripts, as for an NPC.
        return WalkAtLinePlan(walk, map, entity, cell, scripts, true, container: true).Failure is var failure and not GameSessionFailure.None ? failure : null;
    }

    // The container's destroy as planned before anything changes: the regeneration a never generated 0x200 container runs first (null when none) and the walk after it.
    private (BreakGeneration? Generation, List<BodyItem> Walk, GameSessionFailure Refusal) PlanContainerDestroy(SessionMapId map, string entity, CellCoord cell)
    {
        var generation = PlanBreakGeneration(map, entity);
        var survivors = generation?.Plan.Kept.Select(item => item.Entity).ToHashSet(StringComparer.Ordinal);
        var (walk, refusal) = PlanHolderDestroyDrop(map, entity, cell, SessionHolderKind.Container, survivors);
        return (generation, walk, refusal);
    }

    private bool ContainerDestroyed(SessionMapId map, string entity) =>
        RecordedObject(_maps, map, entity) is { Condition: SessionObjectCondition.Destroyed };

    /// <summary>
    /// ARC-WORLD-2502 (ledger DD1–DD9): the script destroy of a container of the shown map; the container path of <see cref="DestroyMapNpc"/>'s rule. A junk pile (<paramref name="junkPile"/>: prototype 3043, description 3023) is only destroyed (DD2). Any other container
    /// with flag 0x200 that was never generated is regenerated first (the break's own planning, <c>GenerateOnceWorld</c>), as the break of such a container does (ARC-WORLD-1301; a revision of its own: the clear destroys every item but the
    /// persistent ones, RK5, and the walk is planned over those, so a refusal comes before the generation); then the container is destroyed (<see cref="SessionObjectCondition.Destroyed"/> with no spill cell: the items it still holds stay in its list, DD6) and every item of its list with object flag 0x400000 (the data's,
    /// <see cref="SessionItemFacts.Invulnerable"/>) is taken out and dropped on the container's cell by the drop rule with its decay event, the list walked from its last item to its first, an item the hero sold into the container as the ground record it
    /// becomes. A container already destroyed (a break, an earlier destroy) is left as it is (<see cref="GameSessionDisposition.NoChange"/>). Limits as <see cref="DestroyMapNpc"/>; the goods a regeneration makes are made items, whose flags read as
    /// clear, so none of them is dropped. The host's destroy point (2) and its runs of the container are the caller's. ARC-SCRIPT-2880 (IE3): each item taken out runs its remove-item script (28) with the container as the triggerer, as for <see cref="DestroyMapNpc"/> (the walk is planned over what the regeneration keeps; the runs are made before it and committed with the destroy).
    /// </summary>
    public GameSessionMutationResult DestroyMapContainer(GameSessionVersion expected, SessionMapId map, string entity, CellCoord cell, bool junkPile, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidObject, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        if (_revision >= long.MaxValue - 3) return new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, Version);
        if (ContainerDestroyed(map, entity) || _walkingHolders.Contains(entity)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);

        var destroyed = new MapChangeEdit(map, MapChangeKey.ForEntity(entity, ObjectConditionProperty), (long)SessionObjectCondition.Destroyed);
        if (junkPile) return ApplyChanges(Version, null, [destroyed]);

        // The walk is planned over what the regeneration keeps, so a refused destroy has changed nothing.
        var (generation, walk, refusal) = PlanContainerDestroy(map, entity, cell);
        if (refusal != GameSessionFailure.None) return new(GameSessionDisposition.Rejected, refusal, Version);
        // ARC-SCRIPT-4508 (IAT43), ARC-SCRIPT-4627: with removal scripts to run the regeneration comes first and the walk runs per item at its lines, the destroyed condition last (0x4639E0).
        var (linePlan, scriptFailure) = WalkAtLinePlan(walk, map, entity, cell, scripts, true, container: true);
        if (scriptFailure != GameSessionFailure.None) return new(GameSessionDisposition.Rejected, scriptFailure, Version);
        if (linePlan is not null) return DestroyMapContainerAtLine(linePlan, generation, map, entity, cell);

        // The seed's items lie where they dropped (the item.dropped map change), written with the destroy: one change, all refusals before the commit.
        var edits = new List<MapChangeEdit> { destroyed };
        foreach (var item in walk.Where(item => item.Seed)) edits.Add(new(map, MapChangeKey.ForEntity(item.Entity, ItemDroppedProperty), DroppedValue(cell)));
        // 0x4639E0 regenerates a container with flag 0x200 first (0x463E20): the generation is one revision of its own, as the break's is.
        // ARC-SCRIPT-4521: the lines and the failure of the regeneration's runs come back with the destroy's result, before the walk's own.
        var regenerated = SessionRestockRegeneration.None;
        if (generation is not null)
        {
            regenerated = Regenerate(generation.World, map, generation.Plan);
            Revise();
        }

        var written = ApplyChanges(Version, null, edits);
        if (written.Disposition != GameSessionDisposition.Changed) return generation is null ? written : new(written.Disposition, written.Failure != GameSessionFailure.None ? written.Failure : regenerated.FirstFailure, Version) { Messages = regenerated.PrintedLines };
        if (walk.Count > 0)
        {
            DropWalk(walk, map, cell, worn: false);
            Revise();
        }
        return new(GameSessionDisposition.Changed, regenerated.FirstFailure, Version) { Messages = regenerated.PrintedLines };
    }
}
