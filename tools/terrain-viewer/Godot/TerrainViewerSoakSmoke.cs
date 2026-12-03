using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-1398 native observation (stage "soak", only when named, map mode with --hero, a sector of the main map with a map exit: the Crash Site window has
// none, the stage pins that sector by itself: `./arcanum smoke pr --stages soak`; the zone `soak`, not part of the per-PR scope or of the daily complete run):
// a long, scripted, play-like loop that watches the resource counters for a leak. One cycle opens and closes each window key (I C L T W M and S, the sleep
// window, which may refuse where resting is not allowed), takes a quick save (F7) and loads it back (F8), walks out of the window's centre sector until the
// main map's window moves and back until it moves back (ARC-DEV-2734, the stream stage's route helpers), then leaves the map by an exit and returns by the
// exit back (two whole map loads). The cycles repeat for ARC_SOAK_STAGE_MINUTES (6 by default); a full collection runs and the counters are read
// (ViewerSoakSample, the soak's own record) at the start of every cycle. After the 120 s warm-up (ViewerSoakReport) a counter that grew past its allowance
// (ViewerSoakLimits) fails the stage; the summary line gives each counter's first, last and maximum reading.
public partial class TerrainViewerApp
{
    private async Task RunAreaSoakSmokeAsync()
    {
        static void Fail(string why)
        {
            GD.Print("ARC-DEV-1398 soak smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_SOAK_SMOKE_FAILED");
        }
        static void Require(bool value, string why) { if (!value) Fail(why); }
        if (_areaSession is not { } session || session.QueryHero() is null)
        { GD.Print($"ARC-DEV-1398 native-smoke soak NONE map={_readyMapName} (no hero)"); return; }
        // The stage waits for drawn frames; a headless run draws none.
        if (DisplayServer.GetName() == "headless") { GD.Print("ARC-DEV-1398 native-smoke soak NONE (headless: no frame is drawn)"); return; }
        var minutes = ViewerSoakSettings.StageMinutes(System.Environment.GetEnvironmentVariable, out var problem);
        if (minutes is null) { Fail(problem ?? "bad length"); return; }

        async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        async Task Draw() { await Frame(); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true;
        var saves = System.IO.Directory.CreateTempSubdirectory("arc-dev-1398-").FullName;
        _saveLibraryForSelfTest = new(saves);
        try
        {
            _worldFocused = true;
            if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await Frame(); }
            for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await Frame(); AdoptWorldMapData(); }
            Require(_mapWindowCentre is not null, $"map {_readyMapName} is not shown as a window (the window moves need the main map)");

            bool Shown(Key key) => key switch
            {
                Key.M => _spellPane?.Shown == true, Key.I => WindowOpen(InterfaceMode.Inventory), Key.C => WindowOpen(InterfaceMode.Character),
                Key.L => WindowOpen(InterfaceMode.Logbook), Key.T => WindowOpen(InterfaceMode.Schematic), Key.S => SleepOpen, _ => WorldMapOpen,
            };
            var windows = new (Key Key, string Name, bool Needed)[]
            {
                (Key.I, "inventory", true), (Key.C, "sheet", true), (Key.L, "logbook", true), (Key.T, "schematics", true), (Key.W, "worldmap", true),
                (Key.M, "spells", true), (Key.S, "sleep", false),
            };
            var samples = new List<ViewerSoakSample>();
            var started = System.Diagnostics.Stopwatch.StartNew();
            var cycle = 0; var sleepRefused = 0; var windowMoves = 0;
            // ARC-DEV-2734: one walk on the shown window to the nearest cell of a wanted sector deep enough beyond the centre sector to move the window,
            // with the stream stage's route helpers; the view follows the hero (it was put on the hero before the first walk).
            async Task Walk(Func<AreaSectorCoordinate, bool> wanted, string what)
            {
                var walking = (AreaGridSession)_worldActor.Session!; var chart = walking.Chart; var centre = _mapWindowCentre!.Value;
                var origin = walking.State.CommittedCell;
                var (parents, order) = SmokeReachable(walking);
                var goal = new[] { 40, 24, 8, 2 }.SelectMany(depth => order.Where(cell =>
                    {
                        var world = chart.ToWorld(cell);
                        return Beyond(centre, world) >= StreamMargin + depth && wanted(new(world.X >> 6, world.Y >> 6));
                    }).Take(1)).Select(cell => (CellCoord?)cell).FirstOrDefault();
                Require(goal is not null, $"cycle {cycle}: no cell to walk {what} from {chart.ToWorld(origin)}, window ({centre.X},{centre.Y}), {order.Count} cells reached");
                var goalWorld = chart.ToWorld(goal!.Value);
                var path = SmokePath(chart, parents, origin, goal.Value);
                var leg = 0; var logged = _mapStreamLog.Count; var frames = 0;
                SmokeSteer(path, goalWorld, ref leg);
                Require(WorldRoute(walking)?.Status == RouteFollowStatus.Following, $"cycle {cycle}: no route {what} to {goalWorld}: {_worldRouteDiagnostic}");
                // frames: the synthetic smoke clock steps once per iteration (0.1 s of walk, 0.1 s of wall time while a window loads), so the count bounds the walk
                while (frames < 8000)
                {
                    AreaSmokeFrame(); frames++; SmokeSteer(path, goalWorld, ref leg);
                    if (MapStreamInFlight) await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
                    else if (frames % 4 == 0) await Frame();
                    Require(_readyMapName is not null && _mapStreamFailedAt is null, $"cycle {cycle}: the window did not load: {_mapStreamStatus}");
                    var now = (AreaGridSession)_worldActor.Session!;
                    if (!MapStreamInFlight && now.State.Phase == MovementPhase.Settled && now.Chart.ToWorld(now.State.CommittedCell) == goalWorld && !WindowDue(goalWorld)) break;
                }
                var end = (AreaGridSession)_worldActor.Session!;
                Require(!MapStreamInFlight && end.Chart.ToWorld(end.State.CommittedCell) == goalWorld,
                    $"cycle {cycle}: the walk {what} stopped at {end.Chart.ToWorld(end.State.CommittedCell)} short of {goalWorld}: {_worldRouteDiagnostic}; {_mapStreamStatus}");
                Require(_mapStreamLog.Count > logged && _mapWindowCentre != centre, $"cycle {cycle}: the window did not move on the walk {what} to {goalWorld}: {_mapStreamStatus}");
                await Draw();
                Require(_canvas!.AreaVisibleCount > 0, $"cycle {cycle}: nothing is drawn after the walk {what}");
            }
            // A window move the cell calls for that has not begun yet: a slow load can bring the hero to the goal before the move after it starts.
            bool WindowDue(AreaStepCell cell) => _mapWindowCentre is { } centre && new AreaSectorCoordinate(cell.X >> 6, cell.Y >> 6) is var sector
                && sector != centre && sector != _mapStreamFailedAt && Beyond(centre, cell) >= StreamMargin;
            // ARC-DEV-2734: out until the main map's window moves, then back until it stands around the sector it began on.
            async Task WindowMoves()
            {
                var testTime = _worldTestTime;
                Require(_mapWindowCentre is not null, $"cycle {cycle}: map {_readyMapName} is not shown as a window");
                var home = _mapWindowCentre!.Value;
                SelectSimulatedPadForSelfTest(); _mapStreamSmokeActive = true;
                try
                {
                    var start = (AreaGridSession)_worldActor.Session!;
                    AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, start.Snapshot, start.Chart), start.State.CommittedCell);
                    _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
                    _mapStreamLog.Clear(); var givenUp = _mapStreamGivenUp; var session = _areaSession;
                    await Walk(sector => sector != home, "out");
                    // A walk back along a diagonal may move the window to a corner sector first.
                    for (var walks = 0; _mapWindowCentre != home; walks++)
                    {
                        Require(walks < 3, $"cycle {cycle}: the window did not come back to ({home.X},{home.Y}): {_mapStreamStatus}");
                        await Walk(sector => sector == home, "back");
                    }
                    Require(_mapStreamGivenUp == givenUp, $"cycle {cycle}: a window move was given up: {_mapStreamStatus}");
                    Require(ReferenceEquals(_areaSession, session), $"cycle {cycle}: a window move did not carry the session");
                    windowMoves += _mapStreamLog.Count;
                }
                finally
                {
                    // The log holds each move's session: kept, it would itself grow the heap the soak reads (the swap records are the stage's own too).
                    _mapStreamLog.Clear(); _streamSwaps.Clear(); _mapStreamSmokeActive = false;
                    ReleaseSimulatedPadForSelfTest(); RestoreWorldTestTime(testTime);
                }
            }
            async Task<bool> Leg(Func<Arcanum.Data.Maps.MapTransitionSite, bool> wanted)
            {
                if (await UseMapExitAsync(wanted) is null) return false;
                await Draw();
                return true;
            }
            while (cycle == 0 || started.Elapsed.TotalSeconds < minutes.Value * 60)
            {
                // A full collection first, so the live-heap reading is of this moment, not of the last time the runtime chose to collect.
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                var sample = ReadResourceSample((int)started.Elapsed.TotalSeconds);
                samples.Add(sample);
                GD.Print($"ARC-DEV-1398 soak cycle={cycle} " + sample.Text()[(ViewerResourceLine.Prefix.Length + 1)..]);

                foreach (var (key, name, needed) in windows)
                {
                    InventoryKey(key); await Draw();
                    if (!Shown(key))
                    {
                        Require(!needed, $"cycle {cycle}: the {name} window did not open (stack {StackText()})");
                        sleepRefused++; continue;
                    }
                    InventoryKey(key); await Draw();
                    Require(!Shown(key), $"cycle {cycle}: the key did not close the {name} window again (stack {StackText()})");
                }

                // A quick save and its load through the load screen, on the map the cycle stands on.
                QuickKey(Key.F7);
                Require(_quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true, $"cycle {cycle}: F7 did not save: {_quickSaveStatus}");
                QuickKey(Key.F8); // an automated run loads at once (the deferred load screen's frames are the quick-save smoke's synthetic ones, which do not mix with the real frames here)
                Require(_quickSaveStatus?.StartsWith("F8 quick loaded", StringComparison.Ordinal) == true, $"cycle {cycle}: F8 did not load: {_quickSaveStatus}");
                await Draw();

                // Across the main map's window moves, out and back.
                await WindowMoves();

                // Out through an exit to another map and back: two whole map loads.
                var homeRuntime = CurrentAreaMap;
                Require(await Leg(site => site.DestinationRuntime != homeRuntime), $"cycle {cycle}: map {_readyMapName} has no usable exit to another map in this window (pass --sector with one that has)");
                Require(await Leg(site => site.DestinationRuntime == homeRuntime), $"cycle {cycle}: no exit back");
                cycle++;
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            samples.Add(ReadResourceSample((int)started.Elapsed.TotalSeconds));
            GD.Print(ViewerSoakReport.Summary(samples));
            var exceeded = ViewerSoakLimits.Exceeded(samples);
            Require(exceeded.Count == 0, "counters past their allowance after the warm-up: " + string.Join("; ", exceeded));
            GD.Print("ARC-DEV-1398 native-smoke soak PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Minutes = minutes, Cycles = cycle, WindowMoves = windowMoves, SleepRefused = sleepRefused }));
        }
        finally
        {
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            _saveLibraryForSelfTest = null; _quickKeys.Reset();
            try { System.IO.Directory.Delete(saves, true); } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }
}
