using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4325 (slice 4 of #4292): what the hero's occupancy overlay needs from the side that shows the world, kept narrow: the session, the
/// hero's grid (its chart), the shown map's attackable object targets (which name the destroyed, switched-off and switched-on objects), the AI
/// host (its movers), the companion group and the combat host (a critter's death). The viewer implements it over its hosts, the headless quest
/// kit over its world. It decides nothing: every rule of the overlay is <see cref="AreaPcOverlay"/>'s.
/// </summary>
public interface IPcOccupancyLive
{
    /// <summary>The session the overlay reads (null before one is bound: the overlay is then empty).</summary>
    GameSessionOwner? Session { get; }
    /// <summary>The hero's AREA grid session whose chart maps the world cells to the chart's (null when the hero has none).</summary>
    AreaGridSession? Grid { get; }
    /// <summary>The runtime number of the shown map.</summary>
    int Map { get; }
    /// <summary>The shown map's object targets (null while the map has none bound); the same instance while nothing was rebound.</summary>
    AreaObjectTargets? ObjectTargets();
    /// <summary>The AI host of the shown map (null without one).</summary>
    AreaAiHost? Ai { get; }
    /// <summary>The group of the hero's companions of the moment (null without one).</summary>
    AreaCompanionGroup? Companions { get; }
    /// <summary>The combat host of the shown map (null without one: nobody then reads as dead by a body).</summary>
    AreaCombatHost? Combat { get; }
    /// <summary>ARC-MAGIC-5460: the type and flags of a prototype file by its number, which say whether a created scenery blocks; null while the module's prototypes cannot be read yet.</summary>
    Func<int, SessionSummonPrototype?>? CreatedPrototypes => null;
    /// <summary>The light level (0..255) of the shown map's world cells as the light-aware checks read it now, for the many cells of one route plan. Full light everywhere for a world without lighting.</summary>
    Func<CellCoord, int> CellLights() => static _ => AttackRules.MaxLightLevel;
    /// <summary>The prowling training of an NPC by its own sheet; none reads as untrained.</summary>
    SkillTraining ProwlingTraining(string entity) => SkillTraining.None;
}

/// <summary>
/// ARC-WORLD-016/065/092/1436 (ARC-SCRIPT-4325): the hero's live occupancy overlay, written once for the viewer and the headless quest kit
/// (they were <c>AreaPcOccupancy</c> and its helpers in the viewer and nothing in the kit). The hero's steps and its route are admitted against
/// it: the companions' cells and records, the destroyed and switched-off objects (the original's lists skip them, ledger FC1-FC3), the AI host's
/// movers and the NPCs the map data stores off that a script switched on (ARC-WORLD-1436). It also answers the death state of a critter record
/// (the route's critter checks). Caller-serialized, like the world; every answer is cached while its inputs are the same instances.
/// </summary>
public sealed class AreaPcOverlay(IPcOccupancyLive live)
{
    private static readonly IReadOnlySet<AreaObjectKey> NoRemoved = new HashSet<AreaObjectKey>();
    private (IReadOnlySet<AreaObjectKey> Removed, AreaOccupancy Value)? _removedOnly;
    private (AreaOccupancy? Base, object Host, long Version, object Free, AreaOccupancy Value)? _pcMovers;
    private readonly Dictionary<AreaOccupancy, AreaOccupancy> _companionMovers = new(ReferenceEqualityComparer.Instance);
    private (object Host, long Version, object Free) _companionMoversStamp = (new(), -1, new());
    private (object Host, long Movers, GameSessionVersion Session, HashSet<string> Free)? _freeMovers;
    private readonly Dictionary<object, AreaOccupancy?> _switchedOnOccupancy = new(ReferenceEqualityComparer.Instance);
    private (object List, object? Host, long Moved, object? Free)? _switchedOnStamp;
    private static readonly object NoBase = new();
    private readonly AreaCreatedPieces _pieces = new();
    private readonly Dictionary<object, AreaOccupancy> _piecesOver = new(ReferenceEqualityComparer.Instance);
    private (object? World, AreaChart? Chart, IReadOnlySet<CellCoord> Cells) _piecesStamp = (null, null, new HashSet<CellCoord>());

    /// <summary>The PC's live overlay: the companions' (which moves the removed objects too), or with no companions the removed objects alone
    /// (null when there are none), with the AI host's movers, the switched-on NPCs and the created critters that have not moved laid over it.</summary>
    public AreaOccupancy? Pc() => WithWindows(WithPieces(WithCreated(WithSwitchedOn(WithAiMovers(CompanionPc())))));

    // The hero's own body jumps windows; the monster body of a spell only as its art does.
    private AreaOccupancy? WithWindows(AreaOccupancy? occupancy) => live.Session?.QueryTraitArt(AiSchedulerRules.Pc) is { } monster && !WindowJumpRules.MayJump(AreaNpcWornArt.TraitArt(0, monster))
        ? (occupancy ?? AreaOccupancy.None).WithWindowsBlocked() : occupancy;

    /// <summary>ARC-MAGIC-5460: the world cells of the shown map that created scenery holds against every walk (the same set while no piece came or went).</summary>
    public IReadOnlySet<CellCoord> Pieces() => _pieces.Cells(live.Session, live.Map, live.CreatedPrototypes);

    /// <summary>ARC-MAGIC-5490: the created sceneries standing on the shown map by their world cell, as the line of fire reads them (kept while <see cref="AreaCreatedPieces"/>'s stamp stays).</summary>
    public IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>> Sceneries() => _pieces.Sceneries(live.Session, live.Map, live.CreatedPrototypes);

    private readonly AreaKnownTraps _traps = new();

    /// <summary>ARC-WORLD-5470: the cells of the shown map's traps that the PC's side and a free NPC know, in world cells (the same sets while no trap was laid, spotted, fired, disarmed or removed).</summary>
    public AreaTrapCells KnownTraps() => _traps.World(live.Session, live.Map, live.ObjectTargets());

    /// <summary><see cref="KnownTraps()"/> in the cells of <paramref name="chart"/>, for the routes planned on it.</summary>
    public AreaTrapCells KnownTraps(AreaChart chart) => _traps.On(chart, live.Session, live.Map, live.ObjectTargets());

    /// <summary>ARC-WORLD-5470: the cells whose trap the hero knows, on its grid's chart (<see cref="AreaGridSession.KnownTraps"/>); null without a grid.</summary>
    public IReadOnlySet<CellCoord>? HeroKnownTraps() => live.Grid is { } grid ? KnownTraps(grid.Chart).PcSide : null;

    private readonly AreaBurningTiles _fires = new();

    /// <summary>The chart cells with burning scenery that the critter <paramref name="walker"/> keeps out of now (the hero is <see cref="AiSchedulerRules.Pc"/>); null when nothing burns or it does not mind fire
    /// (<see cref="AreaBurningTiles.Avoids"/>). The same set while no fire began or ended.</summary>
    public IReadOnlySet<CellCoord>? Fires(AreaChart chart, string walker) =>
        _fires.On(chart, live.Session, live.Map, live.ObjectTargets()) is { Count: > 0 } fires && AreaBurningTiles.Avoids(live.Session, live.Combat, walker) ? fires : null;

    /// <summary>The burning cells the hero keeps out of, on its grid's chart (<see cref="AreaGridSession.Fires"/>); null without a grid.</summary>
    public IReadOnlySet<CellCoord>? HeroFires() => live.Grid is { } grid ? Fires(grid.Chart, AiSchedulerRules.Pc) : null;

    /// <summary>
    /// The light of the cells of <paramref name="chart"/> when the critter <paramref name="walker"/> (the hero is <see cref="AiSchedulerRules.Pc"/>) keeps to the dark now (<see cref="StealthRules.KeepsToDark"/>); null for any other.
    /// The light is taken at the first cell asked, so an answer that is only looked at costs nothing.
    /// </summary>
    public Func<CellCoord, int>? WayLight(AreaChart chart, string walker)
    {
        if (live.Session is not { } session) return null;
        var hero = walker == AiSchedulerRules.Pc;
        if (!session.IsConcealed(hero ? SessionCombatant.Hero : SessionCombatant.Critter(walker))
            || !StealthRules.KeepsToDark(true, hero ? session.QueryHeroSkills()?[Skill.Prowling].Training ?? SkillTraining.None : live.ProwlingTraining(walker))) return null;
        Func<CellCoord, int>? levels = null;
        return cell => chart.ToWorld(cell) is var at ? (levels ??= live.CellLights())(new(checked((int)at.X), checked((int)at.Y))) : default;
    }

    /// <summary><see cref="WayLight"/> of the hero on its grid's chart (<see cref="AreaGridSession.Light"/>); null without a grid.</summary>
    public Func<CellCoord, int>? HeroWayLight() => live.Grid is { } grid ? WayLight(grid.Chart, AiSchedulerRules.Pc) : null;

    /// <summary>ARC-MAGIC-5460: the overlay of <see cref="Pieces"/> alone, for a reader that asks no live actor (the pointer over the ground); null without a piece.</summary>
    public AreaOccupancy? PiecesOnly() => WithPieces(null);

    // The pieces are the outermost layer, so no cache of the layers below has to know them; its own is keyed by the layer below and emptied when the set or the chart changed.
    private AreaOccupancy? WithPieces(AreaOccupancy? occupancy)
    {
        if (Pieces() is not { Count: > 0 } world || live.Grid is not { } grid) return occupancy;
        if (!ReferenceEquals(_piecesStamp.World, world) || _piecesStamp.Chart != grid.Chart)
        {
            _piecesOver.Clear();
            _piecesStamp = (world, grid.Chart, world.Select(cell => grid.Chart.ToChart(new(cell.X, cell.Y))).ToHashSet());
        }
        if (_piecesOver.Count > 64) _piecesOver.Clear();
        var key = (object?)occupancy ?? NoBase;
        if (_piecesOver.TryGetValue(key, out var known)) return known;
        return _piecesOver[key] = (occupancy ?? AreaOccupancy.None).WithPieces(_piecesStamp.Cells);
    }

    /// <summary>Whether the AI movers' overlay of the PC is held (the resources probe's check that a full clear dropped it).</summary>
    public bool HoldsMovers => _pcMovers is not null;

    /// <summary>The overlay of a companion's step: the AI host's movers, the switched-on NPCs and the created critters that have not moved laid over <paramref name="occupancy"/> (identity without either).</summary>
    public AreaOccupancy ForCompanion(AreaOccupancy occupancy) => WithPieces(WithCreated(WithSwitchedOn(AiMoversMoved(occupancy))) ?? occupancy)!;

    /// <summary>The shown map's objects the session destroyed or switched off (the same set while nothing changed); they block no step.</summary>
    public IReadOnlySet<AreaObjectKey> Removed() =>
        live.Session is { } session && live.ObjectTargets() is { } targets ? targets.Gone(session) : NoRemoved;

    /// <summary>One object's membership of <see cref="Removed"/>, without walking every object of the map (ARC-RENDER-3126).</summary>
    public bool IsRemoved(AreaObjectKey key) => live.Session is { } session && live.ObjectTargets() is { } targets && targets.IsGone(session, key);

    /// <summary>ARC-WORLD-1436: the NPCs the map data stores off that the session switched on, with their data cells (none without object targets or a session).</summary>
    public IReadOnlyList<(AreaObjectKey Key, string Entity, CellCoord World)> SwitchedOnNpcs() =>
        live.Session is { } session && live.ObjectTargets() is { } targets ? targets.SwitchedOn(session) : [];

    /// <summary>ARC-WORLD-073: whether a T0 critter record is dead in the session or its map data (the route's critter checks).</summary>
    public bool CritterDead(AreaObjectKey key) => live.Session is { } owner && CritterDead(live.Combat, owner, live.Map, key);

    /// <summary>Whether a critter record is dead in the session or its map data (a drop's and a line of fire's dead test too).</summary>
    public static bool CritterDead(AreaCombatHost? combat, GameSessionOwner owner, int map, AreaObjectKey key) =>
        combat?.Target(owner, map, key) is { } target &&
            (target.Dead || target.Build.Combat is { } built && owner.QueryLife(built.Target).View?.Status.IsDead == true);

    private AreaOccupancy? CompanionPc()
    {
        if (live.Companions is { } group) return group.OccupancyForPc();
        var removed = Removed();
        if (removed.Count == 0) return null;
        if (_removedOnly is { } known && ReferenceEquals(known.Removed, removed)) return known.Value;
        var value = AreaOccupancy.None.WithRemoved(removed);
        _removedOnly = (removed, value);
        return value;
    }

    private AreaOccupancy? WithAiMovers(AreaOccupancy? occupancy)
    {
        if (live.Ai is not { } host || host.Movers.All.Count == 0 || live.Grid is not { } grid) return occupancy;
        var free = CellFreeMovers(host);
        if (_pcMovers is { } known && ReferenceEquals(known.Base, occupancy) && ReferenceEquals(known.Host, host) && known.Version == host.Movers.Version && ReferenceEquals(known.Free, free)) return known.Value;
        var moved = (occupancy?.Moved ?? new HashSet<AreaObjectKey>()).Concat(host.Movers.Moved);
        var held = (occupancy?.Occupied ?? new HashSet<CellCoord>()).Concat(host.Movers.Held(free.Contains).Select(cell => grid.Chart.ToChart(new(cell.X, cell.Y))));
        var value = new AreaOccupancy(moved, held);
        _pcMovers = (occupancy, host, host.Movers.Version, free, value);
        return value;
    }

    private AreaOccupancy AiMoversMoved(AreaOccupancy occupancy)
    {
        if (live.Ai is not { } host || host.Movers.All.Count == 0 || live.Grid is not { } grid) return occupancy;
        var free = CellFreeMovers(host);
        if (!ReferenceEquals(_companionMoversStamp.Host, host) || _companionMoversStamp.Version != host.Movers.Version || !ReferenceEquals(_companionMoversStamp.Free, free) || _companionMovers.Count > 64)
        {
            _companionMovers.Clear();
            _companionMoversStamp = (host, host.Movers.Version, free);
        }
        if (_companionMovers.TryGetValue(occupancy, out var known)) return known;
        var value = new AreaOccupancy(occupancy.Moved.Concat(host.Movers.Moved),
            occupancy.Occupied.Concat(host.Movers.Held(free.Contains).Select(cell => grid.Chart.ToChart(new(cell.X, cell.Y)))));
        _companionMovers[occupancy] = value;
        return value;
    }

    // ARC-WORLD-4594, ARC-WORLD-1474: the movers that hold no cell now (dead, switched off or destroyed) and the dead switched-on NPCs, the life stamp
    // of the overlays. Each is a session write, which the movers' version does not count, so the set is read again when the session revised or the
    // movers changed; an unchanged set keeps its instance, and with it the overlays built over it.
    private HashSet<string> CellFreeMovers(AreaAiHost host)
    {
        var session = live.Session?.Version ?? default;
        if (_freeMovers is { } known && ReferenceEquals(known.Host, host) && known.Movers == host.Movers.Version && known.Session == session) return known.Free;
        var free = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mover in host.Movers.All)
            if (host.HoldsNoCell(mover.Entity)) free.Add(mover.Entity);
        foreach (var npc in SwitchedOnNpcs())
            if (host.MoverDead(npc.Entity)) free.Add(npc.Entity);
        if (_freeMovers is { } before && ReferenceEquals(before.Host, host) && before.Free.SetEquals(free)) free = before.Free;
        _freeMovers = (host, host.Movers.Version, session, free);
        return free;
    }

    /// <summary>ARC-WORLD-1436: the overlay with the cells of the NPCs switched on from the map data's off flag held (the T0 evidence lists no blocker for them); the ones the AI walked off their cell are its movers', and a companion (which
    /// does not run) has left its data cell.</summary>
    private AreaOccupancy? WithSwitchedOn(AreaOccupancy? occupancy)
    {
        if (live.Grid is not { } grid || SwitchedOnNpcs() is not { Count: > 0 } list) return occupancy;
        var ai = live.Ai;
        var free = ai is null ? null : CellFreeMovers(ai);
        var stamp = (List: (object)list, Host: (object?)ai, Moved: ai?.Movers.Version ?? -1, Free: (object?)free);
        if (_switchedOnStamp != stamp) { _switchedOnStamp = stamp; _switchedOnOccupancy.Clear(); }
        var key = (object?)occupancy ?? NoBase;
        if (_switchedOnOccupancy.TryGetValue(key, out var known)) return known;
        var cells = list.Where(n => ai is { } host ? host.Scene.Npcs.Any(m => m.Entity == n.Entity) && !host.Movers.IsMoved(n.Entity) && !free!.Contains(n.Entity) : live.Companions?.Companions.Any(c => c.Entity == n.Entity) != true)
            .Select(n => grid.Chart.ToChart(new(n.World.X, n.World.Y))).ToArray();
        var value = cells.Length == 0 ? occupancy : (occupancy ?? AreaOccupancy.None).WithHeld(cells);
        _switchedOnOccupancy[key] = value;
        return value;
    }

    private readonly Dictionary<object, AreaOccupancy> _createdOver = new(ReferenceEqualityComparer.Instance);
    private (object List, AreaChart Chart, object? Group, CellCoord[] Cells)? _createdStamp;

    /// <summary>ARC-MAGIC-5584: the overlay with the cells of the created critters and the raised bodies of the map that have not moved held (<see cref="AreaAiHost.StandingWithoutBlocker"/>; the T0 evidence lists no blocker for them), less those of the party, whose cells the group
    /// holds. A lookup while nothing changed; the cells are read again when that list, the chart or the group changed.</summary>
    private AreaOccupancy? WithCreated(AreaOccupancy? occupancy)
    {
        if (live.Grid is not { } grid || live.Ai?.StandingWithoutBlocker() is not { Count: > 0 } list) return occupancy;
        var group = live.Companions;
        if (_createdStamp is not { } stamp || !ReferenceEquals(stamp.List, list) || stamp.Chart != grid.Chart || !ReferenceEquals(stamp.Group, group))
        {
            _createdOver.Clear();
            stamp = (list, grid.Chart, group, CreatedCells(list, grid.Chart, group));
            _createdStamp = stamp;
        }
        if (stamp.Cells.Length == 0) return occupancy;
        if (_createdOver.Count > 64) _createdOver.Clear();
        var key = (object?)occupancy ?? NoBase;
        if (_createdOver.TryGetValue(key, out var known)) return known;
        return _createdOver[key] = (occupancy ?? AreaOccupancy.None).WithHeld(stamp.Cells);
    }

    /// <summary>
    /// Ledger DC7: the world tiles the critters the session created on the shown map stand on now, for the drop map: where the AI host walked it, else its recorded place, else its creation tile. The dead are
    /// told apart, because a tile's list holds them and the path's gate (DC2) lets them pass. One switched off or destroyed is on no tile; one of the companion group is the group's, whose tiles the overlay holds. The session names
    /// them, so one the host has not synced yet is among them.
    /// </summary>
    public (IReadOnlyList<CellCoord> Living, IReadOnlyList<CellCoord> Bodies) CreatedTiles()
    {
        List<CellCoord> living = [], bodies = [];
        if (live.Session is not { } session) return (living, bodies);
        var (map, ai, group) = (new SessionMapId(live.Map), live.Ai, live.Companions);
        foreach (var made in session.QueryCreatedObjects(map))
        {
            if (made.Kind != SessionCreatedKind.Critter || group?.Companions.Any(c => c.Entity == made.Entity) == true) continue;
            // The host knows the flags of its row; one it has not synced has only the session's.
            if (AreaCreatedCritters.Gone(session, live.Map, made.Entity, 0) || ai?.Gone(made.Entity) == true) continue;
            var cell = ai?.Movers.Of(made.Entity)?.Cell ?? (session.QueryNpcPlace(made.Entity) is { } place && place.Map == map ? place.World : made.Cell);
            (ai?.MoverDead(made.Entity) ?? session.QueryNpcDead(made.Entity) ? bodies : living).Add(cell);
        }
        return (living, bodies);
    }

    /// <summary>
    /// Ledger DC7: the dead critters of the map data that lie off their row on the shown map, by entity, for the drop map: where the AI host has it (it walked, was pushed or its body was pulled), else its recorded
    /// place, else the cell it was recorded on as a companion (one that died in the party, of this map or of another; every later move of the body writes that same record, and a companion's record on its home map clears an older place there).
    /// The overlay holds no cell for them, because a body blocks no step (DC2). One switched off, destroyed or away on another map is not among them; the created ones are <see cref="CreatedTiles"/>'s.
    /// </summary>
    public IReadOnlyDictionary<string, CellCoord> MovedBodies()
    {
        var bodies = new Dictionary<string, CellCoord>(StringComparer.Ordinal);
        if (live.Session is not { } session) return bodies;
        var (map, ai, group) = (new SessionMapId(live.Map), live.Ai, live.Companions);
        void Add(string entity, CellCoord cell)
        {
            if (SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter || bodies.ContainsKey(entity) || !(ai?.MoverDead(entity) ?? session.QueryNpcDeadByLife(entity))) return;
            if (group?.Companions.Any(c => c.Entity == entity) == true) return;
            var home = new SessionMapId(EntityHomes.HomeOf(session, entity) ?? live.Map);
            if (AreaCompanionPlacement.Where(session, home, entity).Map != map || AreaCreatedCritters.Gone(session, home.RuntimeMap, entity, 0) || ai?.Gone(entity) == true) return;
            bodies.Add(entity, cell);
        }
        foreach (var mover in ai?.Movers.All ?? [])
            if (ai!.Movers.IsMoved(mover.Entity)) Add(mover.Entity, mover.Cell);
        foreach (var place in session.QueryNpcPlaces(map))
            if (ai?.Movers.Of(place.Entity) is null) Add(place.Entity, place.World);
        foreach (var change in session.QueryMapChanges(map))
            if (change.Key is { Scope: MapChangeScope.Entity, Property: AreaCompanionPlacement.Property, Entity: { } entity } && ai?.Movers.Of(entity) is null
                && AreaCompanionPlacement.Decode(change.Value) is { } placed) Add(entity, placed.World);
        return bodies;
    }

    // Its own method: a lambda in WithCreated would allocate its closure at every call.
    private static CellCoord[] CreatedCells(IReadOnlyList<AreaAiNpc> list, AreaChart chart, AreaCompanionGroup? group) =>
        [.. list.Where(made => group is null || !group.Absent.Contains(made.Row.Key) && !group.Companions.Any(c => c.Entity == made.Entity)).Select(made => chart.ToChart(new(made.Origin.X, made.Origin.Y)))];
}
