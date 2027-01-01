using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>One window move of a <see cref="QuestWindowWalk"/>: the centre sector left and entered, the cell the actor stood on and whether the walk resumed its goal in the new window.</summary>
public sealed record QuestWindowMove(AreaSectorCoordinate From, AreaSectorCoordinate To, AreaStepCell Actor, bool Resumed, long LoadMs);

/// <summary>
/// ARC-DEV-4445 (viewer rules S2b): the walk of the hero over a streamed main map's windows, in the kit, headless. The route is planned over the windows
/// (<see cref="AreaMapWalk.Plan"/>), the follower is steered along it (<see cref="AreaWindowRouteSteer"/>), the window moves are decided by the viewer's own
/// policy (<see cref="AreaMapStreamPolicy"/>: when to move, the move given up when the actor walked off the new window, the goal handed on) and the loads are the
/// viewer's load (<see cref="AreaLoadOperation"/>, the window around the actor's sector on the carried session's data rules). The session is one the whole walk through. A
/// window loads in one go here, so the actor walks <see cref="MeanwhileFrames"/> frame(s) meanwhile (the smoke's one frame a second of load); the drawing of the window, the
/// camera and the load running in the background stay with the windowed stub. Walk gait only, no objects or critters on the way (the smoke's walk has none).
/// </summary>
public sealed class QuestWindowWalk
{
    /// <summary>The frames the actor walks while a window loads (the stage's frame is a second of walk, a load takes a second or two).</summary>
    public const int MeanwhileFrames = 1;
    /// <summary>The most cells (either axis) a frame's walk moves the actor (a second's walk is at most 6 steps, ARC-WORLD-020).</summary>
    public const int StepsPerFrame = 6;

    private readonly TerrainViewerArguments _arguments;
    private readonly DiagnosticGridActor _actor = new();
    private readonly List<QuestWindowMove> _moves = [];
    private RouteFollower? _follower;
    private AreaGridSession? _followerSession;
    private readonly AreaMapWindow _window = new();
    private TerrainViewerArguments _shown;

    private QuestWindowWalk(TerrainViewerArguments arguments, GameSessionOwner session, TerrainLoadResult load)
    {
        _arguments = arguments; _shown = arguments; Session = session; _window.Show(load.AreaMapWindowCentre ?? throw new InvalidOperationException("QUEST_NOT_A_WINDOW_MAP"), load.Area!.Snapshot.RuntimeMap);
    }

    /// <summary>The game session carried across every window move.</summary>
    public GameSessionOwner Session { get; }

    /// <summary>The centre sector of the shown window.</summary>
    public AreaSectorCoordinate Centre => _window.Centre!.Value;

    /// <summary>The frames walked.</summary>
    public int Frames { get; private set; }

    /// <summary>The window moves published, in order.</summary>
    public IReadOnlyList<QuestWindowMove> Moves => _moves;

    /// <summary>The window moves given up (the actor walked off the loaded window meanwhile, or no cell of it held the goal).</summary>
    public int GivenUp { get; private set; }

    /// <summary>The arguments the walk loads its windows with (and plans its route by).</summary>
    public TerrainViewerArguments Arguments => _arguments;

    /// <summary>The walk's grid session in the shown window.</summary>
    public AreaGridSession Grid => (AreaGridSession)_actor.Session!;

    /// <summary>The actor's cell in world coordinates.</summary>
    public AreaStepCell Cell => Grid.Chart.ToWorld(Grid.State.CommittedCell);

    public RouteFollower? Follower => _follower;

    public AreaStepCell? FarGoal => _window.FarGoal?.Goal;

    /// <summary>Opens the main map's window around <paramref name="start"/> in the game folder <paramref name="root"/> with a fresh session and the actor standing there.</summary>
    public static QuestWindowWalk Open(string root, string mapName, AreaStepCell start)
    {
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", mapName]);
        launch = launch with { AreaMapArrival = new(start.X, start.Y) };
        var load = AreaLoadOperation.Execute(1, launch, default);
        var area = load.Area ?? throw new InvalidOperationException("QUEST_NO_AREA");
        var session = QuestSession.Create(area.Snapshot.RuntimeMap, start, 8);
        var walk = new QuestWindowWalk(launch, session, load);
        walk.Stand(load, start, NeighborDirection.XPlus);
        return walk;
    }

    /// <summary>The route of the stage's goal over the map's windows from where the actor stands (<see cref="AreaMapWalk.Plan"/>).</summary>
    public AreaWindowRouteResult PlanRoute(AreaStepCell goal, CancellationToken token = default) => AreaMapWalk.Plan(_arguments, Cell, goal, token);

    /// <summary>Stands a fresh grid actor on the world cell <paramref name="at"/> of the loaded window and tells the session (the viewer's ConfigureAreaActor).</summary>
    private void Stand(TerrainLoadResult load, AreaStepCell at, NeighborDirection facing)
    {
        var area = load.Area!; var steps = load.AreaStepSnapshot!;
        _actor.Configure(steps, SimulationTime.At(Frames), chart: area.Plan.Chart, start: area.Plan.Chart.ToChart(at), facing: facing);
        _window.Show(load.AreaMapWindowCentre ?? Centre, area.Snapshot.RuntimeMap);
        WriteLocation();
    }

    private void WriteLocation()
    {
        var cell = Cell;
        var placement = new ActorPlacement(Session.QueryActor().Map, new(checked((int)cell.X), checked((int)cell.Y)), Grid.State.Facing);
        if (Session.QueryActor() != placement) Session.PlaceActor(Session.Version, placement);
    }

    private AreaRouteSource Source(AreaGridSession grid) => new(grid.Snapshot, grid.Chart, grid.Occupancy, () => grid.Portals?.Invoke(), () => true, knownTraps: grid.KnownTraps, fires: grid.Fires, light: grid.Light);

    /// <summary>The follower of the shown window's actor (made again for each window, as the viewer's WorldRoute is for a new session).</summary>
    public RouteFollower FollowerFor(AreaGridSession grid)
    {
        if (ReferenceEquals(_followerSession, grid) && _follower is not null) return _follower;
        _followerSession = grid;
        return _follower = new RouteFollower(Source(grid), corridorLimits: new RouteCorridorLimits(), corridorAllowed: () => Session.Rules.Navigation.FarClickDoesNotMove != true, straightRetry: true,
            segmentEndCritterEndsWalk: () => Session.Rules.Navigation.SegmentEndCritterEndsWalk == true, replanOnDenial: true,
            refusedStepEndsWalk: () => Session.Rules.Navigation.RefusedStepEndsWalk == true) { NoStraightWhenHidden = () => Session.Rules.Navigation.HiddenWalkerHasNoStraightLine, NewPieceOn = (from, direction) => AreaOccupancyRules.PieceHolds(grid.Occupancy?.Invoke()?.Pieces, from, direction) };
    }

    /// <summary>One frame (a second of the smoke's clock): the route drives the actor, the committed cell is written as the hero's location; then, as the viewer's per-frame pass does, a window move is begun and
    /// published when the actor stands beyond the centre sector by the margin. Returns the actor's cell before the frame.</summary>
    public AreaStepCell Frame()
    {
        var before = Cell;
        Step();
        MoveWindowIfDue();
        return before;
    }

    private void Step()
    {
        Frames++;
        var grid = Grid; var route = FollowerFor(grid);
        var until = SimulationTime.At(Frames);
        var drive = route.Drive(grid.State, until, (time, input) =>
        {
            var advance = _actor.Advance(time, input.ToArray());
            if (advance.Movement.Status != MovementStatus.Completed) throw new InvalidOperationException($"QUEST_GRID_{advance.Movement.Status}_{advance.Movement.Failure?.Kind}");
            return advance.Movement;
        });
        if (!drive.Completed) throw new InvalidOperationException("QUEST_GRID_" + drive.FailureCode);
        WriteLocation();
    }

    private void MoveWindowIfDue()
    {
        if (_window.Due(Cell) is not { } sector) return;
        var started = System.Diagnostics.Stopwatch.StartNew();
        var at = Cell;
        var next = AreaRecordedPlaces.For(AreaMapWindow.Load(_shown, sector, at), Session);
        var load = AreaLoadOperation.Execute(Frames + 1, next, default);
        var loadMs = started.ElapsedMilliseconds;
        // The actor walks on while the window loads: the smoke's frame a second of wall time.
        for (var i = 0; i < MeanwhileFrames; i++) Step();
        var now = Cell;
        var area = load.Area!;
        if (!AreaMapStreamPolicy.Admits(area.Plan.Chart, load.AreaStepSnapshot!, now)) { GivenUp++; return; }
        AreaStepCell? goal = null;
        var route = _follower;
        if (route is { Status: RouteFollowStatus.Following or RouteFollowStatus.Arrived, Target: { } target })
            goal = AreaMapStreamPolicy.HandOnGoal(_window.FarGoal, Grid.Chart.ToWorld(target), route.Status == RouteFollowStatus.Following);
        var facing = Grid.State.Facing; var from = Centre;
        _shown = AreaRecordedPlaces.For(AreaMapWindow.Load(_shown, sector, now), Session);
        Stand(load, now, facing);
        _window.FarGoal = null;
        var placed = Grid; var resumed = false;
        if (goal is { } wanted && FollowerFor(placed) is { } follower
            && AreaMapGoalHandOff.Resume(Source(placed), placed.Chart, placed.State.CommittedCell, wanted) is { } resume)
        {
            follower.SetTarget(resume.Target, SimulationTime.At(Frames)); resumed = true;
            if (resume.FarGoal is { } far) _window.FarGoal = (far, placed.Chart.ToWorld(resume.Target));
        }
        _window.Published();
        _moves.Add(new(from, sector, now, resumed, loadMs));
    }

    /// <summary>Whether the actor stands on the cell it was last written at in the session (the hero's location, ARC-DEV-150).</summary>
    public bool SessionHoldsActor() => Session.QueryActor() is { } held && held.Cell.X == Cell.X && held.Cell.Y == Cell.Y;
}
