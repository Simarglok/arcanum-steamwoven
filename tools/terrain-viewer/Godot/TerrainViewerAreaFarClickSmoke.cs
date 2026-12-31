using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-072 native far-click check (part of the map stage on a map with a session): the player's click route on a goal more
// than 32 tiles away, reachable over the shown chart, under both rule modes. Original: the goal is refused and the PC does not
// move (ledger LR4, LR7); Steamwoven: the goal is walked along a corridor (ARC-WORLD-042). The session's mode and the actor's
// place are restored afterwards. A scripted conversation a following companion's step would open is held (ARC-WORLD-118).
public partial class ViewerToolsApp
{
    private const int FarClickMinimum = RouteLimits.AxisDistanceMaximum + 8, FarClickSearchCells = 65536, FarClickFrames = 400;

    private async Task RunAreaFarClickSmokeAsync()
    {
        if (_areaSession is not { } session || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid)
        { GD.Print($"ARC-WORLD-072 native-smoke far click NONE map={_readyMapName} (no session)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-WORLD-072 far-click smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_FAR_CLICK_SMOKE_FAILED");
        }
        // The first cell in breadth-first order over open steps at least FarClickMinimum tiles away on the larger axis, over no exit
        // tile (a step onto one would start a map transfer).
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var start = grid.State.CommittedCell;
        var routes = new AreaRouteSource(grid.Snapshot, grid.Chart, grid.Occupancy, () => grid.Portals?.Invoke());
        var exits = new HashSet<Arcanum.Data.Traversal.AreaStepCell>(_mapTransfers?.TriggerCells ?? []);
        var seen = new HashSet<CellCoord> { start }; var queue = new Queue<CellCoord>([start]); CellCoord? goal = null;
        while (goal is null && seen.Count < FarClickSearchCells && queue.TryDequeue(out var cell))
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var next = RoutePlanner.Neighbor(cell, direction);
                if (seen.Contains(next) || !routes.Contains(next) || routes.Assess(cell, direction) != RouteStepVerdict.Open || exits.Contains(grid.Chart.ToWorld(next))) continue;
                seen.Add(next); queue.Enqueue(next);
                if (Math.Max(Math.Abs((long)next.X - start.X), Math.Abs((long)next.Y - start.Y)) >= FarClickMinimum) { goal = next; break; }
            }
        if (goal is not { } target) { GD.Print($"ARC-WORLD-072 native-smoke far click NONE map={_readyMapName} (no reachable cell {FarClickMinimum} tiles away, searched {seen.Count})"); return; }
        var prior = session.Rules.Mode; var mapBefore = CurrentAreaMap;
        object? original = null, steamwoven = null;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            AreaSmokePlace(map, start);
            var route = WorldRoute((AreaGridSession)_worldActor.Session!) ?? throw new InvalidOperationException("AREA_ROUTE_REQUIRED");
            Require(session.SelectRules(RuleMode.Original) != GameSessionDisposition.Rejected, "Original selected");
            route.SetTarget(target, WorldTime);
            for (var i = 0; i < 4; i++) AreaSmokeFrame();
            var still = (AreaGridSession)_worldActor.Session!;
            Require(route.Status == RouteFollowStatus.Stopped && route.StopReason == "ROUTE_TARGET_OUT_OF_RANGE" && route.Corridor is null,
                $"Original refuses the far goal ({DescribeWorldRoute(route)})");
            Require(still.State.CommittedCell == start && still.State.Phase == MovementPhase.Settled, $"Original: the PC does not move (at {still.State.CommittedCell})");
            original = new { route.StopReason, Moved = false };

            Require(session.SelectRules(RuleMode.Steamwoven) != GameSessionDisposition.Rejected, "Steamwoven selected");
            route.SetTarget(target, WorldTime);
            var frames = 0;
            // frames: the synthetic smoke clock steps once per iteration, so the count bounds the walk's own time
            while (frames < FarClickFrames && route.Status == RouteFollowStatus.Following)
            {
                AreaSmokeFrame(); frames++;
                if (frames % 8 == 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            Require(CurrentAreaMap == mapBefore && !AreaTransferPending, "the walk stays on the map (no transfer)");
            var walked = (AreaGridSession)_worldActor.Session!;
            Require(route.Status == RouteFollowStatus.Arrived && walked.State.CommittedCell == target,
                $"Steamwoven walks the far goal ({DescribeWorldRoute(route)}, at {walked.State.CommittedCell}, frames {frames})");
            Require(route.Corridor is { Outcome: RouteCorridorOutcome.Found }, "Steamwoven walks it along a corridor");
            steamwoven = new { Frames = frames, Waypoints = route.Corridor!.Waypoints.Count, route.Corridor.Cells };
            AreaSmokePlace(map, start);
            await RunFarTownRouteSmokeAsync(session, grid, routes, start, target, exits, Require);
            AreaSmokePlace(map, start);
        }
        finally
        {
            session.SelectRules(prior);
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
        Require(session.Rules.Mode == prior, "the session's mode is as it was");
        GD.Print("ARC-WORLD-072 native-smoke far click PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Map = _readyMapName, From = grid.Chart.ToWorld(start), Goal = grid.Chart.ToWorld(target),
            Distance = Math.Max(Math.Abs((long)target.X - start.X), Math.Abs((long)target.Y - start.Y)), Original = original, Steamwoven = steamwoven,
            Parity = "NOT_VERIFIED (rule read in the original executable, LR4/LR7; no original-runtime run)" }));
    }

    // A route of the town map (as Travel begins it) whose first waypoint is the far cell and whose second is near it. The list outlives a travel, so a second Travel from the route's end begins so (ARC-WORLD-6809).
    private async Task RunFarTownRouteSmokeAsync(GameSessionOwner session, AreaGridSession shown, AreaRouteSource routes, CellCoord start, CellCoord far, HashSet<Arcanum.Data.Traversal.AreaStepCell> exits, Action<bool, string> require)
    {
        CellCoord? beyond = null; var from = far;
        foreach (var direction in Enum.GetValues<NeighborDirection>())
        {
            var at = far; var steps = 0;
            for (; steps < 3 && routes.Contains(RoutePlanner.Neighbor(at, direction)) && routes.Assess(at, direction) == RouteStepVerdict.Open && !exits.Contains(shown.Chart.ToWorld(RoutePlanner.Neighbor(at, direction))); steps++)
                at = RoutePlanner.Neighbor(at, direction);
            if (steps == 3) { beyond = at; break; }
        }
        require(beyond is not null, $"a second waypoint three steps from {far}");
        var second = beyond!.Value;
        var (one, two) = (shown.Chart.ToWorld(far), shown.Chart.ToWorld(second));
        HeroRunsHost()?.LoseAll("ARC-WORLD-6809 smoke");
        // Short frames: the goals look at the walk again while the last step toward the first waypoint is under way.
        _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
        BeginTownRoute([(one.X, one.Y), (two.X, two.Y)]);
        require(HeroRunsHost()?.WalkRun is { Depth: 2 }, "one run holds both waypoints");
        CellCoord At() => ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
        var (frames, reached) = (0, false);
        // frames: the stage's own clock steps a twentieth of a second per iteration, so the count bounds the walk's own time
        for (; frames < 40 * FarClickFrames && (HeroWalking || ((AreaGridSession)_worldActor.Session!).State.Phase != MovementPhase.Settled); frames++)
        {
            _areaSmokeTime++;
            TickAreaClock(_talkSmokeHostMs = Math.Max(_talkSmokeHostMs, _spellSmokeHostMs) + 50);
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            reached |= At() == far;
            if (frames % 8 == 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        require(reached && At() == second, $"the route goes on from its far first waypoint {far} to the second {second}: at {At()}, first reached {reached}, frames {frames}, {DescribeWorldRoute(WorldRoute((AreaGridSession)_worldActor.Session!)!)}");
        if (_camera is not null) _camera.TravelFollow = false;
        GD.Print($"ARC-WORLD-6809 native-smoke far town route PASS map={_readyMapName} from={start} first={far} second={second} frames={frames} mode={session.Rules.Mode}");
    }
}
