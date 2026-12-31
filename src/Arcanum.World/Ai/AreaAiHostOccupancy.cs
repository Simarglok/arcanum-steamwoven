// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

// Which critters stand on which tiles of the shown map.
public sealed partial class AreaAiHost
{
    private CellCoord? CompanionCell(string id)
    {
        foreach (var (entity, _, cell) in _scene.Shared.Companions())
            if (entity == id) return cell;
        return null;
    }

    /// <summary>
    /// ARC-DEV-144 (MIG13 S9c, GT94): the critters standing on <paramref name="cell"/> for the burning objects' damage: the hero, the shown map's NPCs that are still on it and the companions here, dead ones included (the damage path itself
    /// ignores a dead critter, 0x4B4784, but it counts as reached for the round gate). Items lying on the tile are not listed (NOT READY: the map's objects take no damage in the viewer).
    /// </summary>
    public IReadOnlyList<string> CrittersOn(CellCoord cell)
    {
        var found = new List<string>();
        if (Tile(Pc) == cell) found.Add(Pc);
        foreach (var npc in _scene.Npcs)
            if (!Gone(npc.Entity) && Tile(npc.Entity) == cell && !found.Contains(npc.Entity)) found.Add(npc.Entity);
        foreach (var companion in _scene.Shared.Companions())
            if (companion.Cell == cell && !found.Contains(companion.Entity)) found.Add(companion.Entity);
        return found;
    }

    // A living critter (the hero, a companion, an NPC of the map) other than the mover on the cell.
    private bool LivingCritterOn(CellCoord cell, string mover)
    {
        if (mover != Pc && Tile(Pc) == cell && !(Status(Pc)?.IsDead ?? true)) return true;
        foreach (var npc in _scene.Npcs)
            if (npc.Entity != mover && Tile(npc.Entity) == cell && !Gone(npc.Entity) && !CreatedUnlisted(npc.Entity) && !(Status(npc.Entity)?.IsDead ?? true)) return true;
        return _scene.Shared.Companions().Any(c => c.Cell == cell && c.Entity != mover);
    }

    // ARC-MAGIC-5584: a created critter that is destroyed or switched off; false for every other critter.
    private bool CreatedUnlisted(string entity) => _created.Contains(entity) && _npcs.TryGetValue(entity, out var npc) && AreaCreatedCritters.Gone(_session, _scene.RuntimeMap, entity, npc.Row);

    /// <summary>ARC-WORLD-4594, ARC-MAGIC-5584: whether a critter of this host holds no cell now: dead, switched off or destroyed, a created one included.</summary>
    public bool HoldsNoCell(string entity) => MoverDead(entity) || Gone(entity) || CreatedUnlisted(entity);

    private (AreaAiScene Scene, GameSessionVersion Session, long Movers, IReadOnlyList<AreaAiNpc> Value)? _standing;
    // The NPCs of the scene its map data holds dead: a handful on a few maps, so they are looked for once per scene.
    private (AreaAiScene Scene, AreaAiNpc[] Npcs)? _mapBodies;

    private AreaAiNpc[] MapBodies()
    {
        if (_mapBodies is not { } known || !ReferenceEquals(known.Scene, _scene)) _mapBodies = known = (_scene, [.. _scene.Npcs.Where(npc => AreaNpcWornArt.DeadInData(npc.Row))]);
        return known.Npcs;
    }

    /// <summary>
    /// The living critters without a mover that the step evidence of the map data has no blocker for. ARC-MAGIC-5584 (ledger CPB1): the created critters that stand on their creation cell (<see cref="AreaAiNpc.Origin"/>) without a mover and hold it, as the original's tile list holds a
    /// critter from its creation on. The map data has no blocker for them, and from the first step on <see cref="Movers"/> holds their cells, so each is held once. The same goes for an NPC its map data holds dead that was raised: the evidence has it as dead on its cell. These two kinds alone are walked, and only when the
    /// session, the movers or the host's roster changed since the last call; an unchanged list keeps its instance.
    /// </summary>
    public IReadOnlyList<AreaAiNpc> StandingWithoutBlocker()
    {
        var bodies = MapBodies();
        if (_created.Count == 0 && bodies.Length == 0) return [];
        var session = _session.Version;
        if (_standing is { } known && ReferenceEquals(known.Scene, _scene) && known.Session == session && known.Movers == Movers.Version) return known.Value;
        var list = new List<AreaAiNpc>();
        foreach (var entity in _created)
            if (Movers.Of(entity) is null && _npcs.TryGetValue(entity, out var npc) && !HoldsNoCell(entity)) list.Add(npc);
        foreach (var npc in bodies)
            if (Movers.Of(npc.Entity) is null && _npcs.ContainsKey(npc.Entity) && !HoldsNoCell(npc.Entity)) list.Add(npc);
        var value = _standing is { } before && before.Value.SequenceEqual(list) ? before.Value : list;
        _standing = (_scene, session, Movers.Version, value);
        return value;
    }

    /// <summary>
    /// The created critters the host runs whose saved light burns, dead or alive: the original's create builds the light of the object at once, a kill leaves it, a destroy frees it and the
    /// object's off flag switches it off (<see cref="Gone"/>). A created critter in the party is the companion group's (0x442260, 0x4D9590; ledger R5857-1, ARC-RENDER-5857).
    /// </summary>
    public IReadOnlyList<AreaAiNpc> CreatedLit() => _created.Count == 0 ? [] : [.. _created.Where(entity => !Gone(entity)).Select(entity => _npcs.GetValueOrDefault(entity)).OfType<AreaAiNpc>()];

    /// <summary>ARC-AI-4617: how many planner overlays the host built since it was built (one per route plan or step question while what the
    /// overlay reads stays as it is, never one per assessed step).</summary>
    public int OverlayBuilds { get; private set; }

    // ARC-AI-4617: the overlay of one plan or step question, kept from one assessed step to the next while its stamp stays the same and built
    // again when the stamp moved. The route source asks at every step it assesses, and a plan that fails may assess hundreds of steps. The stamp
    // covers everything the overlay reads: the session's revision (the removed set and the switched-on NPCs), the movers' version, the hero's
    // cell and the companions' cells, which the shown map's grids keep outside the session; so a portal's unlock script that the step test runs
    // and that destroys an object or moves a critter changes the overlay of the steps after it, as a live overlay does.
    private Func<AreaOccupancy?> OccupancyOnce(string mover, string? target, bool roundWindows = false)
    {
        (GameSessionVersion Session, long Movers, CellCoord? Hero, IReadOnlyList<(string Entity, AreaObjectKey Key, CellCoord Cell)> Companions, AreaOccupancy Value)? built = null;
        return () =>
        {
            var session = _session.Version;
            var movers = Movers.Version;
            var hero = Tile(Pc);
            var companions = _scene.Shared.Companions();
            if (built is { } known && known.Session == session && known.Movers == movers && known.Hero == hero
                && (ReferenceEquals(known.Companions, companions) || known.Companions.SequenceEqual(companions))) return known.Value;
            var value = Occupancy(mover, target, companions);
            if (roundWindows || !JumpsWindows(mover)) value = value.WithWindowsBlocked();
            built = (session, movers, hero, companions, value);
            return value;
        };
    }

    // The planner's overlay for the mover: every moved T0 record, and the live cells of the hero, the companions and the other movers
    // (chart cells); the target's own cell does not block a path into it.
    private AreaOccupancy Occupancy(string mover, string? target, IReadOnlyList<(string Entity, AreaObjectKey Key, CellCoord Cell)> companions)
    {
        OverlayBuilds++;
        var moved = new List<AreaObjectKey>(Movers.Moved);
        var held = new List<CellCoord>();
        if (mover != Pc && target != Pc && Tile(Pc) is { } hero) held.Add(ToChart(hero));
        // ARC-WORLD-4594, ARC-WORLD-1474: a dead, switched-off or destroyed mover holds no cell (each is a session write, so OccupancyOnce's session stamp
        // builds this again).
        foreach (var other in Movers.All)
            if (other.Entity != mover && other.Entity != target && !HoldsNoCell(other.Entity)) held.AddRange(new[] { other.Cell }.Concat(other.From is { } f ? [f] : []).Select(ToChart));
        foreach (var (entity, key, cell) in companions)
        {
            moved.Add(key);
            if (entity != mover && entity != target) held.Add(ToChart(cell));
        }
        if (target is not null && (Key(target) ?? FoughtObject(mover, target)) is { } targetKey) moved.Add(targetKey);
        // ARC-WORLD-1436: an NPC switched on from the map data's off flag stands where the data has it and holds that cell (the T0 evidence lists none for it).
        foreach (var (_, entity, world) in _scene.Shared.SwitchedOn())
            if (entity != mover && entity != target && _npcs.ContainsKey(entity) && !Movers.IsMoved(entity) && !Gone(entity) && !MoverDead(entity)) held.Add(ToChart(world));
        // ARC-MAGIC-5584: a created critter or a raised body of the map that has not moved holds the cell it was made or lay on; one in the party is the group's, above.
        foreach (var made in StandingWithoutBlocker())
            if (made.Entity != mover && made.Entity != target && !companions.Any(c => c.Entity == made.Entity)) held.Add(ToChart(made.Origin));
        var occupancy = new AreaOccupancy(moved, held).WithPieces(Pieces());
        return _scene.Shared.Removed() is { Count: > 0 } removed ? occupancy.WithRemoved(removed) : occupancy;
    }
}
