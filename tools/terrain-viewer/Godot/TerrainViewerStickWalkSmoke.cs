using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private static readonly Vec2[] StickWays = [new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0), new(-1, -1), new(0, -1), new(1, -1)];

    /// <summary>
    /// The native stage "stick-walk" (only when named, with a hero, in a window of the main map): the left stick of a simulated pad is pushed once and held. The hero goes round the bushes that stand in his way and on in its direction,
    /// walks on after a window of the game closed over him and after the map's window moved, each within 0.25 s, and nothing asks him to let the stick go. ARC_STICK_WAYS=N holds it instead for N frames of 0.05 s over long ways, with a companion, and
    /// reports every stand of more than 0.3 s with what the gate, the walk and the ground say of it.
    /// </summary>
    private async Task RunStickWalkStageAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("stick-walk smoke FAIL: " + why);
            throw new InvalidOperationException("STICK_WALK_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _worldActor.Session is not AreaGridSession) { GD.Print($"native-smoke stick-walk NONE map={_readyMapName} (needs a hero)"); return; }
        var ways = int.TryParse(System.Environment.GetEnvironmentVariable("ARC_STICK_WAYS"), out var asked) ? asked : 0;
        if (ways == 0 && _mapWindowCentre is null) { GD.Print($"native-smoke stick-walk NONE map={_readyMapName} (needs a window of the main map)"); return; }
        if (ways > 0 && _mapWindowCentre is not null && _smokeCompanion is null) await RunAreaMapCompanionSmokeAsync(quick: true);
        var (focused, simulated, testTime, settings, turnBased, streams, ai) = (_worldFocused, _worldFocusSimulationForSelfTest, _worldTestTime, _gameSettings, _turnBasedSetting, _mapStreamSmokeActive, _aiForSmoke);
        var (clock, time, host) = (7000.0, 0, 41_000_000L);
        AreaGridSession Grid() => (AreaGridSession)_worldActor.Session!;
        async Task Frame(Vec2 stick)
        {
            clock += .05; time++;
            if (time % 40 == 0) session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            TickAreaClock(host += 50);
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(stick) }, .05, true, SimulationTime.At(time, 20));
            if (MapStreamInFlight) await ToSignal(GetTree().CreateTimer(.05), SceneTreeTimer.SignalName.Timeout);
            else if (time % 4 == 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        // The stick rests, he stands and the probe's clock is ahead of the session's.
        async Task Rest()
        {
            time = Math.Max(time, 20 * (int)Math.Ceiling(DiagnosticGridActor.Seconds(WorldTime.Value)) + 20);
            // frames: the stage's own clock, a step and the gate's two frames
            for (var i = 0; i < 30 && (i < 4 || Grid().State.Phase != MovementPhase.Settled || !_worldGate.IsOpen); i++) await Frame(default);
            Require(_worldGate.IsOpen && ShownHeroRunsHost?.WalkRun is null, "he stands and the world listens: " + AreaSmokeGateWhy());
        }
        // Frames of the held stick until his next step begins.
        async Task<int> FramesToStep(Vec2 stick)
        {
            var frames = 0;
            // frames: a step begins within a few of them, or the check fails
            for (; frames < 60; frames++) { await Frame(stick); if (Grid().State.Phase != MovementPhase.Settled) break; }
            return frames + 1;
        }
        try
        {
            ResetControllersForSelfTest();
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused, _turnBasedSetting, _aiForSmoke) = (() => clock, true, true, false, ways > 0);
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadPreferences.Default }; ConfigureControllers();
            Controllers.Observe(DeviceSignal.PadButton(1, SimulatedPadId)); Controllers.Update(2);
            if (ways > 0) { _mapStreamSmokeActive = true; await Rest(); await StickWaysAsync(ways, Grid, Frame); GD.Print("native-smoke stick-walk PASS"); return; }

            var bushes = 0; var rules = session.Rules.Mode;
            try
            {
                foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
                {
                    Require(session.SelectRules(mode) != GameSessionDisposition.Rejected, mode + " chosen");
                    bushes += await StickBushesAsync(Grid, Frame, Rest, (value, why) => Require(value, $"{mode}: {why}"));
                }
            }
            finally { session.SelectRules(rules); }

            // The original's windows: one closes over a stick that is still held.
            _gameSettings = _gameSettings with { Control = ControlChoice.Original }; ConfigureControllers();
            var free = StickFree(Grid(), 12);
            AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, Grid().Snapshot, Grid().Chart), free.From); await Rest();
            Require(await FramesToStep(free.Stick) <= 3, "a push walks him");
            OpenLogbook(); Require(LogbookOpen, "the logbook opened");
            for (var i = 0; i < 12; i++) await Frame(free.Stick);
            Require(LogbookOpen && !_stickHeld && Grid().State.Phase == MovementPhase.Settled, "under a window he stands");
            EndLogbook();
            var window = await FramesToStep(free.Stick);
            Require(window <= 5, $"the window closed and he walks on: {window} frames of 0.05 s, gate {_worldGate.IsOpen}");
            await Rest();

            // The map's window moves while he walks.
            _gameSettings = _gameSettings with { Control = ControlChoice.Gamepad }; ConfigureControllers();
            Controllers.Observe(DeviceSignal.PadButton(1, SimulatedPadId)); Controllers.Update(clock + 1);
            AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, Grid().Snapshot, Grid().Chart), free.From); await Rest();
            await StickGaitAsync(Grid, Frame, free.Stick.Normalized(), Require); await Rest();
            await StickCourseAsync(Grid, Frame, Rest, Require); await Rest();
            await StickGlideAsync(Grid, Frame, Rest, Require); await Rest();
            var (centre, moves) = (_mapWindowCentre!.Value, _mapWindowMoves);
            var beyond = StickFree(Grid(), 12, cell => Beyond(centre, Grid().Chart.ToWorld(cell)) >= StreamMargin + 1);
            AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, Grid().Snapshot, Grid().Chart), beyond.From); await Rest();
            _mapStreamSmokeActive = true;
            // frames: the load takes wall time, one frame of it each
            for (var i = 0; i < 1200 && _mapWindowMoves == moves; i++) await Frame(beyond.Stick);
            Require(_mapWindowMoves > moves, "the window moved: " + _mapStreamStatus);
            _mapStreamSmokeActive = false;
            var moved = await FramesToStep(beyond.Stick);
            Require(moved <= 5, $"the map's window moved and he walks on: {moved} frames of 0.05 s, gate {_worldGate.IsOpen}");
            GD.Print($"native-smoke stick-walk PASS bushes={bushes} window={window} moved={moved}");
        }
        finally
        {
            _mapStreamSmokeActive = false; _gameSettings = settings; ResetControllersForSelfTest(); ReleaseSimulatedPadForSelfTest(); _controllerClockForSelfTest = null;
            (_worldFocusSimulationForSelfTest, _worldFocused, _turnBasedSetting, _mapStreamSmokeActive, _aiForSmoke) = (simulated, focused, turnBased, streams, ai);
            RestoreWorldTestTime(testTime);
        }
    }

    // The gait the stick chooses holds within the tile: the step under way is run or walked to its end, its ART too, and the next one begins without a stand.
    private async Task StickGaitAsync(Func<AreaGridSession> grid, Func<Vec2, Task> frame, Vec2 stick, Action<bool, string> require)
    {
        string Seen() => $"{grid().State.Phase} {grid().State.CommittedCell} {_worldActor.State.Action} {string.Join(",", grid().State.Segment?.Assessment.Provenance ?? [])}";
        // frames: his first step begins within a few of them, or the check fails
        for (var i = 0; i < 20 && grid().State.Phase == MovementPhase.Settled; i++) await frame(stick * .6);
        require(grid().State.Segment is not null && _worldActor.State.Action == ActorDiagnosticAction.Walk, "a light push walks: " + Seen());
        var tile = grid().State.Segment!.StepId;
        foreach (var (push, action) in new[] { (1.0, ActorDiagnosticAction.Run), (.6, ActorDiagnosticAction.Walk) })
        {
            await frame(stick * push);
            // A quick move inward may be a stick let go, so the walk begins when it rests.
            if (action == ActorDiagnosticAction.Walk) await frame(stick * push);
            if (action == ActorDiagnosticAction.Run) require(grid().State.Segment?.StepId == tile, "still on his first tile: " + Seen());
            for (var i = 0; i < 12; i++)
            {
                require(grid().State.Phase != MovementPhase.Settled && _worldActor.State.Action == action, $"{action} at once and on, frame {i}: {Seen()}");
                await frame(stick * push);
            }
        }
        GD.Print("stick-walk gait PASS");
    }

    // A reachable cell from which this many steps in one direction are open.
    private (CellCoord From, Vec2 Stick) StickFree(AreaGridSession grid, int steps, Func<CellCoord, bool>? fits = null)
    {
        var source = RouteSourceFor(grid);
        foreach (var from in SmokeReachable(grid).Order.Where(cell => fits?.Invoke(cell) != false))
            foreach (var stick in StickWays)
            {
                var (toward, at, open) = (DiagnosticGridActor.Resolve(stick)!.Value, from, 0);
                for (; open < steps && source.Assess(at, toward) == RouteStepVerdict.Open; open++) at = RoutePlanner.Neighbor(at, toward);
                if (open == steps) return (from, stick);
            }
        throw new InvalidOperationException("STICK_WALK_SMOKE_NO_FREE_WAY");
    }

    // Bushes, stones and trees near the start: the stick is pushed two cells before one, he walks up to it and comes to the ground behind it without a stand and without entering a cell twice.
    private async Task<int> StickBushesAsync(Func<AreaGridSession> grid, Func<Vec2, Task> frame, Func<Task> rest, Action<bool, string> require)
    {
        var passed = 0; var used = new HashSet<CellCoord>();
        foreach (var from in SmokeReachable(grid()).Order.Take(4000).ToArray())
        {
            if (passed == 6) break;
            foreach (var stick in StickWays)
            {
                var (toward, source) = (DiagnosticGridActor.Resolve(stick)!.Value, RouteSourceFor(grid()));
                var bush = RoutePlanner.Neighbor(from, toward);
                if (((int)toward & 1) == 0 || used.Any(other => Math.Max(Math.Abs(other.X - bush.X), Math.Abs(other.Y - bush.Y)) < 6) || !source.StepRefusedByObject(from, toward)) continue;
                var back = (NeighborDirection)(((int)toward + 4) % 8); var start = RoutePlanner.Neighbor(RoutePlanner.Neighbor(from, back), back);
                if (source.Assess(from, back) != RouteStepVerdict.Open || source.Assess(start, toward) != RouteStepVerdict.Open) continue;
                // Small: the cells behind it are free.
                if (source.Assess(RoutePlanner.Neighbor(bush, toward), toward) != RouteStepVerdict.Open || HeldWay.Next(source, from, toward) is null) continue;
                used.Add(bush); passed++;
                AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, grid().Snapshot, grid().Chart), start); await rest();
                var step = RoutePlanner.Neighbor(default, toward);
                int Won() { var at = grid().State.CommittedCell; return (at.X - from.X) * step.X + (at.Y - from.Y) * step.Y; }
                var cells = new List<CellCoord> { start }; var (stood, longest) = (0, 0);
                // frames: 6 s of the stage's own clock, a dozen steps
                for (var i = 0; i < 160 && Won() < 3; i++) { await frame(stick); longest = Math.Max(longest, stood = grid().State.Phase == MovementPhase.Settled ? stood + 1 : 0); if (cells[^1] != grid().State.CommittedCell) cells.Add(grid().State.CommittedCell); }
                require(Won() >= 3, $"round the thing at {bush} toward {toward} from {from}: {string.Join(" ", cells.Select(c => $"({c.X},{c.Y})"))}, last {_worldActor.Session!.State.Phase}");
                require(longest <= 6, $"he stands {longest * 50} ms before the thing at {bush}");
                require(cells.Distinct().Count() == cells.Count, $"no cell twice round {bush}: {string.Join(" ", cells.Select(c => $"({c.X},{c.Y})"))}");
                await rest();
                break;
            }
        }
        require(passed >= 3, $"at least three things to go round near the start: {passed}");
        return passed;
    }

    private async Task StickWaysAsync(int frames, Func<AreaGridSession> grid, Func<Vec2, Task> frame)
    {
        var (way, stood, cells, steps, moves, last) = (0, 0, 0, 0, _mapWindowMoves, ""); var causes = new SortedDictionary<string, int>(StringComparer.Ordinal); var slowest = 0.0;
        AreaStepCell? before = null;
        _worldAdvanceObserverForSelfTest = advance => { foreach (var step in advance.AreaEvidence) last = $"{step.Key.Direction} {step.Assessment.ReasonCode} live {step.Live?.ReasonCode}"; };
        try
        {
            for (var i = 0; i < frames; i++)
            {
                var stick = StickWays[way].Normalized();
                await frame(stick);
                var here = grid().State.CommittedCell; var at = grid().Chart.ToWorld(here);
                if (at != before) { cells++; before = at; stood = 0; steps++; }
                else stood = grid().State.Phase == MovementPhase.Settled ? stood + 1 : 0;
                if (stood == 7)
                {
                    var toward = DiagnosticGridActor.Resolve(stick)!.Value; var source = RouteSourceFor(grid());
                    string Open(int turn) => string.Concat(new[] { turn, -turn }.Distinct().Select(t => (NeighborDirection)(((int)toward + t + 8) % 8)).Select(d => source.Assess(here, d) == RouteStepVerdict.Open ? "o" : "x"));
                    var main = _areaSession?.QueryGoals().MainRunOf(AreaHeroRunsHost.Hero); var looked = System.Diagnostics.Stopwatch.GetTimestamp(); new HeldStickWalk(StickGround).Frame(new(toward, false, null, here, false, false), 0); slowest = Math.Max(slowest, System.Diagnostics.Stopwatch.GetElapsedTime(looked).TotalMilliseconds); var round = HeldWay.Next(source, here, toward);
                    var cause = !_worldGate.IsOpen ? "the world's gate waits for the stick to rest" : HeroLyingDown ? "he lies" : _areaSession?.QueryCombatRound() is not null ? "a round" : WorldModal ? "a window"
                        : !source.Contains(RoutePlanner.Neighbor(here, toward)) ? "the end of the loaded ground" : Open(0) == "o" ? "NO REASON: the step ahead is open" : round is not null ? "an obstacle he could go round" : "a wall, a corner or a door";
                    causes[cause] = causes.GetValueOrDefault(cause) + 1;
                    GD.Print($"stick-walk stand frame={i} at={at.X},{at.Y} way={toward} moves={_mapWindowMoves - moves} cause={cause} held={_stickHeld} straight={Open(0)} 45={Open(1)} 90={Open(2)} run={main?.Bottom.Goal}/{main?.Top.Goal} last={last}");
                }
                if (stood >= 12)
                {
                    // frames: a rest of up to three frames opens a gate that waits for the stick, so the long run goes on after it.
                    for (var rest = 0; rest < 3 && !_worldGate.IsOpen; rest++) await frame(default);
                    way = (way + 3) % 8; stood = 0;
                }
                else if (steps >= 60) { steps = 0; way = (way + 1) % 8; }
            }
        }
        finally { _worldAdvanceObserverForSelfTest = null; }
        GD.Print($"stick-walk summary map={_readyMapName} frames={frames} cells={cells} moves={_mapWindowMoves - moves} stands={causes.Values.Sum()} companions={_areaCompanions?.Companions.Count(c => c.Entity == _smokeCompanion)} end={before} slowest look={slowest:F2} ms");
        foreach (var (cause, count) in causes) GD.Print($"stick-walk cause {count} x {cause}");
    }
}
