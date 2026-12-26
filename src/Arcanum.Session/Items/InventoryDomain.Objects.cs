using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

// What the session itself put on the maps and numbered: junk piles, pools of blood and created objects (scenery, eye candy, critters). A created critter also holds items, so it is a holder in the seed of the map
// it stands on, and comes, moves and goes there together with its record.
internal sealed partial class InventoryDomain
{
    /// <summary>The number was given to a new object of this origin; it is never given again.</summary>
    internal void NumberGiven(SessionObjectOrigin origin, int number) => Objects.NumberGiven(origin, number);

    // ---- junk piles ----

    /// <summary>Items on one cell have gathered into a new pile.</summary>
    internal void GatherPile(SessionJunkPile pile) => Objects.AddPile(pile);

    /// <summary>A dropped item joins the pile it fell on.</summary>
    internal void JoinPile(SessionJunkPile pile, SessionJunkPileItem item) => Objects.ReplacePile(pile with { Items = Array.AsReadOnly([.. pile.Items, item]) });

    /// <summary>The pile was laid out anew: each of its items lies in the slot named for it.</summary>
    internal void ArrangePile(SessionJunkPile pile, IReadOnlyList<InventoryArrangePlacement> placements)
    {
        var slots = placements.ToDictionary(placement => placement.Key, placement => placement.Slot, StringComparer.Ordinal);
        Objects.ReplacePile(pile with { Items = Array.AsReadOnly(pile.Items.Select(item => item with { Slot = slots[item.Entity] }).ToArray()) });
    }

    /// <summary>The item lies in no pile any more.</summary>
    internal void LeavePile(string item) => Objects.LeaveItem(item);

    /// <summary>The pile is gone; its items stay where they lie.</summary>
    internal void ForgetJunkPile(string entity) => Objects.RemovePile(entity);

    // ---- pools of blood ----

    /// <summary>A dead critter left this pool.</summary>
    internal void LeavePool(SessionBloodPool pool) => Objects.AddPool(pool);

    /// <summary>The pool is gone.</summary>
    internal void ForgetPool(string entity) => Objects.RemovePool(entity);

    // ---- created objects ----

    /// <summary>The session created this object. A critter is at once a holder of its map's seed (when none is attached, the next one gets it in <see cref="Complete"/>).</summary>
    internal void RecordCreated(SessionCreatedObject made)
    {
        Objects.AddCreated(made);
        if (made.Kind == SessionCreatedKind.Critter && _seeds.TryGetValue(made.Map, out var seed) && seed.AddCreatedHolder(made.Entity)) SeedGeneration++;
    }

    /// <summary>A created critter stands on another map now, with all it holds: it is a holder of that map's seed and of no other's.</summary>
    internal void MoveCreatedCritter(string entity, SessionMapId map, CellCoord cell)
    {
        Objects.MoveCreated(entity, map, cell);
        foreach (var (seedMap, seed) in _seeds)
            if (seedMap != map && seed.RemoveCreatedHolder(entity)) SeedGeneration++;
        if (_seeds.TryGetValue(map, out var destination) && destination.AddCreatedHolder(entity)) SeedGeneration++;
    }

    /// <summary>Created scenery or eye candy is gone.</summary>
    internal void ForgetCreated(string entity) => Objects.RemoveCreated(entity);

    /// <summary>A created critter is gone, after its items: with what it wore, their slots, its place among the holders of its map and its record.</summary>
    internal void ForgetCreatedCritter(string entity)
    {
        ForgetHolder(entity);
        foreach (var seed in _seeds.Values) if (seed.RemoveCreatedHolder(entity)) SeedGeneration++;
        Objects.RemoveCreated(entity);
    }

    /// <summary>A spell run ended: the objects it created stay and belong to no run.</summary>
    internal void LetGoOfRun(int run) => Objects.ReleaseRun(run);

    // ---- restore ----

    // ARC-WORLD-063: the junk piles within the bounds, each a pile entity (junk:n) once, on a valid map and cell, its items once in all
    // piles with rectangles inside the grid that do not overlap; a placed item in a pile lies on the pile's map and cell, any other
    // item in a pile is no item of the hero's, of an NPC's added list or deleted (a seed item, checked when its seed attaches).
    internal GameSessionFailure RestoreJunkPiles(IReadOnlyList<SessionJunkPile> saved, IReadOnlySet<string> destroyed)
    {
        if (saved.Count > SessionJunkPile.MaxPiles || saved.Sum(pile => (long)(pile?.Items?.Count ?? 0)) > SessionJunkPile.MaxItems) return GameSessionFailure.BudgetExceeded;
        var piles = new HashSet<string>(StringComparer.Ordinal);
        var items = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pile in saved)
        {
            if (pile?.Items is null || SessionJunkPile.Number(pile.Entity) is null || !piles.Add(pile.Entity) || !SessionValidation.Map(pile.Map) ||
                !GameSessionOwner.DropCellFits(pile.Cell)) return GameSessionFailure.InvalidSnapshot;
            foreach (var item in pile.Items)
            {
                if (item is null || !SessionValidation.Entity(item.Entity) || !items.Add(item.Entity) || piles.Contains(item.Entity) ||
                    !InventoryGridRules.Fits(item.Grid, InventoryGridRules.ContainerRows) || destroyed.Contains(item.Entity))
                    return GameSessionFailure.InvalidSnapshot;
                var held = PlacedItem(item.Entity) is { } placed ? placed.Map != pile.Map || placed.Cell != pile.Cell
                    : Taken.Contains(item.Entity) || NpcOf(item.Entity) is not null;
                if (held) return GameSessionFailure.InvalidSnapshot;
            }
            // Rectangles inside the grid (checked above) overlap when they cover fewer cells than their areas add up to.
            if (pile.Items.Sum(item => (long)item.Width * item.Height) !=
                InventoryGridRules.Occupied(pile.Items.Select(item => item.Grid), InventoryGridRules.ContainerRows).Count(cell => cell))
                return GameSessionFailure.InvalidSnapshot;
            Objects.AddPile(pile with { Items = Array.AsReadOnly(pile.Items.ToArray()) });
        }
        return GameSessionFailure.None;
    }

    // ARC-RENDER-041: the saved pools within the bound, each a pool entity (pool:n) once, left by the hero (only in a session with one)
    // or an NPC, at most once per recorded death, on a valid map and cell, created at or after that death and not after the saved clock.
    internal GameSessionFailure RestoreBloodPools(IReadOnlyList<SessionBloodPool> saved, bool hero, long clockMs)
    {
        if (saved.Count > SessionBloodPool.MaxPools) return GameSessionFailure.BudgetExceeded;
        var entities = new HashSet<string>(StringComparer.Ordinal);
        var deaths = new HashSet<(string, long)>();
        foreach (var pool in saved)
        {
            if (pool is null || SessionBloodPool.Number(pool.Entity) is null || !entities.Add(pool.Entity) ||
                (pool.Critter == SessionEventKinds.PlayerEntity ? !hero : !SessionValidation.Entity(pool.Critter) || pool.Critter == SessionEventKinds.AbsentRole) ||
                !deaths.Add((pool.Critter, pool.DeathTimeMs)) || !SessionValidation.Map(pool.Map) || pool.Cell.X < 0 || pool.Cell.Y < 0 ||
                pool.DeathTimeMs < 0 || pool.CreatedMs < pool.DeathTimeMs || pool.CreatedMs > clockMs)
                return GameSessionFailure.InvalidSnapshot;
            Objects.AddPool(pool);
        }
        return GameSessionFailure.None;
    }

    // ARC-DEV-084 (TM1): the high-water marks of the junk and pool numbers, after the piles and pools are in: a mark never sits below
    // a number a saved pile or pool holds (the older schema's load had no mark, so its piles and pools set it).
    internal GameSessionFailure RestoreObjectMarks(SessionObjectRecords saved)
    {
        if (saved.LastJunkNumber < 0 || saved.LastPoolNumber < 0) return GameSessionFailure.InvalidSnapshot;
        Objects.NumberGiven(SessionObjectOrigin.JunkPile, Math.Max(saved.LastJunkNumber, Objects.Piles.Select(pile => SessionJunkPile.Number(pile.Entity) ?? 0).DefaultIfEmpty(0).Max()));
        Objects.NumberGiven(SessionObjectOrigin.BloodPool, Math.Max(saved.LastPoolNumber, Objects.Pools.Select(pool => SessionBloodPool.Number(pool.Entity) ?? 0).DefaultIfEmpty(0).Max()));
        return GameSessionFailure.None;
    }

    // The saved created objects within the bounds, each a scenery or eye-candy entity once, by the prefix of its kind, of a prototype in range, on a valid map and cell, created not after the saved clock.
    internal GameSessionFailure RestoreCreatedObjects(SessionObjectRecords saved, long clockMs)
    {
        if (saved.Created.Count > SessionCreatedObject.MaxObjects) return GameSessionFailure.BudgetExceeded;
        if (saved.LastCreatedNumber < 0) return GameSessionFailure.InvalidSnapshot;
        var entities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var made in saved.Created)
        {
            if (made is null || !Enum.IsDefined(made.Kind) || SessionCreatedObject.KindOf(made.Entity) != made.Kind || !entities.Add(made.Entity) ||
                made.Prototype is < 1 or > SessionCreatedObject.MaxPrototype || !SessionValidation.Map(made.Map) || !GameSessionOwner.DropCellFits(made.Cell) ||
                Math.Abs((long)made.OffsetX) > SessionCreatedObject.MaxOffset || Math.Abs((long)made.OffsetY) > SessionCreatedObject.MaxOffset ||
                made.CreatedMs < 0 || made.CreatedMs > clockMs || made.Run is < 0 ||
                made.Summoner is not null && (!SessionValidation.Entity(made.Summoner) || made.Summoner == SessionEventKinds.AbsentRole))
                return GameSessionFailure.InvalidSnapshot;
            Objects.AddCreated(made);
        }
        Objects.NumberGiven(SessionObjectOrigin.Scenery, Math.Max(saved.LastCreatedNumber, saved.Created.Select(made => SessionCreatedObject.Number(made.Entity) ?? 0).DefaultIfEmpty(0).Max()));
        return GameSessionFailure.None;
    }

    /// <summary>A created object whose run the save did not keep is on no run's list: a later run in that slot must not find it.</summary>
    internal void LetGoOfLostRuns(Func<int, bool> kept)
    {
        foreach (var run in Objects.Created.Select(made => made.Run).OfType<int>().Distinct().ToArray())
            if (!kept(run)) Objects.ReleaseRun(run);
    }
}
