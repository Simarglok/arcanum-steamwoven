using Arcanum.Data.Content;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-046: a start without command-line inputs (a player's build) reads the game folder from the launcher settings
// (the `launcher` line of user://arcanum.cfg), or detects one at the fixed GOG candidates when none is stored or the stored one is no longer a game
// folder (for this start only), adds the identity of a stored folder that had none, and opens map mode on the main map with the main
// menu, as ./arcanum area does. The developer launcher always passes its inputs, so its runs never come here.
// ARC-UI-014: the launcher screen shows first on the first run, when the stored folder is gone, when the installation changed, with
// "show at start", and on request (--launcher, or Shift held while the start waits for it); its Play stores the folder it opens with
// the rule mode and "show at start". Every ordinary run, with inputs or without, takes its rule mode from the same file, and the
// options window's Rules line writes it there.
public partial class TerrainViewerApp
{
    /// <summary>Names a test's settings file (<c>arcanum.cfg</c> format, ARC-UI-1130); an automated run without it has no file at all.</summary>
    public const string LauncherSettingsTestVariable = "LAUNCHER_SETTINGS_TEST_PATH";
    /// <summary>ARC-UI-014: how long a start that would skip the launcher screen waits for Shift (an ordinary run only).</summary>
    private const ulong LauncherShiftWaitMsec = 750;

    private protected bool _launcherPathResolved;
    private protected string? _launcherPath;
    private protected LauncherSettingsRead? _launcherRead;
    private protected LauncherSettings _launcherSettings = LauncherSettings.Defaults;
    private protected LauncherPanel? _launcherPanel;
    private protected LauncherScreen? _launcher;
    private protected LauncherHdSettings? _launcherHd;
    /// <summary>ARC-DEV-074: stops the running unpack or (ARC-DEV-3515) Steam copy (Cancel, Quit).</summary>
    private CancellationTokenSource? _installCancel;
    /// <summary>The self-test's stand-in for the unpacker (null result: no tool) instead of this machine's innoextract.</summary>
    private protected Func<GogInstallerUnpacker?>? _launcherUnpackerForSelfTest;
    /// <summary>The self-test's stand-in for the start Play begins (a synthetic folder cannot load).</summary>
    private protected Action<TerrainViewerArguments>? _launcherStartForSelfTest;
    /// <summary>ARC-RENDER-3420: this process was restarted for the separate rendering thread, so it never restarts again.</summary>
    private bool _renderThreadRestarted;
    /// <summary>ARC-RENDER-3420: the start being prepared reads the separate rendering thread as on from the saved settings.</summary>
    private bool _renderThreadWanted;
    /// <summary>ARC-DEV-069: the first-start preparation of the game data that Play (or a stored folder's start) is waiting for; the self-test awaits it.</summary>
    private protected Task? _prepareTask;
    /// <summary>The self-test's stand-in for the preparation (a synthetic folder holds no real archives to build from).</summary>
    private protected Func<GameFolderCheck, Action<PrototypeProvisionProgress>, CancellationToken, PrototypeProvisionResult>? _launcherProvisionForSelfTest;
    /// <summary>ARC-UI-5789: how long a fullscreen window may take to leave the mode before its move to another monitor is given up.</summary>
    private const ulong MonitorMoveLimitMsec = 5000;
    /// <summary>The move of a fullscreen window to another monitor while it runs, else null.</summary>
    private Task? _monitorMove;
    /// <summary>The self-test's made-up monitors instead of the attached ones.</summary>
    private protected Func<IReadOnlyList<LauncherScreenInfo>>? _launcherScreensForSelfTest;
    /// <summary>The newer build of this start (ARC-DEV-6423), and the self-test's build, place and answers instead of a player's package.</summary>
    private protected LauncherStartUpdate? _startUpdate;
    private protected LauncherUpdateHost? _launcherUpdatesForSelfTest;
    /// <summary>The self-test's platform (synthetic candidate folders) instead of this machine's.</summary>
    private protected GameFolderPlatform? _launcherPlatformForSelfTest;

    /// <summary>The launcher settings file of this run: the test path, none for an automated run without one, else the user's.</summary>
    private protected string? LauncherSettingsPath()
    {
        if (_launcherPathResolved) return _launcherPath;
        var test = OS.GetEnvironment(LauncherSettingsTestVariable);
        _launcherPath = !string.IsNullOrWhiteSpace(test) ? test : ViewerAutomatedStorage.Automated ? null : ViewerSettingsFile.UserFile();
        _launcherPathResolved = true;
        return _launcherPath;
    }

    /// <summary>The launcher settings, read once a run (<see cref="_launcherSettings"/> then follows Play, Reset and the Rules line).</summary>
    private LauncherSettingsRead LauncherSettingsRead()
    {
        if (_launcherRead is { } read) return read;
        var path = LauncherSettingsPath();
        read = path is null ? LauncherSettingsCodec.Deserialize(null) : LauncherSettingsFile.Load(path);
        GD.Print($"ARC-DEV-046 launcher settings status={read.Status} file={path ?? "none (automated run)"} defaulted=[{string.Join(',', read.Defaulted)}] unknown=[{string.Join(',', read.UnknownKeys)}]");
        _launcherSettings = read.Settings;
        return _launcherRead = read;
    }

    /// <summary>A start without inputs: the stored or detected folder, through the launcher screen when it shows.</summary>
    private protected async Task StartFromGameFolderAsync(bool requested, bool restarted = false)
    {
        // The start runs on after _Ready returns: a failure here would otherwise fault an unobserved task, leaving the window on its
        // loading line (or a smoke waiting for its timeout).
        try
        {
            var read = LauncherSettingsRead();
            ApplyStoredWindowMode(read.Settings.Display);
            var startup = GameFolderStartup.Resolve(read.Settings, _launcherPlatformForSelfTest ?? GameFolderPlatform.Current());
            if (startup.StoredCheck is { } stored) PrintGameFolder("stored", stored);
            foreach (var check in startup.Detection?.Checked ?? []) PrintGameFolder("candidate", check);
            if (startup.SettingsChanged)
            {
                var path = LauncherSettingsPath();
                GD.Print($"ARC-DEV-046 launcher settings save={(path is null ? "skipped (automated run)" : LauncherSettingsFile.Save(path, startup.Settings).ToString())}");
                _launcherSettings = startup.Settings;
                read = read with { Settings = startup.Settings };
            }
            if (startup.Folder is { } folder)
                GD.Print($"ARC-DEV-046 game folder ready source={startup.Source} origin={folder.Origin} gog={folder.Identity!.GogMarker} "
                         + $"verifiedRelease={folder.Identity.VerifiedRelease} version={folder.Identity.Version ?? "none"} identityChanged={startup.IdentityChanged} "
                         + $"showLauncher={startup.ShowLauncher}");
            else GD.Print("ARC-DEV-046 game folder not found");
            _startUpdate = new(_launcherUpdatesForSelfTest ?? LauncherUpdateHost.Player(), LauncherSettingsPath());
            read = _startUpdate.ForgetInstalled(read);
            var reason = RenderThreadRestart.Reason(LauncherScreen.Decide(read.Settings, startup, requested, _startUpdate.Running), restarted);
            // ARC-RENDER-3420: the restarted process continues a start the player already let go on, so it does not wait for Shift again.
            if (reason == LauncherShowReason.None && !restarted && !ViewerAutomatedStorage.Automated && await ShiftDuringStart()) reason = LauncherShowReason.Requested;
            GD.Print($"ARC-UI-014 launcher reason={reason}");
            if (reason == LauncherShowReason.None)
            {
                _renderThreadWanted = read.Settings.SeparateRenderThread;
                // A stored, unchanged folder goes straight on; the game data (prototype files) is checked first and, only when the installation has
                // none, prepared with the progress on the status line. A failure opens the launcher screen with the reason.
                await PrepareAndStartAsync(startup.Folder!, null, () =>
                {
                    var screen = new LauncherScreen(read, startup, LauncherShowReason.Requested);
                    OpenLauncher(screen);
                    return screen;
                });
                return;
            }
            OpenLauncher(new LauncherScreen(read, startup, reason));
            if (_nativeSmoke && RunToolLauncherSmokeAsync() is { } smoke) await smoke;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            GD.PrintErr($"ARC-UI-014 game folder start FAILED: {error.GetType().Name}: {error.Message}");
            ShowFailure("Diagnostic mode unresolved | failure stage=GameFolder code=StartFailed | terrain 0/0/0 | static census 0/admitted 0/outside-scope 0");
            if (_nativeSmoke) GetTree().Quit(1);
        }
    }

    /// <summary>Shift pressed at the start or while the start waits <see cref="LauncherShiftWaitMsec"/> for it.</summary>
    private async Task<bool> ShiftDuringStart()
    {
        ShowStatus("Diagnostic mode unresolved | loading stage=GameFolder | hold Shift to open the launcher");
        var end = Time.GetTicksMsec() + LauncherShiftWaitMsec;
        while (!global::Godot.Input.IsPhysicalKeyPressed(Key.Shift) && !global::Godot.Input.IsKeyPressed(Key.Shift))
        {
            if (Time.GetTicksMsec() >= end || _exiting) return false;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        return true;
    }

    private void OpenLauncher(LauncherScreen screen)
    {
        _launcher = screen;
        screen.SetWindowMode(_launcherSettings.Display.WindowMode, _launcherSettings.Display.Kind); // F11 works before the screen opens too
        if (_launcherPanel is null)
        {
            _launcherPanel = new LauncherPanel { Pad = () => _pad.Controllers is { Device: Arcanum.Input.ActiveDevice.Pad } pad ? pad.PadFamily : null }; AddChild(_launcherPanel);
            _launcherPanel.CandidateRequested += index => LauncherChange(launcher => launcher.UseCandidate(index));
            _launcherPanel.FolderChosen += path => LauncherChange(launcher =>
            {
                var check = GameFolderLocator.Choose(path);
                PrintGameFolder("chosen", check);
                launcher.UseFolder(check);
            });
            _launcherPanel.RulesRequested += mode => LauncherChange(launcher => launcher.SelectRules(mode));
            _launcherPanel.ShowAtStartRequested += show => LauncherChange(launcher => launcher.SetShowAtStart(show));
            _launcherPanel.DebugModeRequested += on => LauncherChange(launcher => launcher.SetDebugMode(on));
            _launcherPanel.HoldToQuitRequested += on => LauncherChange(launcher => launcher.SetHoldToQuit(on));
            _launcherPanel.RenderThreadRequested += on => LauncherChange(launcher => launcher.SetSeparateRenderThread(on));
            _launcherPanel.SkipStartupMoviesRequested += on => LauncherChange(launcher => launcher.SetSkipStartupMovies(on));
            _launcherPanel._fonts.Asked += LauncherChange;
            _launcherPanel.MonitorRequested += monitor => LauncherChange(launcher => launcher.SetMonitor(monitor));
            _launcherPanel.WindowRequested += kind => SwitchWindowMode(kind is not null, kind);
            // ARC-UI-143: the HD lines, saved at once in the settings files.
            _launcherHd = new(_launcherPanel, LauncherHdPort());
            _launcherPanel.InstallRequested += LauncherInstallRequested;
            _launcherPanel.InstallChosen += (installer, target) => _ = LauncherInstallAsync(installer, target);
            _launcherPanel.CancelInstallRequested += () => { GD.Print("ARC-DEV-074/069 cancel requested (installer unpack, Steam copy or game data)"); _installCancel?.Cancel(); };
            WireSteamInstall(_launcherPanel);
            LauncherUpdater.Attach(_launcherPanel, LauncherSettingsPath(), screen.Settings, _startUpdate?.Updates, LauncherChange);
            _launcherPanel.PlayRequested += LauncherPlay;
            _launcherPanel.ResetRequested += () => LauncherChange(LauncherReset);
            _launcherPanel.QuitRequested += () => { GD.Print("ARC-UI-014 launcher quit"); _installCancel?.Cancel(); if (_quitForSelfTest is { } stand) stand("launcher"); else GetTree().Quit(); };
        }
        ReloadGameSettings();
        _launcherHd!.Open();
        _launcherPanel.Render(screen);
        ShowLauncherMonitors(screen);
        GD.Print($"ARC-UI-014 launcher open reason={screen.Reason} file={screen.FileStatus} folder={screen.Folder?.Status.ToString() ?? "none"} canPlay={screen.CanPlay}");
    }

    private void LauncherChange(Action<LauncherScreen> change)
    {
        if (_launcher is not { } launcher) return;
        change(launcher);
        _launcherPanel?.Render(launcher);
        ShowLauncherMonitors(launcher);
    }

    /// <summary>ARC-UI-5789: the attached monitors, read again at every change of the screen (one may come or go while it is open).</summary>
    private void ShowLauncherMonitors(LauncherScreen launcher)
    {
        if (_launcherPanel is { } panel) panel.Monitors = LauncherMonitors.List(launcher.Settings.Display.Monitor, (_launcherScreensForSelfTest ?? ViewerScreens.Attached)());
    }

    private void LauncherReset(LauncherScreen launcher)
    {
        if (launcher.Busy) return;
        var defaults = launcher.Reset();
        var path = LauncherSettingsPath();
        var status = path is null ? (LauncherSettingsSaveStatus?)null : LauncherSettingsFile.Reset(path, defaults);
        launcher.ResetDone(status == LauncherSettingsSaveStatus.Saved);
        if (status == LauncherSettingsSaveStatus.Saved || path is null) _launcherSettings = defaults;
        GD.Print($"ARC-UI-014 launcher reset save={status?.ToString() ?? "skipped (automated run)"}");
        ApplyStoredWindowMode(defaults.Display); // ARC-UI-2771: the reset display (fullscreen) is on the window too, as the file says
    }

    private GogInstallerUnpacker? FindUnpacker()
        => _launcherUnpackerForSelfTest is { } stand ? stand() : GogInstallerUnpacker.FindTool() is { } tool ? new GogInstallerUnpacker(tool) : null;

    /// <summary>ARC-DEV-074: "Install from GOG installer…": without innoextract the screen says how to get it; otherwise the file and
    /// folder dialogs open.</summary>
    private void LauncherInstallRequested()
    {
        if (_launcher is not { Busy: false } launcher) return;
        if (FindUnpacker() is null)
        {
            GD.Print("ARC-DEV-074 installer unpack tool=missing");
            launcher.InstallToolMissing();
            _launcherPanel?.Render(launcher);
            return;
        }
        _launcherPanel?.PickInstaller();
    }

    /// <summary>ARC-DEV-074: unpacks <paramref name="installer"/> into <paramref name="target"/> off the main thread (the tool is a child
    /// process), shows its progress, and on success chooses the verified folder like a folder the player picked.</summary>
    private async Task LauncherInstallAsync(string installer, string target)
    {
        if (_launcher is not { } launcher || launcher.Busy) return;
        var unpacker = FindUnpacker();
        if (unpacker is null) { launcher.InstallToolMissing(); _launcherPanel?.Render(launcher); return; }
        launcher.BeginInstall(installer, target);
        _launcherPanel?.Render(launcher);
        GD.Print($"ARC-DEV-074 installer unpack start installer={installer} target={target}");
        using var cancel = _installCancel = new CancellationTokenSource();
        GogInstallResult result;
        try
        {
            var stage = (GogInstallStage?)null;
            result = await ViewerEngineTeardown.Work.Track(Task.Run(() => unpacker.UnpackAsync(installer, target, progress =>
            {
                // Progress comes from the tool's reader threads: the screen is updated on the main thread, the log line only at a stage change.
                if (stage != progress.Stage) { stage = progress.Stage; GD.Print($"ARC-DEV-074 installer unpack stage={progress.Stage} files={progress.FilesTotal} bytes={progress.BytesTotal}"); }
                Callable.From(() =>
                {
                    if (_launcher != launcher || !launcher.Busy) return;
                    launcher.InstallProgress(progress);
                    _launcherPanel?.Render(launcher);
                }).CallDeferred();
            }, cancel.Token)));
        }
        catch (OperationCanceledException) { result = new(GogInstallStatus.Cancelled); }
        catch (Exception error)
        {
            // Whatever escapes must still end the busy state, or Play and the folder buttons stay off for good.
            result = new(GogInstallStatus.ExtractFailed, error.GetType().Name + ": " + error.Message);
        }
        finally { _installCancel = null; }
        GD.Print($"ARC-DEV-074 installer unpack result status={result.Status} detail={result.Detail ?? "none"} folder={result.Folder?.Path ?? "none"}");
        if (_launcher != launcher) return; // the screen closed (Play cannot run while busy, so this is a quit)
        launcher.InstallDone(result);
        if (result.Folder is { } folder) PrintGameFolder("unpacked", folder);
        _launcherPanel?.Render(launcher);
    }

    /// <summary>ARC-UI-2771: the stored window mode applies at the start (fullscreen is the default of a first start). An automated run keeps its window as
    /// it is, so a smoke never goes fullscreen.</summary>
    private void ApplyStoredWindowMode(LauncherDisplay display)
    {
        if (ViewerAutomatedStorage.Automated) return;
        var fullscreen = display.WindowMode == LauncherWindowMode.Fullscreen;
        ApplyMonitor(display.Monitor); // before the mode: fullscreen takes the monitor the window is on, and leaves back to that place
        if (_monitorMove is null) ViewerWindowMode.Set(GetWindow(), fullscreen ? KindOf(display) : null); // a move under way ends in fullscreen by itself
        GD.Print($"ARC-UI-2771 window mode applied={(fullscreen ? "fullscreen" : "windowed")} {ViewerWindowMode.Describe(GetWindow())}");
    }

    /// <summary>ARC-UI-5789: puts the window on the chosen monitor. The system's choice, and a monitor that is not attached, leave the window
    /// where it is; the stored choice is never changed here.</summary>
    private void ApplyMonitor(LauncherMonitor choice)
    {
        if (ViewerAutomatedStorage.Automated || choice.IsSystem) return;
        var screens = ViewerScreens.Attached();
        var found = LauncherMonitors.Find(choice, screens);
        if (found is not null)
        {
            if (!ViewerWindowMode.IsFullscreen(GetWindow())) ViewerScreens.MoveTo(GetWindow(), found);
            else if (_monitorMove is null && GetWindow().CurrentScreen != found.Number) _monitorMove = MoveFullscreenAsync(found);
        }
        GD.Print($"ARC-UI-5789 monitor attached={screens.Count} chosen={(found is null ? "not attached, the system's choice" : (found.Number + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))} "
                 + $"window={GetWindow().Position}+{GetWindow().Size} usable={found?.Usable}");
    }

    /// <summary>ARC-UI-5789: a fullscreen window changes its monitor (Play or Reset on the launcher screen): it leaves fullscreen, waits for the
    /// end of the system's transition (macOS takes no move before it), moves and enters fullscreen again. A window that does not leave in time stays
    /// where it is; the next start opens on the monitor.</summary>
    private async Task MoveFullscreenAsync(LauncherScreenInfo screen)
    {
        await Task.Yield(); // the field is set before any of this runs
        var window = GetWindow();
        try
        {
            var start = Time.GetTicksMsec();
            var left = ViewerScreens.LeaveFullscreen(window);
            // One frame more than the end of the transition: the engine's own handling of it has run by then.
            do await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            while (!left.IsCompleted && Time.GetTicksMsec() - start < MonitorMoveLimitMsec && !_exiting);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (_exiting) return;
            if (left.IsCompleted) ViewerScreens.MoveTo(window, screen);
            GD.Print($"ARC-UI-5789 fullscreen move left={left.IsCompleted} after={Time.GetTicksMsec() - start}ms wanted={screen.Number + 1} now={window.CurrentScreen + 1} "
                     + $"window={window.Position}+{window.Size}");
            ViewerWindowMode.Set(window, KindOf(_launcherSettings.Display));
            GD.Print($"ARC-UI-5789 fullscreen again {ViewerWindowMode.Describe(window)}");
        }
        catch (Exception error) when (error is not OperationCanceledException) { GD.PrintErr($"ARC-UI-5789 fullscreen move FAILED: {error.GetType().Name}: {error.Message}"); }
        finally { ViewerScreens.EndLeaveFullscreen(); _monitorMove = null; }
    }

    /// <summary>ARC-UI-2771, ARC-UI-6650: F11 (between a window and the kind of fullscreen chosen last) and the launcher's window line switch the window, and the choice is stored as the display at the next start.
    /// An automated run stores nothing, and its launcher line leaves the window alone.</summary>
    private void SwitchWindowMode(bool? fullscreen, LauncherFullscreenKind? chosen = null)
    {
        // ARC-UI-5789: the window is between two modes for a moment; the pressed button goes back to the choice that stands.
        if (_monitorMove is not null) { LauncherChange(_ => { }); return; }
        var window = GetWindow();
        var now = fullscreen ?? !ViewerWindowMode.IsFullscreen(window);
        var mode = now ? LauncherWindowMode.Fullscreen : LauncherWindowMode.Windowed;
        var display = _launcherSettings.Display with { WindowMode = mode, Kind = chosen ?? _launcherSettings.Display.Kind };
        _launcherSettings = _launcherSettings with { Display = display }; // the choice of this run, also when the file refuses it
        if (_launcher is not null) LauncherChange(launcher => launcher.SetWindowMode(mode, display.Kind));
        if (fullscreen is null || !ViewerAutomatedStorage.Automated) ViewerWindowMode.Set(window, now ? KindOf(display) : null);
        if (ViewerAutomatedStorage.Automated || LauncherSettingsPath() is not { } path) return;
        // The file is read again, so another run's stored folder, rules and flags are kept (one field changes).
        var saved = LauncherSettingsFile.Save(path, LauncherSettingsFile.Load(path).Settings with { Display = display });
        GD.Print($"ARC-UI-2771 window mode stored={(now ? "fullscreen" : "windowed")} save={saved} {ViewerWindowMode.Describe(window)}");
    }

    private static LauncherFullscreenKind KindOf(LauncherDisplay display) => ViewerFullscreen.Kind(display.Kind, OS.GetName());

    /// <summary>The game opens in fullscreen when that is the choice, also after an Escape. It never leaves fullscreen: a window the player made
    /// fullscreen with the system's own button stays so. (ARC-UI-6650)</summary>
    private void ReturnToFullscreen()
    {
        if (ViewerAutomatedStorage.Automated || _monitorMove is not null || _launcherSettings.Display.WindowMode != LauncherWindowMode.Fullscreen) return;
        if (!ViewerWindowMode.IsFullscreen(GetWindow())) ViewerWindowMode.Set(GetWindow(), KindOf(_launcherSettings.Display));
        GD.Print($"ARC-UI-6650 window mode for the game {ViewerWindowMode.Describe(GetWindow())}");
    }

    /// <summary>Escape outside a game shows the desktop until Play or the next start; the player's choice stays as it is. (ARC-UI-6650)</summary>
    private void LeaveFullscreenForNow()
    {
        if (_monitorMove is not null) return;
        ViewerWindowMode.Set(GetWindow(), null);
        GD.Print($"ARC-UI-6650 window mode left with Escape, not stored {ViewerWindowMode.Describe(GetWindow())}");
    }

    private void LauncherPlay()
    {
        if (_launcher is not { } launcher) return;
        if (launcher.Play() is not { } settings) { _launcherPanel?.Render(launcher); return; }
        var path = LauncherSettingsPath();
        var saved = path is null ? null : (LauncherSettingsSaveStatus?)LauncherSettingsFile.Save(path, settings);
        // A refused or failed save does not stop the start: the chosen folder and rules apply to it.
        GD.Print($"ARC-UI-014 launcher play folder={settings.GameRoot} rules={RuleModeNames.Name(settings.Rules)} showAtStart={settings.ShowAtStart} "
                 + $"debugMode={settings.DebugMode} skipStartupMovies={settings.SkipStartupMovies} hdTextFont={HdTextFontChoices.Name(settings.HdTextFont)} hdPlaceFonts={settings.HdPlaceFonts} save={saved?.ToString() ?? "skipped (automated run)"}");
        _launcherSettings = settings;
        ApplyMonitor(settings.Display.Monitor);
        ReturnToFullscreen();
        // ARC-RENDER-3420: the restarted game reads the setting from the file, so a start that could not save it goes on in this process.
        _renderThreadWanted = settings.SeparateRenderThread && saved == LauncherSettingsSaveStatus.Saved;
        // ARC-DEV-069: the screen stays open (busy) while the game data is checked and, on a first start, prepared; it closes when the game starts.
        _steamWatchAtPlay = _steamWatchCancel is { IsCancellationRequested: false };
        _steamWatchCancel?.Cancel(); // ARC-DEV-3519: its archive check must not go on behind the game
        _ = PrepareAndStartAsync(launcher.Folder!, launcher, null);
    }

    /// <summary>ARC-RENDER-3420: when the start wants the separate rendering thread and this process was not restarted for it, quits and
    /// starts the game again with the engine's option; true when it does. The engine reads its thread model only at its start. A game that is
    /// closing, or asks the quit question (a close request while the start waited), goes on in this process.</summary>
    private bool RestartForRenderThread()
    {
        var driver = RenderingServer.GetCurrentRenderingDriverName();
        if (_renderThreadWanted && RenderThreadRestart.Ignored(OperatingSystem.IsMacOS(), driver))
            GD.Print("ARC-DEV-4696 separate rendering thread not applied: macOS Metal");
        if (_exiting || QuitAsking) return false;
        // A start from sources runs on the editor binary, which needs its project folder again.
        var project = OS.HasFeature("editor") ? ProjectSettings.GlobalizePath("res://") : null;
        if (RenderThreadRestart.Child(_renderThreadWanted, _renderThreadRestarted, ViewerAutomatedStorage.Automated, OperatingSystem.IsMacOS(),
                RenderingServer.GetCurrentRenderingMethod(), driver, EngineArgumentsForRestart(), OS.GetCmdlineUserArgs(), project) is not { } arguments) return false;
        GD.Print($"ARC-RENDER-3420 restarting for the separate rendering thread arguments=[{string.Join(' ', arguments)}]");
        OS.SetRestartOnExit(true, arguments);
        GetTree().Quit();
        return true;
    }

    /// <summary>ARC-DEV-3479: the engine arguments for the restarted process: those the engine reports plus the options it consumed itself
    /// (<c>--remote-debug</c> among them, without which the restarted game holds no connection to the editor's debugger), read from the
    /// process's real command line. On macOS that line comes from <c>sysctl KERN_PROCARGS2</c>; elsewhere it is not read.</summary>
    private static string[] EngineArgumentsForRestart()
    {
        var reported = OS.GetCmdlineArgs();
        var real = OperatingSystem.IsMacOS() ? LauncherProcessArguments.Mac() : [];
        return reported.Concat(RenderThreadRestart.Consumed(real, reported)).ToArray();
    }

    /// <summary>ARC-DEV-069: the folder where the prepared game data lives: beside the launcher settings (an automated run without a test path uses
    /// its isolated folder), never in the game folder.</summary>
    private string PrototypeCacheRoot()
    {
        var settings = LauncherSettingsPath();
        return System.IO.Path.Combine(settings is null ? ViewerAutomatedStorage.Folder() : System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(settings))!, "prototypes");
    }

    /// <summary>ARC-DEV-069: before the game starts on <paramref name="folder"/>, makes sure its prototype files exist: the installation's own, a cache
    /// built from the player's <c>Arcanum.exe</c> on an earlier start, or (the first start only, about half a minute) built now off the main thread
    /// with its progress on <paramref name="launcher"/> or the status line. Success mounts the cache for every reader and starts the game; a failure
    /// leaves (or opens, through <paramref name="reopen"/>) the launcher screen with the reason.</summary>
    private Task PrepareAndStartAsync(GameFolderCheck folder, LauncherScreen? launcher, Func<LauncherScreen>? reopen)
        => _prepareTask = PrepareAndStartCoreAsync(folder, launcher, reopen);

    private async Task PrepareAndStartCoreAsync(GameFolderCheck folder, LauncherScreen? launcher, Func<LauncherScreen>? reopen)
    {
        try
        {
            if (launcher is not null) { launcher.BeginPrototypes(); _launcherPanel?.Render(launcher); }
            else ShowStatus("Diagnostic mode unresolved | loading stage=GameData | " + LauncherScreen.Describe(new PrototypeProvisionProgress(PrototypeProvisionStage.Checking)));
            using var cancel = _installCancel = new CancellationTokenSource();
            PrototypeProvisionResult result;
            // A progress line posted by the build thread can run after the result was handled: it is dropped once the run is over.
            var finished = false;
            try
            {
                var stage = (PrototypeProvisionStage?)null;
                result = await ViewerEngineTeardown.Work.Track(Task.Run(() => ProvidePrototypes(folder, progress =>
                {
                    // Progress comes from the build's thread: the screen is updated on the main thread, the log line only at a stage change.
                    if (stage != progress.Stage) { stage = progress.Stage; GD.Print($"ARC-DEV-069 prototypes stage={progress.Stage}"); }
                    Callable.From(() =>
                    {
                        if (finished) return;
                        if (launcher is not null) { if (_launcher != launcher) return; launcher.PrototypesProgress(progress); _launcherPanel?.Render(launcher); }
                        else ShowStatus("Diagnostic mode unresolved | loading stage=GameData | " + LauncherScreen.Describe(progress));
                    }).CallDeferred();
                }, cancel.Token)));
            }
            catch (OperationCanceledException) { result = new(PrototypeProvisionStatus.Cancelled); }
            catch (Exception error)
            {
                // Whatever escapes must still end the busy state, or Play and the folder buttons stay off for good.
                result = new(PrototypeProvisionStatus.BuildFailed, Detail: error.GetType().Name + ": " + error.Message);
            }
            finally { finished = true; _installCancel = null; }
            GD.Print($"ARC-DEV-069 prototypes status={result.Status} files={result.Files} mapFiles={result.MapFiles} cache={result.MountFolder ?? "none"} detail={result.Detail ?? "none"}");
            if (launcher is not null && _launcher != launcher) return; // the screen closed (a quit)
            if (result.Succeeded)
            {
                ReturnToFullscreen(); // Escape works while the game data is prepared too
                if (_monitorMove is { } move) await move; // ARC-UI-5789: the game opens (or restarts) once the window is on its monitor
                if (_exiting || launcher is not null && _launcher != launcher) return; // a quit during the move
                PrototypeCacheMount.Use(result.MountFolder);
                if (launcher is not null) { _launcher = null; _launcherPanel?.CloseView(); }
                // ARC-RENDER-3420: only now, so a first start's preparation of the game data shows its progress and can be cancelled.
                if (RestartForRenderThread()) return;
                if (launcher is null) _startUpdate?.Look(this, _launcherSettings.LookForUpdates); // the launcher screen has a look of its own (ARC-DEV-6423)
                StartFromLauncher(folder);
                return;
            }
            launcher ??= reopen?.Invoke();
            if (launcher is null)
            {
                ShowFailure($"Diagnostic mode unresolved | failure stage=GameData code={result.Status} | {LauncherScreen.Describe(result)} | terrain 0/0/0 | static census 0/admitted 0/outside-scope 0");
                if (_nativeSmoke) GetTree().Quit(1);
                return;
            }
            launcher.PrototypesDone(result);
            _launcherPanel?.Render(launcher);
            if (_steamWatchAtPlay) StartSteamWatch(resume: true); // the start failed: the watch Play ended goes on
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            GD.PrintErr($"ARC-DEV-069 game data start FAILED: {error.GetType().Name}: {error.Message}");
            ShowFailure("Diagnostic mode unresolved | failure stage=GameData code=StartFailed | terrain 0/0/0 | static census 0/admitted 0/outside-scope 0");
            if (_nativeSmoke) GetTree().Quit(1);
        }
    }

    private PrototypeProvisionResult ProvidePrototypes(GameFolderCheck folder, Action<PrototypeProvisionProgress> progress, CancellationToken cancel)
        => _launcherProvisionForSelfTest is { } stand ? stand(folder, progress, cancel) : PrototypeProvisioner.Provision(folder, PrototypeCacheRoot(), progress, cancel);

    /// <summary>The map-mode start over a ready folder (the launcher's Play, or a start the screen does not show for).</summary>
    private void StartFromLauncher(GameFolderCheck folder)
    {
        // ARC-DEV-050: the stored debug mode joins a --debug-mode flag; neither turns the other off.
        if (_launcherSettings.DebugMode) EnableDebugMode("launcher settings");
        // ARC-UI-3453: the stored choice joins a --skip-startup-movies flag, in the same way.
        if (_launcherSettings.SkipStartupMovies) SkipStartupMovies("launcher settings");
        var arguments = TerrainViewerArguments.ForGameFolder(folder.Inputs!);
        if (_launcherStartForSelfTest is { } stand) { stand(arguments); return; }
        try { StartWithArguments(arguments); }
        catch (ArgumentException)
        {
            ShowFailure("Diagnostic mode unresolved | failure stage=Arguments code=Usage | terrain 0/0/0 | static census 0/admitted 0/outside-scope 0");
        }
    }

    /// <summary>ARC-UI-014: the options window's Rules line, stored in the launcher settings (one owner per file: this store).
    /// The file is read again first and only its rule mode changes, so a folder another run stored since this one started is kept.</summary>
    private protected void SaveLauncherRules()
    {
        var path = LauncherSettingsPath();
        if (path is null)
        {
            _launcherSettings = _launcherSettings with { Rules = _ruleMode };
            GD.Print($"ARC-UI-014 launcher settings rules={RuleModeNames.Name(_ruleMode)} save=skipped (automated run)");
            return;
        }
        var current = LauncherSettingsFile.Load(path);
        var settings = current.Settings with { Rules = _ruleMode };
        var saved = LauncherSettingsFile.Save(path, settings);
        if (saved == LauncherSettingsSaveStatus.Saved) _launcherSettings = settings;
        GD.Print($"ARC-UI-014 launcher settings rules={RuleModeNames.Name(_ruleMode)} save={saved} file={current.Status}");
    }

    private static void PrintGameFolder(string kind, GameFolderCheck check)
        => GD.Print($"ARC-DEV-046 game folder {kind} origin={check.Origin} status={check.Status} detail={check.Detail ?? "none"} path={check.Path}");
}
