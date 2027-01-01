using System.Collections.ObjectModel;
using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

/// <summary>
/// Where a companion stands, kept in the session as one map-local entity change of the NPC (property
/// <see cref="Property"/> on the NPC's map, project-defined): the world cell and facing packed into one value, so a
/// placement is one atomic change. Absent means its serialized T0 cell. Values outside the packing are refused.
/// </summary>
public static class AreaCompanionPlacement
{
    public const string Property = "npc.cell";

    // ARC-DEV-094: one packing for a companion's cell and the place of a walking resident (SessionNpcPlacement).
    public static long Encode(CellCoord world, NeighborDirection facing) => SessionNpcPlacement.Encode(world, facing);

    public static (CellCoord World, NeighborDirection Facing)? Decode(long value) => SessionNpcPlacement.Decode(value);

    public static MapChangeKey Key(string entity) => MapChangeKey.ForEntity(entity, Property);

    /// <summary>
    /// ARC-AI-1622: an NPC the AI host walked before the hero took it into the party stands where the session recorded it (<see cref="GameSessionOwner.QueryNpcPlace"/>, written at each
    /// step the host commits), not on its map row's T0 cell, which is where a group built from the row would start it. Records that place as the companion's cell (the group starts a
    /// companion on it) when <paramref name="map"/> is where the NPC stands, no companion cell is recorded for it yet and a place is. Returns the session's failure, None otherwise.
    /// </summary>
    public static GameSessionFailure SeedFromNpcPlace(GameSessionOwner session, AreaCompanionTemplate template, SessionMapId map)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(template);
        var where = Where(session, template.Home, template.Entity);
        if (where.Error is not null || where.Map != map || where.Placement is not null) return GameSessionFailure.None;
        if (session.QueryNpcPlace(template.Entity) is not { } place || place.Map != map) return GameSessionFailure.None;
        var result = session.ApplyChanges(session.Version, null, Edits(template, map, place.World, place.Facing));
        return result.Disposition == GameSessionDisposition.Rejected ? result.Failure : GameSessionFailure.None;
    }

    /// <summary>
    /// The place the hero's new companion joined from (ARC-WORLD-5873): where the AI host walked or turned it on <paramref name="map"/>, while no companion cell is recorded for it. The join (0x45DE90) writes neither
    /// the location nor the rotation. The first placement recorded (<see cref="Edits(AreaCompanionTemplate, SessionMapId, CellCoord, NeighborDirection)"/>) takes the walked place away, so only a join finds one (or, once, a save from before this rule whose companion stands as its map data has it). Null for a
    /// free NPC. A critter the session created keeps its walked place, the session's record of where it stands: every companion record writes it too, and the host's record (<see cref="GameSessionOwner.RecordNpcPlace"/>) takes the companion cell away, so the
    /// one found here is always its present one (ARC-WORLD-6229).
    /// </summary>
    internal static (CellCoord World, NeighborDirection Facing)? JoinedFrom(GameSessionOwner session, AreaCompanionTemplate template, SessionMapId map) =>
        map == template.Home && session.QueryCompanion(template.Entity).Standing != CompanionStanding.Free
            && Where(session, template.Home, template.Entity) is { Error: null, Placement: null } where && where.Map == map
            && session.QueryNpcPlace(template.Entity) is { } place && place.Map == map ? (place.World, place.Facing) : null;

    // A companion's own record replaces the place the AI host left it on, so neither a later join nor the host (once the NPC is its own again) goes back to that older place (ARC-WORLD-5873).
    private static MapChangeEdit NoNpcPlace(SessionMapId home, string entity) => new(home, SessionNpcPlacement.Key(entity), null);

    /// <summary>
    /// Where the session recorded the NPCs that stand on <paramref name="map"/>, for the AI host: the place the host left each on, else the companion cell of one that has no such place: the body of a companion that
    /// died on its home map is the host's again and lies where it died (ledger CW11). The two never disagree but in an older save: there the host's place is the later one when the body was pulled, but may be the older one of a follower that joined before ARC-WORLD-5873; the records do not tell the cases apart.
    /// </summary>
    internal static IReadOnlyList<SessionNpcPlace> StandingPlaces(GameSessionOwner session, SessionMapId map)
    {
        var places = session.QueryNpcPlaces(map);
        var walked = places.Select(place => place.Entity).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. places,
            .. session.QueryMapChanges(map)
                .Where(change => change.Key.Scope == MapChangeScope.Entity && change.Key.Property == Property && change.Key.Entity is { } entity && !walked.Contains(entity) && Decode(change.Value) is not null)
                .OrderBy(change => change.Key.Entity, StringComparer.Ordinal)
                .Select(change => new SessionNpcPlace(change.Key.Entity!, map, Decode(change.Value)!.Value.World, Decode(change.Value)!.Value.Facing, session.QueryNpcOffset(change.Key.Entity!))),
        ];
    }

    /// <summary>The cell of one NPC's entry of <see cref="StandingPlaces"/>, asked for it alone; null when none is recorded there or it is away on another map.</summary>
    internal static CellCoord? StandingCell(GameSessionOwner session, SessionMapId map, string entity)
    {
        if (session.QueryMapChange(map, MapKey(entity)) is { } away && away != map.RuntimeMap) return null;
        if (session.QueryNpcPlace(entity) is { } place) return place.Map == map ? place.World : null;
        return session.QueryMapChange(map, Key(entity)) is { } value ? Decode(value)?.World : null;
    }

    /// <summary>ARC-WORLD-017: on the NPC's home map, the runtime map it stands on while it is elsewhere (absent = home).</summary>
    public const string MapProperty = Arcanum.World.EntityHomes.AwayProperty;

    public static MapChangeKey MapKey(string entity) => MapChangeKey.ForEntity(entity, MapProperty);

    /// <summary>
    /// ARC-DEV-079 (MIG4): on the NPC's home map, the world cell its stored object lies on (the T0 cell the home map's data lists it at),
    /// written with every recorded placement (every placement but the stored cell in the map data's facing) and cleared with the one that equals it. The original's object carries
    /// its own record wherever it stands (FM3); here the record is read from the home map's data, and a home that opens only as a window
    /// (the main world map) needs the sector to read, which nothing else keeps once the NPC has left (the T0 cell is not a change).
    /// </summary>
    public const string HomeProperty = "npc.home";

    public static MapChangeKey HomeKey(string entity) => MapChangeKey.ForEntity(entity, HomeProperty);

    /// <summary>The recorded stored cell of <paramref name="entity"/> on its home map, or null (none recorded, or unreadable).</summary>
    public static CellCoord? HomeCell(GameSessionOwner session, SessionMapId home, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.QueryMapChange(home, HomeKey(entity)) is { } value && Decode(value) is { } placed ? placed.World : null;
    }

    /// <summary>The recorded stored cells of the NPCs of <paramref name="home"/>, by entity (an unreadable value is left out).</summary>
    public static IReadOnlyDictionary<string, CellCoord> HomeCells(GameSessionOwner session, SessionMapId home)
    {
        ArgumentNullException.ThrowIfNull(session);
        var cells = new SortedDictionary<string, CellCoord>(StringComparer.Ordinal);
        foreach (var change in session.QueryMapChanges(home))
            if (change.Key.Scope == MapChangeScope.Entity && change.Key.Property == HomeProperty && change.Key.Entity is { } entity && Decode(change.Value) is { } placed)
                cells[entity] = placed.World;
        return cells;
    }

    /// <summary>
    /// Where a companion stands (ARC-WORLD-017, project policy): on its home map unless the home map's
    /// <see cref="MapProperty"/> names another runtime map, and there on that map's <see cref="Property"/> (absent on the
    /// home map = its T0 cell; required elsewhere). An unreadable value is an error, never a guess.
    /// </summary>
    public static AreaCompanionWhere Where(GameSessionOwner session, SessionMapId home, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        var map = home;
        if (session.QueryMapChange(home, MapKey(entity)) is { } away)
        {
            if (away is < 1 or > int.MaxValue || away == home.RuntimeMap) return new(home, null, "map unreadable");
            map = new((int)away);
        }
        if (session.QueryMapChange(map, Key(entity)) is not { } value)
            return map == home ? new(map, null, null) : new(map, null, "placement missing on map " + map.RuntimeMap);
        return Decode(value) is { } placed ? new(map, placed, null) : new(map, null, "placement unreadable");
    }

    /// <summary>
    /// ARC-SCRIPT-4278: whether the session places the NPC on another map than <paramref name="shown"/>: its away change names one, or it still carries the teleported mark on one (a map's open takes the mark off,
    /// so this holds one sent to its own home map, which keeps no away change). An NPC the session records nowhere else answers false.
    /// </summary>
    public static bool StandsElsewhere(GameSessionOwner session, SessionMapId shown, string entity)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(entity);
        if (session.QueryEntityChanges(entity, SessionTeleportedMark.Property).Any(mark => mark.Map != shown)) return true;
        return Arcanum.World.EntityHomes.HomeOf(session, entity) is { } home && Where(session, new(home), entity).Map != shown;
    }

    /// <summary>ARC-SCRIPT-4298 (lifted from the viewer's <c>CompanionIncluded</c>): whether a map's companion template is in the shown map's group: a follower or a waiting one always, a free one only
    /// when it stands elsewhere than at its home (or its placement cannot be read).</summary>
    public static bool Included(GameSessionOwner session, AreaCompanionTemplate template)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(template);
        if (session.QueryCompanion(template.Entity).Standing != CompanionStanding.Free) return true;
        var where = Where(session, template.Home, template.Entity);
        return where.Map != template.Home || where.Placement is not null || where.Error is not null;
    }

    /// <summary>The changes that record a companion standing on <paramref name="map"/> at <paramref name="world"/>: the placement
    /// (<see cref="Edit"/>) and the stored cell of its home map (<see cref="HomeProperty"/>), which is written whenever the placement is
    /// written and cleared when it is cleared (ARC-DEV-079). The place the AI host left the NPC on before it joined goes with it (ARC-WORLD-5873).</summary>
    public static IReadOnlyList<MapChangeEdit> Edits(AreaCompanionTemplate template, SessionMapId map, CellCoord world, NeighborDirection facing)
    {
        ArgumentNullException.ThrowIfNull(template);
        var edit = Edit(template, map, world, facing);
        // ARC-MAGIC-050: a created critter has no home map data to point at: the session holds it on the map it stands on.
        // Its walked place is the session's record of where it stands (the object directory, the AI host's restore and the drop map read it), so it goes along and is right when the critter leaves the group or dies in it.
        if (template.Created) return [edit, new(map, SessionNpcPlacement.Key(template.Entity), SessionNpcPlacement.Encode(world, facing))];
        return [edit, new(template.Home, HomeKey(template.Entity), edit.Value is null ? null : Encode(template.HomeWorld, NeighborDirection.XPlus)), NoNpcPlace(template.Home, template.Entity)];
    }

    /// <summary>The change that records a companion standing on <paramref name="map"/> at <paramref name="world"/>: on its
    /// home map, its T0 cell in the facing of its map data (<see cref="AreaCompanionTemplate.MapFacing"/>, ARC-RENDER-5735) clears the key; anywhere else the cell is always written.</summary>
    public static MapChangeEdit Edit(AreaCompanionTemplate template, SessionMapId map, CellCoord world, NeighborDirection facing)
    {
        ArgumentNullException.ThrowIfNull(template);
        return map == template.Home && world == template.HomeWorld && facing == template.MapFacing
            ? new(map, Key(template.Entity), null)
            : new(map, Key(template.Entity), Encode(world, facing));
    }

    /// <summary>ARC-WORLD-2161: <see cref="Edits(AreaCompanionTemplate, SessionMapId, CellCoord, NeighborDirection)"/> for an NPC known by its entity, its home map and its stored cell there.
    /// The facing of its map data is not known here (ARC-RENDER-5735), so the placement is always written, on its stored cell too.</summary>
    public static IReadOnlyList<MapChangeEdit> Edits(string entity, SessionMapId home, CellCoord homeWorld, SessionMapId map, CellCoord world, NeighborDirection facing)
    {
        return [new(map, Key(entity), Encode(world, facing)), new(home, HomeKey(entity), Encode(homeWorld, NeighborDirection.XPlus)), NoNpcPlace(home, entity)];
    }
}

/// <summary>A companion standing on a map whose body the map's own scene does not draw: its identity, the map whose stored data holds
/// it (<see cref="HomeMap"/>) and the stored cell recorded for it there (<see cref="HomeCell"/>, null for an NPC that left before it
/// was recorded).</summary>
public readonly record struct AreaVisitor(string Entity, int HomeMap, CellCoord? HomeCell);

/// <summary>
/// ARC-DEV-079 (MIG4, TM3): the companions that stand on <c>map</c> (a recorded cell, <see cref="AreaCompanionPlacement.Property"/>) and
/// have no body among <c>templates</c>, the bodies of the map's own scene (ARC-WORLD-048 named them as not talkable for want of a kept
/// body; since this slice their body is read from their home map by <see cref="AreaHomeDirectory"/>). A cell is recorded on a map other
/// than the home map only while the companion stands there (the transfer clears it on the map it leaves); <c>shown</c> keeps only cells the
/// viewer has loaded (on the main map, a companion recorded in another window is not "here", whatever its home). The home map is the one
/// that carries the NPC's away change (<see cref="Arcanum.World.EntityHomes"/>), else the map itself (a companion of another window of
/// it); the stored cell is the one recorded on that map.
/// </summary>
public static class AreaVisitors
{
    public static IReadOnlyList<AreaVisitor> Here(GameSessionOwner session, SessionMapId map, IEnumerable<AreaCompanionTemplate> templates,
        Func<CellCoord, bool>? shown = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(templates);
        var known = templates.Select(t => t.Entity).ToHashSet(StringComparer.Ordinal);
        return session.QueryMapChanges(map)
            .Where(c => c.Key.Scope == MapChangeScope.Entity && c.Key.Property == AreaCompanionPlacement.Property && c.Key.Entity is { } e && !known.Contains(e)
                && (shown is null || (AreaCompanionPlacement.Decode(c.Value) is { } placed && shown(placed.World))))
            .Select(c => c.Key.Entity!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(entity =>
            {
                var home = Arcanum.World.EntityHomes.HomeOf(session, entity) ?? map.RuntimeMap;
                return new AreaVisitor(entity, home, AreaCompanionPlacement.HomeCell(session, new(home), entity));
            })
            // ARC-SCRIPT-4119: a destroyed visitor's body is not read.
            .Where(visitor => !AreaUseScriptHost.Destroyed(session, visitor.HomeMap, visitor.Entity)).ToArray();
    }

    /// <summary>The stored cell to read <paramref name="map"/>'s window around when the map opens only as a window and the viewer holds
    /// none of it: the lowest-entity NPC of that map that stands on another map now (its away change, <c>npc.map</c>: the companions the
    /// resolver is asked about), else the lowest-entity NPC with a recorded stored cell (a follower waiting elsewhere on its own map).
    /// The resolver holds one window per map: NOT READY for companions away from two windows of one map, whose second is kept out of the
    /// rules until MIG9.</summary>
    public static CellCoord? HomeWindow(GameSessionOwner session, int map)
    {
        ArgumentNullException.ThrowIfNull(session);
        var cells = AreaCompanionPlacement.HomeCells(session, new(map));
        foreach (var (entity, cell) in cells)
            if (session.QueryMapChange(new(map), AreaCompanionPlacement.MapKey(entity)) is not null) return cell;
        return cells.Count == 0 ? null : cells.First().Value;
    }
}

/// <summary>A companion's map and recorded placement there (null = its T0 cell on its home map), or why it cannot be read.</summary>
public readonly record struct AreaCompanionWhere(SessionMapId Map, (CellCoord World, NeighborDirection Facing)? Placement, string? Error);

/// <summary>One companion of the shown map: its own authoritative grid session and follow goal.</summary>
public sealed class AreaCompanion
{
    internal AreaCompanion(AreaCompanionTemplate template, AreaGridSession grid, CompanionFollower follow)
    {
        Template = template; Grid = grid; Follow = follow;
    }

    public AreaCompanionTemplate Template { get; }
    public AreaSpeaker Speaker => Template.Speaker;
    public string Entity => Template.Entity;
    public AreaCompanionFacts Facts => Template.Facts;
    public AreaObjectKey Key => Template.Key;
    /// <summary>The serialized T0 chart cell of the NPC on its home map.</summary>
    public CellCoord Origin => Template.HomeOrigin;
    public AreaGridSession Grid { get; internal set; }
    public CompanionFollower Follow { get; }
    public CompanionStanding Standing { get; internal set; }
    public CompanionFollowUpdate LastUpdate { get; internal set; }
    public int Jumps { get; internal set; }
    /// <summary>Whether a run of the companion's own walk lives: after its leader, to an ordered tile or off a shared cell, up to the end of its last step. An arrival, a refused step or an interrupt ends the
    /// whole run and nothing is left of it (ledger OL19, R5879). The loyalty step runs only without one (decision D5).</summary>
    public bool FollowGoal => Follow.Route.Status == RouteFollowStatus.Following || Grid.State.Phase != MovementPhase.Settled;
    /// <summary>ARC-WORLD-045: when the companion's next AI tick (and loyalty step) is due, or null before its first.</summary>
    public SimulationTime? NextAiTick { get; internal set; }
    /// <summary>ARC-WORLD-075: whether the companion's walk passes living critters, set from the session at each
    /// <see cref="AreaCompanionGroup.Drive"/> and <see cref="AreaCompanionGroup.StepTo"/>: yes while it is not in combat mode. Its follow and walk-order goals plan with the
    /// request's flag 0x10 (the approach walks' path step asks the flag builder with its second argument set, as the PC's walk does,
    /// ledger LR2 and LR10) and its steps are admitted like the PC's since ARC-WORLD-074; false keeps the ordinary overlay.</summary>
    public bool PassesCritters { get; internal set; }
    /// <summary>The way it faces now, the one answer of the group for the drawing, the rules and the travel (the original's art rotation, which travels with the object, 0x4D39A0; ARC-RENDER-5871).</summary>
    public NeighborDirection Facing => Grid.State.Facing;
    /// <summary>ARC-WORLD-111: the gait clock of its drawn walk cycle; a rebuilt group starts a fresh one (until it moves or turns, its body is the T0 frame when it faces as its map data).</summary>
    public AreaBodyCycle Cycle { get; } = new();
    /// <summary>ARC-WORLD-115: whether the AI host's last step of it runs (its gait while the host holds it).</summary>
    public bool AiRunning { get; internal set; }
    /// <summary>ARC-RENDER-2539: whether the step the AI host gave was the stealth walk (a concealed follower below prowling expert, 0x42EDC0). ARC-RENDER-2564: for a companion the host does not hold it is set at each
    /// <see cref="AreaCompanionGroup.Drive"/> from the follow decision's own walk (the group's <see cref="AreaCompanionGroup.ProwlingTraining"/> and the session's flag).</summary>
    public bool AiSneaking { get; internal set; }
    /// <summary>The grid's time when the AI host gave its last step.</summary>
    internal SimulationTime? StepGivenAt { get; set; }
    /// <summary>ARC-RENDER-2564 (0x42EDC0): the follow decision's run is not permitted, so it walks: the concealment flag is set and the prowling training is below master, or (ARC-COMBAT-5726, 0x42B940) the encumbrance level is 4 or more.
    /// Set at each <see cref="AreaCompanionGroup.Drive"/>.</summary>
    public bool RunRefused { get; internal set; }
    /// <summary>ARC-COMBAT-5726: whether the follow decision's walk runs now; in the Original setting a companion that becomes overloaded then runs on until this run ends.</summary>
    internal bool FollowRunning { get; set; }
    /// <summary>A script sent it out of the loaded window (<see cref="AreaCompanionGroup.SendBeyond"/>): the session has its place, and the group is built again without it.</summary>
    public bool Beyond { get; internal set; }
    // The leader's step last compared, and the answer: a Speed is read once a step.
    private (ActiveSegment Step, bool Outpaced)? _leaderStep;
    /// <summary>Whether this companion's walk does not keep up with the step its leader takes (a stride up to a quarter longer still does); null while the leader stands.</summary>
    internal bool? OutpacedBy(MovementState leader)
    {
        if (leader.Segment is not { } step) return null;
        if (_leaderStep is { } known && ReferenceEquals(known.Step, step)) return known.Outpaced;
        var outpaced = Grid.StepTime(MovementGait.Walk, step.Direction) is { } own && own.Value.CompareTo(step.Duration.Value * ExactScalar.Create(5, 4)) > 0;
        _leaderStep = (step, outpaced);
        return outpaced;
    }
    /// <summary>ARC-RENDER-5384: the pixel offset of its map data (object fields 3 and 4), which its T0 body is drawn at.</summary>
    public (int X, int Y) MapOffset => _mapOffset ??= new AreaAiNpc(Entity, Speaker.Row, default).MapOffset;
    private (int X, int Y)? _mapOffset;
    /// <summary>ARC-RENDER-5384: the pixel offset it stands at now (the same fields every critter has): the map data's until its first walk turns or ends, an action's end node zeroes it or it is moved at once.
    /// Unlike an NPC the AI walks it is carried whole over the straight steps (its grid walks from centre to centre).</summary>
    public (int X, int Y) Rest { get; internal set; }
    private NeighborDirection? _walking;

    internal void Centre() { Rest = (0, 0); _walking = null; }

    // ARC-RENDER-5551 (WO9): an interrupted push adds its last line sample; the offset of a walk the push ended was dropped with the walk (WO4).
    internal void LeaveOffCentre((int X, int Y) offset)
    {
        var before = _walking is null ? Rest : (X: 0, Y: 0);
        Rest = (before.X + offset.X, before.Y + offset.Y); _walking = null;
    }

    // After each advance: a walk that changed its direction or came to rest drops the offset (WO3, WO4).
    internal void ObserveWalk(Func<string, bool>? goesOn = null)
    {
        if (Rest == (0, 0)) return;
        var state = Grid.State;
        if (state.Phase == MovementPhase.Settled) { if (_walking is not null && goesOn?.Invoke(Entity) != true) Centre(); }
        else if (_walking is { } before && before != state.Facing) Centre();
        else _walking = state.Facing;
    }
}

/// <summary>
/// ARC-WORLD-016: the measured companions of one AREA map as moving actors. Each one walks on its own
/// <see cref="AreaGridSession"/> over the map's T0 step evidence with the live overlay of <see cref="AreaOccupancy"/>:
/// its T0 record no longer blocks, and the PC and the other companions block where they stand (ARC-WORLD-075: only while the
/// companion is in combat mode; out of it its plan and steps pass them and T0 critters, <see cref="AreaCompanion.PassesCritters"/>). While the session
/// party says it follows the PC, <see cref="CompanionFollower"/> drives it after the PC at each frame boundary; a
/// waiting or free companion stands where it stopped. The PC is admitted against the companions in the same way.
/// Placement lives in the session (<see cref="AreaCompanionPlacement"/>) only when the host records it (quick save,
/// leaving the map), like the PC's. The drawn body is the NPC's T0 frame moved with the actor; ARC-WORLD-111: the viewer
/// draws its walk or run cycle and its facing on it (<see cref="AreaBodyMoveArt"/>). ARC-WORLD-017: a companion stands on the map the session names (<see cref="AreaCompanionPlacement.Where"/>),
/// so a group holds the companions of every home map standing here (visitors too) and lists the home companions standing
/// elsewhere as <see cref="Absent"/>; <see cref="Carry"/> gives the session changes of a map transfer. Caller-serialized;
/// no Godot.
/// </summary>
public sealed class AreaCompanionGroup
{
    public const string ActorPrefix = "AREA_COMPANION_";
    public const string Capabilities = "AREA_NPC_T0_BODY_FOLLOWER_V1";
    private readonly AreaStepSnapshot _steps;
    private readonly AreaChart _chart;
    private readonly SessionMapId _map;
    private readonly AreaCompanion[] _companions;
    private readonly HashSet<AreaObjectKey> _absent;
    private readonly IReadOnlyList<string> _away;

    private AreaCompanionGroup(AreaStepSnapshot steps, AreaChart chart, SessionMapId map, AreaCompanion[] companions, HashSet<AreaObjectKey> absent,
        IReadOnlyList<string> away)
    {
        _steps = steps; _chart = chart; _map = map; _companions = companions; _absent = absent; _away = away;
    }

    public IReadOnlyList<AreaCompanion> Companions => _companions;
    /// <summary>ARC-MAGIC-4644: the companions as a cast map's visitors (<see cref="AreaSpellCastMap"/>). Each is found by its entity whichever
    /// rows the shown window holds (a row in another window of this map, or on its home map); one the window's rows already list is not joined twice.</summary>
    public IReadOnlyList<(string Entity, AreaObjectRecord Row)> CastVisitors() => [.. _companions.Select(c => (c.Entity, c.Speaker.Row))];

    /// <summary>ARC-MAGIC-021: where the companions stand for a cast map: each on its committed cell, one that is <see cref="Absent"/> on none.</summary>
    public void PlaceForCast(IDictionary<AreaObjectKey, (long X, long Y)?> placed)
    {
        ArgumentNullException.ThrowIfNull(placed);
        foreach (var key in _absent) placed[key] = null;
        foreach (var companion in _companions) placed[companion.Key] = WorldCell(companion.Speaker);
    }

    public SessionMapId Map => _map;
    /// <summary>Companions whose home is this map and who stand on another one or, led by the hero, outside the loaded window, or whose recorded placement here cannot
    /// be read: their T0 record is not in the world here (not drawn, picked, talked to or blocking).</summary>
    public IReadOnlySet<AreaObjectKey> Absent => _absent;

    // The absent ones that stood on this map outside the loaded window when the group was built, by their map rows.
    private IReadOnlyDictionary<AreaObjectKey, string> _outside = new Dictionary<AreaObjectKey, string>();

    /// <summary>The map rows that are none of the AI host's now: the companions' and the <see cref="Absent"/> ones, without the row of one outside the loaded window whom the hero leads no more since the
    /// group was built. The viewer asks its AI host before it builds the group again, and the host takes a leaver back only in the scene that first names him no follower.</summary>
    public HashSet<AreaObjectKey> HeldRows(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return [.. _companions.Select(c => c.Key), .. _absent.Where(key => !_outside.TryGetValue(key, out var entity) || !IsTheMaps(entity))];

        bool IsTheMaps(string entity) => session.QueryCompanion(entity).Standing == CompanionStanding.Free
            && !AreaUseScriptHost.Destroyed(session, Map.RuntimeMap, entity) && !AreaCompanionPlacement.StandsElsewhere(session, Map, entity);
    }
    /// <summary>Companions the session places here that could not stand on this map's chart (cell not admitted, outside the
    /// chart, unreadable or missing placement).</summary>
    public IReadOnlyList<string> Skipped { get; private init; } = [];

    /// <summary>
    /// The companions of <paramref name="templates"/> the session places on map <paramref name="map"/>, each on its
    /// recorded placement there, or on its home map where it joined from (<see cref="AreaCompanionPlacement.JoinedFrom"/>, recorded at once), else on its T0 cell.
    /// </summary>
    /// <param name="timing">ARC-WORLD-020: per-gait step durations; a companion runs while its follow decision is a run
    /// (research ARC-RES-047 L11). Null keeps the fixed step duration.</param>
    public static AreaCompanionGroup Create(IEnumerable<AreaCompanionTemplate> templates, AreaStepSnapshot steps, AreaChart chart,
        GameSessionOwner session, SessionMapId map, SimulationTime time, GaitTiming? timing = null)
    {
        ArgumentNullException.ThrowIfNull(templates); ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(chart); ArgumentNullException.ThrowIfNull(session);
        var list = new List<AreaCompanion>(); var skipped = new List<string>(); var absent = new HashSet<AreaObjectKey>(); var away = new List<string>(); var outside = new Dictionary<AreaObjectKey, string>();
        AreaCompanionGroup? group = null;
        foreach (var template in templates)
        {
            var entity = template.Entity;
            // ARC-SCRIPT-4119: a companion a script destroyed is in no world, wherever it was recorded.
            if (AreaUseScriptHost.Destroyed(session, template.Home.RuntimeMap, entity))
            {
                if (map == template.Home) absent.Add(template.Key);
                continue;
            }
            var where = AreaCompanionPlacement.Where(session, template.Home, entity);
            if (where.Map != map)
            {
                // A home companion away is not in this map's world.
                if (map == template.Home) { absent.Add(template.Key); away.Add($"script {template.Speaker.ScriptId} on map {where.Map.RuntimeMap}"); }
                continue;
            }
            if (where.Error is { } error)
            {
                // Reported, never guessed: on its home map its T0 body does not stand in for an unreadable placement.
                skipped.Add(entity + " " + error);
                if (map == template.Home) absent.Add(template.Key);
                continue;
            }
            var start = template.HomeOrigin; var facing = template.MapFacing; // ARC-RENDER-5735: one without a record stands as its map data draws it.
            // One that joined after it walked or turned stands where it was. A place this map does not admit is not taken, as the AI host takes none (its map data's cell stands in) (ARC-WORLD-5873).
            var joined = AreaCompanionPlacement.JoinedFrom(session, template, map) is { } from && Admitted(steps, chart, Chart(chart, from.World.X, from.World.Y)) ? from : ((CellCoord World, NeighborDirection Facing)?)null;
            // A refused write leaves only the record out: it stands there all the same, and the group's next record tries again.
            if (joined is not null) AreaCompanionPlacement.SeedFromNpcPlace(session, template, map);
            if ((where.Placement ?? joined) is { } placed) { start = Chart(chart, placed.World.X, placed.World.Y); facing = placed.Facing; }
            if (!Admitted(steps, chart, start))
            {
                skipped.Add(entity + " cell not admitted");
                // One the hero leads that stands outside the loaded window: its map row, when this window has it, is no body of anyone. A free one is the AI host's, whose mover takes the row there.
                if (map == template.Home && !template.Created && session.QueryCompanion(entity).Standing != CompanionStanding.Free) { absent.Add(template.Key); outside[template.Key] = entity; }
                continue;
            }
            var index = list.Count;
            // Every companion and route source reads the group's live overlay at assessment time.
            AreaOccupancy Admission() => Windows(group!.WithExtra(group.OccupancyFor(index, leader: true)));
            AreaOccupancy Planning() => Windows(group!.WithExtra(group.OccupancyFor(index, leader: false)));
            // A window is a wall to a body that jumps none; a spell can change the body.
            var ownBody = AreaNpcWornArt.Now(template.Speaker.Row, entity, session, static _ => null);
            AreaOccupancy Windows(AreaOccupancy live) => (session.QueryTraitArt(entity) is { } monster ? AreaNpcWornArt.TraitArt(0, monster) : ownBody) is { } art && !WindowJumpRules.MayJump(art) ? live.WithWindowsBlocked() : live;
            // ARC-WORLD-075: its plan and its steps pass living critters while it is not in combat mode (read at each drive).
            bool Passes() => group!._companions[index].PassesCritters;
            // ARC-AI-4169: the plan and the steps ask the live passage of every door and window as this follower asks it (read at each use).
            IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? Passages() => group!.Passages?.Invoke(template.Entity);
            var grid = new AreaGridSession(steps, time, chart: chart, start: start, facing: facing,
                actorId: ActorPrefix + template.Speaker.Index, capabilities: Capabilities) { Occupancy = Admission, CrittersPass = Passes, Timing = timing, Portals = Passages, Dead = key => group!.Dead?.Invoke(key) == true,
                // ARC-WORLD-5458: it steps at its own Speed.
                Pace = () => group!.PaceOf?.Invoke(template.Entity) ?? GaitPace.Base,
                // ARC-WORLD-5468: and with its own body's stride; a body that does not answer keeps the group's timing.
                BodyTiming = timing is null ? null : () => group!.TimingOf?.Invoke(template.Entity, template.Speaker.Row) ?? timing };
            var source = new AreaRouteSource(steps, chart, Planning, Passages, crittersPass: Passes, dead: key => group!.Dead?.Invoke(key) == true,
                knownTraps: () => group!.KnownTraps?.Invoke(), fires: () => group!.Fires?.Invoke(template.Entity), light: () => group!.WayLight?.Invoke(template.Entity));
            var companion = new AreaCompanion(template, grid, new CompanionFollower(source, segmentEndCritterCheck: () => group!._segmentEndCritter));
            // ARC-RENDER-5384: the offset recorded for it; one without a record (never moved, or a save from before schema 113) has its map data's.
            companion.Rest = session.QueryNpcOffset(entity) ?? companion.MapOffset;
            // ARC-RENDER-2564 (0x42EDC0): a concealed follower below prowling expert steps the stealth walk (a run wanted ignored), one below master never runs; the flags come from the AI host's step or, for a companion it does not hold, from the group's drive.
            grid.Gait = () => companion.AiSneaking ? MovementGait.Sneak : companion.LastUpdate.Action == FollowAction.Run && !companion.RunRefused ? MovementGait.Run : MovementGait.Walk;
            // ARC-MAGIC-1189 (ledger TT10, SP2): the walk check before each of its steps (0x427110): a trap the companion spots on the next tile refuses the step.
            var entityId = companion.Entity;
            // A companion the AI host holds takes the host's steps, whose own walk check (AreaAiHost.StepBlocked) already rolled for this step.
            grid.StepCharge = (key, _) =>
            {
                if (group!.HeldByAi?.Invoke(entityId) == true) return null;
                if (!AreaWindowJumpTraps.Passes(session, companion.Grid, key) && group.StepTrap?.Invoke(entityId, WorldCell(chart, key.To)) == true) { companion.Follow.TrapSpotted(); return TrapSpottedReason; }
                // ARC-AI-4169 (ledger DN3, 0x440700): then the closed door on the step's way is opened by this follower, or refuses the step.
                return group.StepDoors?.Invoke(entityId, companion.Grid.Assess(key.From, key.To, key.Direction)) == false ? DoorRefusedReason : null;
            };
            // Also for one the AI host walks: one asker, so each tile is asked once.
            grid.Slips = cell => group!.StepSlips?.Invoke(entityId, WorldCell(chart, cell)) == true;
            grid.StepPassesCritters = (from, to) => companion.Follow.Route.GivenStepPassesCritters(from, to);
            // ARC-MAGIC-5460: under Original a step it planned before a created piece came is walked through the piece.
            grid.StepPassesPieces = (from, to) => group!.PlannedStepPassesNewPieces?.Invoke() == true && companion.Follow.Route.StepPlanned(from, to);
            companion.Follow.Obstacles = () => Planning().Pieces;
            companion.Follow.Route.NewPieceOn = (from, direction) => AreaOccupancyRules.PieceHolds(Planning().Pieces, from, direction);
            list.Add(companion);
        }
        group = new(steps, chart, map, list.ToArray(), absent, away.AsReadOnly()) { _inCombatMode = entity => session.QueryCombatMode(SessionCombatant.Critter(entity)), Skipped = skipped.AsReadOnly(), _outside = outside };
        group.Refresh(session);
        return group;
    }

    /// <summary>ARC-WORLD-065: the T0 records of the objects the session destroyed or switched off (read at every overlay; the same
    /// set while nothing changed); every overlay moves them. Null is none.</summary>
    public Func<IReadOnlySet<AreaObjectKey>>? Removed { get; set; }

    /// <summary>ARC-WORLD-5470: the chart cells whose trap the followers know (the PC's side, <see cref="AreaTrapCells.PcSide"/>), read by each plan. Null: none.</summary>
    public Func<IReadOnlySet<CellCoord>?>? KnownTraps { get; set; }

    /// <summary>The burning chart cells a follower (its session entity) keeps out of (<see cref="AreaPcOverlay.Fires"/>), read by each plan. Null: none.</summary>
    public Func<string, IReadOnlySet<CellCoord>?>? Fires { get; set; }
    /// <summary>The light of the chart's cells for a follower that keeps to the dark (<see cref="AreaPcOverlay.WayLight"/>), read by each plan. Null: none does.</summary>
    public Func<string, Func<CellCoord, int>?>? WayLight { get; set; }

    /// <summary>ARC-AI-4169: the live passage of the shown map's doors and windows as the follower (its session entity) asks it; null, or a null answer, keeps their T0 rules.</summary>
    public Func<string, IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>?>? Passages { get; set; }

    /// <summary>ARC-AI-4169 (ledger DN3, goals 11, 12 and 70): asked as a follower's own walk starts a step: the host opens the first shut door the step crosses for the follower, and by the rules the other leaf (<see cref="AreaPortalSteps.OpenForFollower"/>); false refuses the
    /// step (<see cref="DoorRefusedReason"/>). Null: no door is opened.</summary>
    public Func<string, AreaStepAssessment, bool>? StepDoors { get; set; }

    /// <summary>ARC-AI-4169: the reason a companion's step gives when the door on its way refuses the use (a trap met, the door's use script).</summary>
    public const string DoorRefusedReason = "DOOR_USE_REFUSED";

    /// <summary>ARC-MAGIC-1189: the reason a companion's step gives when it spots a trap on its next tile (<see cref="StepTrap"/>).</summary>
    public const string TrapSpottedReason = "TRAP_SPOTTED";

    /// <summary>ARC-MAGIC-1189 (ledger TT10, SP2): the walk check of a companion's step: the companion's session entity and the world cell of its next tile in, whether it spots an unknown
    /// trap there out (the step is then refused; the companion marks it, so the player knows it). Null: no check, as before.</summary>
    public Func<string, CellCoord, bool>? StepTrap { get; set; }

    /// <summary>Asked when a follower's step reaches the centre of a world cell: whether it slips there, which ends its walk. Null: nobody slips.</summary>
    public Func<string, CellCoord, bool>? StepSlips { get; set; }

    /// <summary>Told after the drive of a follower that slipped: it falls.</summary>
    public Action<string>? Falls { get; set; }

    private static CellCoord WorldCell(AreaChart chart, CellCoord chartCell)
    {
        var cell = chart.ToWorld(chartCell);
        return new(checked((int)cell.X), checked((int)cell.Y));
    }

    /// <summary>ARC-WORLD-075: whether a T0 critter record is dead in the session, for the critter checks of a companion's walk that
    /// passes critters (a living critter on its goal, DC2, or before a segment's last step, LR5). Null is none dead.</summary>
    public Func<AreaObjectKey, bool>? Dead { get; set; }

    /// <summary>ARC-WORLD-115: what the host adds to every companion's overlay (the AI's moved NPCs: their T0 records away, their live
    /// cells held); null adds nothing.</summary>
    public Func<AreaOccupancy, AreaOccupancy>? Extra { get; set; }

    /// <summary>ARC-MAGIC-5460: the session's rule switch <c>PlannedStepPassesNewPieces</c>, read at each step a created piece holds; null is Steamwoven's.</summary>
    public Func<bool>? PlannedStepPassesNewPieces { get; set; }

    private AreaOccupancy WithExtra(AreaOccupancy occupancy) => Extra?.Invoke(occupancy) ?? occupancy;

    /// <summary>ARC-WORLD-115: whether the AI host holds a companion (by entity) while it fights: its follow decisions are not made, its
    /// walk goes only where the host's steps send it (<see cref="StepTo"/>). Null is none held.</summary>
    public Func<string, bool>? HeldByAi { get; set; }

    /// <summary>Whether a spell or a state keeps the companion from walking after its leader (<see cref="AreaAiHost.FollowHoldOf"/>).</summary>
    public Func<string, FollowHold>? HoldOf { get; set; }

    /// <summary>ARC-RENDER-5384: whether the walk the AI host gives a companion has steps left: its body rests between them, but the walk is not over. Null: none.</summary>
    public Func<string, bool>? WalkGoesOn { get; set; }
    /// <summary>ARC-WORLD-5458: the pace of a companion (<see cref="WalkPaces"/>), asked at each of its steps; null is the middle rate.</summary>
    public Func<string, GaitPace>? PaceOf { get; set; }
    /// <summary>ARC-WORLD-5468: the timing of the body a companion has now (<see cref="AreaCritterArtFiles.Timing"/>), asked at each of its steps; null (or a null answer) is the group's own.</summary>
    public Func<string, AreaObjectRecord, GaitTiming?>? TimingOf { get; set; }

    /// <summary>ARC-RENDER-2564 (0x42EDC0, 0x4C60C0 with skill 6): the prowling training of a companion's own sheet, read for a concealed companion the AI host does not hold (its follow decision's walk is then the stealth
    /// walk below expert, and never a run below master); no sheet reads as untrained. Null: untrained for every companion.</summary>
    public Func<string, SkillTraining>? ProwlingTraining { get; set; }

    /// <summary>
    /// ARC-WORLD-115: the AI host's step of the companion <paramref name="entity"/> onto the neighbouring chart cell
    /// <paramref name="next"/>: its walk's ordered goal to that cell (<see cref="CompanionFollower.WalkTo"/>, observed at its grid's
    /// time). A body that stands begins it here, one in the middle of a step at that step's end in <see cref="Drive"/>. False for a companion not here, a cell outside the step evidence and a step its grid refuses, which is then not
    /// taken later either. With <paramref name="passesCritters"/>
    /// (ARC-AI-3908) the neighbouring step is admitted past living critters.
    /// </summary>
    public bool StepTo(string entity, CellCoord next, bool running, bool sneaking = false, bool passesCritters = false)
    {
        if (_companions.FirstOrDefault(c => c.Entity == entity) is not { } companion) return false;
        companion.AiRunning = running;
        companion.AiSneaking = sneaking && !running;
        companion.RunRefused = false;
        var state = companion.Grid.State;
        companion.StepGivenAt = state.Time;
        companion.PassesCritters = !_inCombatMode(entity); // as it is now, not as the last drive found it
        var from = state.Phase == MovementPhase.Settled || state.Segment is not { } segment ? state.CommittedCell : state.Phase == MovementPhase.Returning ? segment.From : segment.To;
        // ARC-AI-3908 (ledger LR12): a step that passes critters is given as it is (the AI host planned the path), since a goal planned onto a living critter is refused.
        if (!(passesCritters && companion.Follow.GiveStep(from, next, state.Time)) && !companion.Follow.WalkTo(next, state.Time)) return false;
        if (state.Phase == MovementPhase.Settled) return Began(companion);
        if (from == next || WayOpen(companion, from, next)) return true;
        companion.Follow.Interrupt(state.Time, StepRefusedReason);
        return false;
    }

    // Why a walk ended whose given step the grid would refuse at the end of the step under way.
    private const string StepRefusedReason = "AI_STEP_REFUSED";

    // A step given to a body that stands begins there and then, so the host knows at once whether it was refused (ledger R7007-1). That centre may also lie ahead of this frame's drive (EndStep).
    // A walk that is neither begun nor ended waits to plan again, and goes on.
    private bool Began(AreaCompanion companion)
    {
        companion.Grid.Reopen();
        companion.LastUpdate = new(companion.AiRunning ? FollowAction.Run : FollowAction.Walk, null);
        Walk(companion, companion.Grid.State.Time, held: true, _ended);
        return companion.Grid.State.Phase != MovementPhase.Settled || companion.Follow.Route.Status == RouteFollowStatus.Following;
    }

    // Whether the grid would let the body, on its way to the centre of from, walk the way it was given from there.
    private static bool WayOpen(AreaCompanion companion, CellCoord from, CellCoord next)
    {
        var route = companion.Follow.Route;
        if (route.Given) return companion.Grid.StepOpen(from, next);
        if (route.PlanWalk(from, next, straight: false).Plan is not { Outcome: RouteOutcome.Found } plan) return false;
        // From a tile the body had set out to the way back takes two steps.
        foreach (var direction in plan.Segment)
        {
            var to = RoutePlanner.Neighbor(from, direction);
            if (!companion.Grid.StepOpen(from, to, companion.PassesCritters)) return false;
            from = to;
        }
        return true;
    }

    /// <summary>The milliseconds the companion's step under way still takes from its grid's time; 0 when it stands or is not here.</summary>
    public int StepRest(string entity)
    {
        if (_companions.FirstOrDefault(c => c.Entity == entity)?.Grid.State is not { Segment: { } segment } state) return 0;
        var rest = segment.EndTime.Value - state.Time.Value;
        return (int)Int128.Clamp(rest.Numerator * 1000 / rest.Denominator, 0, 10_000);
    }

    // A companion's own combat mode in the session, which decides whether it passes living critters.
    private Func<string, bool> _inCombatMode = static _ => false;

    // What the steps begun and ended between two drives did, told with the next drive's advances.
    private readonly List<(AreaCompanion Companion, GridAdvance Advance)> _ended = [];

    /// <summary>
    /// The AI host's walk goes on from the centre of the tile (the original does everything of a tile's end there, in one update, ledger R7002-1): the companion's body, which the frame drives after the host's goals, is walked to the end of its step
    /// first. So it slips there before the next tile is paid, its door opened or its trap met, and its next step begins at that same time. False while the body is still on its way to the tile given last: no drive has come since, or it takes another step to it (it had set out the other way).
    /// </summary>
    public bool EndStep(string entity)
    {
        if (_companions.FirstOrDefault(c => c.Entity == entity) is not { } companion) return true;
        var state = companion.Grid.State;
        if (state.Segment is not { } segment) return companion.StepGivenAt != state.Time || !companion.Follow.Ordered || companion.Follow.Route.Status != RouteFollowStatus.Following;
        Walk(companion, segment.EndTime, held: true, _ended);
        return companion.Grid.State.Phase == MovementPhase.Settled;
    }

    /// <summary>ARC-WORLD-1582 (ledger TT17): the companion's own walk ends on the tile of a trap object it just stepped onto: its goal stops (a started step still ends at its cell centre)
    /// and only the start distance begins another run. False for a companion not here or one with no goal running.</summary>
    public bool EndWalkOnTrap(string entity) =>
        _companions.FirstOrDefault(c => c.Entity == entity) is { } companion && companion.Follow.EndWalkOnTrap(companion.Grid.State.Time);

    /// <summary>The start of a turn-based round, and the opening of the companion's character sheet (under the same stop reason), end the companion's own walk, which is no run of the goal table (ledger TH6): its goal stops, a started step still ends at its cell centre as the hero's
    /// and the NPCs' do, and after the round the follow decision begins anew.</summary>
    public void EndWalk(string entity)
    {
        if (_companions.FirstOrDefault(c => c.Entity == entity) is { } companion) companion.Follow.Interrupt(companion.Grid.State.Time, CompanionFollower.RoundReason);
    }

    /// <summary>ARC-WORLD-115: the AI host's turn of a settled companion toward the chart cell <paramref name="toward"/> (its grid stands
    /// again on its cell with the new facing; a companion mid-step keeps its facing).</summary>
    public void FaceTo(string entity, CellCoord toward)
    {
        if (_companions.FirstOrDefault(c => c.Entity == entity) is not { } companion) return;
        var grid = companion.Grid;
        var state = grid.State;
        if (state.Phase != MovementPhase.Settled || state.CommittedCell == toward) return;
        if (AreaCombatHost.Facing(state.CommittedCell, toward) is not { } facing || facing == state.Facing) return;
        companion.Grid = Rebuilt(grid, state.Time, state.CommittedCell, facing);
        companion.Cycle.Turn();
    }

    /// <summary>ARC-DEV-105 (MIG9 S5, the follower catch-up 0x4AD4D0, which ends in the move 0x43E770): the AI host's move of the companion
    /// <paramref name="entity"/> onto the chart cell <paramref name="cell"/> (the PC's cell): its grid stands settled there at its own time with
    /// its facing, as a follow jump does. False for a companion not here or a cell outside the step evidence.</summary>
    /// <param name="keepOffset">ARC-RENDER-5384: a push, which keeps the pixel offset; every other move at once writes it 0, 0.</param>
    /// <param name="facing">ARC-COMBAT-5628: the facing it takes (a fast walk); null keeps its own.</param>
    public bool JumpTo(string entity, CellCoord cell, bool keepOffset = false, NeighborDirection? facing = null)
    {
        if (_companions.FirstOrDefault(c => c.Entity == entity) is not { } companion || !Admitted(_steps, _chart, cell)) return false;
        var grid = companion.Grid;
        companion.Follow.Interrupt(grid.State.Time);
        companion.Grid = Rebuilt(grid, grid.State.Time, cell, facing ?? grid.State.Facing);
        if (companion.Facing != grid.State.Facing) companion.Cycle.Turn();
        if (!keepOffset) companion.Centre();
        companion.Jumps++;
        return true;
    }

    /// <summary>
    /// A script's move of the companion <paramref name="entity"/> alone to a place of this map outside the loaded window (0x43E770 moves the object and tests no place): its walk ends and the session records it on the world cell
    /// <paramref name="world"/> with its facing and no pixel offset. Its body here stands for no one from then on (<see cref="AreaCompanion.Beyond"/>), so the host builds the group again. False for a companion not here or a refused record.
    /// </summary>
    public bool SendBeyond(GameSessionOwner session, string entity, CellCoord world)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_companions.FirstOrDefault(c => c.Entity == entity) is not { } companion) return false;
        var template = companion.Template;
        // The record is written on its stored cell too: away from the window nothing else says where it stands.
        IReadOnlyList<MapChangeEdit> edits = template.Created ? Arrive(template, _map, _map, world, companion.Facing)
            : [.. AreaCompanionPlacement.Edits(entity, template.Home, template.HomeWorld, _map, world, companion.Facing), companion.MapOffset == (0, 0) ? NoOffset(template, _map) : OffsetEdit(template, _map, (0, 0))];
        if (session.ApplyChanges(session.Version, null, edits).Disposition == GameSessionDisposition.Rejected) return false;
        companion.Follow.Interrupt(companion.Grid.State.Time);
        companion.Beyond = true;
        SentBeyond?.Invoke(entity, companion.NextAiTick);
        return true;
    }

    /// <summary>Told of a companion that <see cref="SendBeyond"/> took out of the window, with its next AI pass (null: none was scheduled).</summary>
    internal Action<string, SimulationTime?>? SentBeyond { get; set; }

    /// <summary>Whether this map's loaded window holds the world cell.</summary>
    internal bool Shows(CellCoord world) => Admitted(_steps, _chart, Chart(_chart, world.X, world.Y));

    internal CellCoord WorldOf(CellCoord cell) => WorldCell(_chart, cell);

    // ARC-WORLD-075: the session's rule switch SegmentEndCritterEndsWalk, read at each drive.
    private bool _segmentEndCritter;

    /// <summary>The PC's overlay: every companion's T0 record is moved (here or away), and the companions hold their live cells;
    /// removed objects are moved too.</summary>
    public AreaOccupancy OccupancyForPc() =>
        _companions.Length == 0 && _absent.Count == 0 && Removed?.Invoke() is not { Count: > 0 } ? AreaOccupancy.None : Cached(-1, true);

    /// <summary>The PC's live cells, set by the host after each PC advance (committed cell and a started step's cell).</summary>
    public IReadOnlyList<CellCoord> Pc { get; private set; } = [];

    /// <summary>Companion <paramref name="index"/>'s overlay: the PC (unless <paramref name="leader"/> is false, for
    /// planning toward it) and the other companions block; every companion's T0 record is moved.</summary>
    private AreaOccupancy OccupancyFor(int index, bool leader) => Cached(index, leader);

    // A planner asks for the overlay at every step it assesses: one value per (mover, PC cells, companion states) is
    // reused while none of them changed (states are immutable and replaced by each advance).
    private readonly Dictionary<(int Index, bool Leader), (object[] Inputs, AreaOccupancy Value)> _cache = [];
    private static readonly IReadOnlySet<AreaObjectKey> NoneRemoved = new HashSet<AreaObjectKey>();

    private AreaOccupancy Cached(int index, bool leader)
    {
        var removed = Removed?.Invoke() ?? NoneRemoved;
        var inputs = new object[_companions.Length + 2];
        inputs[0] = Pc;
        inputs[1] = removed;
        for (var i = 0; i < _companions.Length; i++) inputs[i + 2] = (object?)_companions[i].Grid?.State ?? this;
        if (_cache.TryGetValue((index, leader), out var known) && known.Inputs.Length == inputs.Length
            && known.Inputs.Zip(inputs).All(pair => ReferenceEquals(pair.First, pair.Second))) return known.Value;
        var held = new List<CellCoord>();
        if (leader && index >= 0) held.AddRange(Pc);
        for (var i = 0; i < _companions.Length; i++)
            if (i != index && _companions[i].Grid is { } other) held.AddRange(Held(other.State));
        var value = new AreaOccupancy(_companions.Select(c => c.Key).Concat(_absent).Concat(removed), held);
        _cache[(index, leader)] = (inputs, value);
        return value;
    }

    private static IEnumerable<CellCoord> Held(MovementState state)
    {
        yield return state.CommittedCell;
        if (state.Segment is { } segment && segment.To != state.CommittedCell) yield return segment.To;
        if (state.Segment is { } other && other.From != state.CommittedCell) yield return other.From;
    }

    /// <summary>Reads each companion's standing from the session (call after a dialog or a load).</summary>
    public void Refresh(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        foreach (var companion in _companions) companion.Standing = session.QueryCompanion(companion.Entity).Standing;
    }

    /// <summary>ARC-WORLD-045: a conversation with the companion interrupts its goals (0x424070 at level 2, which a walk yields to): its own walk ends with the step under way.</summary>
    public void InterruptGoals(AreaObjectKey key)
    {
        foreach (var companion in _companions.Where(c => c.Key == key)) companion.Follow.Interrupt(companion.Grid.State.Time);
    }

    /// <summary>
    /// ARC-WORLD-045: the AI ticks due at <paramref name="now"/> (the PC stands as <paramref name="pc"/>). A following companion's
    /// tick runs the session's loyalty step (<see cref="GameSessionOwner.RunLoyaltyStep"/>) with the facts the host gives (none:
    /// no step) and whether a run of its walk lives or its pass starts one, then schedules its next tick by its distance to the PC
    /// (<see cref="AreaCompanionLoyalty.AiTickDelayMs"/>); a waiting or free companion has no tick. Returns each step's result.
    /// </summary>
    public IReadOnlyList<(AreaCompanion Companion, SessionLoyaltyResult Result)> Loyalty(GameSessionOwner session, MovementState pc, SimulationTime now,
        Func<AreaCompanion, PartyConsentFacts?> facts)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(pc); ArgumentNullException.ThrowIfNull(facts);
        var results = new List<(AreaCompanion, SessionLoyaltyResult)>();
        foreach (var companion in _companions)
        {
            var record = session.QueryCompanion(companion.Entity);
            companion.Standing = record.Standing;
            var following = companion.Standing == CompanionStanding.Following;
            // A map NPC that a critter of the group leads has its passes too (its follow starts at them); it has no loyalty step.
            if (!following && session.QueryNpcLink(companion.Entity) is null) { companion.NextAiTick = null; continue; }
            if (!AiPassDue(companion, now)) continue;
            var distance = FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, pc.CommittedCell);
            var delay = AreaCompanionLoyalty.AiTickDelayMs(distance);
            companion.NextAiTick = new SimulationTime(now.Value + ExactScalar.Create(delay, 1000));
            if (!following || facts(companion) is not { } stepFacts) continue;
            // Beyond the start distance the pass has just started a run (0x4346A0 comes before the test, OL19), also one that finds no way and ends at once here; only a follower that cannot act starts none (0x4348E0).
            var runs = companion.FollowGoal || distance > FollowDistanceRules.StartOf(record.SpreadOut) && HoldOf?.Invoke(companion.Entity) != FollowHold.Held;
            var result = session.RunLoyaltyStep(session.Version, companion.Entity, stepFacts, runs);
            if (result.Step is { Kind: LoyaltyStepKind.Left }) companion.Standing = CompanionStanding.Free;
            results.Add((companion, result));
        }
        return results;
    }

    // Whether the companion's AI pass is due (none scheduled: yes). A host clock that went back (a fresh actor session) leaves a tick further away than any delay: it is due now.
    private static bool AiPassDue(AreaCompanion companion, SimulationTime now) => companion.NextAiTick is not { } due || PassDue(due, now);

    internal static bool PassDue(SimulationTime due, SimulationTime now) => now.Value >= due.Value
        || due.Value > now.Value + ExactScalar.Create(AreaCompanionLoyalty.MaxAiTickDelayMs, 1000);

    // What the follow decision asks of this companion at the frame, with its leader's movement.
    private FollowFacts FactsOf(GameSessionOwner session, AreaCompanion companion, MovementState leader, SimulationTime frontier) =>
        new(session.Rules.Navigation, AiPassDue(companion, frontier), () => companion.OutpacedBy(leader), () => HoldOf?.Invoke(companion.Entity) ?? FollowHold.None);

    /// <summary>
    /// One frame: the PC stands as <paramref name="pc"/> after its advance to <paramref name="frontier"/>; each
    /// following companion decides and drives to the same boundary. A jump stands it settled on the PC's cell (the
    /// next decision steps it off). Returns every companion advance's results in order (for logging).
    /// </summary>
    /// <param name="heldOnly">ARC-WORLD-115: a turn-based round: a companion moves only on its own subturn, by its AI, so one the AI host does not hold
    /// only ends the step under way and stands.</param>
    public IReadOnlyList<(AreaCompanion Companion, GridAdvance Advance)> Drive(GameSessionOwner session, MovementState pc, SimulationTime frontier,
        bool heldOnly = false)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(pc);
        Pc = Held(pc).ToArray();
        _segmentEndCritter = session.Rules.Navigation.SegmentEndCritterEndsWalk;
        var advances = new List<(AreaCompanion Companion, GridAdvance Advance)>(_ended);
        _ended.Clear();
        foreach (var companion in _companions)
        {
            var record = session.QueryCompanion(companion.Entity);
            companion.Standing = record.Standing;
            companion.PassesCritters = !session.QueryCombatMode(SessionCombatant.Critter(companion.Entity));
            var grid = companion.Grid;
            if (frontier.Value <= grid.State.Time.Value) continue;
            // ARC-WORLD-115: a companion the AI host holds makes no follow decision; its walk drives only the host's steps.
            var held = HeldByAi?.Invoke(companion.Entity) == true;
            var stands = heldOnly && !held;
            // In a round no follow decision is made: a walk that still has a way ends, and the step under way (the follower's own or the last one of its turn) goes on to its cell in the gait it began with.
            if (stands)
            {
                if (companion.Follow.Route is { Status: RouteFollowStatus.Following, Given: false }) companion.Follow.Interrupt(grid.State.Time, CompanionFollower.RoundReason);
                companion.FollowRunning = false;
            }
            var update = stands ? grid.State.Phase == MovementPhase.Settled ? new(FollowAction.Hold, null) : new(companion.LastUpdate.Action, null)
                : held ? new CompanionFollowUpdate(companion.AiRunning ? FollowAction.Run : FollowAction.Walk, null)
                : FollowDecision(session, companion, record, pc, frontier);
            // ARC-COMBAT-5726: whether the companion ran up to this frame by its own follow decision (a run under way, for the Original setting).
            var ran = companion.FollowRunning;
            companion.LastUpdate = update;
            companion.FollowRunning = false;
            if (!held && !stands)
            {
                // ARC-RENDER-2564 (0x42EDC0): the gait function reads the concealment flag and the prowling training for every critter, the AI host's or not.
                var prowling = session.IsConcealed(SessionCombatant.Critter(companion.Entity));
                var facts = new AiMoverFacts(Prowling: prowling, ProwlingTraining: prowling ? ProwlingTraining?.Invoke(companion.Entity) ?? SkillTraining.None : SkillTraining.None,
                    Encumbrance: update.Action == FollowAction.Run ? session.QueryNpcEncumbranceLevel(companion.Entity) : 0);
                companion.AiSneaking = AiExecutorRules.Sneaks(facts);
                companion.RunRefused = !AiExecutorRules.KeepsRunning(facts, ran && session.Rules.Navigation.OverloadedRunnerRunsOn);
                companion.FollowRunning = update.Action == FollowAction.Run && !companion.RunRefused;
            }
            if (update.JumpTo is { } jump)
            {
                if (!Admitted(_steps, _chart, jump)) continue;
                companion.Grid = Rebuilt(grid, frontier, jump, grid.State.Facing);
                companion.Centre();
                companion.Jumps++;
                continue;
            }
            Walk(companion, frontier, held, advances);
        }
        return advances;
    }

    private void Walk(AreaCompanion companion, SimulationTime target, bool held, List<(AreaCompanion Companion, GridAdvance Advance)> advances)
    {
        var (grid, slipped) = (companion.Grid, false);
        var drive = companion.Follow.Drive(grid.State, target, (until, batches) =>
        {
            var advance = grid.Advance(until, batches.ToArray());
            if (advance.Movement.Status != MovementStatus.Completed)
                throw new InvalidOperationException($"GRID_COMPANION_{advance.Movement.Status}_{advance.Movement.Failure?.Kind}");
            advances.Add((companion, advance));
            if (advance.SlippedOn is not null) { slipped = true; companion.Follow.Interrupt(grid.State.Time, AreaGridSession.SlippedReason); }
            companion.ObserveWalk(held ? WalkGoesOn : null);
            return advance.Movement;
        });
        if (!drive.Completed) throw new InvalidOperationException("GRID_COMPANION_" + drive.FailureCode);
        if (slipped) Falls?.Invoke(companion.Entity);
    }

    /// <summary>
    /// The follow decision of one companion the host does not hold. The hero's follower follows the PC; ARC-WORLD-2132: a map NPC that another critter of the group leads (the session's NPC-led link,
    /// its leader a companion of this group) follows that leader's committed cell, as the original's non-combat perform makes no leader-type test (docs/world/party-runtime.md); one whose leader this group does not hold,
    /// or that waits, holds.
    /// </summary>
    private CompanionFollowUpdate FollowDecision(GameSessionOwner session, AreaCompanion companion, SessionCompanion record, MovementState pc, SimulationTime frontier)
    {
        if (session.QueryNpcLink(companion.Entity) is { } link)
        {
            var leader = _companions.FirstOrDefault(c => c.Entity == link.Leader);
            return Decide(leader?.Grid.State ?? pc, leader is not null && !record.WaitFlag);
        }
        return Decide(pc, record.Standing == CompanionStanding.Following && !record.WaitFlag);

        CompanionFollowUpdate Decide(MovementState leader, bool following) =>
            companion.Follow.Update(companion.Grid.State, leader.CommittedCell, record.SpreadOut, following, frontier, FactsOf(session, companion, leader, frontier));
    }

    /// <summary>
    /// Records every companion's committed cell and facing on this map in the session, in one atomic step: a companion
    /// back on its home T0 cell facing the default clears the change. Returns the refusal (None when applied).
    /// </summary>
    public GameSessionFailure Record(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        // ARC-MAGIC-050: a created critter the session destroyed since the group was built has no placement to record.
        // ARC-SCRIPT-4119: neither has one a script destroyed (a created one the session removed reads as destroyed too).
        var result = session.ApplyChanges(session.Version, null, _companions.Where(c => !Destroyed(session, c)).SelectMany(Stay).ToArray());
        return result.Disposition == GameSessionDisposition.Rejected ? result.Failure : GameSessionFailure.None;
    }

    /// <summary>
    /// ARC-SCRIPT-4924 (ledger CW11): records the committed cell and facing of the companions <paramref name="fallen"/> says are dead, before the group is built again without them. The original
    /// never moves a corpse (the kill writes no location), so the cell a companion stood on when it died is where its body lies; the cell recorded last (<c>npc.cell</c>) is older when it walked after that record.
    /// </summary>
    public GameSessionFailure RecordFallen(GameSessionOwner session, Func<AreaCompanion, bool> fallen)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(fallen);
        var edits = _companions.Where(c => !Destroyed(session, c) && fallen(c)).SelectMany(Stay).ToArray();
        if (edits.Length == 0) return GameSessionFailure.None;
        var result = session.ApplyChanges(session.Version, null, edits);
        return result.Disposition == GameSessionDisposition.Rejected ? result.Failure : GameSessionFailure.None;
    }

    /// <summary>ARC-SCRIPT-4119: whether a script destroyed one of the group's companions since it was built, so the host builds the group again.</summary>
    public bool HoldsDestroyed(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        foreach (var companion in _companions)
            if (Destroyed(session, companion)) return true;
        return false;
    }

    private static bool Destroyed(GameSessionOwner session, AreaCompanion companion) => AreaUseScriptHost.Destroyed(session, companion.Template.Home.RuntimeMap, companion.Entity);

    private IReadOnlyList<MapChangeEdit> Stay(AreaCompanion companion)
    {
        if (companion.Beyond) return []; // its record is where it was sent
        var state = companion.Grid.State; var world = _chart.ToWorld(state.CommittedCell);
        var edits = AreaCompanionPlacement.Edits(companion.Template, _map, new(checked((int)world.X), checked((int)world.Y)), state.Facing);
        return [.. edits, companion.MapOffset == (0, 0) && companion.Rest == (0, 0) ? NoOffset(companion.Template, _map) : OffsetEdit(companion.Template, _map, companion.Rest)];
    }

    // ARC-RENDER-5551: a companion whose map data sets no offset holds a record only while an interrupted push left it off its tile's centre.
    private static MapChangeEdit NoOffset(AreaCompanionTemplate template, SessionMapId map) => new(template.Created ? map : template.Home, SessionNpcOffset.Key(template.Entity), null);

    // ARC-RENDER-5384: the pixel offset of a companion that stands off its tile's centre or whose map data sets one, one record wherever it stands (on its home map; a created critter's on the map it is on).
    private static MapChangeEdit OffsetEdit(AreaCompanionTemplate template, SessionMapId map, (int X, int Y) offset) =>
        new(template.Created ? map : template.Home, SessionNpcOffset.Key(template.Entity), SessionNpcOffset.Fits(offset) ? SessionNpcOffset.Encode(offset) : null);

    /// <summary>
    /// ARC-WORLD-017 (research C15, C16, V4): the session changes of the PC leaving this map for
    /// <paramref name="destination"/> at the world cell <paramref name="arrival"/>. Every companion the session party says
    /// follows the PC goes with it, at any distance, onto the same arrival cell with its own facing (the next follow
    /// decision on the destination steps it off the shared cell); its home map names the destination, or forgets the away
    /// map when the destination is home. Every other companion (waiting, free, or ordered to wait by the change of place: ARC-DEV-073, the
    /// unconscious ones in <paramref name="facts"/>) stays where it stands on this map. The host applies the changes together with the
    /// PC's placement and the returned move list in one <see cref="GameSessionOwner.ApplyChanges"/>.
    /// </summary>
    public (IReadOnlyList<MapChangeEdit> Changes, IReadOnlyList<AreaCompanion> Carried, SessionMoveList MoveList) Carry(GameSessionOwner session,
        SessionMapId destination, CellCoord arrival, SessionTransferFacts? facts = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (destination == _map) throw new ArgumentException("AREA_COMPANION_CARRY_SAME_MAP", nameof(destination));
        // ARC-DEV-073 (MIG10): the session's move list says who travels and who is ordered to wait (an unconscious follower stays).
        var moveList = session.QueryTransferMoveList(facts ?? new SessionTransferFacts());
        var (changes, carried) = Carry(destination, arrival, moveList);
        return (changes, carried, moveList);
    }

    /// <summary>ARC-DEV-113: <see cref="Carry(GameSessionOwner, SessionMapId, CellCoord, SessionTransferFacts?)"/> for the move list the
    /// session's change of place built: the edits of the companions that travel onto the arrival and of those that stay.</summary>
    public (IReadOnlyList<MapChangeEdit> Changes, IReadOnlyList<AreaCompanion> Carried) Carry(SessionMapId destination, CellCoord arrival,
        SessionMoveList moveList)
    {
        ArgumentNullException.ThrowIfNull(moveList);
        if (destination == _map) throw new ArgumentException("AREA_COMPANION_CARRY_SAME_MAP", nameof(destination));
        var travelling = moveList.Travelling.ToHashSet(StringComparer.Ordinal);
        var changes = new List<MapChangeEdit>(); var carried = new List<AreaCompanion>();
        foreach (var companion in _companions)
        {
            if (!travelling.Contains(companion.Entity)) { changes.AddRange(Stay(companion)); continue; }
            changes.AddRange(Arrive(companion.Template, _map, destination, arrival, companion.Facing));
            carried.Add(companion);
        }
        return (changes.AsReadOnly(), carried.AsReadOnly());
    }

    /// <summary>
    /// ARC-WORLD-037: the session changes that stand a companion that follows the PC from map <paramref name="from"/> on
    /// <paramref name="destination"/> at the world cell <paramref name="arrival"/> (as <see cref="Carry"/> does for the
    /// group): its placement on the map it leaves is cleared, its cell on the destination written, and its home map names
    /// the destination (or forgets the away map when the destination is home). On the same map only the cell is written.
    /// ARC-DEV-351 (RL22, TG9): on another map the object also gets the original's OF_TELEPORTED mark (<see cref="SessionTeleportedMark"/>) on the cell it is
    /// written on, which the open of that map takes off to notify it (a follower that travels with the PC: at once; a former follower sent home alone: when its
    /// home map opens).
    /// </summary>
    public static IReadOnlyList<MapChangeEdit> Arrive(AreaCompanionTemplate template, SessionMapId from, SessionMapId destination, CellCoord arrival,
        NeighborDirection facing)
    {
        ArgumentNullException.ThrowIfNull(template);
        var edits = ArrivePlace(template, from, destination, arrival, facing);
        // ARC-RENDER-5384 (0x4D39A0, WO4): the relocation writes the pixel offsets 0, 0.
        return new AreaAiNpc(template.Entity, template.Speaker.Row, default).MapOffset == (0, 0) ? [.. edits, NoOffset(template, from)] : [.. edits, OffsetEdit(template, destination, (0, 0))];
    }

    private static IReadOnlyList<MapChangeEdit> ArrivePlace(AreaCompanionTemplate template, SessionMapId from, SessionMapId destination, CellCoord arrival, NeighborDirection facing)
    {
        if (from == destination) return AreaCompanionPlacement.Edits(template, destination, arrival, facing);
        // ARC-MAGIC-050: a created critter moves whole with the session's change of place (the session records it on the destination); no away change names its home.
        if (template.Created)
            return
            [
                new(from, AreaCompanionPlacement.Key(template.Entity), null),
                new(from, SessionTeleportedMark.Key(template.Entity), null),
                new(destination, AreaCompanionPlacement.Key(template.Entity), AreaCompanionPlacement.Encode(arrival, facing)),
                new(destination, SessionNpcPlacement.Key(template.Entity), SessionNpcPlacement.Encode(arrival, facing)),
                new(destination, SessionTeleportedMark.Key(template.Entity), SessionNpcPlacement.Fits(arrival, facing) ? SessionNpcPlacement.Encode(arrival, facing) : null),
            ];
        return Arrive(template.Entity, template.Home, template.HomeWorld, from, destination, arrival, facing);
    }

    /// <summary>
    /// ARC-WORLD-2161: <see cref="Arrive(AreaCompanionTemplate, SessionMapId, SessionMapId, CellCoord, NeighborDirection)"/> for a follower with no body here (one whose follow facts do not read, or whose home map could not give a body): the original's
    /// move list carries the whole object, so the session's placement edits stand it on the destination all the same; the body is read from its home map when that map shows it (a visitor). It keeps the facing it had here (ARC-RENDER-5735: the original's relocation writes no rotation).
    /// </summary>
    public static IReadOnlyList<MapChangeEdit> Arrive(AreaBodylessFollower follower, SessionMapId from, SessionMapId destination, CellCoord arrival)
    {
        ArgumentNullException.ThrowIfNull(follower);
        return from == destination
            ? AreaCompanionPlacement.Edits(follower.Entity, follower.Home, follower.HomeWorld, destination, arrival, follower.Facing)
            : Arrive(follower.Entity, follower.Home, follower.HomeWorld, from, destination, arrival, follower.Facing);
    }

    /// <summary>ARC-WORLD-2039: the edits of <see cref="Arrive(AreaCompanionTemplate, SessionMapId, SessionMapId, CellCoord, NeighborDirection)"/> for an NPC known by its entity, its home map and its stored cell there (a free NPC a script's teleport sends to another map).</summary>
    public static IReadOnlyList<MapChangeEdit> Arrive(string entity, SessionMapId home, CellCoord homeWorld, SessionMapId from, SessionMapId destination, CellCoord arrival, NeighborDirection facing) =>
    [
        new(from, AreaCompanionPlacement.Key(entity), null),
        // ARC-SCRIPT-4278: the object leaves that map whole, so a mark no open of it took off goes with it (StandsElsewhere reads the marks).
        new(from, SessionTeleportedMark.Key(entity), null),
        .. AreaCompanionPlacement.Edits(entity, home, homeWorld, destination, arrival, facing),
        new(home, AreaCompanionPlacement.MapKey(entity), destination == home ? null : destination.RuntimeMap),
        new(destination, SessionTeleportedMark.Key(entity), SessionNpcPlacement.Fits(arrival, facing) ? SessionNpcPlacement.Encode(arrival, facing) : null),
    ];

    /// <summary>The companions the session party says follow the PC, with the facing each stands with now.</summary>
    public IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)> Following(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return _companions.Where(c => session.QueryCompanion(c.Entity).Standing == CompanionStanding.Following)
            .Select(c => (c.Template, c.Facing)).ToArray();
    }

    /// <summary>
    /// ARC-DEV-073 (MIG10): the companions that leave this map with the PC, with the facing each stands with now, and the session's move
    /// list for the change of place (the unconscious followers are ordered to wait and stay; <see cref="Following"/> without the wait
    /// orders).
    /// </summary>
    public (IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)> Companions, SessionMoveList MoveList) Leaving(
        GameSessionOwner session, SessionTransferFacts facts)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(facts);
        var moveList = session.QueryTransferMoveList(facts);
        return (Leaving(moveList), moveList);
    }

    /// <summary>ARC-DEV-113: the companions that leave this map in <paramref name="moveList"/> (the session's change of place built it),
    /// with the facing each stands with now.</summary>
    public IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)> Leaving(SessionMoveList moveList)
    {
        ArgumentNullException.ThrowIfNull(moveList);
        var travelling = moveList.Travelling.ToHashSet(StringComparer.Ordinal);
        return _companions.Where(c => travelling.Contains(c.Entity)).Select(c => (c.Template, c.Facing)).ToArray();
    }

    /// <summary>The companion of a speaker, if it stands on this map.</summary>
    public AreaCompanion? Of(AreaSpeaker speaker) => _companions.FirstOrDefault(c => c.Speaker.Row.Key == speaker.Row.Key);

    /// <summary>The world cell a speaker stands on now: a companion's committed cell, else its T0 cell.</summary>
    public (long X, long Y) WorldCell(AreaSpeaker speaker)
    {
        if (Of(speaker) is not { } companion) return (speaker.WorldX, speaker.WorldY);
        var world = _chart.ToWorld(companion.Grid.State.CommittedCell);
        return (world.X, world.Y);
    }

    /// <summary>
    /// The companions' T0 body commands moved with their live actors: shifted by the projected offset of the continuous
    /// anchor from the home T0 chart cell, ordered at the committed cell. Charts share one projection, so the same shift
    /// stands a visitor on another map's chart. Frame, flip, alpha and visual key stay the T0 body's.
    /// </summary>
    public IReadOnlyList<AreaDrawCommand> Commands()
    {
        var moved = new List<AreaDrawCommand>();
        foreach (var companion in _companions)
        {
            var pose = PoseOf(companion);
            var step = AreaCritterLights.StepOffset(companion.Grid.State.Anchor.U, companion.Grid.State.Anchor.V, companion.Grid.State.CommittedCell);
            var (dropX, dropY) = (companion.Rest.X - companion.MapOffset.X, companion.Rest.Y - companion.MapOffset.Y);
            foreach (var body in companion.Template.Commands)
            {
                // ARC-RENDER-5384: as an NPC the AI walked (AreaAiMovers.Commands): the visual still carries the map data's offset, and the body ranks by the one it has.
                var command = body;
                if ((dropX, dropY) != (0, 0))
                {
                    var (first, second) = AreaScenePlan.SameCellRanks(companion.Rest.X, companion.Rest.Y);
                    command = body with { FirstRank = first, SecondRank = second };
                }
                moved.Add(command with
                {
                    Destination = new TerrainRect(checked(command.Destination.X + pose.ShiftX), checked(command.Destination.Y + pose.ShiftY), command.Destination.Width, command.Destination.Height),
                    MapX = checked((int)pose.CellX), MapY = checked((int)pose.CellY),
                    StepOffsetX = step.X + dropX, StepOffsetY = step.Y + dropY,
                });
            }
        }
        return moved.AsReadOnly();
    }

    /// <summary>ARC-AI-1605, ARC-RENDER-5384: a companion's pixel offset from its committed cell's centre: the rest of the step it is walking and the offset it carries.</summary>
    public static (int X, int Y) OffsetOf(AreaCompanion companion)
    {
        ArgumentNullException.ThrowIfNull(companion);
        var state = companion.Grid.State;
        var step = AreaCritterLights.StepOffset(state.Anchor.U, state.Anchor.V, state.CommittedCell);
        return (step.X + companion.Rest.X, step.Y + companion.Rest.Y);
    }

    /// <summary>ARC-DEV-353: where each companion of this group stands (its committed world cell and the projected shift of its continuous
    /// anchor from the home T0 chart cell), the pose its body command carries and its carried light is stood by.</summary>
    public IReadOnlyList<AreaCritterPose> Poses() => _companions.Select(PoseOf).ToArray();

    /// <summary>
    /// ARC-RENDER-5731: the companions as NPCs of the shown map: their row, and the world cell their home cell has on this group's chart. That cell is the base the shift of <see cref="Poses"/> is counted from, also for a companion
    /// of another map, so <see cref="AreaCritterLights.Stand"/> of the two gives where its body stands (never a place of its home map).
    /// </summary>
    public IReadOnlyList<AreaAiNpc> Npcs() => _companions.Select(c =>
    {
        var home = _chart.ToWorld(c.Origin);
        return new AreaAiNpc(c.Entity, c.Speaker.Row, new(checked((int)home.X), checked((int)home.Y)));
    }).ToArray();

    /// <summary>ARC-RENDER-5731: <paramref name="scene"/> (the shown map's own NPCs) and the companions of <paramref name="group"/> it does not list: those carried here from another map, or from another window of this one.</summary>
    public static IReadOnlyList<AreaAiNpc> WithCarried(IReadOnlyList<AreaAiNpc> scene, AreaCompanionGroup? group)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (group is not { _companions.Length: > 0 }) return scene;
        var companions = group.Npcs().ToDictionary(npc => npc.Entity, StringComparer.Ordinal);
        foreach (var npc in scene) companions.Remove(npc.Entity);
        return companions.Count == 0 ? scene : [.. scene, .. companions.Values];
    }

    /// <summary>
    /// ARC-RENDER-5382: the anchor what is drawn on a companion's body shares with it (0x43B390, ledger WO5), as <see cref="AreaAiMovers.StandOf"/>: its committed world cell and the pixel offsets there, with
    /// <paramref name="mapOffset"/> (the map data's offset its T0 body is drawn at). Taken from the body's own pose, so both round alike. Null for a key that is no companion of this group.
    /// </summary>
    public (long CellX, long CellY, int OffsetX, int OffsetY)? StandOf(AreaObjectKey key, (int X, int Y) mapOffset = default)
    {
        // ARC-UI-5699: asked every frame by the floating text, so no closure here.
        AreaCompanion? companion = null;
        foreach (var one in _companions) if (one.Key == key) { companion = one; break; }
        if (companion is null) return null;
        var pose = PoseOf(companion);
        var cell = companion.Grid.State.CommittedCell;
        // The pose's shift is from the home cell in chart cells, also for a visitor whose map has another chart.
        var (_, _, x, y) = AreaCritterLights.Stand(companion.Origin.X, companion.Origin.Y, mapOffset.X, mapOffset.Y, pose with { CellX = cell.X, CellY = cell.Y });
        return (pose.CellX, pose.CellY, x, y);
    }

    private AreaCritterPose PoseOf(AreaCompanion companion)
    {
        var state = companion.Grid.State;
        double du = GridActorMath.Seconds(state.Anchor.U) - companion.Origin.X, dv = GridActorMath.Seconds(state.Anchor.V) - companion.Origin.Y;
        int px = (int)Math.Round(40 * (dv - du), MidpointRounding.AwayFromZero), py = (int)Math.Round(20 * (du + dv), MidpointRounding.AwayFromZero);
        var world = _chart.ToWorld(state.CommittedCell);
        return new AreaCritterPose(companion.Key, world.X, world.Y, px + companion.Rest.X - companion.MapOffset.X, py + companion.Rest.Y - companion.MapOffset.Y);
    }

    /// <summary>
    /// ARC-WORLD-017: the light of a moved body command (from <see cref="Commands"/>) where it stands now: its ART
    /// channel, and with <paramref name="local"/> the source's object colour at its current cell (tile class plus stationary
    /// lights, as for a T0 body). Null for a command that is not a companion body of this group.
    /// </summary>
    public AreaLitColors? Light(AreaDrawCommand command, AmbientPair pair, AreaLocalLighting? local)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (_companions.FirstOrDefault(c => c.Key == command.Identity)?.Template is not { } template
            || !template.Visuals.TryGetValue(command.Visual, out var visual)) return null;
        // ARC-RENDER-018, ARC-RENDER-026: an additive, multiply or constant-alpha body stays unlit where it stands.
        var channel = command.Unlit ? AreaAmbientChannel.Unlit : AreaAmbientPolicy.Channel(visual.RawArt);
        if (local is not null) return local.Body(command, visual, channel, pair);
        var color = AreaLocalLighting.Ambient(channel, pair);
        return new AreaLitColors(color, color);
    }

    public string Status()
    {
        var away = (_away.Count == 0 ? "" : "; away: " + string.Join(", ", _away)) + (Skipped.Count == 0 ? "" : "; skipped: " + string.Join(", ", Skipped));
        if (_companions.Length == 0) return "companions: none on this map" + away;
        return string.Join("; ", _companions.Select(c =>
        {
            var state = c.Grid.State; var world = _chart.ToWorld(state.CommittedCell);
            var route = c.Follow.Route;
            return $"companion script {c.Speaker.ScriptId} {c.Standing} at ({world.X},{world.Y}){(c.Template.Home != _map ? " visiting" : "")} {state.Phase} follow={c.Follow.LastAction}"
                + $" route={route.Status}{(route.StopReason is { } reason ? " " + reason : "")} jumps={c.Jumps}";
        })) + away;
    }

    private static CellCoord Chart(AreaChart chart, long worldX, long worldY) => chart.ToChart(new AreaStepCell(worldX, worldY));

    // A follower's actor stood anew (a turn, a jump) keeps every hook of the one before, its live doors among them (ARC-AI-4169).
    private AreaGridSession Rebuilt(AreaGridSession grid, SimulationTime time, CellCoord cell, NeighborDirection facing) =>
        new(_steps, time, chart: _chart, start: cell, facing: facing, actorId: grid.State.Binding.ActorId, capabilities: Capabilities)
        {
            Occupancy = grid.Occupancy, CrittersPass = grid.CrittersPass, StepPassesCritters = grid.StepPassesCritters, StepPassesPieces = grid.StepPassesPieces, Dead = grid.Dead, Timing = grid.Timing, BodyTiming = grid.BodyTiming, Pace = grid.Pace,
            Gait = grid.Gait, StepCharge = grid.StepCharge, Slips = grid.Slips, Portals = grid.Portals,
        };

    private static bool Admitted(AreaStepSnapshot steps, AreaChart chart, CellCoord cell) =>
        chart.Contains(cell) && steps.IsAdmitted(chart.ToWorld(cell));
}
