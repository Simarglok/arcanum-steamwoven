using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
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
// (ViewerSoakLimits; video memory by its floors, two screen buffers aside) fails the stage; the summary line gives each counter's first, last and maximum reading.
// ARC-DEV-3845 (stage "soak-moves", the same needs): the window moves alone, with the map's AI host on. A cycle is one walk out and back from the same
// start cell, no map is unloaded between the readings (the cycle's window moves must carry the session and rebind the one host built for the map, and
// the host's goal runs must step), the game clock runs with the walk, and the counters are judged on their floors, the least reading of a minute
// (ViewerSoakLimits.ExceededFloors, MoveAllowances): the AI's sound voices and overlays make single readings jump.
public partial class ViewerToolsApp
{
    private async Task RunAreaSoakSmokeAsync(bool movesOnly = false)
    {
        var task = movesOnly ? "ARC-DEV-3845" : "ARC-DEV-1398";
        var stage = movesOnly ? "soak-moves" : "soak";
        void Fail(string why)
        {
            GD.Print($"{task} {stage} smoke FAIL: " + why);
            throw new InvalidOperationException(movesOnly ? "AREA_SOAK_MOVES_SMOKE_FAILED" : "AREA_SOAK_SMOKE_FAILED");
        }
        void Require(bool value, string why) { if (!value) Fail(why); }
        if (_areaSession is not { } session || session.QueryHero() is null)
        { GD.Print($"{task} native-smoke {stage} NONE map={_readyMapName} (no hero)"); return; }
        // The stage waits for drawn frames; a headless run draws none.
        if (DisplayServer.GetName() == "headless") { GD.Print($"{task} native-smoke {stage} NONE (headless: no frame is drawn)"); return; }
        var minutes = ViewerSoakSettings.StageMinutes(System.Environment.GetEnvironmentVariable, out var problem);
        if (minutes is null) { Fail(problem ?? "bad length"); return; }

        async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        async Task Draw() { await Frame(); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true;
        var saves = ViewerAutomatedStorage.TempFolder("arc-dev-1398-");
        _saveLibraryForSelfTest = new(saves);
        var aiBefore = _aiForSmoke;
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
            // ARC-DEV-3845: the moves leg's state: its start cell and the one AI host it keeps.
            AreaAiHost? aiHost = null; AreaStepCell? startCell = null; long aiSteps = 0; var walkStalls = 0;
            // ARC-DEV-2734: one walk on the shown window to the nearest cell of a wanted sector deep enough beyond the centre sector to move the window,
            // with the stream stage's route helpers; the view is put on the hero after every frame of the walk.
            async Task Walk(Func<AreaSectorCoordinate, bool> wanted, string what)
            {
                var centre = _mapWindowCentre!.Value; var logged = _mapStreamLog.Count; var frames = 0;
                var refused = new HashSet<AreaStepCell>();
                while (true)
                {
                    var walking = (AreaGridSession)_worldActor.Session!; var chart = walking.Chart; var from = _mapWindowCentre!.Value;
                    var origin = walking.State.CommittedCell;
                    var (parents, order) = SmokeReachable(walking);
                    var goal = new[] { 40, 24, 8, 2 }.SelectMany(depth => order.Where(cell =>
                        {
                            var world = chart.ToWorld(cell);
                            return !refused.Contains(world) && Beyond(from, world) >= StreamMargin + depth && wanted(new(world.X >> 6, world.Y >> 6));
                        }).Take(1)).Select(cell => (CellCoord?)cell).FirstOrDefault();
                    Require(goal is not null, $"cycle {cycle}: no cell to walk {what} from {chart.ToWorld(origin)}, window ({from.X},{from.Y}), {order.Count} cells reached");
                    var goalWorld = chart.ToWorld(goal!.Value);
                    var path = SmokePath(chart, parents, origin, goal.Value);
                    var leg = 0; var stood = 0; var at = chart.ToWorld(origin); var stalled = false;
                    SmokeSteer(path, goalWorld, ref leg);
                    Require(WorldRoute(walking)?.Status == RouteFollowStatus.Following, $"cycle {cycle}: no route {what} to {goalWorld}: {_worldRouteDiagnostic}");
                    // frames: the synthetic smoke clock steps once per iteration (0.1 s of walk, 0.1 s of wall time while a window loads), so the count bounds the walk
                    while (frames < 8000)
                    {
                        AreaSmokeFrame(); frames++; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); SmokeSteer(path, goalWorld, ref leg);
                        // ARC-DEV-3845: a smoke does not tick the area clock by itself; the AI host's goal runs step only in a ticked frame.
                        if (movesOnly) TickAreaClock(_talkSmokeHostMs += 100);
                        if (MapStreamInFlight) await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
                        else if (frames % 4 == 0) await Frame();
                        Require(_readyMapName is not null && _mapStreamFailedAt is null, $"cycle {cycle}: the window did not load: {_mapStreamStatus}");
                        var now = (AreaGridSession)_worldActor.Session!; var here = now.Chart.ToWorld(now.State.CommittedCell);
                        if (!MapStreamInFlight && now.State.Phase == MovementPhase.Settled && here == goalWorld && !WindowDue(goalWorld)) break;
                        // ARC-DEV-3845: with the AI on, an NPC may stand on the goal; a hero that has not left its cell for 20 s of walk takes another goal.
                        stood = here != at || MapStreamInFlight ? 0 : stood + 1; at = here;
                        if (movesOnly && stood >= 200) { stalled = true; break; }
                    }
                    var end = (AreaGridSession)_worldActor.Session!; var reached = end.Chart.ToWorld(end.State.CommittedCell);
                    if (stalled)
                    {
                        walkStalls++;
                        GD.Print($"ARC-DEV-3845 soak-moves cycle={cycle} walk {what} stalled at {reached} short of {goalWorld}: {_worldRouteDiagnostic}");
                        // The window already stands as the walk wanted it: nothing is left to walk for.
                        if (_mapWindowCentre != centre && wanted(_mapWindowCentre!.Value)) break;
                        refused.Add(goalWorld);
                        Require(refused.Count < 4, $"cycle {cycle}: the walk {what} stalled on {refused.Count} goals, last at {reached} short of {goalWorld}: {_worldRouteDiagnostic}; {_mapStreamStatus}");
                        continue;
                    }
                    Require(!MapStreamInFlight && reached == goalWorld,
                        $"cycle {cycle}: the walk {what} stopped at {reached} short of {goalWorld}: {_worldRouteDiagnostic}; {_mapStreamStatus}");
                    break;
                }
                Require(_mapStreamLog.Count > logged && _mapWindowCentre != centre, $"cycle {cycle}: the window did not move on the walk {what}: {_mapStreamStatus}");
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
                    // ARC-DEV-3845: the moves leg starts every cycle on the same cell, so its readings look at one view.
                    var from = startCell is { } fixedCell ? start.Chart.ToChart(fixedCell) : start.State.CommittedCell;
                    Require(start.Chart.Contains(from), $"cycle {cycle}: the start cell {startCell} is outside the window");
                    AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, start.Snapshot, start.Chart), from);
                    if (movesOnly) HoldAiOn();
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
            // ARC-DEV-3845: the moves leg turns the map's AI host on at its first placement and keeps it. Each cycle first calms the NPCs, so no fight holds the
            // window (the main map's residency keeps those near the walk awake).
            void HoldAiOn()
            {
                if (aiHost is null)
                {
                    _aiForSmoke = true; _aiHostBuilds = _aiHostRebinds = 0;
                    AreaSmokeFrame();
                    aiHost = AreaAiHostNow();
                    Require(aiHost is not null && _aiHostBuilds == 1, $"the AI host was not built (builds={_aiHostBuilds})");
                }
                CalmNpcsForSmoke(session, session.QueryMapInventory(new(CurrentAreaMap))?.Holders.Where(h => h.Kind == SessionHolderKind.Npc).Select(h => h.Entity) ?? []);
            }
            async Task MovesCycle()
            {
                if (startCell is null)
                {
                    var shown = (AreaGridSession)_worldActor.Session!;
                    startCell = shown.Chart.ToWorld(shown.State.CommittedCell);
                }
                var moves = windowMoves; var rebinds = aiHost is null ? 0 : _aiHostRebinds; var steps = _aiStepsSeen;
                await WindowMoves();
                moves = windowMoves - moves; rebinds = _aiHostRebinds - rebinds; steps = _aiStepsSeen - steps; aiSteps += steps;
                GD.Print($"ARC-DEV-3845 soak-moves cycle={cycle} moves={moves} rebinds={rebinds} aiSteps={steps} npcs={aiHost!.Scene.Npcs.Count} movers={aiHost.Movers.All.Count}");
                Require(ReferenceEquals(_aiHost, aiHost) && _aiHostBuilds == 1, $"cycle {cycle}: the AI host was not kept across the window moves (builds={_aiHostBuilds})");
                Require(rebinds == moves, $"cycle {cycle}: the AI host was rebound {rebinds} times for {moves} window moves");
                Require(steps > 0, $"cycle {cycle}: the AI host took no goal step across the window moves");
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
                GD.Print($"{task} {stage} cycle={cycle} " + sample.Text()[(ViewerResourceLine.Prefix.Length + 1)..]);
                if (movesOnly) { await MovesCycle(); cycle++; continue; }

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
            if (movesOnly) GD.Print(ViewerSoakReport.FloorSummary(samples, ViewerSoakLimits.MoveAllowances));
            var pixels = DisplayServer.WindowGetSize(); var screenBuffer = ViewerSoakLimits.ScreenBufferBytes(pixels.X, pixels.Y);
            if (!movesOnly)
            {
                var steady = samples.Where(sample => sample.ElapsedSeconds >= ViewerSoakReport.WarmupSeconds).ToList();
                GD.Print($"ARC-DEV-6403 soak video: window={pixels.X}x{pixels.Y} screenBuffer={screenBuffer} withScreenBuffers={steady.Zip(ViewerSoakLimits.WithoutScreenBuffers(steady, screenBuffer)).Count(pair => pair.First != pair.Second)} of {steady.Count}");
            }
            var exceeded = movesOnly ? ViewerSoakLimits.ExceededFloors(samples, ViewerSoakLimits.MoveAllowances) : ViewerSoakLimits.Exceeded(samples, screenBufferBytes: screenBuffer);
            Require(exceeded.Count == 0, "counters past their allowance after the warm-up: " + string.Join("; ", exceeded));
            if (movesOnly) GD.Print("ARC-DEV-3845 native-smoke soak-moves PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Minutes = minutes, Cycles = cycle, WindowMoves = windowMoves, AiRebinds = _aiHostRebinds, AiSteps = aiSteps, WalkStalls = walkStalls }));
            else GD.Print("ARC-DEV-1398 native-smoke soak PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Minutes = minutes, Cycles = cycle, WindowMoves = windowMoves, SleepRefused = sleepRefused }));
        }
        finally
        {
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            if (movesOnly) { _aiForSmoke = aiBefore; RetireAiHost(); _aiHostStamp = null; }
            _saveLibraryForSelfTest = null; _quickKeys.Reset();
            try { System.IO.Directory.Delete(saves, true); } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }
}
