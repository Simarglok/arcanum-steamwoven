using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaMapTransfer.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // Native observation (ARC-WORLD-031, map mode, after the resource stages): stand next to an exit object whose
    // destination map mode opens, click an opaque pixel of its sprite through the production ground-click seam, let the
    // frames apply the transfer and, for another map, await its load; the actor stands on the authored arrival and the
    // carried session records it there. Then, when the arrival map has a jump point, walk onto it by a ground click.
    // ARC-WORLD-038 (with a session): F7 next to the exit and F8 a step away come back to the saved cell on this map; after
    // a transfer to another map (and its jump smoke), F8 loads the saved map again with the actor on the saved cell. Uses a
    // temporary slot. The hero is saved off its tile's centre (ledger WO10): the change of map stands it on the centre, the load of the other map's
    // save at the saved offset.
    private async Task RunAreaMapTransferSmokeAsync()
    {
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        string? quickDirectory = null;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (_mapTransfers is not { } transfers) { GD.Print("ARC-WORLD-031 native-smoke transfer NONE " + _areaUseStatus); return; }
            var exits = transfers.Triggers.Where(key => transfers.Refusal(transfers.Site(key)!) is null).ToArray();
            // Prefer another map, then a move on this one.
            var key = exits.OrderBy(k => transfers.Site(k)!.DestinationRuntime == transfers.Map.RuntimeMap ? 1 : 0)
                .Select(k => (Key: k, Cell: UsableCell(transfers.Map, k))).FirstOrDefault(p => p.Cell is not null);
            var exit = key.Key;
            if (key.Cell is not { } near) { GD.Print($"ARC-WORLD-031 native-smoke transfer NO-EXIT map={_readyMapName} objects={transfers.Triggers.Count} opened={exits.Length}"); await RunAreaMapJumpSmokeAsync(); return; }
            var map = transfers.Map; var row = transfers.Object(exit); var site = transfers.Site(exit)!;
            var from = _readyMapName;
            AreaSmokePlace(map, near);
            // ARC-WORLD-038: F7 next to the exit, for the F8 from the destination below (the step away and F8 on the same map are headless, QuestScenarioCompanionCarryRealDataTests).
            var saved = false;
            if (_areaSession is not null)
            {
                quickDirectory = ViewerAutomatedStorage.TempFolder("arc-world-038-");
                _saveLibraryForSelfTest = new(quickDirectory);
                StandHeroOffCentreForSmoke(SavedHeroOffset);
                QuickKey(Key.F7);
                if (_quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) != true) throw new InvalidOperationException("AREA_MAP_QUICK_SAVE " + _quickSaveStatus);
                saved = true;
                for (var i = 0; i < 3; i++) AreaSmokeFrame();
            }
            var session = _areaSession;
            var command = _readyArea!.Plan.Commands.Single(c => c.Identity == exit);
            var loadScreensBefore = _transitionLoads;
            AreaSmokeClick(await AreaSmokeTriggerPointAsync(command));
            for (var wait = 0; wait < 40 && transfers.Pending is null; wait++) AreaSmokeFrame(); // ARC-DEV-174: the click starts the use goal; its last node asks for the use within a few table steps
            if (transfers.Pending is not { } pending) throw new InvalidOperationException("AREA_MAP_TRANSFER_USE_NOT_ACCEPTED " + _areaUseStatus);
            // An item on the game cursor goes back before the old map goes, with its drop sound (ARC-UI-6493).
            var heldAtExit = _areaSession is { } leaving ? HoldForPutBackSounds(leaving) : null;
            StandHeroOffCentreForSmoke(LeavingHeroOffset); // the use's end centred it: the arrival below is what must
            AreaSmokeFrame();
            if (heldAtExit is not null) RequireHeardItemSounds("an exit with an item on the game cursor", $"drop {heldAtExit}");
            GD.Print($"ARC-UI-6493 put back at an exit: {heldAtExit ?? "not driven (nothing to lift)"} sameMap={pending.SameMap}");
            if (!pending.SameMap)
            {
                if (_mapHandoff is null && SameMapName(_readyMapName, from)) throw new InvalidOperationException("AREA_MAP_TRANSFER_LOAD_NOT_STARTED " + _areaUseStatus);
                // ARC-DEV-204 (B16): the load screen as the player sees it, while the destination loads (when named).
                await CaptureLoadScreenAsync();
                await (_lastLoad ?? Task.CompletedTask);
            }
            if (!SameMapName(_readyMapName, pending.To.Name) || _worldActor.Session is not AreaGridSession arrived) throw new InvalidOperationException("AREA_MAP_TRANSFER_NOT_PUBLISHED " + _areaUseStatus);
            var at = arrived.Chart.ToWorld(arrived.State.CommittedCell);
            if (at != pending.Arrival) throw new InvalidOperationException($"AREA_MAP_TRANSFER_ARRIVAL {at} {pending.Arrival}");
            RequireViewRests("an exit to " + (pending.SameMap ? "the same map" : "another map"));
            RequireHeroOffset("a change of map", (0, 0));
            if (session is not null && (!ReferenceEquals(_areaSession, session) || _areaSession.QueryActor().Map.RuntimeMap != pending.To.Runtime
                || _areaSession.QueryActor().Cell.X != pending.Arrival.X || _areaSession.QueryActor().Cell.Y != pending.Arrival.Y))
                throw new InvalidOperationException("AREA_MAP_TRANSFER_SESSION_NOT_CARRIED");
            // ARC-DEV-204 (B16, SM13): a change to another map showed the load screen (black with the clock) and the clock is gone with the map there.
            if (!pending.SameMap && (_transitionLoads <= loadScreensBefore || _transitionScreen.Loading))
                throw new InvalidOperationException($"AREA_MAP_TRANSFER_LOAD_SCREEN loads={_transitionLoads - loadScreensBefore} loading={_transitionScreen.Loading}");
            GD.Print($"ARC-DEV-204 load screen loads={_transitionLoads - loadScreensBefore} clockFramesDrawn={_transitionClockFramesDrawn} shade={_transitionScreen.Shade}");
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            if (_canvas!.AreaVisibleCount == 0) throw new InvalidOperationException("AREA_MAP_TRANSFER_NOTHING_DRAWN");
            var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_MAP_TRANSFER_CAPTURE");
            if (!string.IsNullOrWhiteSpace(capture))
            {
                using var image = GetViewport().GetTexture().GetImage();
                if (image.SavePng(capture) != Error.Ok) throw new InvalidOperationException("AREA_MAP_TRANSFER_CAPTURE_FAILED");
            }
            GD.Print("ARC-WORLD-031 native-smoke transfer PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                From = from, To = pending.To.Name, pending.To.Catalogue, site.Script, Arrival = pending.Arrival, SameMap = pending.SameMap,
                Session = _areaSession?.Version.Revision, Carried = session is not null, Exits = exits.Length, Visible = _canvas.AreaVisibleCount }));
            ReportAreaMapCarry(from!, pending.SameMap);
            if (_areaSession is not null && !pending.SameMap) await RunAreaTransitionFadeSmokeAsync(pending);
            await RunAreaMapJumpSmokeAsync();
            // ARC-DEV-116 (MIG11 S5, B09): only when named, the companion carried here is released and goes home on the fold's forced pass.
            if (MapSmokeStages()?.Contains("follower-home") == true) await SendAreaMapFormerFollowerHomeAsync();
            // ARC-WORLD-038: on the destination (after its jump smoke), F8 loads the save's map again and stands the actor on
            // the saved cell.
            if (saved && !pending.SameMap && _areaSession is { } carried)
            {
                for (var i = 0; i < 3; i++) AreaSmokeFrame();
                var quickLoadScreens = _transitionLoads;
                var retired = SceneBefore("quick-load-other-map", session: true); // the leak guard checks below that the viewer lets go of it
                QuickKey(Key.F8);
                if (_mapHandoff is null) throw new InvalidOperationException("AREA_MAP_QUICK_LOAD_NOT_STARTED " + _quickSaveStatus);
                // ARC-UI-1362: a load that opens another map shows the load screen (black with the clock) from the key until the map is there.
                if (_transitionLoads != quickLoadScreens + 1 || !_transitionScreen.Loading || _transitionScreen.Alpha < 1)
                    throw new InvalidOperationException($"AREA_MAP_QUICK_LOAD_SCREEN_NOT_SHOWN loads={_transitionLoads - quickLoadScreens} loading={_transitionScreen.Loading} alpha={_transitionScreen.Alpha}");
                await (_lastLoad ?? Task.CompletedTask);
                RequireShownCastRows("quick-load-other-map");
                RequireViewRests("a load of another map's save");
                if (_transitionScreen.Covering || _transitionScreen.Loading)
                    throw new InvalidOperationException($"AREA_MAP_QUICK_LOAD_SCREEN_STAYED shade={_transitionScreen.Shade} loading={_transitionScreen.Loading}");
                // The saved cell in world cells: a window map (ARC-RENDER-024) loads again around the saved cell, on its own chart.
                if (!SameMapName(_readyMapName, from) || _worldActor.Session is not AreaGridSession back || back.Chart.ToWorld(back.State.CommittedCell) != map.Chart.ToWorld(near)
                    || _areaSession is null || ReferenceEquals(_areaSession, carried) || _areaSession.QueryActor().Map.RuntimeMap != map.RuntimeMap
                    || _areaSession.QueryActor().Cell.X != map.Chart.ToWorld(near).X || _areaSession.QueryActor().Cell.Y != map.Chart.ToWorld(near).Y)
                    throw new InvalidOperationException($"AREA_MAP_QUICK_LOAD_OTHER_MAP map={_readyMapName} status={_quickSaveStatus} use={_areaUseStatus}");
                RequireHeroOffset("a load of another map's save", SavedHeroOffset);
                GD.Print($"ARC-DEV-5816 native-smoke hero-offset-map PASS offset={_worldActor.Rest} from={pending.To.Name} to={from}");
                StandHeroOffCentreForSmoke((0, 0)); // the stages after this one start on the centre
                // ARC-WORLD-037: a companion the follow smoke joined comes back with the save.
                if (_smokeCompanion is { } joined && _areaCompanions?.Companions.Any(c => c.Entity == joined) != true)
                    throw new InvalidOperationException("AREA_MAP_QUICK_LOAD_COMPANION_MISSING " + _areaCompanions?.Status());
                // ARC-DEV-337 (B52): the follower's portrait shows its life after the load too (the drawn half of the retired follower-far F8 check).
                if (_smokeCompanion is { } shown && _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == shown) is { } back2)
                {
                    RefreshFollowerPortraits();
                    if (_followerPortraits?.EntitiesForSelfTest.Contains(shown) != true || _followerPortraits.BarsForSelfTest(shown) is not { Health: > 0 } || CompanionLife(back2) is not { Health: > 0 })
                        throw new InvalidOperationException("AREA_MAP_QUICK_LOAD_PORTRAIT " + _areaCompanions?.Status());
                }
                await RequireRetiredAsync(retired);
                GD.Print("ARC-WORLD-038 native-smoke quickload PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                    OtherMap = new { From = pending.To.Name, To = from, Cell = map.Chart.ToWorld(near) }, Session = _areaSession.Version.Revision,
                    Companions = _areaCompanions?.Companions.Count ?? 0 }));
                // The companion is back on its home map; last, so the AI's rolls and clocks of the checks above stay as they were (ARC-RENDER-5886).
                if (MapSmokeStages()?.Contains("follower-home") == true && _smokeCompanion is { } home)
                {
                    // The loaded world's clock is this stage's, in whole seconds; the check steps twentieths.
                    _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
                    await CheckCompanionReadersSmokeAsync(home, "home", (value, why) => { if (!value) { GD.Print("ARC-RENDER-5886 smoke FAIL: " + why); throw new InvalidOperationException("AREA_COMPANION_READERS_FAILED"); } });
                    _areaSmokeTime = _areaSmokeTime / 20 + 1;
                }
            }
            else GD.Print($"ARC-WORLD-038 native-smoke quickload {(saved ? "NONE (the exit stays on the map)" : "NONE (no session)")}");
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            _saveLibraryForSelfTest = null; _quickKeys.Reset();
            if (quickDirectory is not null) try { System.IO.Directory.Delete(quickDirectory, recursive: true); } catch (System.IO.IOException) { }
        }
    }

    // Two different places inside the tile, so that a check names the one that came back.
    private static readonly (int X, int Y) SavedHeroOffset = (17, -9), LeavingHeroOffset = (-13, 6);

    private void StandHeroOffCentreForSmoke((int X, int Y) offset)
    {
        _worldActor.OffCentreStand = (offset, null);
        PublishWorldSelection();
    }

    // The hero stands at the offset inside its tile, and its body is drawn and lit there.
    private void RequireHeroOffset(string after, (int X, int Y) offset)
    {
        var drawn = (_readyActorInput!.InstanceOffsetX, _readyActorInput.InstanceOffsetY);
        if (_worldActor.Rest == offset && drawn == (offset.X, offset.Y)) return;
        GD.Print($"ARC-DEV-5816 hero-offset smoke FAIL: after {after} the hero stands at {_worldActor.Rest} and is drawn at {drawn}, not at {offset}");
        throw new InvalidOperationException("AREA_HERO_OFFSET_SMOKE_FAILED");
    }

    // ARC-DEV-204 (B16, SM13): a script's fade-and-teleport on the shown map (the flags 0x6: the fade-out and the fade-in), made from the transfer
    // just taken but to the map shown, so it is a relocation onto the arrival cell: the fade-out starts at the request and holds the change
    // for its 2 s (20 smoke frames), the screen is black when it runs, the fade-in takes 2 s more, and nothing else of the hero moves meanwhile.
    private async Task RunAreaTransitionFadeSmokeAsync(AreaMapTransfer taken)
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-DEV-204 fade smoke: FAIL " + why); throw new InvalidOperationException("ARC-DEV-204 fade smoke: " + why); }
        await FreeVoicesAsync(8); // the smoke frames of the fade-out run in one frame of the engine, so none of their sounds ends before the teleport sound
        for (var i = 0; i < 3; i++) AreaSmokeFrame();
        var owner = _areaSession!; var grid = (AreaGridSession)_worldActor.Session!;
        var transfer = taken with { FromMap = taken.To.Runtime, Fade = new Arcanum.Scripting.Scr.ScrTeleportFade(0, InterfaceSoundIds[0], 1) };
        var soundsBefore = _transitionSoundsPlayed; var moviesBefore = _transitionMoviesSkipped;
        Require(transfer.SameMap && owner.QueryChangeOfPlace() is null && !_transitionScreen.Covering, "a clean start");
        var heldOnMap = HoldForPutBackSounds(owner);
        Require(RequestMapChange(owner, transfer, grid), "the request was taken");
        Require(_transitionScreen.FadingOut && TransitionFadePending && AreaTransferPending, "the fade-out started and holds the change");
        Require(owner.QueryChangeOfPlace() is null, "the session has no request while the fade-out runs");
        var held = 0;
        while (TransitionFadePending && held < 40) { AreaSmokeFrame(); held++; }
        Require(!TransitionFadePending && held is >= 19 and <= 21, $"the change ran when the screen was black, after {held} frames (about 20)");
        Require(owner.QueryChangeOfPlace() is null && !owner.ChangeOfPlaceInProgress, "the change ran to its end");
        Require(_gameCursorItem is null, "a move on the shown map puts the held item back");
        if (heldOnMap is not null) RequireHeardItemSounds("a move on the shown map with an item on the game cursor", $"drop {heldOnMap}");
        RequireViewRests("a jump on the shown map");
        // The sound plays on the hero at its departure point after the fade-out (SN29); the movie is NOT READY and says so once.
        Require(_audio is null || _transitionSoundsPlayed == soundsBefore + 1, "the teleport sound played on the hero: " + _cueNotice);
        Require(_transitionMoviesSkipped == moviesBefore + 1, "the movie step was met once and not shown");
        Require(_transitionScreen.Shade == AreaTransitionShade.FadingIn, "the fade-in runs after the change: " + _transitionScreen.Shade);
        var fadeIn = 0;
        while (_transitionScreen.Covering && fadeIn < 40) { AreaSmokeFrame(); fadeIn++; }
        Require(!_transitionScreen.Covering && fadeIn is >= 19 and <= 21, $"the fade-in took {fadeIn} frames (about 20)");
        GD.Print($"ARC-DEV-204 native-smoke fade PASS held={held} fadeIn={fadeIn} sounds={_transitionSoundsPlayed} movies={_transitionMoviesSkipped}");
    }

    // ARC-DEV-204 (B16): one drawn frame of the load screen (black with the clock in the top-right corner) to ARC_AREA_LOAD_SCREEN_CAPTURE, when set
    // and the load is still going; the clock's frame number is printed with it.
    private async Task CaptureLoadScreenAsync()
    {
        var path = System.Environment.GetEnvironmentVariable("ARC_AREA_LOAD_SCREEN_CAPTURE");
        if (string.IsNullOrWhiteSpace(path) || !_transitionScreen.Loading) return;
        for (var frame = 0; frame < 2; frame++)
        {
            TickTransitionScreen(400);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        if (!_transitionScreen.Loading) { GD.Print("ARC-DEV-204 load screen capture skipped: the load was over"); return; }
        using var image = GetViewport().GetTexture().GetImage();
        GD.Print($"ARC-DEV-204 load screen capture {(image.SavePng(path) == Error.Ok ? "saved" : "FAILED")} clockFrame={_transitionPanel?.ClockFrame} alpha={_transitionPanel?.VeilAlpha}");
    }

    // Map folder names compare without case: a destination spells its folder as the catalogue does, the command line as
    // the user typed it (ARC-RENDER-024: the main map, Arcanum1-024-fixed, comes back as arcanum1-024-fixed).
    private static bool SameMapName(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // On the map shown, a jump point reachable from the actor: a ground click on its tile walks there, and entering it moves
    // the actor to the jump point's arrival.
    private async Task RunAreaMapJumpSmokeAsync()
    {
        if (_mapTransfers is not { } transfers || _worldActor.Session is not AreaGridSession session) return;
        var map = transfers.Map;
        var routes = new AreaRouteSource(map.Steps, map.Chart);
        var start = session.State.CommittedCell;
        var seen = new Dictionary<CellCoord, CellCoord> { [start] = start }; var queue = new Queue<CellCoord>([start]);
        CellCoord? goal = null;
        while (queue.TryDequeue(out var cell) && seen.Count < 50000)
        {
            if (cell != start && transfers.CellSite(map.Chart.ToWorld(cell)) is { Trigger: Arcanum.Data.Maps.MapTransitionTrigger.JumpPoint } jumpSite
                && transfers.Refusal(jumpSite) is null)
            { goal = cell; break; }
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var next = RoutePlanner.Neighbor(cell, direction);
                if (seen.ContainsKey(next) || !routes.Contains(next) || routes.Assess(cell, direction) != RouteStepVerdict.Open) continue;
                seen.Add(next, cell); queue.Enqueue(next);
            }
        }
        if (goal is not { } jump) { GD.Print($"ARC-WORLD-031 native-smoke jump NONE map={_readyMapName} jump-cells={transfers.TriggerCells.Count}"); return; }
        // A fresh session on the smoke's test clock, a few open steps before the jump point on the found path (within the
        // click route's reach).
        var near = jump;
        for (var back = 0; back < 6 && seen[near] != near; back++) near = seen[near];
        AreaSmokePlace(map, near);
        session = (AreaGridSession)_worldActor.Session!;
        var site = transfers.CellSite(map.Chart.ToWorld(jump))!;
        if (WorldRoute(session) is not { } route) throw new InvalidOperationException("AREA_MAP_JUMP_NO_ROUTE");
        route.SetTarget(jump, WorldTime);
        var frames = 0;
        while (frames < 600 && _readyMapName is not null && _worldActor.Session is AreaGridSession walking
            && walking.Chart.ToWorld(walking.State.CommittedCell) != new AreaStepCell(site.Arrival.X, site.Arrival.Y)) { AreaSmokeFrame(); frames++; }
        if (_mapHandoff is not null) await (_lastLoad ?? Task.CompletedTask);
        if (_worldActor.Session is not AreaGridSession landed || landed.Chart.ToWorld(landed.State.CommittedCell) != new AreaStepCell(site.Arrival.X, site.Arrival.Y))
        {
            GD.Print($"ARC-WORLD-031 smoke detail jump goal={map.Chart.ToWorld(jump)} arrival={site.Arrival} frames={frames} at={(_worldActor.Session as AreaGridSession)?.State.CommittedCell} route={_worldRouteDiagnostic} status={_areaUseStatus}");
            throw new InvalidOperationException("AREA_MAP_JUMP_NOT_APPLIED");
        }
        GD.Print("ARC-WORLD-031 native-smoke jump PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Map = _readyMapName, From = map.Chart.ToWorld(jump), site.Arrival, site.DestinationCatalogue, Frames = frames }));
        // ARC-WORLD-037: a follower the follow smoke joined jumps with the PC.
        if (_smokeCompanion is not null)
        {
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            ReportAreaMapCarry(_readyMapName!, site.DestinationRuntime == map.RuntimeMap);
        }
    }

    // A cell reachable from the chart's start from which the use rule accepts a use of the trigger.
    private CellCoord? UsableCell(AreaMapRuntime map, AreaObjectKey trigger)
    {
        var usable = UsableFrom(trigger);
        var routes = new AreaRouteSource(map.Steps, map.Chart);
        var start = map.Chart.Spawn;
        var seen = new HashSet<CellCoord> { start }; var queue = new Queue<CellCoord>([start]);
        while (queue.TryDequeue(out var cell))
        {
            if (usable(cell)) return cell;
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var next = RoutePlanner.Neighbor(cell, direction);
                if (seen.Contains(next) || !routes.Contains(next) || routes.Assess(cell, direction) != RouteStepVerdict.Open) continue;
                seen.Add(next); queue.Enqueue(next);
            }
        }
        return null;
    }
}
