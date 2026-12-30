using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaTransition.cs; the game names none of them.
public partial class ViewerToolsApp
{
    private async Task RunAreaTransitionSmokeAsync()
    {
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            var report = new List<object>();
            report.Add(await UseNextToTriggerAsync(79));
            // ARC-RENDER-012: the cave's own ambient and stationary lights, observed after the transfer.
            if (_areaAmbient is not null) report.Add(await RunCaveLightingSmokeAsync());
            report.Add(await UseNextToTriggerAsync(1));
            report.Add(await RunAreaWalkToUseSmokeAsync());
            report.Add(await RunAreaResetDropsTransferSmokeAsync());
            // Leave the exterior published for the later resource stages.
            report.Add(await UseNextToTriggerAsync(1));
            GD.Print("ARC-WORLD-009 native-smoke transition PASS " + System.Text.Json.JsonSerializer.Serialize(report));
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    // In the cave: an accepted use, then a reset before the next frame. The reset drops the queued transfer, the
    // map stays the cave and the session is the same; the actor is back on the cave arrival cell, in the grid and in the session.
    private async Task<object> RunAreaResetDropsTransferSmokeAsync()
    {
        var (_, trigger) = _areaTransitions!.Triggers().Single();
        var map = _areaTransitions.Current;
        var session = _areaSession!; var revision = session.Version.Revision;
        AreaSmokePlace(map, UseCell(map, new(trigger.WorldX!.Value, trigger.WorldY!.Value)));
        var command = _readyArea!.Plan.Commands.Single(c => c.Identity == trigger.Key);
        AreaSmokeClick(await AreaSmokeTriggerPointAsync(command));
        for (var wait = 0; wait < 40 && _areaTransitions.Pending is null; wait++) AreaSmokeFrame(); // ARC-DEV-174: the click starts the use goal; its last node asks for the use within a few table steps
        if (_areaTransitions.Pending is null) throw new InvalidOperationException("AREA_RESET_CASE_USE_NOT_ACCEPTED " + _areaUseStatus);
        ResetWorldScene();
        for (var i = 0; i < 4 && (_worldResetPending || _worldLifecycleSession is not null); i++) AreaSmokeFrame();
        // ARC-DEV-150: the hero's moves (the place, the reset's return to the spawn) are written to the session, so its revision moves; what must hold is that the
        // session is the same one, still on the cave, with the hero's location on the spawn cell.
        var spawn = map.Chart.ToWorld(map.Chart.Spawn); var held = session.QueryActor();
        if (_areaTransitions.Pending is not null || _areaTransitions.CurrentMap != map.RuntimeMap || !ReferenceEquals(_areaSession, session)
            || held.Map.RuntimeMap != map.RuntimeMap || held.Cell.X != spawn.X || held.Cell.Y != spawn.Y
            || _worldResetPending || ((AreaGridSession)_worldActor.Session!).State.CommittedCell != map.Chart.Spawn)
            throw new InvalidOperationException("AREA_RESET_DID_NOT_DROP_TRANSFER " + _areaUseStatus);
        return new { ResetDropsTransfer = true, Map = map.RuntimeMap, Session = revision };
    }

    /// <summary>ARC-DEV-181: a smoke that waits on the hero's attack ticks the area clock for it by <paramref name="ms"/> (a frame of the smokes' 1/20 s time); the swing's hit step and the repeat are the goal's.</summary>
    private void SmokeTickHeroRuns(int ms = 50)
    {
        if (ShownHeroRunsHost is not { } runs || runs.AttackRun is null && runs.ThrowRun is null && runs.CastRun is null && runs.SkillRun is null) return;
        // One monotonic host clock for the smokes that tick it by hand (a clock that runs back resets the frame's time observation): this counter and the cast smoke's.
        _talkSmokeHostMs = Math.Max(_talkSmokeHostMs, _spellSmokeHostMs) + ms;
        if (_spellSmokeHostMs != 0) _spellSmokeHostMs = _talkSmokeHostMs;
        TickAreaClock(_talkSmokeHostMs);
    }

    private void AreaSmokeFrame()
    {
        // ARC-DEV-169/174/175: a smoke does not tick the area clock itself (a native smoke's viewer does not); the hero's talk, use and pickup runs need it to step, so the frame ticks it while one is on the table.
        // ARC-DEV-290: and the hero's states (a knock-down or stun the router now steps on a loaded session too, where it was lost before for want of a hero host).
        if (ShownHeroRunsHost is { } runs && (runs.TalkRun is not null || runs.UseRun is not null || runs.PickupRun is not null || runs.AttackRun is not null || runs.ThrowRun is not null || runs.CastRun is not null || runs.SkillRun is not null
            || runs.DownRun is not null || runs.StunRun is not null)) TickAreaClock(_talkSmokeHostMs += 100);
        _areaSmokeTime++;
        // ARC-DEV-204: a smoke's frame is a tenth of a second of the change-of-place screen too (a fade-out runs in 20 of them).
        TickTransitionScreen(100);
        WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .1, true, SimulationTime.At(_areaSmokeTime));
    }

    // A fresh session at the cell, then neutral frames until the safety gate opens.
    private void AreaSmokePlace(AreaMapRuntime map, CellCoord cell)
    {
        _areaSmokeTime = 0; _worldTestTime = SimulationTime.At(0);
        ConfigureAreaActor(map, cell, NeighborDirection.XPlus);
        for (var i = 0; i < 3; i++) AreaSmokeFrame();
        // ARC-DEV-290: a knock-down an earlier stage left (a critical miss's) plays out before the next stage starts: the router steps the hero's state runs on every session now, and a hero still
        // getting up refuses the stage's first action. A hero that stays down (unconscious, dead) is the stage's to handle.
        for (var i = 0; i < 200 && (HeroRunsHost() is { DownRun: not null } || HeroLyingDown) && _areaSession?.QueryHeroLife() is { Status: { IsDead: false, IsUnconscious: false } }; i++) AreaSmokeFrame();
        if (_worldGate.IsOpen) return;
        // The frontier line prints only a bare code, so the cause goes on a line of its own.
        GD.Print("ARC-DEV-133 smoke placement gate closed: " + AreaSmokeGateWhy());
        throw new InvalidOperationException("AREA_SMOKE_GATE_CLOSED");
    }

    // What keeps the safety gate closed (ARC-DEV-133): a failed placement names its cause.
    private string AreaSmokeGateWhy() =>
        $"focused={_worldFocused} palette={PaletteOpen} window={AnyWindowOpen} saveList={SaveListOpen} mainMenu={MainMenuOpen} death={HeroDeathCovering} "
        + $"bugReport={ReportModalOpen} uiFocus={WorldUiFocus} lifecycle={_worldLifecycleSession is not null} dragging={_dragging} "
        + $"activeDevice={_worldReducer.ActiveDevice?.ToString() ?? "-"} simulatedFocus={_worldFocusSimulationForSelfTest} frameClock={_frameClockForSelfTest}";

    // Frames the trigger, then returns an opaque pixel of its sprite outside the HUD.
    private async Task<Vector2> AreaSmokeTriggerPointAsync(AreaDrawCommand command)
    {
        PublishWorldSelection();
        _camera!.ResetWorld(new GamepadLab.Core.Vec2(command.Destination.X + command.Destination.Width / 2d,
            command.Destination.Y + command.Destination.Height / 2d), WorldViewport, 1);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return OpaqueScreenPoint(command) ?? throw new InvalidOperationException("AREA_TRIGGER_NOT_VISIBLE");
    }

    // ARC-DEV-169: a click on a dialog NPC starts the hero's talk goal on the table; the table steps while the area clock is ticked (a smoke ticks it itself, 0.1 s a frame, as the walks' smokes do), and
    // the goal's last node asks for the dialog at its first steps: a few frames, not the click itself.
    private long _talkSmokeHostMs = 80_000_000L;

    /// <summary>The trigger object that is the frontmost pickable object under the screen point, if any.</summary>
    private Arcanum.Data.Area.AreaObjectKey? AreaTriggerAt(Vector2 screen) => AreaObjectAtScreen(screen) is { } hit && IsAreaTrigger(hit) ? hit : null;

    private void AreaSmokeTalkFrame() => AreaSmokeFrame();

    private void AreaSmokeFramesUntilConversation(int frames = 40)
    {
        for (var i = 0; i < frames && !ConversationOpen; i++) AreaSmokeTalkFrame();
    }

    private void AreaSmokeClick(Vector2 point)
    {
        // ARC-DEV-2005: the frame count is in the stage's own unit (a scaled stage counts twentieths of a second, At(count) would read it as seconds and
        // stamp the click a long way ahead of the stage's frames): a stage that has a test time keeps it, the last frame's.
        _worldTestTime ??= SimulationTime.At(_areaSmokeTime);
        _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = point, GlobalPosition = point });
    }

    private async Task<object> UseNextToTriggerAsync(int expected)
    {
        var (endpoint, trigger) = _areaTransitions!.Triggers().Single();
        var map = _areaTransitions.Current;
        var near = UseCell(map, new(trigger.WorldX!.Value, trigger.WorldY!.Value));
        AreaSmokePlace(map, near);
        var command = _readyArea!.Plan.Commands.Single(c => c.Identity == trigger.Key);
        AreaSmokeClick(await AreaSmokeTriggerPointAsync(command));
        for (var wait = 0; wait < 40 && _areaTransitions.Pending is null; wait++) AreaSmokeFrame(); // ARC-DEV-174: as above
        if (_areaTransitions.Pending is null) throw new InvalidOperationException("AREA_USE_NOT_ACCEPTED " + _areaUseStatus);
        AreaSmokeFrame();
        if (_areaTransitions.CurrentMap != expected || _areaTransitions.Pending is not null) throw new InvalidOperationException("AREA_TRANSITION_NOT_APPLIED");
        var arrival = _areaTransitions.Current.Chart.ToWorld(((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        if (arrival.X != endpoint.ArrivalX || arrival.Y != endpoint.ArrivalY || _areaSession!.QueryActor().Map.RuntimeMap != expected)
            throw new InvalidOperationException("AREA_ARRIVAL_MISMATCH");
        for (var frame = 0; frame < 5; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_TRANSITION_CAPTURE");
        if (_areaWallCheck is { WallCount: > 0 }) await CheckAreaWallFadeAsync(string.IsNullOrWhiteSpace(capture) ? null : $"{capture}-map{expected}");
        if (!string.IsNullOrWhiteSpace(capture))
        {
            using var image = GetViewport().GetTexture().GetImage();
            if (image.SavePng($"{capture}-map{expected}.png") != Error.Ok) throw new InvalidOperationException("AREA_TRANSITION_CAPTURE_FAILED");
            // A wider view of the arrival surroundings, then the actor-framed view again.
            _camera!.ResetWorld(WorldAnchor, WorldViewport, .5);
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            using var wide = GetViewport().GetTexture().GetImage();
            if (wide.SavePng($"{capture}-map{expected}-wide.png") != Error.Ok) throw new InvalidOperationException("AREA_TRANSITION_CAPTURE_FAILED");
            _camera.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
        }
        return new { From = map.RuntimeMap, To = expected, UsedFrom = map.Chart.ToWorld(near), Arrival = arrival, Session = _areaSession.Version.Revision,
            Drawn = _readyArea.Plan.Commands.Count, Walls = _readyArea.Snapshot.Objects.Count(o => o.Type == 0) };
    }

    // From the exterior return cell (three cells from the entrance), one left click on the entrance sets the
    // click-to-move goal within use range; the frames drive the authoritative session there, and the same use
    // is requested on arrival and applied once settled. A ground click first cancels a pending walk-to-use.
    private async Task<object> RunAreaWalkToUseSmokeAsync()
    {
        var (_, trigger) = _areaTransitions!.Triggers().Single();
        var command = _readyArea!.Plan.Commands.Single(c => c.Identity == trigger.Key);
        var start = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
        AreaSmokePlace(_areaTransitions.Current, start);
        var point = await AreaSmokeTriggerPointAsync(command);
        AreaSmokeClick(point);
        if (ShownHeroRunsHost?.UseRun is null) throw new InvalidOperationException("AREA_WALK_NOT_STARTED " + _areaUseStatus);
        // A ground click on the actor's own cell (or the nearest cell whose centre is plain ground) replaces the
        // walk-to-use; no use follows.
        var ground = Enumerable.Range(0, 7).SelectMany(r => Enumerable.Range(-r, 2 * r + 1).Select(d => new CellCoord(start.X + d, start.Y - r)))
            .Select(cell => { var c = AreaCellPicking.Center(cell); return _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)c.X, (float)c.Y); })
            .First(p => !_hud!.Rect.HasPoint(p) && GetViewport().GetVisibleRect().HasPoint(p) && AreaTriggerAt(p) is null);
        AreaSmokeClick(ground);
        if (ShownHeroRunsHost?.UseRun is not null) throw new InvalidOperationException("AREA_WALK_NOT_CANCELLED_BY_GROUND_CLICK");
        for (var i = 0; i < 40; i++) AreaSmokeFrame();
        if (_areaTransitions.CurrentMap != 1 || _areaTransitions.Pending is not null) throw new InvalidOperationException("AREA_CANCELLED_WALK_USED");
        // The hero walked in those frames: place it and frame the trigger again before the second click.
        AreaSmokePlace(_areaTransitions.Current, start);
        AreaSmokeClick(await AreaSmokeTriggerPointAsync(command));
        if (ShownHeroRunsHost?.UseRun is null) throw new InvalidOperationException("AREA_WALK_NOT_RESTARTED " + _areaUseStatus);
        for (var i = 0; i < 400 && _areaTransitions.CurrentMap == 1; i++) AreaSmokeFrame();
        if (_areaTransitions.CurrentMap != 79 || _areaSession!.QueryActor().Map.RuntimeMap != 79)
            throw new InvalidOperationException("AREA_WALK_TO_USE_NOT_APPLIED " + _areaUseStatus);
        return new { WalkToUse = true, GroundClickCancels = true, From = start, Frames = _areaSmokeTime, Session = _areaSession.Version.Revision };
    }

    // A cell next to the trigger reachable over the map's step evidence from the chart's start.
    private static CellCoord UseCell(AreaMapRuntime map, Arcanum.Data.Traversal.AreaStepCell trigger)
    {
        var routes = new AreaRouteSource(map.Steps, map.Chart);
        var start = map.Chart.Spawn; var goal = map.Chart.ToChart(trigger);
        var seen = new HashSet<CellCoord> { start }; var queue = new Queue<CellCoord>([start]);
        while (queue.TryDequeue(out var cell))
        {
            if (Math.Max(Math.Abs(cell.X - goal.X), Math.Abs(cell.Y - goal.Y)) is > 0 and <= 1) return cell;
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var next = Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(cell, direction);
                if (seen.Contains(next) || !routes.Contains(next) || routes.Assess(cell, direction) != Arcanum.Simulation.Navigation.RouteStepVerdict.Open) continue;
                seen.Add(next); queue.Enqueue(next);
            }
        }
        throw new InvalidOperationException("AREA_TRIGGER_UNREACHABLE");
    }

    private Vector2? OpaqueScreenPoint(AreaDrawCommand command)
    {
        var transform = AreaDrawItem.RasterTransform(GetViewport()); var size = GetViewport().GetVisibleRect().Size;
        var hud = _hud!.Rect;
        for (var y = 0; y < (int)size.Y; y += 2)
        for (var x = 0; x < (int)size.X; x += 2)
            if (!hud.HasPoint(new(x + .5f, y + .5f)) && AreaAlphaAt(command, _readyArea!.Frames, transform, x, y) != 0 && AreaTriggerAt(new(x + .5f, y + .5f)) == command.Identity)
                return new Vector2(x + .5f, y + .5f);
        return null;
    }
}
