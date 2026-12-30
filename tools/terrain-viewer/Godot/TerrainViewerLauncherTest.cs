using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Settings;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>ARC-UI-014 over synthetic folders and a temporary settings file, in the production app with a stand-in for the start:
    /// the first run shows the launcher without a folder (Play off), a non-game folder is named in words, a chosen game folder with
    /// Original and "show at start" is stored by Play; the next start shows it again for "show at start"; the options window's Rules
    /// line writes the file; Reset replaces a newer build's file with the defaults.</summary>
    private static async Task AssertLauncherAsync(Node host)
    {
        var directory = ViewerAutomatedStorage.TempFolder("arc-ui-014-");
        var viewport = new SubViewport { Size = new(800, 600), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var app = new ViewerToolsApp { SelfTestBootstrap = true };
        viewport.AddChild(app); host.AddChild(viewport);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        app.SetProcess(false); app.SetProcessInput(false);
        string summary;
        try { summary = await app.LauncherForSelfTest(directory); }
        finally
        {
            viewport.Free();
            System.IO.Directory.Delete(directory, recursive: true);
        }
        GD.Print($"ARC-UI-014 self-test PASS synthetic launcher ({summary})");
    }
}

public partial class ViewerToolsApp
{
    /// <summary>ARC-DEV-5484: how long the launcher self-test waits for work of another thread (the Steam watch, an unpack, a copy). Wall time,
    /// not frames: a headless run draws about five frames in a millisecond, so 1200 frames were over in about 220 ms, while the watch
    /// needs ten looks and its 200 ms settle period. A good run needs a quarter of a second; the rest is room for a loaded machine.</summary>
    private static readonly TimeSpan LauncherWaitLimit = TimeSpan.FromSeconds(30);

    /// <summary>Lets frames pass until <paramref name="done"/>; after <see cref="LauncherWaitLimit"/> it fails and names <paramref name="what"/>
    /// and the screen's lines, if the screen was ever shown.</summary>
    private async Task LauncherWaitForSelfTest(Func<bool> done, string what, Action<bool, string> require)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done())
        {
            require(clock.Elapsed < LauncherWaitLimit, $"{what} (waited {LauncherWaitLimit.TotalSeconds:0} s): {string.Join(" | ", _launcherPanel?.LinesForSelfTest() ?? [])}");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    internal async Task<string> LauncherForSelfTest(string directory)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("launcher: " + why); }
        var settingsPath = System.IO.Path.Combine(directory, "settings", LauncherSettingsFile.FileName);
        var game = System.IO.Path.Combine(directory, "game");
        foreach (var (name, bytes) in new[] { ("tig.dat", 3), ("arcanum1.dat", 5), ("arcanum2.dat", 7), ("modules/Arcanum.dat", 11) })
        {
            var path = System.IO.Path.Combine(game, name);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllBytes(path, new byte[bytes]);
        }
        var empty = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(directory, "empty")).FullName;
        TerrainViewerArguments? started = null;
        (_launcherPathResolved, _launcherPath, _launcherStartForSelfTest) = (true, settingsPath, arguments => started = arguments);
        _launcherPlatformForSelfTest = new(GameFolderPlatformKind.MacOS, System.IO.Path.Combine(directory, "home"), System.IO.Path.Combine(directory, "Applications"), null, null, _ => null);
        // ARC-UI-5789: made-up monitors, never the machine's own; one is attached until the monitor section.
        IReadOnlyList<LauncherScreenInfo> screens = [LauncherScreenInfo.Create(0, "Built-in Display", 0, 0, 2, new(0, 50, 3024, 1800))];
        _launcherScreensForSelfTest = () => screens;
        string[] Lines() => [.. _launcherPanel!.LinesForSelfTest()];
        LauncherSettings Stored() => LauncherSettingsFile.Load(settingsPath).Settings;
        async Task Start(bool requested) { _launcherRead = null; started = null; await StartFromGameFolderAsync(requested); }
        // ARC-DEV-069: Play prepares the game data off the main thread before it starts; a synthetic folder holds no archives to build from, so
        // the preparation is a stand-in (the installation has its own prototype files) except in its own section below.
        _launcherProvisionForSelfTest = (_, _, _) => new(PrototypeProvisionStatus.Present);
        PrototypeCacheMount.Use(null);
        async Task Play() { _prepareTask = null; _launcherPanel!.PlayForSelfTest(); if (_prepareTask is { } task) await task; }

        // ARC-UI-3432: the whole screen fits 1280x800; a lower viewport scrolls to the end of the help text.
        async Task Layout(string state, bool fits = true)
        {
            var window = (SubViewport)GetViewport();
            var was = window.Size;
            foreach (var size in new Vector2I[] { new(1280, 800), new(800, 600), new(640, 400) })
            {
                window.Size = size;
                _launcherPanel!.ScrollForSelfTest(false);
                for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var (panel, content, view) = _launcherPanel.LayoutForSelfTest();
                var at = $"{state} at {size.X}x{size.Y}: panel {panel}, lines {content}, shown {view}";
                Require(new Rect2(Vector2.Zero, size).Encloses(panel), "the panel stays inside the viewport, " + at);
                Require(!fits || size.Y < 800 || content.X <= view.X + 1 && content.Y <= view.Y + 1 && _launcherPanel.LastLineShownForSelfTest(), "everything shows without scrolling, " + at);
                Require(size.Y > 400 || content.Y > view.Y && !_launcherPanel.LastLineShownForSelfTest(), "a low viewport has more lines than it shows, " + at);
                _launcherPanel.ScrollForSelfTest(true);
                for (var frame = 0; frame < 2; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_launcherPanel.LastLineShownForSelfTest(), "scrolling reaches the end of the help text, " + at);
            }
            window.Size = was;
            _launcherPanel!.ScrollForSelfTest(false);
        }

        await LauncherStartHoldForSelfTest(Require);
        // First run: no file, no candidate: the screen, without a folder, Play off.
        await Start(false);
        Require(_launcher is { Reason: LauncherShowReason.FirstRun } && _launcherPanel!.IsOpen && !_launcherPanel.PlayEnabledForSelfTest && started is null,
            "the first run shows the launcher without a folder: " + string.Join(" | ", Lines()));
        Require(Lines()[2] == "Game folder: none found. Choose the folder of the installed game." && Lines()[3] == "Rules: [Steamwoven] Original",
            "folder and rules lines: " + string.Join(" | ", Lines()));
        _launcherPanel!.ChooseForSelfTest(empty);
        Require(!_launcherPanel.PlayEnabledForSelfTest && Lines()[5].StartsWith("Not a game folder the game can open: no tig.dat here", StringComparison.Ordinal),
            "a non-game folder is named in words: " + Lines()[5]);
        await Play();
        Require(started is null, "Play does nothing without a ready folder");
        // ARC-DEV-3581: how many lines the refused folder's path wraps into depends on the depth of the temporary folder (an export nests it
        // deeper), so that path only has to stay in the panel and scroll; the 1280x800 fit is required of the drive root, refused as well.
        await Layout("a refused temporary folder", fits: false);
        _launcherPanel.ChooseForSelfTest(System.IO.Path.GetPathRoot(empty)!);
        Require(!_launcherPanel.PlayEnabledForSelfTest && Lines()[5].StartsWith("Not a game folder the game can open: no tig.dat here", StringComparison.Ordinal),
            "the drive root is refused in words: " + Lines()[5]);
        await Layout("a refused folder");
        _launcherPanel.ChooseForSelfTest(game);
        _launcherPanel.RulesForSelfTest(RuleMode.Original);
        _launcherPanel.ShowAtStartForSelfTest(true);
        // ARC-DEV-050: the debug mode is off until ticked; it is stored at once and Play turns the run's debug mode on.
        Require(Lines()[6] == "Debug mode: off", "the debug mode is off by default: " + Lines()[6]);
        _launcherPanel.DebugModeForSelfTest(true);
        // ARC-RENDER-3420: off until ticked; stored at once (an automated run never restarts for it).
        Require(Lines()[12] == "Separate rendering thread: off", "the separate rendering thread is off by default: " + Lines()[12]);
        _launcherPanel.RenderThreadForSelfTest(true);
        Require(Lines()[12] == "Separate rendering thread: on", "the separate rendering thread is ticked: " + Lines()[12]);
        // ARC-UI-3453: off until ticked; stored at once, and the run skips the start-up movies.
        Require(Lines()[13] == "Skip start-up movies: off", "the start-up movies play by default: " + Lines()[13]);
        _launcherPanel.SkipStartupMoviesForSelfTest(true);
        Require(Lines()[13] == "Skip start-up movies: on", "the start-up movies option is ticked: " + Lines()[13]);
        // Every choice is stored when it is made; the folder waits for Play. (ARC-UI-6743)
        _launcherPanel.HoldToQuitForSelfTest(false);
        Require(Stored() is { Rules: RuleMode.Original, ShowAtStart: true, DebugMode: true, SeparateRenderThread: true, SkipStartupMovies: true, HoldToQuit: false, GameRoot: null } && !_launcherSettings.HoldToQuit,
            "each choice is stored at once, and the folder is not: " + Stored());
        _launcherPanel.HoldToQuitForSelfTest(true);
        Require(Stored().HoldToQuit, "and changed back at once");
        // ARC-UI-4332: the HD text font is Alegreya SemiBold until chosen; the choice is stored at once and Play keeps it.
        _launcherPanel.HdTextFontForSelfTest(HdTextFontChoice.YrsaSemiBold);
        Require(Stored().HdTextFont == HdTextFontChoice.YrsaSemiBold && Stored().GameRoot is null, "the HD text font is stored at once, and nothing else is: " + Stored());
        var skipBefore = _startupMoviesSkip;
        var debugBefore = DebugMode;
        Require(_launcherPanel.PlayEnabledForSelfTest && Lines()[3] == "Rules: Steamwoven [Original]" && Lines()[4] == "Show at every start: on"
                && Lines()[6] == "Debug mode: on", "a game folder, Original, show at start and debug mode: " + string.Join(" | ", Lines()));
        await Play();
        Require(DebugMode && Stored().DebugMode, "Play stored the debug mode and turned it on");
        Require(Stored().SeparateRenderThread, "Play stored the separate rendering thread");
        Require(Stored().HdTextFont == HdTextFontChoice.YrsaSemiBold, "Play kept the HD text font: " + Stored().HdTextFont);
        DebugMode = debugBefore;
        Require(Stored().SkipStartupMovies && _startupMoviesSkip == "launcher settings", "Play stored the skip of the start-up movies and applied it");
        _startupMoviesSkip = skipBefore;
        Require(started?.GameRoot is { } root && System.IO.Path.GetFullPath(root) == System.IO.Path.GetFullPath(game) && !_launcherPanel.IsOpen,
            "Play started the chosen folder's map mode: " + started?.GameRoot);
        var stored = Stored();
        Require(stored is { Rules: RuleMode.Original, ShowAtStart: true, GameIdentity: not null } && stored.GameRoot == started!.GameRoot,
            "Play stored the folder, its identity, the rules and show at start");

        // The next start: the stored folder with "show at start" shows the screen again; Play opens it.
        await Start(false);
        Require(_launcher is { Reason: LauncherShowReason.ShowAtStart, CanPlay: true } && Lines()[3] == "Rules: Steamwoven [Original]", "show at start: " + string.Join(" | ", Lines()));
        _launcherPanel.ShowAtStartForSelfTest(false);
        await Play();
        Require(started is not null && !Stored().ShowAtStart, "Play with show at start off");
        await Start(false);
        Require(started is not null && _launcher is null && !_launcherPanel.IsOpen, "a stored unchanged folder goes straight to the start");
        await Start(true);
        Require(_launcher is { Reason: LauncherShowReason.Requested } && started is null, "--launcher or Shift opens it on request");

        // The options window's Rules line writes the same file.
        var balance = RuleOptions.Standard.With(RuleOptions.BuyPrice, 150);
        Require(LauncherSettingsFile.Save(LauncherSettingsPath()!, Stored() with { RuleOptions = balance }) == LauncherSettingsSaveStatus.Saved, "an option stored in the file");
        _ruleMode = RuleMode.Steamwoven;
        SaveLauncherRules();
        Require(Stored() is { Rules: RuleMode.Steamwoven, GameRoot: not null } && Stored().RuleOptions.Equals(balance), "the Rules line stored Steamwoven and kept the folder and the options");

        // ARC-DEV-074: install from the GOG installer over a stand-in for innoextract (the real one runs in the opt-in Session test).
        await Start(true);
        var installer = System.IO.Path.Combine(directory, "setup_synthetic.exe");
        System.IO.File.WriteAllBytes(installer, [1, 2, 3]);
        var unpacked = System.IO.Path.Combine(directory, "unpacked");
        _launcherUnpackerForSelfTest = () => null;
        _launcherPanel!.InstallRequestForSelfTest();
        Require(Lines()[5].Contains("innoextract", StringComparison.Ordinal) && Lines()[7] == "Installer: idle, install on",
            "without the tool the screen says how to get it: " + Lines()[5]);
        byte[] exe = [1, 2, 3, 4, 5];
        var blockExtract = false;
        GogToolRunner stand = async (tool, arguments, onLine, cancel) =>
        {
            List<string> lines = [];
            void Emit(string line) { lines.Add(line); onLine(line); }
            (string Name, byte[] Bytes)[] files = [("tig.dat", [1, 2, 3]), ("arcanum1.dat", [1]), ("arcanum2.dat", [1]), ("modules/Arcanum.dat", [1]), ("Arcanum.exe", exe)];
            switch (arguments[0])
            {
                case "--gog-game-id": Emit("GOG.com game ID is " + GameFolderLocator.GogProductId); break;
                case "--list": foreach (var (name, bytes) in files) Emit($"{bytes.Length} {name}"); break;
                case "--test": foreach (var (name, _) in files) Emit($" - \"{name}\""); break;
                default:
                    if (blockExtract) { try { await Task.Delay(System.Threading.Timeout.Infinite, cancel); } catch (OperationCanceledException) { } return new(-1, lines); }
                    var target = arguments[arguments.ToList().IndexOf("--output-dir") + 1];
                    foreach (var (name, bytes) in files)
                    {
                        var path = System.IO.Path.Combine(target, name);
                        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                        System.IO.File.WriteAllBytes(path, bytes);
                        Emit($" - \"{name}\"");
                    }
                    break;
            }
            return new(0, lines);
        };
        var options = new GogInstallOptions { ExpectedExeSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(exe)).ToLowerInvariant(), FreeSpace = _ => long.MaxValue };
        _launcherUnpackerForSelfTest = () => new GogInstallerUnpacker("/stub/innoextract", stand, options);
        Task Idle() => LauncherWaitForSelfTest(() => !_launcher!.Busy, "the unpack did not end", Require);
        var folderBefore = _launcher!.Folder?.Path;
        _launcherPanel.InstallForSelfTest(installer, unpacked);
        Require(_launcher is { Busy: true, CanPlay: false } && Lines()[7] == "Installer: unpacking, install off, cancel shown" && !_launcherPanel.PlayEnabledForSelfTest,
            "while unpacking Play and the install button are off: " + string.Join(" | ", Lines()));
        _launcherPanel.ChooseForSelfTest(game);
        await Play();
        Require(started is null && _launcher!.Folder?.Path == folderBefore, "no folder is chosen and Play does nothing while unpacking");
        await Idle();
        Require(_launcher is { Busy: false, CanPlay: true } && _launcher.Folder?.Path == unpacked
                && Lines()[5].StartsWith("Unpacked the GOG installer into", StringComparison.Ordinal) && Lines()[7] == "Installer: idle, install on",
            "the unpacked folder is chosen: " + string.Join(" | ", Lines()));
        await Play();
        Require(started?.GameRoot is { } unpackedRoot && System.IO.Path.GetFullPath(unpackedRoot) == unpacked && Stored().GameRoot == started.GameRoot,
            "Play opens and stores the unpacked folder: " + started?.GameRoot);
        // A folder with files in it is refused in words and nothing changes; a cancel stops the tool.
        await Start(true);
        _launcherPanel.InstallForSelfTest(installer, unpacked);
        await Idle();
        Require(Lines()[5].StartsWith("Choose a new or empty folder", StringComparison.Ordinal), "a used folder is refused: " + Lines()[5]);
        blockExtract = true;
        var cancelled = System.IO.Path.Combine(directory, "cancelled");
        _launcherPanel.InstallForSelfTest(installer, cancelled);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _launcherPanel.CancelInstallForSelfTest();
        await Idle();
        Require(Lines()[5].StartsWith("Unpacking was cancelled.", StringComparison.Ordinal) && _launcher!.Folder?.Path != cancelled, "a cancel is named: " + Lines()[5]);
        _launcherUnpackerForSelfTest = null;

        await LauncherSteamForSelfTest(directory, settingsPath, Require, Start, Play, () => started);
        await StartUpdateForSelfTest(directory, settingsPath, Require, Start, Play, () => started is not null);

        // ARC-DEV-069: an installation without prototype files is prepared on the first Play, off the main thread, with its progress on the screen.
        await Start(true);
        _launcherPanel!.ChooseForSelfTest(game);
        var cache = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(directory, "cache-stand-in")).FullName;
        var release = new ManualResetEventSlim();
        _launcherProvisionForSelfTest = (_, progress, cancel) =>
        {
            progress(new(PrototypeProvisionStage.Building));
            progress(new(PrototypeProvisionStage.Building, 312, PrototypeProvisioner.InstalledFileCount));
            try { release.Wait(cancel); }
            catch (OperationCanceledException) { return new(PrototypeProvisionStatus.Cancelled); }
            return new(PrototypeProvisionStatus.Built, cache, Files: PrototypeProvisioner.InstalledFileCount);
        };
        started = null; _prepareTask = null;
        _launcherPanel.PlayForSelfTest();
        await LauncherWaitForSelfTest(() => _launcher?.Notice?.Contains("312/1423", StringComparison.Ordinal) ?? false, "the preparation's progress did not arrive", Require);
        Require(_launcher is { Busy: true, Preparing: true, CanPlay: false } && !_launcherPanel.PlayEnabledForSelfTest && started is null && _launcherPanel.IsOpen
                && Lines()[5].StartsWith("Preparing the game data from your Arcanum.exe (first start only", StringComparison.Ordinal)
                && Lines()[7] == "Installer: unpacking, install off, cancel shown" && _launcherPanel.CancelTextForSelfTest() == "Cancel",
            "while the game data is prepared the screen is busy with the progress and a Cancel: " + string.Join(" | ", Lines()));
        Require(!Lines()[5].Contains("run Arcanum.exe", StringComparison.OrdinalIgnoreCase) && !Lines()[5].Contains("start Arcanum.exe", StringComparison.OrdinalIgnoreCase),
            "the screen never tells the player to run the original");
        _launcherPanel.CancelInstallForSelfTest();
        await _prepareTask!;
        Require(_launcher is { Busy: false, CanPlay: true } && Lines()[5].StartsWith("Preparing the game data was cancelled", StringComparison.Ordinal) && started is null
                && PrototypeCacheMount.Folder is null, "a cancel is named, the screen stays open and nothing is mounted: " + Lines()[5]);
        _launcherProvisionForSelfTest = (_, _, _) => new(PrototypeProvisionStatus.UnverifiedExecutable);
        await Play();
        Require(_launcher is { Busy: false, CanPlay: true } && started is null && Lines()[5].Contains("not the retail 1.0.7.4 one", StringComparison.Ordinal)
                && !Lines()[5].Contains("run Arcanum.exe", StringComparison.OrdinalIgnoreCase), "an executable that cannot be built from is named: " + Lines()[5]);
        _launcherProvisionForSelfTest = (_, progress, cancel) =>
        {
            progress(new(PrototypeProvisionStage.Storing, 1423, 1423));
            return new(PrototypeProvisionStatus.Cached, cache, Files: PrototypeProvisioner.InstalledFileCount);
        };
        await Play();
        Require(started?.GameRoot is { } preparedRoot && System.IO.Path.GetFullPath(preparedRoot) == System.IO.Path.GetFullPath(game) && !_launcherPanel.IsOpen
                && PrototypeCacheMount.Folder == cache, "a prepared folder starts the game with its cache mounted: " + started?.GameRoot);
        // A stored folder goes straight on through the same preparation; a failure opens the screen with the reason.
        _launcherProvisionForSelfTest = (_, _, _) => new(PrototypeProvisionStatus.NoExecutable);
        await Start(false);
        Require(_launcher is { Reason: LauncherShowReason.Requested, Busy: false } && started is null && Lines()[5].Contains("which was not found", StringComparison.Ordinal),
            "a stored folder that cannot be prepared opens the screen: " + string.Join(" | ", Lines()));
        _launcherProvisionForSelfTest = (_, _, _) => new(PrototypeProvisionStatus.Present);
        await Play();
        Require(started is not null && PrototypeCacheMount.Folder is null, "an installation with its own files mounts no cache");
        _launcherProvisionForSelfTest = null;

        _launcherProvisionForSelfTest = (_, _, _) => new(PrototypeProvisionStatus.Present);
        // Reset keeps the stored game folder: without Play the next start opens the game and is no first run. (ARC-UI-6743)
        await Start(true);
        _launcherPanel.DebugModeForSelfTest(true);
        _launcherPanel.ResetForSelfTest();
        var kept = Stored();
        Require(kept is { DebugMode: false, GameRoot: { } left } && System.IO.Path.GetFullPath(left) == System.IO.Path.GetFullPath(game), "Reset leaves the game folder stored: " + kept);
        _launcher = null; // Quit ends the program with the screen
        _launcherPanel.CloseView();
        await Start(false);
        Require(started is not null && _launcher is null, "the start after Reset and Quit goes straight to the game");
        // Reset replaces even a newer build's file with the defaults.
        System.IO.File.WriteAllText(settingsPath, "launcher={\"schema\":2,\"gameRoot\":\"/x\"}\n");
        await Start(true);
        _launcherPanel.ShowAtStartForSelfTest(true);
        Require(Lines()[4] == "Show at every start: on" && Lines()[5].StartsWith("This choice is for this start only", StringComparison.Ordinal) && _launcher!.Trouble == LauncherTrouble.Settings,
            "a choice the file refuses is named and holds: " + string.Join(" | ", Lines()));
        _launcherPanel.ChooseForSelfTest(game);
        await Play();
        Require(started is not null && System.IO.File.ReadAllText(settingsPath) == "launcher={\"schema\":2,\"gameRoot\":\"/x\"}\n", "Play never overwrites a newer build's launcher object");
        await Start(true);
        Require(_launcher!.FileStatus == LauncherSettingsReadStatus.OtherSchema && Lines()[1].Contains("newer build's", StringComparison.Ordinal), "the newer file is named");
        _launcherPanel.ResetForSelfTest();
        Require(LauncherSettingsFile.Load(settingsPath) is { Status: LauncherSettingsReadStatus.Read } reset && reset.Settings == LauncherSettings.Defaults
                && Lines()[5] == "Settings reset to the defaults.", "Reset wrote the defaults over it: " + Lines()[5]);

        // ARC-UI-5789: the monitor list is hidden with one monitor, lists two by name, and the choice is stored at once; a monitor taken away stays
        // chosen and stored, and Reset keeps it.
        Require(Lines()[19] == "Monitor: hidden", "one monitor: " + Lines()[19]);
        var two = screens = [screens[0], LauncherScreenInfo.Create(1, "DELL U2720Q", 3024, 0, 2, new(3024, 50, 3840, 2110))];
        await Start(true);
        Require(_launcherPanel.MonitorsForSelfTest().SequenceEqual([LauncherMonitors.SystemText, "Built-in Display", "DELL U2720Q"]) && Lines()[19] == "Monitor: " + LauncherMonitors.SystemText,
            "two monitors: " + string.Join(" | ", _launcherPanel.MonitorsForSelfTest()));
        _launcherPanel.MonitorForSelfTest(2);
        Require(Lines()[19] == "Monitor: DELL U2720Q" && Stored().Display.Monitor == two[1].Choice, "the choice shows and is stored at once: " + Lines()[19]);
        _launcherPanel.ChooseForSelfTest(game);
        await Play();
        Require(started is not null && Stored().Display.Monitor == two[1].Choice, "Play kept the monitor: " + Stored().Display);
        screens = [two[0], LauncherScreenInfo.Create(1, "LG", 3024, 0, 2, new(3024, 50, 3840, 2110))];
        await Start(true);
        Require(Lines()[19] == "Monitor: DELL U2720Q (not attached)", "a monitor taken away stays chosen: " + Lines()[19]);
        await Play();
        Require(Stored().Display.Monitor == two[1].Choice, "and stays stored");
        screens = two;
        await Start(true);
        var monitorAndFonts = LauncherSettings.DefaultsKeeping(Stored());
        _launcherPanel.ResetForSelfTest();
        var afterReset = Stored();
        Require(afterReset.GameIdentity!.SameAs(monitorAndFonts.GameIdentity), "Reset keeps the identity of the folder"); // two reads give two lists of archives
        Require(monitorAndFonts.Display.Monitor == two[1].Choice && afterReset with { GameIdentity = null } == monitorAndFonts with { GameIdentity = null } && Lines()[19] == "Monitor: DELL U2720Q", "Reset keeps the monitor: " + Lines()[19]);
        GD.Print("ARC-UI-5789 launcher monitors: one hidden, two listed, stored at once, kept when taken away and by Reset");

        // The window line: the system's own fullscreen by default, each choice shown and stored by Play, Reset gives the default back;
        // an automated run's own window stays as it is. (ARC-UI-6650)
        string[] windowLines = ["Window: Fullscreen", "Window: Fullscreen (Windowed)", "Window: Windowed"];
        var ownLine = windowLines[ViewerFullscreen.Line(LauncherDisplay.Default, OS.GetName())];
        Require(Lines()[21] == ownLine, "fullscreen is the default: " + Lines()[21]);
        Require(_launcherPanel.WindowFocusForSelfTest() == ("Window0", nameof(RuleMode.Original)), "keys and the pad reach the line from the rules: " + _launcherPanel.WindowFocusForSelfTest());
        foreach (var (line, chosen) in new[] { (1, LauncherFullscreenKind.Borderless), (0, LauncherFullscreenKind.Exclusive), (2, LauncherFullscreenKind.Exclusive) })
        {
            _launcherPanel.PressWindowForSelfTest(line);
            Require(Lines()[21] == windowLines[line], "the line shows the choice: " + Lines()[21]);
            _launcherPanel.ChooseForSelfTest(game);
            await Play();
            Require(Stored().Display is { } display && display.Kind == chosen && display.WindowMode == (line == 2 ? LauncherWindowMode.Windowed : LauncherWindowMode.Fullscreen),
                "Play stored the choice, and a window keeps the kind for F11: " + Stored().Display);
            await Start(true);
            Require(Lines()[21] == windowLines[line], "the stored choice is shown: " + Lines()[21]);
        }
        _launcherPanel.ResetForSelfTest();
        Require(Lines()[21] == ownLine && Stored().Display is { WindowMode: LauncherWindowMode.Fullscreen, Kind: null }, "Reset gives the default: " + Lines()[21]);
        GD.Print("ARC-UI-6650 launcher window line: three choices shown and stored, the system's own fullscreen by default and after Reset");

        // ARC-UI-143, ARC-UI-2174: the HD lines on the launcher: defaults Off / Auto / Off, each choice saved at once in the settings file the
        // start reads (the one hd line), shown again by the next launcher, Custom's folder, and Reset leaving them alone. HD Off/On is one value.
        // Without a stored folder, whose long temporary path would take lines of its own from the checks of what fits.
        Require(LauncherSettingsFile.Save(settingsPath, Stored() with { GameRoot = null, GameIdentity = null }) == LauncherSettingsSaveStatus.Saved, "the folder is taken out of the file");
        var hdFolder = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(directory, "hd")).FullName;
        var gameSettingsPath = System.IO.Path.Combine(hdFolder, "game.cfg");
        OS.SetEnvironment(GameSettingsStore.TestVariable, gameSettingsPath);
        // An older file: its visual profile and relit look lines are not read and stay untouched; with no hd line, hd interface decides.
        System.IO.File.WriteAllText(gameSettingsPath, "visual profile=hd\nrelit look=1\n");
        (_gameSettingsStore, _gameSettings) = (null, AreaGameSettings.Defaults);
        try
        {
            string[] HdLines() => [.. Lines()[8..10]];
            await Start(true);
            Require(HdLines().SequenceEqual(["HD: Off", "HD pack: Auto"]) && _launcherPanel.HdEnabledForSelfTest() && Lines()[11] == "World zoom: hidden",
                "the HD lines default to Off, Auto and the world zoom row is hidden while HD is Off (an old visual profile line alone does not turn HD on): " + string.Join(" | ", HdLines()) + " | " + Lines()[11]);
            // The HD line is the launcher's only switch: H over the screen changes nothing, also in a run that may switch. (ARC-UI-6534)
            {
                var (open, generation) = (Lines(), _canvas!.VisualGeneration);
                Require(Lines()[10] == LauncherHdSettings.OffNote, "the note says what Off means: " + Lines()[10]);
                _hdSwitchOffered = true;
                PressH();
                _hdSwitchOffered = false;
                Require(_launcherPanel.IsOpen && _canvas.VisualGeneration == generation && !_gameSettings.HdInterface && Lines().SequenceEqual(open), "H over the launcher changed nothing: " + string.Join(" | ", Lines()));
            }
            Require(Lines().Length == 22 && Lines()[20] == "Screen: hidden" && !Lines().Any(line => line.StartsWith("Generated interface", StringComparison.Ordinal)) && !Lines().Any(line => line.StartsWith("HD graphics", StringComparison.Ordinal) || line.StartsWith("HD interface", StringComparison.Ordinal) || line.StartsWith("HD lighting", StringComparison.Ordinal)),
                "the launcher has one HD row, no HD graphics, HD interface or HD lighting line: " + Lines().Length);
            Require(Lines()[15] == "HD text font: hidden", "the HD text font row is hidden while HD is Off: " + Lines()[15]);
            if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_HD_SHOT") is { Length: > 0 } offShot)
            {
                var offWindow = (SubViewport)GetViewport();
                var offWas = offWindow.Size;
                offWindow.Size = new(1280, 800);
                for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var offImage = offWindow.GetTexture().GetImage();
                Require(offImage.SavePng(System.IO.Path.ChangeExtension(offShot, null) + "-hd-off.png") == Error.Ok, "the HD Off launcher screenshot was not written");
                // ARC-UI-5789: the same screen with one monitor attached, and with two and the list open.
                async Task MonitorShot(string name)
                {
                    for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = offWindow.GetTexture().GetImage();
                    Require(image.SavePng(System.IO.Path.ChangeExtension(offShot, null) + name) == Error.Ok, "a monitor screenshot was not written");
                }
                screens = [two[0]];
                await Start(true);
                await MonitorShot("-monitor-one.png");
                screens = two;
                await Start(true);
                offWindow.GuiEmbedSubwindows = true; // the open list is a window of its own, drawn into the picture only when embedded
                _launcherPanel.OpenMonitorsForSelfTest();
                await MonitorShot("-monitor-two-open.png");
                _launcherPanel.CloseMonitorsForSelfTest();
                offWindow.GuiEmbedSubwindows = false;
                offWindow.Size = offWas;
            }
            _launcherPanel.HdForSelfTest(true);
            Require(Lines()[15].StartsWith("HD text font: ", StringComparison.Ordinal) && Lines()[15] != "HD text font: hidden", "the HD text font row shows with HD On: " + Lines()[15]);
            _launcherPanel.HdTextFontForSelfTest(HdTextFontChoice.GrenzeSemiBold);
            Require(Lines()[15] == "HD text font: Grenze SemiBold", "the choice shows: " + Lines()[15]);
            _launcherPanel.HdPackForSelfTest(HdPackSourceMode.GameFolder);
            Require(HdLines().SequenceEqual(["HD: On", "HD pack: Game"]) && Lines()[11] == "World zoom: Auto", "the choices show and the world zoom row appears with HD On: " + string.Join(" | ", HdLines()) + " | " + Lines()[11]);
            await Layout("HD On with the world zoom row");
            await LauncherUpdateForSelfTest(settingsPath, Require);
            await LauncherHdArchiveForSelfTest(gameSettingsPath, Require);
            await LauncherDoublePressForSelfTest(Require);
            await LauncherQuestionForSelfTest(Require);
            LauncherModelForSelfTest(Require);
            // ARC-UI-4332: a graphics run names a file (ARC_LAUNCHER_HD_SHOT, smoke only) to keep the screen with HD On, the default choice and the drop-down of the HD text font line open.
            if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_HD_SHOT") is { Length: > 0 } hdShot)
            {
                var shotWindow = (SubViewport)GetViewport();
                var shotWas = shotWindow.Size;
                shotWindow.Size = new(1280, 800);
                _launcherPanel.HdTextFontForSelfTest(HdTextFontChoice.Alegreya);
                for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _launcherPanel._pages.Turn(2);
                _launcherPanel._fonts._text.ShowPopup();
                for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var shotImage = GetViewport().GetTexture().GetImage();
                Require(shotImage.SavePng(hdShot) == Error.Ok, "the HD launcher screenshot was not written");
                shotWindow.Size = shotWas;
                _launcherPanel._pages.Turn(0);
                _launcherPanel.HdTextFontForSelfTest(HdTextFontChoice.GrenzeSemiBold);
            }
            _launcherPanel.SteamGuideForSelfTest();
            await SteamStepsFit("HD On with the world zoom row", Require);
            _launcherPanel.SteamGuideForSelfTest();
            Require(new GameSettingsStore(false).Load() is { HdInterface: true, HdPackSource: HdPackSourceMode.GameFolder }, "each choice was saved at once in the one settings file");
            Require(System.IO.File.ReadAllText(gameSettingsPath).Contains("hd=1", StringComparison.Ordinal) && System.IO.File.ReadAllText(gameSettingsPath).Contains("visual profile=hd", StringComparison.Ordinal),
                "the hd line is written and the old lines stay in place");
            // ARC-UI-3142: the generated-interface choice is retired; a file that still holds its line reads without error and the line is ignored (HD On is the Steamwoven interface).
            System.IO.File.AppendAllText(gameSettingsPath, "generated interface=1\n");
            Require(new GameSettingsStore(false).Load() is { HdInterface: true, HdPackSource: HdPackSourceMode.GameFolder }, "an old generated interface line is read and ignored");
            // ARC-UI-3059: the world zoom row (Auto by default, read with HD On): 1x is always offered and is saved at once; a step that does not exist is refused; Auto clears it.
            Require(Lines()[11] == "World zoom: Auto" && _launcherPanel.HdWorldZoomEnabledForSelfTest().Contains("Auto") && _launcherPanel.HdWorldZoomEnabledForSelfTest().Contains("1x"), "the zoom row shows Auto and offers 1x: " + Lines()[11]);
            _launcherPanel.HdWorldZoomForSelfTest(1);
            Require(Lines()[11] == "World zoom: 1x" && new GameSettingsStore(false).Load() is { WorldZoomStep: 1 }
                    && System.IO.File.ReadAllText(gameSettingsPath).Contains("world zoom=1", StringComparison.Ordinal), "1x is saved at once: " + Lines()[11]);
            _launcherPanel.HdWorldZoomForSelfTest(9);
            Require(new GameSettingsStore(false).Load() is { WorldZoomStep: 1 }, "a step that does not exist is refused");
            _launcherPanel.HdWorldZoomForSelfTest(0);
            Require(Lines()[11] == "World zoom: Auto" && System.IO.File.ReadAllText(gameSettingsPath).Contains("world zoom=auto", StringComparison.Ordinal), "Auto is saved at once: " + Lines()[11]);
            // The part of the window: Full width by default, saved at once, another value refused; the row fits with two monitors beside it. (ARC-UI-6535)
            Require(Lines()[19] != "Monitor: hidden", "two monitors are attached here: " + Lines()[19]);
            Require(Lines()[20] == "Screen: Full width", "the screen list shows with HD On: " + Lines()[20]);
            _launcherPanel.HdScreenForSelfTest(HdScreen.Original);
            Require(Lines()[20] == "Screen: Original 4:3" && new GameSettingsStore(false).Load() is { HdScreen: HdScreen.Original }
                    && System.IO.File.ReadAllText(gameSettingsPath).Contains("hd screen=original", StringComparison.Ordinal), "Original 4:3 is saved at once: " + Lines()[20]);
            _launcherPanel.HdScreenForSelfTest((HdScreen)7);
            Require(new GameSettingsStore(false).Load() is { HdScreen: HdScreen.Original }, "a screen that does not exist is refused");
            await Layout("HD On with the screen list");
            if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_HD_SHOT") is { Length: > 0 } screenShot)
            {
                var shotWindow = (SubViewport)GetViewport();
                var shotWas = shotWindow.Size;
                shotWindow.Size = new(1280, 800);
                _launcherPanel.HdTextFontForSelfTest(HdTextFontChoice.Alegreya);
                for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = shotWindow.GetTexture().GetImage();
                Require(image.SavePng(System.IO.Path.ChangeExtension(screenShot, null) + "-screen-43.png") == Error.Ok, "the picture with Original 4:3 was not written");
                _launcherPanel.HdTextFontForSelfTest(HdTextFontChoice.GrenzeSemiBold);
                shotWindow.Size = shotWas;
            }
            _launcherPanel.HdScreenForSelfTest(HdScreen.Full);
            Require(Lines()[20] == "Screen: Full width" && new GameSettingsStore(false).Load() is { HdScreen: HdScreen.Full }, "Full width again: " + Lines()[20]);
            await LauncherEffectsForSelfTest(gameSettingsPath, Require);
            await LauncherFontsForSelfTest(Require);
            // The next launcher shows what was saved, and the start's own reading finds the same values.
            _gameSettings = AreaGameSettings.Defaults;
            await Start(true);
            Require(HdLines().SequenceEqual(["HD: On", "HD pack: Game"]), "the next launcher shows the saved choices: " + string.Join(" | ", HdLines()));
            ConfigureGameSettings();
            Require(_gameSettings is { HdInterface: true, HdPackSource: HdPackSourceMode.GameFolder }, "the start reads the launcher's choices");
            // Custom asks for a folder: with no dialog (an automated run) the note names the setting; the chosen folder is saved with the source.
            _launcherPanel.HdPackForSelfTest(HdPackSourceMode.Custom);
            Require(Lines()[10].Contains("no folder dialog here", StringComparison.Ordinal), "Custom without a dialog names the setting: " + Lines()[10]);
            LauncherHdPackFolderForSelfTest(hdFolder);
            Require(new GameSettingsStore(false).Load() is { HdPackSource: HdPackSourceMode.Custom, HdPackPath: { } custom } && custom == hdFolder && Lines()[9] == "HD pack: Custom", "the chosen folder is saved with Custom");
            LauncherHdPackFolderForSelfTest(System.IO.Path.Combine(hdFolder, "missing"));
            Require(Lines()[10].EndsWith("| that folder cannot be used", StringComparison.Ordinal) && new GameSettingsStore(false).Load().HdPackPath == hdFolder, "a missing folder is refused and the saved one stays");
            _launcherPanel.HdForSelfTest(false);
            Require(Lines()[8] == "HD: Off" && Lines()[20] == "Screen: hidden" && Lines()[11] == "World zoom: hidden"
                    && new GameSettingsStore(false).Load() is { HdInterface: false }, "HD Off is saved and hides the world zoom row");
            // The relit look is a part of HD: wanted exactly with the HD profile; the old lines stay untouched in the file (ignored, not rewritten into anything).
            Require(!RelitLookWanted(VisualProfile.Legacy) && RelitLookWanted(VisualProfile.Hd) && System.IO.File.ReadAllText(gameSettingsPath).Contains("relit look=1", StringComparison.Ordinal), "the relit look follows HD only; an old relit look line is ignored");
            // Reset settings leaves the HD lines alone.
            var before = HdLines();
            _launcherPanel.ResetForSelfTest();
            Require(HdLines().SequenceEqual(before) && new GameSettingsStore(false).Load().HdPackSource == HdPackSourceMode.Custom, "Reset leaves the HD lines alone");
        }
        finally
        {
            OS.UnsetEnvironment(GameSettingsStore.TestVariable);
            (_gameSettingsStore, _gameSettings) = (null, AreaGameSettings.Defaults);
            AreaRelight.SetLook(false);
        }
        _launcher = null; _launcherPanel.CloseView();
        _launcherProvisionForSelfTest = null;
        _launcherScreensForSelfTest = null;
        PrototypeCacheMount.Use(null);
        return "first run without a folder, a non-game folder in words, Play storing folder/identity/Original/show at start, show at start "
               + "reopening it, a stored folder going straight on, --launcher, the Rules line writing the file, the GOG installer unpacked by a stand-in "
               + "tool (no tool, progress lock, chosen folder, used folder refused, cancel), the game data prepared on the first Play (progress, cancel, refusal, "
               + "cached, a stored folder), the screen fitting 1280x800 and scrolling in a lower viewport, Reset over a newer build's launcher object, the HD lines (saved at once in the settings file, shown again, Custom's folder, Reset leaves them)";
    }

    /// <summary>ARC-UI-014 native smoke: the launcher a start without inputs opened (run with <c>--launcher</c>, or a first run), over the
    /// player's installation: a folder found, an empty folder refused in words, the folder chosen again, Original and "show at start"
    /// toggled, Play storing them (with <c>LAUNCHER_SETTINGS_TEST_PATH</c>) and starting the main map under Original; the map smoke
    /// stages then run.</summary>
    private async Task RunLauncherSmokeAsync()
    {
        var empty = ViewerAutomatedStorage.TempFolder("arc-ui-014-smoke-");
        try
        {
            static void Require(bool value, string why) { if (!value) throw new InvalidOperationException(why); }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var panel = _launcherPanel!;
            Require(_launcher is { CanPlay: true, Folder: not null } && panel.IsOpen && panel.PlayEnabledForSelfTest,
                "the launcher found a game folder: " + string.Join(" | ", panel.LinesForSelfTest()));
            var folder = _launcher!.Folder!.Path;
            panel.ChooseForSelfTest(empty);
            Require(!panel.PlayEnabledForSelfTest && panel.LinesForSelfTest()[5].StartsWith("Not a game folder", StringComparison.Ordinal), "an empty folder is refused");
            panel.ChooseForSelfTest(folder);
            panel.RulesForSelfTest(RuleMode.Original);
            panel.ShowAtStartForSelfTest(true);
            panel.ShowAtStartForSelfTest(false);
            var lines = panel.LinesForSelfTest().ToArray();
            Require(panel.PlayEnabledForSelfTest && lines[3] == "Rules: Steamwoven [Original]" && lines[4] == "Show at every start: off", "choices: " + string.Join(" | ", lines));
            // ARC-UI-143, ARC-UI-2174: the HD lines are on the screen (their saved values are not touched in an automated run).
            var hdLines = panel.LinesForSelfTest().Skip(8).Take(2).ToArray();
            Require(hdLines.Length == 2 && hdLines[0].StartsWith("HD: ", StringComparison.Ordinal) && hdLines[1].StartsWith("HD pack: ", StringComparison.Ordinal)
                    && !panel.LinesForSelfTest().Any(line => line.StartsWith("Generated interface", StringComparison.Ordinal))
                    && !panel.LinesForSelfTest().Any(line => line.StartsWith("HD graphics", StringComparison.Ordinal) || line.StartsWith("HD interface", StringComparison.Ordinal) || line.StartsWith("HD lighting", StringComparison.Ordinal)),
                "the HD lines (one HD row, ARC-UI-2174; the row count is the layout check's, ARC-DEV-3054): " + string.Join(" | ", hdLines));
            // The screenshot of the launcher itself, when the run asks for one (the end of the smoke has its own).
            if (_nativeSmokeScreenshot is { } shot)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var full = System.IO.Path.GetFullPath(System.IO.Path.ChangeExtension(shot, null) + "-launcher.png");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
                using var image = GetViewport().GetTexture().GetImage();
                Require(image is not null && image.SavePng(full) == Error.Ok, "the launcher screenshot was not written");
                // ARC-DEV-3515: the same screen with the Steam steps shown.
                panel.SteamGuideForSelfTest();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                using var steam = GetViewport().GetTexture().GetImage();
                Require(steam is not null && steam.SavePng(full[..^4] + "-steam.png") == Error.Ok, "the Steam steps screenshot was not written");
                panel.SteamGuideForSelfTest();
            }
            await LauncherEffectsSmokeAsync(Require);
            await LauncherFontsSmokeAsync(Require);
            _prepareTask = null;
            // A on Play, as a player with nothing but a gamepad starts the game.
            foreach (var down in new[] { true, false })
            {
                if (down) panel._contents.FindChildren("Play", "Button", true, false).OfType<Button>().Single().GrabFocus();
                GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = down, Device = SimulatedPadId });
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            if (_prepareTask is { } preparing) await preparing;
            // The launcher's HD Off: the game has no switch and nothing of HD in it. (ARC-UI-6534)
            Require(System.Environment.GetEnvironmentVariable("ARC_HD_PACK") is { Length: > 0 } || !_hdSwitchOffered && !InterfaceHd.Enabled && InterfaceHd.Pack is null && _canvas?.HdSource?.Pack is null && !StripGlow.On, "HD Off started the pure Original look");
            Require(panel._effects.Sample is null, "the sample of the tab went with the launcher");
            Require(!panel.IsOpen && _ruleMode == RuleMode.Original && _arguments?.GameRoot is not null, "Play started the main map under Original");
            var path = LauncherSettingsPath();
            if (path is not null)
                Require(LauncherSettingsFile.Load(path).Settings is { Rules: RuleMode.Original, ShowAtStart: false } stored && stored.GameRoot == _launcherSettings.GameRoot,
                    "Play stored the folder and Original");
            GD.Print("ARC-UI-014 native-smoke launcher PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Lines = lines[..3], Hd = hdLines, Rules = RuleModeNames.Name(_ruleMode), Stored = path is not null }));
        }
        catch (InvalidOperationException error)
        {
            GD.PrintErr("ARC-UI-014 native-smoke launcher FAILED: " + error.Message);
            GetTree().Quit(1);
        }
        finally { System.IO.Directory.Delete(empty, recursive: true); }
    }
}
