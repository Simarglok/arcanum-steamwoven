using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-024: the main world map in map mode, streamed by window. A map too large to load whole opens as a window of
// 3×3 core sectors and their context ring (ARC-DATA-032) around a sector (AreaMapLoadOperation). Whenever the actor
// stands in a core sector other than the window's centre, the window around that sector is loaded in the background while
// the shown one stays drawn and playable; once it is loaded (and no dialog, inventory, sheet, logbook or palette is open)
// it replaces the shown one in one publication, which carries the game session (as a transfer does, MapTransferHandoff
// of kind Stream) and stands the actor where it walked meanwhile, with its route goal kept when the new window holds it.
// The original keeps no fixed window: its sector cache holds the 16 most recently used sectors and a teleport pre-caches
// the 3×3 around its target (docs/research/main-map-streaming.md, SS1-SS4); the 3×3 core is that pre-cache, kept around
// the actor as it walks. The window moves once the actor stands StreamMargin cells beyond the centre sector, so a walk
// along a sector border (or a path that bends back over it) does not reload it at every step; the actor then still has
// at least 48 loaded cells ahead. A window that cannot load leaves the shown one in place and is tried again once the
// actor has stood in the centre sector again; another sector is tried at once. No window moves while the scene holds an
// intent a new scene would drop, in combat mode or under a panel (StreamHeld); a move whose window no longer holds the
// actor when it can publish is given up.
// ARC-WORLD-042: a route goal the new window does not hold (the walk bent away from it and the window followed) is not
// dropped: the walk heads for the end of a partial corridor toward it over the new window (RouteCorridor), the cell nearest
// it, and the far goal is kept, so each later move hands it on until a window holds it. A new goal (a click) replaces it.
public partial class TerrainViewerApp
{
    // ARC-DEV-4446: the shown window's centre, failed sector, far goal and move count are AreaMapWindow (Arcanum.World), the quest kit's walk too.
    private readonly AreaMapWindow _mapWindow = new();
    private protected AreaSectorCoordinate? _mapWindowCentre => _mapWindow.Centre;
    private protected AreaSectorCoordinate? _mapStreamFailedAt => _mapWindow.FailedAt;
    private protected string? _mapStreamStatus;
    private protected int _mapWindowMoves => _mapWindow.Moves;
    private (AreaStepCell Goal, AreaStepCell Toward)? _mapFarGoal { get => _mapWindow.FarGoal; set => _mapWindow.FarGoal = value; }
    // Window moves given up (the actor walked off the new core) or loaded but not published; the walk smoke needs 0.
    private protected int _mapStreamGivenUp;
    // In a native smoke the window moves only in its own stage, so the other stages observe one fixed window.
    private protected bool _mapStreamSmokeActive;

    /// <summary>The window centre of the published map-mode load (null for a whole map).</summary>
    private void NoteMapWindow(TerrainLoadResult result)
    {
        _mapWindow.Show(result.AreaMapWindowCentre);
        if (_mapWindowCentre is null) _mapStreamStatus = null;
    }

    /// <summary>ARC-DATA-037: the arguments with the data rules of the session a load carries (a transfer, a window move, a quick
    /// load), so a map opens under the session's mode; without one the default rules (no rules kept from an earlier load).</summary>
    private static TerrainViewerArguments WithSessionDataRules(TerrainViewerArguments arguments, Arcanum.Session.GameSessionOwner? session) =>
        arguments with { DataRules = session?.Rules.Data };

    private protected bool MapStreamInFlight => _mapHandoff is { Kind: MapHandoffKind.Stream };

    /// <summary>Per frame in map mode: starts the load of the window around the actor's sector when the actor has left the
    /// shown window's centre sector by the margin. A walk to use, talk or pick up, a pending transfer, combat mode or an open
    /// dialog, inventory, sheet, logbook or palette keep the window where it is until it ends.</summary>
    private void ProcessAreaMapStream(AreaGridSession session)
    {
        if (_mapWindowCentre is null || _mapHandoff is not null || StreamHeld || _readyMapName is null || _arguments is null
            || (_nativeSmoke && !_mapStreamSmokeActive)) return;
        var cell = session.Chart.ToWorld(session.State.CommittedCell);
        if (_mapWindow.Due(cell) is { } sector) BeginMapStream(session, cell, sector);
    }

    /// <summary>What keeps the shown window: an intent the scene holds that a new scene would drop (a pending transfer, a walk
    /// to use, talk or pick up), combat mode, or a modal panel.</summary>
    private protected bool StreamHeld => _mapTransfers?.Pending is not null || _useOpenPending is not null || ShownHeroRunsHost?.UseRun is not null || _talkOpenPending is not null || ShownHeroRunsHost?.TalkRun is not null
        || ShownHeroRunsHost?.PickupRun is not null || HeroInCombatMode || WorldModal;

    private protected void BeginMapStream(AreaGridSession session, AreaStepCell cell, AreaSectorCoordinate sector)
    {
        var origin = _arguments!;
        var handoff = new MapTransferHandoff(_areaSession, CurrentAreaMap, _readyMapName!, session.State.Facing, origin, cell, _readyMapName!,
            Kind: MapHandoffKind.Stream);
        _mapHandoff = handoff;
        var next = AreaMapWindow.Load(origin, sector, cell);
        _mapStreamStatus = $"loading the window around sector ({sector.X},{sector.Y})";
        GD.Print("ARC-RENDER-024 stream begin " + System.Text.Json.JsonSerializer.Serialize(new { From = _mapWindowCentre is { } c ? new { c.X, c.Y } : null,
            To = new { sector.X, sector.Y }, Cell = cell }));
        _lastLoad = StreamMapWindowAsync(next, handoff, sector);
    }

    /// <summary>A stream that ends without publishing gives up its handoff; the session it carried ends unless the scene or a
    /// newer handoff still holds it (a reload during the stream leaves it to nobody).</summary>
    private void EndMapStream(MapTransferHandoff handoff)
    {
        if (ReferenceEquals(_mapHandoff, handoff)) _mapHandoff = null;
        if (handoff.Session is { } session && !ReferenceEquals(session, _areaSession) && !ReferenceEquals(session, _mapHandoff?.Session)
            && !ReferenceEquals(session, _mapHandoff?.Previous)) session.Dispose();
    }

    /// <summary>ARC-RENDER-5115: the plan's visibility indexes are built on a worker before the publication needs them (see <see cref="AreaPlanIndexes"/>);
    /// ARC-RENDER-5116: so are the publication's coverage checks (see <see cref="AreaPublishCoverage"/>). A failing check is kept as the verdict and thrown by the publication.
    /// ARC-RENDER-3458: and the parts the publication derives from the load alone (see <see cref="AreaPublishPrepared"/>), which come back with the result,
    /// and the hero's ground indexes (<see cref="AreaHeroGround"/>), which the first read of the hero's life asks for.</summary>
    private static Task<TerrainLoadResult> PrepareAreaPlanIndexesAsync(TerrainLoadResult result)
        => result.Area is { } area
            ? Task.Run(() =>
            {
                AreaPlanIndexes.Prepare(area.Plan); AreaPublishCoverage.Prepare(area);
                using (PerfProbe.Span("load.prepared"))
                {
                    AreaHeroGround.Prepare(area.Snapshot);
                    return result with { Prepared = AreaPublishPrepared.TryBuild(result) };
                }
            })
            : Task.FromResult(result);

    /// <summary>Loads the next window in the background and publishes it in place of the shown one; the shown scene stays
    /// until then. A newer load (a transfer, a reload) supersedes the stream; F7/F8 wait for it (another map is loading).</summary>
    private async Task StreamMapWindowAsync(TerrainViewerArguments next, MapTransferHandoff handoff, AreaSectorCoordinate sector)
    {
        if (_exiting) return;
        var started = System.Environment.TickCount64;
        var prior = Interlocked.Exchange(ref _loadCancellation, new CancellationTokenSource());
        prior?.Cancel(); prior?.Dispose();
        var token = _loadCancellation!.Token;
        _generation = _coordinator.BeginGeneration();
        var generation = _generation;
        TerrainLoadResult result;
        next = WithSessionDataRules(next, handoff.Session);
        try { result = await PrepareAreaPlanIndexesAsync(await _coordinator.LoadAsync(generation, next, token)); }
        catch (OperationCanceledException) { EndMapStream(handoff); return; }
        catch (Exception exception)
        {
            if (_exiting) return;
            // A superseded stream ends quietly; the newer load owns the scene and the status.
            if (!ReferenceEquals(_mapHandoff, handoff)) { EndMapStream(handoff); return; }
            EndMapStream(handoff);
            StreamFailed(sector, Frontier(exception), "not loaded");
            return;
        }
        var loaded = System.Environment.TickCount64 - started;
        // The shown window stays while an intent the new scene would drop is pending (a transfer applies and supersedes the
        // stream; a walk to use, talk or pick up runs to its end), in combat mode, and while a panel is open.
        while (!_exiting && ReferenceEquals(_mapHandoff, handoff) && (StreamHeld || _worldLifecycleSession is not null || _worldResetPending || _worldReloadPending))
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_exiting || !ReferenceEquals(_mapHandoff, handoff)) { EndMapStream(handoff); return; }
        // The actor stands where it walked meanwhile. When the new window does not admit that cell (a hold let the actor walk
        // off its core, or a same-map jump moved it), the move is given up, not applied: the next frame starts the window
        // around where the actor stands, and the actor is never put back on the cell the move began at.
        var area = result.Area!; var chart = area.Plan.Chart;
        AreaStepCell at = chart.ToWorld(chart.Spawn); var facing = handoff.Facing; AreaStepCell? goal = null;
        if (_worldActor.Session is AreaGridSession walking)
        {
            var now = walking.Chart.ToWorld(walking.State.CommittedCell);
            if (!AreaMapStreamPolicy.Admits(chart, result.AreaStepSnapshot!, now))
            {
                EndMapStream(handoff);
                _mapStreamStatus = $"window around ({sector.X},{sector.Y}) given up: the actor walked off it meanwhile"; _mapStreamGivenUp++;
                GD.Print("ARC-RENDER-024 stream abandoned " + System.Text.Json.JsonSerializer.Serialize(new { To = new { sector.X, sector.Y }, Actor = now }));
                RefreshAreaStatus();
                return;
            }
            at = now; facing = walking.State.Facing;
            if (ReferenceEquals(_worldRouteSession, walking) && _worldRoute is { Status: RouteFollowStatus.Following or RouteFollowStatus.Arrived } route
                && route.Target is { } target)
            {
                var heading = walking.Chart.ToWorld(target);
                // Heading for (or already on) the cell nearest a far goal: the far goal is handed on. Another arrived walk ends.
                goal = AreaMapStreamPolicy.HandOnGoal(_mapFarGoal, heading, route.Status == RouteFollowStatus.Following);
            }
        }
        var moved = handoff with { Facing = facing, OriginCell = at };
        _mapHandoff = moved;
        result = result with { Area = area with { Plan = area.Plan.WithSpawn(chart.ToChart(at)) } };
        var arrived = next with { AreaMapArrival = new(at.X, at.Y) };
        var from = _mapWindowCentre;
        // The companions' cells go to the session first, so the new window binds them where they stand.
        Exception? refused = null;
        var published = _coordinator.TryPublish(generation, () =>
        {
            // ARC-DEV-119 (MIG9 S5c): the session goes on across the window move, so the map's AI host does too (it is bound to the new window below).
            _aiKeepAcrossWindowMove = true;
            var swap = System.Diagnostics.Stopwatch.StartNew();
            // ARC-RENDER-3129: the view stays where it is relative to the hero (the original's view does not move when sectors load).
            // A view in Fit mode (the whole-window fit) is framed again as before.
            // ARC-RENDER-5593: the hero is the same object after the window move: its pixel offset stays, and is drawn from the first frame.
            var heroRest = _worldActor.OffCentreStand;
            _streamKeptView = _worldFitView ? null : _camera?.KeepView(WorldAnchor);
            var voicesBefore = _schemeVoices.ToArray(); var actorsBefore = (_cache.ActorCreatedCount, _cache.ActorReusedCount);
            _streamSwapActive = true;
            try { RecordAreaCompanions("window move"); ClearPublishedScene(windowMove: true); _arguments = arrived; PublishReadyResult(arrived, result); if (heroRest.Offset != (0, 0)) { _worldActor.OffCentreStand = heroRest; PublishWorldSelection(); } NoteStreamSwap(voicesBefore, actorsBefore, swap.ElapsedMilliseconds); _cursorReapply = _cursorShown is not null; GD.Print($"ARC-UI-056 window swap on the main thread {swap.ElapsedMilliseconds} ms shown={_cursorShown is not null} shape={Godot.Input.GetCurrentCursorShape()}"); }
            catch (Exception exception) { refused = exception; }
            finally { _aiKeepAcrossWindowMove = false; _streamKeptView = null; _streamSwapActive = false; }
        });
        if (refused is not null)
        {
            // The shown scene is gone: the failure is published as for any load (the session ends with the scene).
            EndMapStream(moved);
            GD.Print("ARC-RENDER-024 stream publication failed " + FailureDetail(refused));
            PublishFailure(TerrainViewerMode.Area, new(TerrainViewerErrorCode.RenderFailure, Stage: TerrainViewerFailureStage.Upload));
            if (_nativeSmoke) { GD.Print("ARC-RENDER-007 frontier=AREA_STREAM_PUBLICATION"); GetTree().Quit(1); }
            return;
        }
        if (!published) { EndMapStream(moved); _mapStreamGivenUp++; return; }
        _mapWindow.Published();
        // ARC-DEV-119: the AI host takes the new window's scene now, so nothing reads the old one's chart, rows or providers before the next frame.
        _ = AreaAiHostNow();
        // The walk goes on to its goal when the new window holds it, else toward it through the cell of the window nearest it.
        var resumed = false; _mapFarGoal = null;
        if (goal is { } wanted && _worldActor.Session is AreaGridSession placed && WorldRoute(placed) is { } follower
            && AreaMapGoalHandOff.Resume(new AreaRouteSource(placed.Snapshot, placed.Chart, placed.Occupancy, () => placed.Portals?.Invoke(), () => !HeroInCombatMode, AreaCritterDeadNow, placed.KnownTraps, placed.Fires), placed.Chart, placed.State.CommittedCell, wanted) is { } resume)
        {
            follower.SetTarget(resume.Target, WorldTime); resumed = true;
            if (resume.FarGoal is { } far) _mapFarGoal = (far, placed.Chart.ToWorld(resume.Target));
        }
        if (from is { } previous) _mapStreamLog.Add((previous, sector, at, resumed, _areaSession, loaded));
        _mapStreamStatus = (_mapStreamStatus?.StartsWith("window moved but", StringComparison.Ordinal) == true ? _mapStreamStatus + "; " : string.Empty)
            + $"window moved to sector ({sector.X},{sector.Y}) in {loaded} ms (move {_mapWindowMoves})";
        GD.Print("ARC-RENDER-024 stream published " + System.Text.Json.JsonSerializer.Serialize(new {
            From = from is { } f ? new { f.X, f.Y } : null, To = new { sector.X, sector.Y }, Actor = at, Goal = goal, Resumed = resumed,
            Toward = _mapFarGoal?.Toward, LoadMs = loaded,
            Moves = _mapWindowMoves, Sectors = area.Snapshot.Sectors.Count(s => s.Present), Visuals = area.Snapshot.Visuals.Count, area.CpuRgbaBytes,
            Session = _areaSession?.Version.Revision }));
        RefreshAreaStatus();
    }

    /// <summary>ARC-RENDER-3129: one window swap's record: its main-thread time, whether every scheme song voice still plays (the original's music goes on when sectors load) whether the view kept its place, and (ARC-RENDER-5451) how many actor textures it uploaded and how many it kept.</summary>
    private protected readonly List<(long SwapMs, bool SoundKept, bool ViewKept, int ActorsUploaded, int ActorsKept)> _streamSwaps = [];

    /// <summary>True only inside the swap callback: the sound and the view of the scene it replaces are kept (a scene cleared by a failure while a stream loads is torn down whole).</summary>
    private bool _streamSwapActive;

    private void NoteStreamSwap(KeyValuePair<long, ViewerAudioHandle>[] voicesBefore, (int Created, int Reused) actorsBefore, long swapMs)
    {
        if (!_nativeSmoke) return; // only the smoke reads the record

        var soundKept = voicesBefore.All(v => _schemeVoices.TryGetValue(v.Key, out var handle) && handle.Equals(v.Value));
        var viewKept = true;
        if (_streamKeptView is { } before && _camera?.KeepView(WorldAnchor) is { } after)
            viewKept = after.Follow == before.Follow && after.Held == before.Held
                && Math.Abs(after.FromActor.X - before.FromActor.X) <= 100 && Math.Abs(after.FromActor.Y - before.FromActor.Y) <= 100;
        _streamSwaps.Add((swapMs, soundKept, viewKept, _cache.ActorCreatedCount - actorsBefore.Created, _cache.ActorReusedCount - actorsBefore.Reused));
    }

    private void StreamFailed(AreaSectorCoordinate sector, string frontier, string what)
    {
        _mapWindow.Failed(sector);
        _mapStreamStatus = $"window around ({sector.X},{sector.Y}) {what} ({frontier}); the shown window stays";
        GD.Print("ARC-RENDER-024 stream failed " + frontier);
        RefreshAreaStatus();
        if (_nativeSmoke) { GD.Print("ARC-RENDER-007 frontier=AREA_STREAM_" + frontier.Replace('/', '_').ToUpperInvariant()); GetTree().Quit(1); }
    }

    private static string Frontier(Exception exception) => exception is AreaException refused ? $"{refused.Issue.Stage}/{refused.Issue.Code}"
        : exception.Message.StartsWith("AREA_", StringComparison.Ordinal) && exception.Message.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? exception.Message
        : exception.GetType().Name;

    /// <summary>ARC-RENDER-1355: a failed publication's log line: the frontier, the exception's type and message, and its first stack
    /// frames (a bare type name hid which lookup failed).</summary>
    internal static string FailureDetail(Exception exception, int frames = 6)
    {
        var top = (exception.StackTrace ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Take(frames);
        return Frontier(exception) + " | " + exception.GetType().Name + ": " + exception.Message.ReplaceLineEndings(" ") + " | at " + string.Join(" <- ", top.Select(f => f.StartsWith("at ", StringComparison.Ordinal) ? f[3..] : f));
    }
    // Every window publication of this run (smoke report): the centres, the actor's cell, the walk and the session.
    private protected readonly List<(AreaSectorCoordinate From, AreaSectorCoordinate To, AreaStepCell Actor, bool Walking, GameSessionOwner? Session, long LoadMs)> _mapStreamLog = [];

    private string MapStreamStatus() => _mapWindowCentre is { } centre
        ? $" | window centre ({centre.X},{centre.Y}), moves {_mapWindowMoves}, zoom floor {FormatZoom(_camera?.ZoomFloor(WorldViewport) ?? CameraPolicy.MinimumZoom)}{(_mapStreamStatus is { } s ? ": " + s : string.Empty)}" : string.Empty;
}
