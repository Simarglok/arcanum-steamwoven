using Arcanum.Presentation;
using Godot;
using Arcanum.Data.Terrain;
using Arcanum.Presentation.Animation;
using Arcanum.World;
using System.Globalization;

namespace Arcanum.TerrainViewer;

using Input = global::Godot.Input;

public partial class TerrainViewerApp : Node
{
    // ARC-DEV-4689: null in play; the resources smoke stage runs one step between a load's permit and its worker.
    private protected static Action? s_afterLoadPermitForSmoke;
    private protected readonly TerrainLoadCoordinator _coordinator = new(afterPermitAcquired: static () => s_afterLoadPermitForSmoke?.Invoke());
    private protected TerrainTextureCache _cache = new();
    private protected TerrainCanvas? _canvas;
    private protected TerrainCameraController? _camera;
    private protected TerrainDiagnosticHud? _hud;
    private protected long _generation;
    private protected bool _dragging;
    private protected bool _nativeSmoke;
    private protected string? _nativeSmokeScreenshot;
    private protected TerrainViewerArguments? _arguments;
    private protected Task? _lastLoad;
    private CancellationTokenSource? _loadCancellation;
    private protected bool _exiting;
    private string? _readySourceId;
    private protected int _readyDecodedCount;
    private protected int _readyStaticDecodedCount;
    private int _readyStaticAdmittedCount;
    private int _readyStaticCensus;
    private int _readyStaticOutsideScope;
    private protected ActorDiagnosticDrawCommand? _readyActor;
    private protected ActorDiagnosticPlacementInput? _readyActorInput;
    private protected ActorDiagnosticScenePlan? _readyActorPlan;
    private protected DiagnosticScenePlan? _readyDiagnosticPlan;
    /// <summary>What runs now, for the parts of the client; the names below and in the other files of this class (<c>_areaSession</c>, <c>_worldActor</c> ...) read and set it.</summary>
    private protected readonly ViewerScene _scene = new() { Actor = new(), ChosenRules = Arcanum.Session.GameRules.Steamwoven };
    private protected TerrainViewerMode? _readyMode { get => _scene.Mode; set => _scene.Mode = value; }
    private protected AreaLoadResult? _readyArea { get => _scene.Area; set => _scene.Area = value; }
    /// <summary>ARC-RENDER-017: the interior shown by <c>--area-map</c>; null for the Crash Site exterior.</summary>
    private protected string? _readyMapName { get => _scene.MapName; set => _scene.MapName = value; }
    private long _readyElapsedMilliseconds;

    /// <summary>Internal-only bootstrap used by the deterministic SubViewport self-test.</summary>
    internal bool SelfTestBootstrap { get; set; }

    private static void LogScriptRefusal(Arcanum.Scripting.Scr.ScrRefusalEntry entry) => GD.Print(entry.Format());

    public override void _Ready()
    {
        // ARC-DEV-3304: read now, because a settings test of the main app turns SelfTestBootstrap on later.
        _mainScene = GetTree().CurrentScene == this;
        // ARC-DEV-3429: a SIGTERM quits from the main loop instead of hanging the process.
        TerminationSignal.QuitOnSigterm(GetTree());
        // ARC-SCRIPT-4093 (ledger IAT10): the engine's one thread is the frame thread; a dispatch from another throws.
        Arcanum.Scripting.Scr.ScrEngineThread.BindCurrent();
        // ARC-DEV-051: the bug report's 120 s log is filled from the first line on.
        BugReportLogger.Install();
        ConnectedPads.Watch();
        // ARC-SCRIPT-3555: one log line per new entry of the run-time record of script refusals (the Ctrl+B report carries the whole record).
        Arcanum.Scripting.Scr.ScrRefusalRecord.Shared.Added -= LogScriptRefusal;
        Arcanum.Scripting.Scr.ScrRefusalRecord.Shared.Added += LogScriptRefusal;
        // One log line per host error the session caught and went on from; the log watchdog names them (swallowed-host-error).
        Arcanum.Session.SessionHostErrors.Report = static error => GD.Print(error.LogLine);
        // ARC-DEV-047: the packaged commit (or a source run) and the user:// folder this build reads and writes.
        GD.Print($"ARC-DEV-047 build {ViewerBuild.Current.Text} runtime={System.Environment.Version} user={OS.GetUserDataDir()}");
        // ARC-DEV-392: a map's transitions are kept on the device for the next process (a smoke run is one process); not in user://, which a smoke replaces.
        // The deterministic self-test (synthetic content) writes nothing into the owner's folder.
        // ARC-DEV-3856: a candidate package (package.py --candidate writes this setting into its own project.godot) leaves the player's folder alone.
        var candidate = ProjectSettings.GetSetting("arcanum/candidate", false).AsBool();
        if (!SelfTestBootstrap) AreaMapTransitionsStore.UseDeviceFolder(candidate ? System.IO.Path.Combine(OS.GetUserDataDir(), "map-cache") : null);
        GD.Print($"ARC-DEV-392 map-cache folder={AreaMapTransitionsStore.Root ?? "off"}");
        var canvas = new TerrainCanvas { Name = "TerrainCanvas" };
        AddChild(canvas);
        _canvas = canvas;
        var cameraNode = new Camera2D { Name = "TerrainCamera", PositionSmoothingEnabled = false };
        AddChild(cameraNode);
        _camera = new TerrainCameraController(cameraNode);
        GetViewport().SizeChanged += HandleViewportSizeChanged;
        _hud = new TerrainDiagnosticHud { Name = "Hud" };
        AddChild(_hud);
        _hud.PanelOpened += RefreshReadyStatus;
        _hud.SetDiagnosticText("Editor diagnostic order | loading", automatedTestMode: false);

        SyncFallbackLook();
        // ARC-DEV-052: automated runs read and measure the panel, so it is shown for them.
        if (SelfTestBootstrap) { _hud.ShowPanel("self-test"); return; }

        var args = OS.GetCmdlineUserArgs().ToList();
        // The process hosting --self-test is automated too: its frame loop drives the frame-bound
        // tests, so it must not cap the engine frame rate (ARC-RENDER-009 pacing).
        _automatedHost = args.Contains("--self-test", StringComparer.Ordinal);
        // ARC-DEV-032: a self-test, a native smoke or the WORLD settings validation never reads or writes the player's settings and saves.
        if (_automatedHost || args.Contains("--native-smoke", StringComparer.Ordinal) || args.Contains("--world-settings-test", StringComparer.Ordinal))
        {
            ViewerAutomatedStorage.MarkAutomated();
            _hud.ShowPanel("automated run");
            // ARC-DEV-045: an automated run keeps drawing while its window cannot draw (minimized).
            // ARC-DEV-060: its pointer is only the events its tests push or parse, never the system pointer.
            if (DisplayServer.GetName() != "headless") { AddChild(new HiddenWindowDrawKeeper()); AddChild(new AutomatedPointerGate()); }
        }
        SyncFallbackLook();
        // ARC-DEV-2270: an interactive window asks the quit question on a close request (Cmd+Q, Alt+F4, the close button).
        InstallQuitRequest();
        if (RunToolCommand(args)) return;
        try
        {
            (_nativeSmoke, _nativeSmokeScreenshot) = TakeNativeSmokeArguments(args);
            // ARC-UI-2461: an automated run reads the Steamwoven kit only where it is told to (ARC_STEAMWOVEN_KIT or a smoke's own folder), never from the checkout's baked sets.
            SteamwovenKitStore.AutomatedRun = AutomatedVisualRun;
            // ARC-UI-014: --launcher opens the launcher screen of a start without inputs.
            var launcher = args.Remove("--launcher");
            // ARC-DEV-050: --debug-mode turns the debug mode on for either kind of start.
            if (ViewerDebugMode.Take(args)) EnableDebugMode("command line");
            // ARC-UI-3453: --skip-startup-movies skips the start-up movies of either kind of start.
            if (ViewerStartupMovies.TakeSkip(args)) SkipStartupMovies("command line");
            // ARC-RENDER-3420: the mark of the process restarted for the separate rendering thread.
            _renderThreadRestarted = RenderThreadRestart.Take(args);
            if (_renderThreadRestarted) GD.Print("ARC-RENDER-3420 started again with the separate rendering thread");
            // Black, not the engine's grey, until the movie screen opens. (ARC-UI-7038)
            if (MoviesEnabled) _startup.ShowBlack(this);
            // ARC-DEV-046: without command-line inputs the game folder comes from the launcher settings.
            if (args.Count == 0)
            {
                _ = StartFromGameFolderAsync(launcher, _renderThreadRestarted);
                return;
            }
            if (launcher) throw new ArgumentException("Usage");
            StartWithArguments(TerrainViewerArguments.Parse(args));
        }
        catch (ArgumentException)
        {
            // Parsing has no resolved mode.  Keep the safe Arguments stage
            // explicit rather than emitting an ambiguous bare usage string.
            ShowFailure("Diagnostic mode unresolved | failure stage=Arguments code=Usage | terrain 0/0/0 | static census 0/admitted 0/outside-scope 0");
        }
    }

    /// <summary>The start's arguments, then its preferences and the first load.</summary>
    private void StartWithArguments(TerrainViewerArguments arguments)
    {
        _arguments = _launchArguments = arguments;
        // ARC-DEV-059: the mode this start resolved, the start line `./arcanum run` waits for.
        GD.Print($"ARC-DEV-059 viewer start mode={ModeName(arguments.Mode)} map={arguments.AreaMapName ?? "-"} main-menu={arguments.MainMenu} smoke={_nativeSmoke}");
        // ARC-DEV-2279: the soak run's counters (ARC_SOAK_LOG), when asked for.
        StartSoak();
        // ARC-DEV-3389: the Ctrl+F performance overlay and, where the system can switch it, the Metal HUD.
        StartPerfOverlay();
        // ARC-DEV-372: the viewer's readers share one index of the game folder per run (a self-test has no game folder and reads none).
        Arcanum.Data.Content.ContentStack.EnableSharing(!SelfTestBootstrap);
        // ARC-DEV-350: the game settings come first, the HD pack source is one of them.
        if (ShowsStartupMovies(arguments)) _startup.Times.Begin(); else _startup.ShowBlack(null);
        ConfigureGameSettings();
        ConfigureAudio();
        if (ShowsStartupMovies(arguments)) BeginHdPackResolve();
        _startup.Times.Step("settings and audio", StartupScreen());
        // ARC-UI-3507 (SL1, SL6): the logos play before the heavy start-up loading, the loading runs under the loading picture, then movie 8 and the
        // menu. Only what the logos need (the settings, the audio and, in the movie code, the content stack) runs before them. Where no movies play
        // (a source run, a smoke, a self-test, a start without the menu) the loading runs at once.
        if (!ShowsStartupMovies(arguments) || !PlayStartupMovies(() => { CompleteStart(arguments); return Task.CompletedTask; }, EnsureVisualProfile))
            CompleteStart(arguments);
    }

    /// <summary>ARC-UI-3507: whether this start puts the start-up movies and the loading picture before its first menu: the menu in map mode
    /// (the same start as the early menu's, <see cref="OpenEarlyMainMenu"/>).</summary>
    private bool ShowsStartupMovies(TerrainViewerArguments arguments)
        => arguments is { MainMenu: true, Mode: TerrainViewerMode.Area } && !SelfTestBootstrap && _sceneFlow is null;

    private bool _visualProfileConfigured;

    /// <summary>The visual profile and the HD pack choice, once: the loading picture needs them (AC5), the loading needs them too.</summary>
    private void EnsureVisualProfile()
    {
        if (_visualProfileConfigured) return;
        _visualProfileConfigured = true;
        ConfigureVisualProfile();
    }

    /// <summary>The start-up loading proper (the original's subsystem, UI and module loads): the visual profile, the world, the
    /// first load and the early menu. Runs under the loading picture where one shows (ARC-UI-3507), else straight after the settings.</summary>
    private void CompleteStart(TerrainViewerArguments arguments)
    {
        EnsureVisualProfile();
        // ARC-DEV-350: after the first frame, so the box finds the viewport at its size.
        if (_hdPackProblem is not null) Callable.From(ShowStartupHdPackProblem).CallDeferred();
        _hud?.SetMode(arguments.Mode);
        InitializeWorld();
        _startup.Times.Step("world", StartupScreen());
        // ARC-DEV-387: a player's start with the menu in map mode does not load the start map yet: the menu opens at once and the map
        // loads when a new game's way begins (New Game), or the map of the save the player chooses loads instead.
        if (DefersStartLoad(arguments))
        {
            _startLoadPending = true; _startLoadLazy = true;
            OpenEarlyMainMenu();
            if (_mainMenu is null) BeginStartLoad("the menu did not open");
            return;
        }
        _lastLoad = StartLoadAsync(arguments);
        // ARC-DEV-381 (O1): the load runs on its worker; the main menu opens now, not after the whole start map is published.
        OpenEarlyMainMenu();
    }

    /// <summary>Marks <paramref name="name"/> once the next frame is drawn (the probe off: nothing); a headless run draws none.</summary>
    private void PerfMarkAfterDraw(string name)
    {
        if (!PerfProbe.Enabled || DisplayServer.GetName() == "headless") return;
        RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw, Callable.From(() => PerfProbe.Mark(name)), (uint)GodotObject.ConnectFlags.OneShot);
    }

    /// <summary>ARC-DEV-4425: what the tool app (its smoke, probes and self-test) adds to a start. The game's own answer to
    /// <c>--native-smoke</c> is the start check only (ARC-DEV-4710: <c>./arcanum package</c> starts the exported app with it).</summary>
    private protected virtual Task? RunToolSmokeAsync(TerrainViewerArguments arguments, TerrainLoadResult result) => RunStartCheckMenuAsync();
    private protected virtual Task? RunToolLauncherSmokeAsync() => RunStartCheckLauncherAsync();
    private protected virtual bool RunToolCommand(IReadOnlyList<string> arguments) => false;
    /// <summary>True when a tool run takes a map load's failure as its own (the map census goes on to the next map).</summary>
    private protected virtual bool CensusLoadFailed(string frontier) => false;

    private protected async Task StartLoadAsync(TerrainViewerArguments arguments, bool orchestrateSmoke = true)
    {
        if (_exiting) return;
        _hud?.SetMode(arguments.Mode);
        _startLoadPending = false; // ARC-DEV-387: any load is the load the menu waited for (or replaces it)
        InitializeWorld(); QuarantineWorld();
        GD.Print($"ARC-RENDER-004 load stage=begin smoke={orchestrateSmoke}");
        PerfProbe.Mark("load.begin");
        // ARC-RENDER-024: a load (a reload, a transfer, a quick load) supersedes a window move in flight; the move's session
        // stays the scene's (the load either carries it or ends it with the scene).
        if (_mapHandoff is { Kind: MapHandoffKind.Stream }) { _mapHandoff = null; _mapStreamStatus = null; }
        var priorCancellation = Interlocked.Exchange(ref _loadCancellation, new CancellationTokenSource());
        priorCancellation?.Cancel();
        priorCancellation?.Dispose();
        var cancellationToken = _loadCancellation!.Token;
        _generation = _coordinator.BeginGeneration();
        var requestGeneration = _generation;
        if (_exiting) return;
        ClearPublishedScene();
        ShowStatus($"Diagnostic mode {ModeName(arguments.Mode)} | loading stage=Arguments | terrain 0/0/0 | static census 0/admitted 0/outside-scope 0 | source-id {arguments.SourceId}");
        TerrainLoadResult? result = null;
        TerrainViewerProgress? reached = null;
        try
        {
            // ARC-DATA-037: a map opens under the data rules of the session the load carries; a load that carries none ends the
            // scene's session and starts a new one, so it opens under the default rules.
            arguments = AreaRecordedPlaces.For(arguments, _mapHandoff?.Adopted, _sceneFlow?.Places);
            result = await PrepareAreaPlanIndexesAsync(await _coordinator.LoadAsync(requestGeneration, arguments, cancellationToken));
            GD.Print($"ARC-RENDER-004 load stage=decoded generation={requestGeneration}");
            PerfProbe.Mark("load.decoded");
            // ARC-DEV-367: the main-thread publication, and the first frame drawn after it.
            if (_exiting || !_coordinator.TryPublish(requestGeneration, () => { using (PerfProbe.Span("load.publish")) PublishReadyResult(arguments, result); })) return;
            PerfMarkAfterDraw("load.first-frame");
            // ARC-DEV-4425: the smoke stages are the derived tool app's; this class has only the start check.
            var smoke = !_exiting && _nativeSmoke && orchestrateSmoke ? RunToolSmokeAsync(arguments, result) : null;
            // A smoke must observe the retired generation become collectable: this frame may not keep it reachable. Its
            // aggregates stay for the failure line of a smoke that throws.
            if (smoke is not null) reached = ProgressFromResult(result);
            result = null;
            if (smoke is not null) await smoke;
            GD.Print($"ARC-RENDER-004 load stage=complete generation={requestGeneration}");
        }
        catch (OperationCanceledException)
        {
            // Reload/exit cancellation is intentionally silent: a newer
            // generation owns the HUD and scene, and no cancelled load may
            // publish an error over it.
        }
        catch (Arcanum.Data.Area.AreaException exception)
        {
            if (_exiting) return;
            GD.Print($"ARC-RENDER-007 failure stage={exception.Issue.Stage} code={exception.Issue.Code} ready=False");
            var error = new TerrainViewerError(TerrainViewerErrorCode.RenderFailure,
                Stage: TerrainViewerFailureStage.Upload, Progress: TerrainViewerProgress.Empty);
            if (CensusLoadFailed($"{exception.Issue.Stage}/{exception.Issue.Code}")) return;
            if (_nativeSmoke) { GetTree().Quit(1); return; }
            _coordinator.TryPublish(requestGeneration, () => PublishFailure(arguments.Mode, error));
        }
        catch (Arcanum.Data.Traversal.AreaStepInvocationException exception)
        {
            if (_exiting) return;
            GD.Print($"ARC-RENDER-007 failure stage=AreaSteps.{exception.Stage} code={exception.Code} ready=False");
            var error = new TerrainViewerError(exception.Code switch
                {
                    Arcanum.Data.Traversal.AreaStepInvocationCode.InputUnavailable => TerrainViewerErrorCode.InputUnavailable,
                    Arcanum.Data.Traversal.AreaStepInvocationCode.LimitExceeded => TerrainViewerErrorCode.ResourceLimit,
                    _ => TerrainViewerErrorCode.FingerprintMismatch
                },
                Stage: TerrainViewerFailureStage.Fingerprint, Progress: TerrainViewerProgress.Empty);
            if (CensusLoadFailed($"AreaSteps.{exception.Stage}/{exception.Code}")) return;
            if (_nativeSmoke) { GetTree().Quit(1); return; }
            _coordinator.TryPublish(requestGeneration, () => PublishFailure(arguments.Mode, error));
        }
        catch (TerrainViewerException exception)
        {
            if (_exiting) return;
            if (CensusLoadFailed($"{exception.Error.Stage}/{exception.Error.Code}")) return;
            if (_nativeSmoke) { GD.Print(FormatFailure(arguments.Mode, exception.Error)); GetTree().Quit(1); return; }
            if (!_coordinator.TryPublish(requestGeneration, () => PublishFailure(arguments.Mode, exception.Error))) return;
        }
        catch (Exception exception)
        {
            if (_exiting) return;
            if (arguments.Mode == TerrainViewerMode.Area)
            {
                GD.Print("ARC-RENDER-007 frontier=" + SmokeFrontier.Of(exception.Message, exception.GetType().Name));
                GD.Print("ARC-DEV-2005 frontier-fault " + PublicationFault.Describe(exception, 24)); // In the player's build too
                // An incomplete area names its first issues (codes and stages, never paths or bytes).
                if (exception is Arcanum.Data.Area.AreaIncompleteException incomplete)
                    GD.Print($"ARC-RENDER-007 issues={incomplete.Report.Issues.Count} first=[{string.Join(", ", incomplete.Report.Issues.Take(8).Select(issue => $"{issue.Code}/{issue.Stage}#{issue.SourceIndex?.ToString() ?? "-"}"))}]");
            }
            var error = new TerrainViewerError(TerrainViewerErrorCode.RenderFailure,
                Stage: TerrainViewerFailureStage.Upload,
                Progress: result is null ? reached ?? TerrainViewerProgress.Empty : ProgressFromResult(result));
            if (CensusLoadFailed(SmokeFrontier.Of(exception.Message, exception.GetType().Name))) return;
            if (_nativeSmoke) { GD.Print(FormatFailure(arguments.Mode, error)); GetTree().Quit(1); return; }
            if (!_coordinator.TryPublish(requestGeneration, () => PublishFailure(arguments.Mode, error))) return;
        }
    }

    /// <summary>
    /// Sole ready-publication path for both production loads and the internal
    /// synthetic harness. It uploads decoded bytes only into the texture cache
    /// and retains scalar/current-plan state after the local result is gone.
    /// </summary>
    private protected void PublishReadyResult(TerrainViewerArguments arguments, TerrainLoadResult result)
    {
        if (result.Area is not null) { PublishAreaReady(arguments, result); return; }
        _cache.Upload(result.Textures);
        _cache.UploadStatic(result.StaticTextures);
        _cache.UploadActor(result.ActorTextures);
        _readyDiagnosticPlan = result.DiagnosticPlan ?? DiagnosticScenePlan.Create(result.Plan, result.StaticPlan);
        _canvas!.Publish(_readyDiagnosticPlan, _cache);
        _camera!.SetPlan(_readyDiagnosticPlan, GetViewport().GetVisibleRect().Size);
        _readySourceId = arguments.SourceId;
        _readyDecodedCount = result.Textures.Count;
        _readyStaticDecodedCount = result.StaticTextures.Count;
        _readyStaticAdmittedCount = result.StaticPlan?.Commands.Count ?? 0;
        _readyStaticCensus = result.StaticCensusCount;
        _readyStaticOutsideScope = result.StaticOutsideScopeCount;
        _readyActor = result.ActorPlan?.Current;
        _readyActorPlan = result.ActorPlan;
        _readyActorInput = arguments.ActorInput;
        _readyMode = arguments.Mode;
        _hud!.SetMode(arguments.Mode);
        InitializeWorld();
        RetireWorldLifecycle();
        _worldActor.Configure(result.TraversalSnapshot ?? throw new InvalidOperationException("GRID_SNAPSHOT_REQUIRED"), WorldTime);
        _worldGridInput = new(); QuarantineWorld(); PublishWorldSelection();
        _worldFitView = false;
        _camera.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
        PaletteScenePublished();
        _readyElapsedMilliseconds = result.ElapsedMilliseconds;
        RefreshReadyStatus();
        GD.Print($"ARC-WORLD-003 ready terrain={result.ResolvedCount}/{result.TileCount}/{result.FacadeCount} static={_readyStaticAdmittedCount} actor-textures={result.ActorTextures.Count} viewport={WorldViewport.X}x{WorldViewport.Y} display={DisplayServer.GetName()} test={SelfTestBootstrap || _nativeSmoke} cardinal-profile={result.TraversalSnapshot?.ProfileId} parity=NOT_VERIFIED");
    }

    /// <param name="windowMove">The clear of a map window's swap, whose publication follows at once; every other clear (a load, a failure, also one inside a swap, the exit) keeps nothing.</param>
    private protected void ClearPublishedScene(bool windowMove = false)
    {
        // ARC-RENDER-5117: the steps are timed (probe on only), each named for the call that follows it.
        using var lap = PerfProbe.Lap("clear");
        // ARC-RENDER-5451: a window move draws the same hero on, so the textures of its body and of the fixed human (which every publication brings) stay uploaded.
        var heroTextures = windowMove ? (_readyActorPlan?.Catalog.Values ?? []).Concat(_humanActorFrames ?? []).Select(frame => frame.TextureKey).ToArray() : null;
        lap.Step("lifecycle");
        RetireWorldLifecycle();
        if (windowMove) _windows.MapWindowMoved(); else _windows.SceneClosed();
        lap.Step("session");
        // What the NPCs run ends (a window move: a cast not yet playing) while the hero's walker still stands: without it the scene has no cast host to end the casts' magic runs, and each would keep its slot.
        if (!windowMove) RetireAiHost(); else if (ReferenceEquals(_aiHost?.Session, _areaSession)) _aiHost?.ReleaseCasts();
        _worldActor.DisposeSession(); _worldGridInput = new();
        // A disposed session's follower must not keep its step snapshot reachable.
        _worldRoute = null; _worldRouteSession = null;
        lap.Step("overlays");
        RetirePassabilityOverlay();
        RetireAreaOverview();
        ClearReadyMetrics();
        lap.Step("canvas");
        _canvas!.ClearScene(); if (!windowMove) _canvas.ForgetShadows();
        lap.Step("art");
        _hoverRing.RetireHoverRing(); _pad.LeaveMap(windowMove);
        RetireSceneryArt();
        RetireTraitBodies();
        _wispGlow.Retire();
        lap.Step("cache");
        if (heroTextures is null) _cache.Clear(); else _cache.ClearForWindowMove(heroTextures);
    }

    /// <summary>Sole failure publication route for normal loads and self-test injection.</summary>
    private protected void PublishFailure(TerrainViewerMode mode, TerrainViewerError error)
    {
        _lastPublishedFailure = $"{error.Stage}/{error.Code}";
        EarlyMenuSceneFailed();
        _worldGate.Close(); _worldReducer.Quarantine();
        _dragging = false; _worldMenuAnalogDirection = 0;
        _camera?.SafetyResetWorld();
        PaletteSceneFailed(error);
        _hud?.SetMode(mode);
        ClearPublishedScene();
        ShowFailureStatus(mode, error);
    }

    private static (bool Enabled, string? ScreenshotPath) TakeNativeSmokeArguments(List<string> args)
    {
        var enabled = args.Remove("--native-smoke");
        var screenshotIndex = args.IndexOf("--native-smoke-screenshot");
        if (screenshotIndex < 0) return (enabled, null);
        if (!enabled || screenshotIndex + 1 >= args.Count) throw new ArgumentException("Usage");
        var screenshotPath = args[screenshotIndex + 1];
        args.RemoveAt(screenshotIndex + 1);
        args.RemoveAt(screenshotIndex);
        return (enabled, screenshotPath);
    }

    public override void _Process(double delta)
    {
        HeldImage.Drain(); // ARC-DEV-5686: the images the rendering thread has uploaded
        // ARC-DEV-3389: only the shown performance panel times the viewer's update; hidden, this is a null test (and, while the Metal
        // HUD is up, a look at the window's size).
        if (_perfMeter is null) ProcessViewerFrame(delta);
        else ProcessTimedViewerFrame(delta);
        if (_perfMode == PerfOverlayMode.MetalHud) FollowMetalHud();
    }

    private void ProcessViewerFrame(double delta)
    {
        RecordFrameCost(); // ARC-DEV-3128
        ProbeFrame(delta);
        PaceFrames();
        SyncControllerPrompts();
        TickAudio();
        if (IsWorld)
        {
            // ARC-DEV-204 (B16): the change-of-place screen moves on the frame's real time, a map load's too; a hero change that waited
            // for the black screen runs now.
            TickMovies(delta * 1000);
            // ARC-UI-3507: until the start-up loading has begun there is no world to update (the logos play before it).
            if (_startup.LoadAwaited) return;
            TickTransitionScreen(delta * 1000);
            try { TickAreaClock(); TickLightAnimation(); TickCarriedLight(); DrainTraitEquipment(); SyncHeroBody(); ProcessWorld(delta); SyncAreaSheet(); SyncAreaLogbook(); SyncAreaSchematics(); SyncAreaBarter(); SyncAreaItemService(); SyncReplyRelease(); SyncItemScriptHandUps(); SyncAreaReading(); SyncAreaSleep(); _fate.Sync(); SyncScriptFades(); SyncAreaWorldMap(); SyncLandingSave(); SyncAreaSaveList(); SyncMainMenu(); SyncAreaAwards(); SyncInterfaceHd(); SyncRelitLook(); TickWindowArtWarm(); TickDirectFrameWarm(); SyncGameBar(); SyncMessagePopup(); RefreshHeroGauges(); RefreshCombatHud(); TickFloaters(); }
            catch (Exception exception) when (exception is InvalidOperationException or GridReplayCapacityException or OverflowException)
            {
                GD.Print($"ARC-WORLD-003 runtime FAIL {exception.GetType().Name} (no state/arrival fabrication)");
                PublishFailure(_arguments?.Mode ?? _readyMode ?? TerrainViewerMode.WorldDiagnostic,new(TerrainViewerErrorCode.ActorPlan,Stage:TerrainViewerFailureStage.ActorPlan));
            }
            // ARC-UI-026: the hero's death, on the frame's real time.
            SyncHeroDeath(delta);
            if (_bodies.FollowWading(CueContent().Tiles)) FollowEyeCandyBodies(); SyncPassabilityOverlay(); SyncAreaInventory(); UpdateAreaHover(); _pad.FollowWorld(delta); _hoverRing.SyncHoverRing(); _shadows.Sync(); ProcessGameCursorItem(); _cursor.SyncCursorArt();
            // ARC-DEV-051: the session-event lines of the bug report's log.
            SyncBugReport();
            SyncOwnerQa();
            return;
        }
    }

    public override void _Input(InputEvent @event)
    {
        // ARC-DEV-3487: nothing of the machine's own pad reaches an automated run, the GUI's built-in navigation included.
        if (IgnoredHostPadEvent(@event)) { GetViewport().SetInputAsHandled(); return; }
        NotePacingActivity();
        ObserveControllerInput(@event);
        // ARC-INPUT-1400: every mouse button event updates the press guard's button state, whatever return below it takes; outside the world it forgets the state.
        if (@event is InputEventMouseButton) { if (IsWorld) _mousePresses.IsDuplicate(@event, AutomatedVisualRun); else _mousePresses.Reset(); }
        // ARC-UI-4869: H switches HD in every interface (not in a text field), before any window or screen takes keys.
        if (RouteGlobalVisualKey(@event)) return;
        // ARC-DEV-2270: while the quit question asks, the game behind it takes no event (its panel answers keys and clicks).
        if (QuitAsking) return;
        // The black around the 4:3 composition is not part of the picture: a click there never reaches the world as a click on an unseen cell. (ARC-UI-2936, ARC-UI-6535)
        if (_composition.OnBlack(@event, GetViewport())) { if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right }) ForgetBarRightPress(); GetViewport().SetInputAsHandled(); return; }
        if (IsWorld) { InputWorld(@event); return; }
        // Before a start has its arguments there is no scene: only the window keys answer.
        if (@event is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.F11) SwitchWindowMode(null);
            else if (key.Keycode == Key.Escape && ViewerWindowMode.IsFullscreen(GetWindow())) LeaveFullscreenForNow();
        }
    }

    private void HandleViewportSizeChanged()
    {
        if (IsWorld && _readyActorPlan is not null) _camera?.ResizeWorld(WorldAnchor, WorldViewport);
        RefreshReadyStatus();
    }

    private protected void RefreshReadyStatus()
    {
        if (_readySourceId is null || _camera is null) return;
        if (PaletteOpen) BindVisualPalette(); // a switch commits between frames (ARC-UI-006)
        // ARC-DEV-4861: the area's status line is a long diagnostic text (about 0.9 ms to build, rebuilt every 0.1 s while the hero is active and at
        // every event). A hidden panel (the player's default) does not show it, so it is not built; the panel's opening rebuilds it (PanelOpened).
        // Automated runs and the self-test keep the panel shown, so they build it as before.
        if (_readyArea is not null) { if (!PacingAutomated && _hud is { PanelShown: false }) return; RefreshAreaStatus(); return; }
        ShowStatus($"Diagnostic mode {ModeName(_readyMode)} | terrain 4096/3033/1063 | static census {_readyStaticCensus}/admitted {_readyStaticAdmittedCount}/outside-scope {_readyStaticOutsideScope} | source-id {_readySourceId} | zoom {FormatZoom(_camera.State.Zoom)} | terrain decoded {_readyDecodedCount} | static decoded {_readyStaticDecodedCount} | cache {_cache.Count} | {_readyElapsedMilliseconds}ms{WorldStatus()}");
    }

    private void ClearReadyMetrics()
    {
        // The conversation host borrows the area session, so it is unbound before the session is disposed.
        UnbindAreaConversations(); UnbindAreaHover();
        StopAreaAmbient(); StopAreaTransitions(); StopAreaWalls(); StopAreaRoofs(); StopSceneryAnimation();
        _readyArea = null; _readyMapName = null;
        _readySourceId = null;
        _readyDecodedCount = 0;
        _readyStaticDecodedCount = 0;
        _readyStaticAdmittedCount = 0;
        _readyStaticCensus = 0;
        _readyStaticOutsideScope = 0;
        _readyActor = null;
        _readyActorInput = null;
        _readyActorPlan = null;
        _readyDiagnosticPlan = null;
        _readyMode = null;
        _readyElapsedMilliseconds = 0;
    }

    private static string ModeName(TerrainViewerMode? mode) => mode switch { TerrainViewerMode.Area => "area", TerrainViewerMode.WorldDiagnostic => "world-diagnostic", _ => "unresolved" };
    private protected static TerrainViewerProgress ProgressFromResult(TerrainLoadResult result)
        => result.Area is not null ? TerrainViewerProgress.Empty : new(result.ResolvedCount, result.TileCount, result.FacadeCount,
            result.StaticCensusCount, result.StaticPlan?.Commands.Count ?? 0, result.StaticOutsideScopeCount);
    private static string FormatFailure(TerrainViewerMode mode, TerrainViewerError error)
    {
        var progress = error.SafeProgress;
        return $"ARC-RENDER-004 native-smoke failure mode={ModeName(mode)} stage={error.Stage} code={error.Code} terrain={progress.TerrainResolved}/{progress.TerrainTiles}/{progress.TerrainFacades} static={progress.StaticCensus}/admitted {progress.StaticAdmitted}/outside-scope {progress.StaticOutsideScope}";
    }
    private void ShowFailureStatus(TerrainViewerMode mode, TerrainViewerError error)
    {
        var progress = error.SafeProgress;
        ShowFailure($"Diagnostic mode {ModeName(mode)} | failure stage={error.Stage} code={error.Code} | terrain {progress.TerrainResolved}/{progress.TerrainTiles}/{progress.TerrainFacades} | static census {progress.StaticCensus}/admitted {progress.StaticAdmitted}/outside-scope {progress.StaticOutsideScope}");
    }
    private protected static string FormatZoom(double zoom) => zoom.ToString("0.###", CultureInfo.InvariantCulture);
    private void ShowStatus(string text) => _hud?.SetDiagnosticText(text, _nativeSmoke || SelfTestBootstrap);
    // ARC-DEV-052: a failure stays on screen as a line of its own while the panel is hidden.
    // ARC-DEV-059: it is printed too, so `./arcanum run` sees a start that failed (the HUD alone is not in the log);
    // not by the self-test's bootstrap apps, whose failures are the expected outcomes of its stages.
    private void ShowFailure(string text)
    {
        if (!SelfTestBootstrap) GD.Print($"ARC-DEV-059 viewer failure {text}");
        _hud?.SetDiagnosticText(text, _nativeSmoke || SelfTestBootstrap, failure: true);
    }
    private bool _mainScene;
    public override void _ExitTree()
    {
        if (_exiting) return;
        _exiting = true;
        CloseEvidence(); // ARC-GPAD-1376: an open evidence session ends with its last line
        SaveStartupPictureCounter(); // ARC-UI-3501: the original writes its splash line at the game's exit
        _walkPlanCancellation?.Cancel(); // ARC-WORLD-042: the walk smoke's background route plan
        HdOptimizedStore.Stop(); // ARC-DEV-376: the background texture conversion must not be inside an engine call at shutdown
        _installCancel?.Cancel(); // ARC-DEV-074: closing the window stops a running innoextract (it would write on after the app)
        _steamWatchCancel?.Cancel(); // ARC-DEV-3519
        DropSectorChart(); // ARC-DEV-118: its task may be reading a sector, and its fallback port holds the game folder's stack open
        ExitWorld();
        GetViewport().SizeChanged -= HandleViewportSizeChanged;
        _generation = _coordinator.BeginGeneration();
        var cancellation = Interlocked.Exchange(ref _loadCancellation, null);
        cancellation?.Cancel();
        _coordinator.Dispose();
        cancellation?.Dispose();
        _canvas?.ReleaseHd(); _hdSource?.Dispose();
        _cursor.ReleaseCursorArt(); // ARC-DEV-1473: the display server would hold the cursor's texture past the rendering server
        _conversationHost = null; ReleaseConversationContent(); ReleaseShopContent();
        DisposeAudio();
        // ARC-RENDER-3414: the body loaders' open art archives.
        CloseBodyArchives();
        // ARC-RENDER-033: the extra art's content stack.
        _extraArt?.Dispose(); _extraArt = null;
        // ARC-WORLD-081: the created items' prototypes.
        _prototypeItems.Dispose();
        // ARC-UI-032: the hotkey bar's item icons.
        _hotkeyItemIcons?.Dispose(); _hotkeyItemIcons = null;
        _inventoryItemIcons?.Dispose(); _inventoryItemIcons = null;
        _cache.Dispose();
        // ARC-DEV-032: the main app (not a self-test's child) removes the automated run's own folder after its last save.
        if (!SelfTestBootstrap) ViewerAutomatedStorage.Delete();
        if (!SelfTestBootstrap) BugReportLogger.Remove();
        if (_mainScene || !SelfTestBootstrap) ConnectedPads.Stop(); // a settings test of the main app turns the flag on later
        // ARC-DEV-3304: last, after everything above let go of its engine objects.
        if (_mainScene) ViewerEngineTeardown.Run();
    }
}
