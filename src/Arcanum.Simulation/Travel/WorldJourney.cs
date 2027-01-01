namespace Arcanum.Simulation.Travel;

/// <summary>One waypoint of a journey: its segment in the route buffer and where the segment ends (snapped to a known area).</summary>
public readonly record struct TravelWaypoint(int Start, int Steps, TravelLocation End, WorldMapPixel Pixel);

public enum TravelWaypointRefusal { None, TooMany, NoRoute }

/// <summary>What one travel step did: the map position after it, the game time it adds, the area it discovered (0 for none),
/// whether it ended a segment, and the landing location when the journey ends with it.</summary>
public readonly record struct TravelStepResult(WorldMapPixel Pixel, TravelLocation Location, long GameMs, int Discovered, bool SegmentEnded,
    TravelLocation? Landing);

/// <summary>Why a journey ends; its landing depends on it (<see cref="WorldJourney.Landing"/>).</summary>
public enum JourneyEnd
{
    /// <summary>The last waypoint is reached.</summary>
    Arrival,
    /// <summary>The player leaves the journey.</summary>
    Cancel,
    /// <summary>A random encounter stops it.</summary>
    Encounter,
}

/// <summary>
/// ARC-WORLD-056: a world-map journey of the retail executable (ledger WT5, WT10–WT12): waypoints whose segments share one
/// <see cref="WorldRoute"/> buffer, and the travel step the original runs every 62 ms of real time (<see cref="StepRealMs"/>).
/// The host supplies the areas, whether the PC knows an area, and whether a sector passes, and applies what a step returns
/// (the clock, the discovery, the landing teleport).
/// </summary>
public sealed class WorldJourney
{
    /// <summary>The real time between travel steps (the WorldMap event's delay).</summary>
    public const long StepRealMs = 62;
    /// <summary>The real time from the start of a journey to its first travel step (TL28, the WorldMap event the start schedules).</summary>
    public const long FirstStepRealMs = 50;
    /// <summary>A waypoint within this many tiles of a known area ends on it (0x66D850).</summary>
    public const long SnapDistance = 320;
    /// <summary>Game time per sector of distance: one hour.</summary>
    public const long MsPerSector = 3_600_000;

    private readonly List<TravelWaypoint> _waypoints = new();
    private readonly IReadOnlyList<TravelArea> _areas;
    private readonly long _width;
    private int _step;

    public WorldJourney(WorldRoute route, IReadOnlyList<TravelArea> areas, long width, WorldMapPixel pixel)
    {
        Route = route ?? throw new ArgumentNullException(nameof(route));
        _areas = areas ?? throw new ArgumentNullException(nameof(areas));
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        _width = width; Pixel = pixel;
    }

    public WorldRoute Route { get; private set; }
    /// <summary>The map position (the original's icon pixel).</summary>
    public WorldMapPixel Pixel { get; private set; }
    public IReadOnlyList<TravelWaypoint> Waypoints => _waypoints.AsReadOnly();
    public long Width => _width;
    /// <summary>The route position the next travel step reads (0 before a journey).</summary>
    public int CurrentStep => _step;

    /// <summary>
    /// Adds a waypoint at a clicked pixel (0x5643E0, world-map mode): at most <see cref="WorldRoute.MaxWaypoints"/>; the segment
    /// starts where the last one ends (the map position for the first) and ends at the pixel's sector centre, or at a known area
    /// within <see cref="SnapDistance"/> of it (0x564970).
    /// </summary>
    [OriginalFunction(0x5643E0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x564970, OriginalFunctionScope.Full)]
    public TravelWaypointRefusal AddWaypoint(WorldMapPixel clicked, Func<int, bool> known, TravelSectorPasses passes, TravelRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(known); ArgumentNullException.ThrowIfNull(passes); ArgumentNullException.ThrowIfNull(rules);
        if (_waypoints.Count >= WorldRoute.MaxWaypoints) return TravelWaypointRefusal.TooMany;
        var (from, offset) = _waypoints.Count == 0 ? (WorldTravelGeometry.Location(Pixel, _width), 0)
            : (_waypoints[^1].End, _waypoints[^1].Start + _waypoints[^1].Steps);
        var end = WorldTravelGeometry.Location(clicked, _width);
        if (WorldTravelGeometry.NearestKnownArea(_areas, known, end, SnapDistance) is var area and > 0) end = _areas[area].Location;
        var plan = Route.Plan(WorldTravelGeometry.Sector(from), WorldTravelGeometry.Sector(end), offset, passes, rules);
        if (!plan.Planned) return TravelWaypointRefusal.NoRoute;
        _waypoints.Add(new(plan.Start, plan.Steps, end, clicked));
        return TravelWaypointRefusal.None;
    }

    /// <summary>
    /// Deletes a waypoint (0x564840, ledger WM97, ARC-UI-085). The last one frees its steps. Under
    /// <see cref="TravelRuleProfile.DeletedWaypointKeepsSteps"/> (the original's A5) any other one only leaves the list, so the later
    /// segments keep the steps planned through it and the journey still walks them. Otherwise the later segments are planned again from
    /// the waypoint before (or the map position), dropping one that lies in the sector it would start from: when one of them has no route the deletion is refused and nothing changes.
    /// An index outside the list is ignored.
    /// </summary>
    [OriginalFunction(0x564840, OriginalFunctionScope.Partial)]
    public TravelWaypointRefusal RemoveWaypoint(int index, TravelSectorPasses passes, TravelRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(passes); ArgumentNullException.ThrowIfNull(rules);
        if (index < 0 || index >= _waypoints.Count) return TravelWaypointRefusal.None;
        var last = index == _waypoints.Count - 1;
        // A re-plan restarts from the map position, so it belongs to the planning phase; a journey under way only ever loses its last waypoint.
        if (!last && !rules.DeletedWaypointKeepsSteps && _step != 0) return TravelWaypointRefusal.NoRoute;
        if (last || rules.DeletedWaypointKeepsSteps)
        {
            _waypoints.RemoveAt(index);
            if (_waypoints.Count == 0) _step = 0;
            return TravelWaypointRefusal.None;
        }
        var route = Route.Clone();
        var rebuilt = _waypoints.Take(index).ToList();
        if (!PlanAnew(route, rebuilt, _waypoints.Skip(index + 1), passes, rules)) return TravelWaypointRefusal.NoRoute;
        Route = route;
        _waypoints.Clear(); _waypoints.AddRange(rebuilt);
        return TravelWaypointRefusal.None;
    }

    // Plans the waypoints on from the last of rebuilt (or the map position) and adds them to it; false when one has no route.
    private bool PlanAnew(WorldRoute route, List<TravelWaypoint> rebuilt, IEnumerable<TravelWaypoint> waypoints, TravelSectorPasses passes, TravelRuleProfile rules)
    {
        foreach (var waypoint in waypoints)
        {
            var (from, offset) = rebuilt.Count == 0 ? (WorldTravelGeometry.Location(Pixel, _width), 0) : (rebuilt[^1].End, rebuilt[^1].Start + rebuilt[^1].Steps);
            // A waypoint that now lies in the sector the walk would already stand in has nothing left to walk to: it goes with the deleted one.
            if (WorldTravelGeometry.Sector(from) == WorldTravelGeometry.Sector(waypoint.End)) continue;
            var plan = route.Plan(WorldTravelGeometry.Sector(from), WorldTravelGeometry.Sector(waypoint.End), offset, passes, rules);
            if (!plan.Planned) return false;
            rebuilt.Add(waypoint with { Start = plan.Start, Steps = plan.Steps });
        }
        return true;
    }

    /// <summary>
    /// The route left here, taken up at another place (the window opens again, 0x5607E0: the waypoints and the step index outlive it). With <paramref name="planAnew"/> the
    /// segments are planned from <paramref name="pixel"/> on, a waypoint in the sector the walk already stands in is dropped, and null says that one has no route; without it
    /// the remaining steps go on as they were planned. This journey is not changed.
    /// </summary>
    public WorldJourney? TakenUpAt(WorldMapPixel pixel, bool planAnew, TravelSectorPasses passes, TravelRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(passes); ArgumentNullException.ThrowIfNull(rules);
        var journey = new WorldJourney(Route.Clone(), _areas, _width, pixel);
        if (planAnew) return journey.PlanAnew(journey.Route, journey._waypoints, _waypoints, passes, rules) ? journey : null;
        journey._waypoints.AddRange(_waypoints); journey._step = _step;
        return journey;
    }

    /// <summary>The sector one route direction on; a step that would leave the map stays where it is (0x4CFFA0 then writes nothing), which only a route taken up at another place can meet.</summary>
    public TravelSector Onward(TravelSector sector, int direction)
    {
        var next = WorldTravelGeometry.Neighbor(sector, direction);
        return next.X < 0 || next.Y < 0 || next.X >= _width || next.Y >= _width ? sector : next;
    }

    /// <summary>
    /// The snap a waypoint takes when its drag ends (0x564940, ledger WM100): the nearest known area within <see cref="SnapDistance"/>
    /// of its location moves its location and its icon pixel onto the area; none keeps the click pixel. The route is not planned
    /// again. True when the waypoint changed.
    /// </summary>
    [OriginalFunction(0x564940, OriginalFunctionScope.Full)]
    public bool SnapWaypoint(int index, Func<int, bool> known)
    {
        ArgumentNullException.ThrowIfNull(known);
        if (index < 0 || index >= _waypoints.Count) return false;
        var waypoint = _waypoints[index];
        if (WorldTravelGeometry.NearestKnownArea(_areas, known, waypoint.End, SnapDistance) is not (var area and > 0)) return false;
        var snapped = waypoint with { End = _areas[area].Location, Pixel = WorldTravelGeometry.Pixel(_areas[area].Location, _width) };
        if (snapped == waypoint) return false;
        _waypoints[index] = snapped;
        return true;
    }

    /// <summary>
    /// One travel step (0x564C20): the map position moves one route direction to the next sector centre, the segment's last
    /// step to its end; the new sector centre discovers an area (WT3); a finished segment drops its waypoint and, with none
    /// left, lands (WT12) and the map position takes the landing; unless the original's segment end (A3) applies, the step adds ⌊distance / 64⌋ hours (1 ms for no
    /// sector). <paramref name="continueJourney"/> is the original's check before the next segment (0x565140): when it
    /// refuses, every waypoint is dropped and the PC lands.
    /// </summary>
    [OriginalFunction(0x564C20, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x565170, OriginalFunctionScope.Full)]
    [OriginalFunction(0x564EE0, OriginalFunctionScope.Full)]
    public TravelStepResult Step(Func<int, bool> known, TravelRuleProfile rules, Func<bool>? continueJourney = null)
    {
        ArgumentNullException.ThrowIfNull(known); ArgumentNullException.ThrowIfNull(rules);
        if (_waypoints.Count == 0) throw new InvalidOperationException("TRAVEL_NO_WAYPOINT");
        var old = Pixel;
        var segment = _waypoints[0];
        var next = Onward(WorldTravelGeometry.Sector(WorldTravelGeometry.Location(Pixel, _width)), Route.Step(_step));
        _step++;
        var ended = _step >= segment.Start + segment.Steps;
        Pixel = ended ? WorldTravelGeometry.Pixel(segment.End, _width) : WorldTravelGeometry.Pixel(WorldTravelGeometry.Centre(next), _width);
        var location = WorldTravelGeometry.Location(Pixel, _width);
        var area = WorldTravelGeometry.AreaInRadius(_areas, location, arrival: false, rules);
        var discovered = area > 0 && !known(area) ? area : 0;
        TravelLocation? landing = null;
        if (ended)
        {
            _waypoints.RemoveAt(0);
            if (_waypoints.Count > 0 && continueJourney?.Invoke() == false) _waypoints.Clear();
            if (_waypoints.Count == 0) { _step = 0; landing = Landing(location, rules, JourneyEnd.Arrival); Pixel = WorldTravelGeometry.Pixel(landing.Value, _width); }
        }
        var sectors = WorldTravelGeometry.Distance(WorldTravelGeometry.Location(old, _width), location) / 64;
        var ms = ended && rules.SegmentEndAddsNoTime ? 0 : Math.Max(1, sectors * MsPerSector);
        return new(Pixel, location, ms, discovered, ended, landing);
    }

    /// <summary>Ends the journey where it stands (leaving travel, 0x5615D0): the landing of the map position, without the area
    /// snap under the original's cancel (A4). The map position takes the landing (WT12). The waypoints and the step index stay, for the next open (<see cref="TakenUpAt"/>).</summary>
    [OriginalFunction(0x5615D0, OriginalFunctionScope.Partial)]
    public TravelLocation Cancel(TravelRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var landing = Landing(WorldTravelGeometry.Location(Pixel, _width), rules, JourneyEnd.Cancel);
        Pixel = WorldTravelGeometry.Pixel(landing, _width);
        return landing;
    }

    /// <summary>Ends the journey for a random encounter (0x5595B0 closes the map, which leaves travel): the party lands on the map position in both rule modes,
    /// where the creatures were made (ARC-WORLD-6994). The waypoints and the step index stay, as under <see cref="Cancel"/>.</summary>
    public TravelLocation StopForEncounter(TravelRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return Landing(WorldTravelGeometry.Location(Pixel, _width), rules, JourneyEnd.Encounter);
    }

    /// <summary>The landing location (0x5649F0): an area whose radius (64 tiles for 0 or below) covers the location, else the
    /// location itself. An encounter never snaps; the player's cancel does so by the rule mode (A4).</summary>
    [OriginalFunction(0x5649F0, OriginalFunctionScope.Partial)]
    public TravelLocation Landing(TravelLocation location, TravelRuleProfile rules, JourneyEnd end)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (end == JourneyEnd.Encounter || end == JourneyEnd.Cancel && rules.CancelSkipsAreaSnap) return location;
        return WorldTravelGeometry.AreaInRadius(_areas, location, arrival: true, rules) is var area and > 0 ? _areas[area].Location : location;
    }
}
