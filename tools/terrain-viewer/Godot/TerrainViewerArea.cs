using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    private int _readyAreaNotApplicable;
    private void PublishAreaReady(TerrainViewerArguments arguments, TerrainLoadResult result)
    {
        // ARC-DEV-367: where the main thread's publication goes (steps print as publish.NAME).
        using var lap = PerfProbe.Lap("publish");
        lap.Step("checks");
        var area = result.Area ?? throw new InvalidOperationException("AREA_RESULT_REQUIRED");
        // Whole-core step evidence bound to this generation is the only admitted movement source;
        // the bounded single-sector snapshot is WORLD-only.
        if (area.Generation != result.Generation || arguments.Mode != TerrainViewerMode.Area ||
            result.ActorPlan?.Profile.Id != ActorDiagnosticProfileId.HumanFixed || result.ActorPlan.Profile.Run is null || result.ActorPlan.Profile.Vault is null ||
            result.TraversalSnapshot is not null || result.AreaStepSnapshot?.EvidenceEpoch != result.Generation)
            throw new InvalidOperationException("AREA_GENERATION_MISMATCH");
        var core = area.Snapshot.Terrain.Where(record => record.Scope == AreaScope.Core).Select(record => record.Key).ToHashSet();
        var drawn = area.Plan.Commands.Where(command => command.Identity is null).Select(command => command.Visual).ToArray();
        if (drawn.Length != core.Count || !core.SetEquals(drawn))
        {
            var drawnSet = drawn.ToHashSet();
            // ARC-DEV-1454: the counts say which side differs, as the failure line is all a flaky run leaves.
            throw new InvalidOperationException($"AREA_TERRAIN_COVERAGE drawn={drawn.Length} distinct={drawnSet.Count} core={core.Count} terrain={area.Snapshot.Terrain.Count} commands={area.Plan.Commands.Count} " +
                $"drawnNotCore={drawnSet.Count(key => !core.Contains(key))} coreNotDrawn={core.Count(key => !drawnSet.Contains(key))} generation={area.Generation}");
        }
        var objectRows = area.Plan.Coverage.Where(row => row.Identity is not null).ToArray();
        if (objectRows.Length != area.Snapshot.Objects.Count || objectRows.Select(row => row.Identity).Distinct().Count() != objectRows.Length)
            throw new InvalidOperationException("AREA_OBJECT_COVERAGE");
        lap.Step("state");
        _cache.UploadActor(result.ActorTextures);
        // Counted once per publication; the status line is rebuilt every frame.
        _readyAreaNotApplicable = area.Plan.Coverage.Count(row => row.Disposition == Arcanum.World.AreaDisposition.Suppressed);
        _readyArea = area; _readyMapName = arguments.AreaMapName; _readySourceId = arguments.SourceId; _readyMode = arguments.Mode;
        _readyActorPlan = result.ActorPlan; _readyActor = result.ActorPlan.Current; _readyActorInput = arguments.ActorInput;
        // ARC-UI-039: the fixed human's frames, which the hero body swaps back to when the session has no hero of another body.
        _humanActorFrames = result.ActorPlan.Catalog.Values.ToArray();
        _readyElapsedMilliseconds = result.ElapsedMilliseconds;
        _hud!.SetMode(arguments.Mode); InitializeWorld(); RetireWorldLifecycle();
        // The plan's chart: the exterior chart for the Crash Site, the whole-map chart for --area-map (ARC-RENDER-017).
        _worldActor.Configure(result.AreaStepSnapshot, WorldTime, chart: area.Plan.Chart);
        NoteMapWindow(result);
        lap.Step("transitions");
        StartAreaTransitions(arguments, result);
        lap.Step("conversations");
        BindAreaConversations(arguments, area);
        lap.Step("companions");
        BindAreaCompanions();
        lap.Step("binders");
        BindAreaHover(arguments);
        BindAreaLogbook(arguments);
        BindAreaSkillTexts(arguments);
        BindAreaSpellData(arguments);
        BindAreaLevelTexts(arguments);
        BindCombatTexts(arguments);
        BindAreaSchematics(arguments);
        BindAreaBarter(arguments);
        BindAreaReading(arguments);
        BindAreaSleep(arguments);
        BindAreaFate(arguments);
        BindAreaWorldMap(arguments);
        lap.Step("ambient");
        StartAreaAmbient(area);
        _worldGridInput = new(); PaletteScenePublished();
        // ARC-RENDER-032: a map loaded as a window (the main world map) has a zoom floor; ARC-RENDER-034: with its terrain overview
        // the view may reach past the window, down to the ordinary 1/8.
        BindAreaOverview(result);
        _camera!.SetAreaPlan(area.Plan, WorldViewport, window: _mapWindowCentre is not null, _mapOverview);
        _canvas!.AreaFailure = error =>
        {
            // ARC-RENDER-3424: a failed upload is rare and leaves only its log, so the line names the disposed object and the methods the error came through.
            GD.Print("ARC-RENDER-007 failure stage=VisibleUpload category=" + error.GetType().Name
                + (error is ObjectDisposedException disposed ? " object=" + disposed.ObjectName : string.Empty) + " " + ObservationFaultTrace(error));
            PublishFailure(TerrainViewerMode.Area, new(TerrainViewerErrorCode.RenderFailure, Stage: TerrainViewerFailureStage.Upload));
            if (_nativeSmoke) GetTree().Quit(1);
        };
        // Frame the actor before the first publication: SetAreaPlan Fits the whole
        // envelope at minimum zoom, and publishing there would submit ~32k items.
        FrameAreaCamera();
        // As in WORLD: quarantine first, then enter Follow on the actor, so the
        // safety reset cannot clear the fresh camera's actor tracking.
        // ARC-UI-039: the session hero's body before the first publication, so the fixed human never shows for a frame.
        lap.Step("hero-body");
        _perfFirstSelection = true;
        SyncHeroBody();
        lap.Step("selection");
        QuarantineWorld(); PublishWorldSelection();
        _worldFitView = false; FrameAreaCamera();
        RefreshAreaStatus();
        GD.Print("ARC-RENDER-007 source-ready " + System.Text.Json.JsonSerializer.Serialize(new {
            area.Generation, area.Snapshot.Reconciliation, DrawnTerrain = drawn.Length, DrawnBodies = area.Plan.DrawableBodies,
            NotApplicable = _readyAreaNotApplicable,
            CpuFrames = area.Frames.Count, area.CpuRgbaBytes, area.InitialUsage, area.FinalUsage, area.ElapsedMilliseconds,
            area.AllocatedBytes, area.ManagedBytes, area.ProcessBytes, Parity = "NOT_VERIFIED" }));
        lap.Step("menu");
        MaybeOpenMainMenu(arguments);
    }
    /// <summary>ARC-RENDER-3129: the view of the window the stream replaces, kept until the new window is framed (the original's view does not move when sectors load).</summary>
    private TerrainCameraController.KeptView? _streamKeptView;

    /// <summary>Frames the actor, or, in a window move, puts the kept view back (same follow state, zoom and offset from the hero) so a free view is not recentred.</summary>
    private void FrameAreaCamera()
    {
        if (_streamKeptView is { } kept) _camera!.RestoreView(kept, WorldAnchor, WorldViewport);
        else _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
    }

    private protected void RefreshAreaStatus()
    {
        if (_readyArea is not { } area || _camera is null || _canvas is null) return;
        var r = area.Snapshot.Reconciliation;
        var b = area.Plan.WorldBounds;
        var limited = b.Width * _camera.State.Zoom > WorldViewport.X - 64 || b.Height * _camera.State.Zoom > WorldViewport.Y - 64;
        var drawnNow = _canvas.AreaStatusCounts; // ARC-RENDER-3417: the last submission's; the status line rebuilds nothing
        ShowStatus($"{(_readyMapName is { } map ? $"Map '{map}' ({area.Snapshot.CatalogueMap}/{area.Snapshot.RuntimeMap})" : "Crash Site area")} | SOURCE READY generation {area.Generation} | core sectors {r.CoreSectors} | terrain {r.CoreTerrain} | static {r.Statics} | core mobile {r.CoreMobiles} | bodies {area.Plan.DrawableBodies} | N/A {_readyAreaNotApplicable} | visible commands {drawnNow.Visible} / culled {drawnNow.Culled} | terrain {(_canvas.AreaTerrainChunked ? $"chunks {drawnNow.Chunks}{(drawnNow.ChunkLevel > 0 ? $" at 1/{1 << drawnNow.ChunkLevel}" : string.Empty)}, resident {drawnNow.ResidentChunks}/{drawnNow.ResidentBytes} bytes" : "per command")} | CPU frames {area.Frames.Count}/{area.CpuRgbaBytes} bytes | GPU {_cache.AreaCount}/{_cache.AreaRgbaBytes} estimated RGBA bytes | load {area.ElapsedMilliseconds}ms | zoom {FormatZoom(_camera.State.Zoom)} | context {r.ContextPresent} present/{r.ContextMissing} absent, {(_mapOverview is not null ? "drawn as the terrain overview" : "not drawn")} | {(_readyMapName is not null ? AreaMapMovementStatus() : InCave ? $"movement: cave sector at new-game T0, walls block tile edges | {AreaWallStatus()}; roofs/portals/active composites absent | cave lit by its own scheme and stationary lights" : "movement: whole core (9 sectors) at new-game T0, core edge refused | roofs/walls/portals/active composites absent, not general support")}{(_readyMapName is null ? " | cave transfer by use, no gameplay" : "")} | {(_worldFitView && limited ? _camera.WindowFloored ? "Fit limited by the window zoom floor" : "Fit limited by minimum zoom" : "area envelope")}{AreaTransitionStatus()}{MapStreamStatus()}{HeroStatusText()}{CombatModeStatus()}{TurnBasedStatus()}{HeroKnockdownStatus()}{AttackStatus()}{HeldThrowStatus()}{AiStatus()}{SpellStatus()}{HotkeyStatus()}{PortalStatus()}{QuickSaveStatus()}{AreaAmbientStatus()}{ConversationStatus()}{CompanionStatus()}{AreaInventoryStatus()}{AreaSheetStatus()}{AreaLogbookStatus()}{AreaSchematicsStatus()}{AreaBarterStatus()}{ItemServiceStatusText()}{AreaReadingStatus()}{AreaSleepStatus()}{AreaWorldMapStatus()}{AreaSaveListStatus()}{AreaMainMenuStatus()}{GameBarStatus()}{AudioStatus()}{SchemeStatus()}{AreaHoverStatus()}{WorldStatus()}");
    }
    private string AreaMapMovementStatus() => "movement: whole map at new-game T0 from the map-list arrival, walls/doors/windows by whole-map step rules | "
        + AreaWallStatus().Replace("cave walls", "walls") + "; active composites absent" + AreaRoofStatus() + " | transitions by use, jump point and tile (unconditional only); companions from the map's data";

    private protected static byte AreaAlphaAt(AreaDrawCommand command, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> frames,
        Transform2D transform, int screenX, int screenY)
    {
        var d = command.Destination; var s = command.Source;
        // ARC-RENDER-3418: the hover asks every body of the map at each moving frame; most are nowhere near the pixel.
        if (AreaNearestAxis.CertainlyOutside(transform.Origin.X, transform.X.X, d.X, d.Width, screenX)
            || AreaNearestAxis.CertainlyOutside(transform.Origin.Y, transform.Y.Y, d.Y, d.Height, screenY)) return 0;
        var x = new AreaNearestAxis(transform.Origin.X, transform.X.X, d.X, d.Width, s.X, s.Width, command.FlipX).SourceIndex(screenX);
        var y = new AreaNearestAxis(transform.Origin.Y, transform.Y.Y, d.Y, d.Height, s.Y, s.Height, command.FlipY).SourceIndex(screenY);
        if (x < 0 || y < 0) return 0;
        var frame = frames[command.Frame];
        return frame.Rgba[(y * frame.Width + x) * 4 + 3];
    }
}
