using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-3515, ARC-DEV-3519: the launcher screen's "Install from Steam…": asks Steam for its console, copies the download command, looks at
// Steam's download folders while the panel is open, and copies the finished depot into the panel's folder by itself. No Steam account data
// is read or stored.
public partial class TerrainViewerApp
{
    /// <summary>The self-test's platform (synthetic Steam folders) instead of this machine's.</summary>
    private protected SteamPlatform? _launcherSteamPlatformForSelfTest;
    /// <summary>The self-test's stand-in for the importer (synthetic files are smaller than the depot and their archives do not open).</summary>
    private protected Func<SteamDepotImporter>? _launcherImporterForSelfTest;
    /// <summary>The self-test's stand-ins for opening an address, the clipboard and the watch's times.</summary>
    private protected Func<string, bool>? _launcherOpenUriForSelfTest;
    private protected Action<string>? _launcherClipboardForSelfTest;
    private protected SteamWatchOptions? _launcherSteamWatchForSelfTest;
    /// <summary>The running watch of Steam's download folders; null when none runs.</summary>
    private CancellationTokenSource? _steamWatchCancel;

    private SteamPlatform SteamMachine() => _launcherSteamPlatformForSelfTest ?? SteamPlatform.Current();
    private SteamDepotImporter SteamImporter() => _launcherImporterForSelfTest?.Invoke() ?? new SteamDepotImporter();

    private void WireSteamInstall(LauncherPanel panel)
    {
        panel.SteamGuideRequested += () =>
        {
            LauncherChange(launcher =>
            {
                launcher.ToggleSteamGuide();
                if (launcher.SteamGuideOpen) launcher.SetSteamTarget(launcher.SteamTarget ?? SteamDepot.DefaultTarget(SteamMachine()));
            });
            if (_launcher is { SteamGuideOpen: true }) StartSteamWatch(); else _steamWatchCancel?.Cancel();
        };
        panel.SteamConsoleRequested += () => LauncherChange(launcher =>
        {
            var opened = _launcherOpenUriForSelfTest?.Invoke(SteamDepot.ConsoleUri) ?? OS.ShellOpen(SteamDepot.ConsoleUri) == Error.Ok;
            GD.Print($"ARC-DEV-3515 steam console opened={opened}");
            launcher.SteamConsoleOpened(opened);
        });
        panel.SteamCopyRequested += () =>
        {
            LauncherChange(launcher =>
            {
                if (_launcherClipboardForSelfTest is { } stand) stand(SteamDepot.ConsoleCommand);
                else DisplayServer.ClipboardSet(SteamDepot.ConsoleCommand);
                launcher.SteamCommandCopied();
            });
            StartSteamWatch(); // an ended import or a cancelled copy stopped it
        };
        panel.SteamImportRequested += LauncherSteamImportRequested;
        panel.SteamSourceChosen += source => LauncherSteamImport(source);
        panel.SteamTargetChosen += target => LauncherChange(launcher => launcher.SetSteamTarget(target));
    }

    /// <summary>ARC-DEV-3519: starts the watch unless one runs. An automated run without synthetic folders has none: it never looks at the
    /// player's Steam.</summary>
    private void StartSteamWatch()
    {
        if (_steamWatchCancel is { IsCancellationRequested: false } || _launcher is not { SteamGuideOpen: true, Busy: false } launcher) return;
        if (ViewerAutomatedStorage.Automated && _launcherSteamPlatformForSelfTest is null) return;
        _ = SteamWatchAsync(launcher);
    }

    /// <summary>Looks at Steam's download folders off the main thread, with a pause between two looks, until the panel or the screen closes,
    /// an import starts, or a finished download is found and imported. Local files only.</summary>
    private async Task SteamWatchAsync(LauncherScreen launcher)
    {
        using var cancel = new CancellationTokenSource();
        _steamWatchCancel = cancel;
        var token = cancel.Token;
        var options = _launcherSteamWatchForSelfTest ?? new SteamWatchOptions();
        var platform = SteamMachine();
        var watcher = new SteamDepotWatcher(() => SteamDepot.Candidates(platform), SteamImporter(), options);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var state = (SteamWatchState?)null;
        GD.Print("ARC-DEV-3519 steam watch start");
        string? finished = null;
        try
        {
            while (finished is null && _launcher == launcher && launcher.SteamGuideOpen && !_exiting)
            {
                if (!launcher.Busy)
                {
                    var report = await ViewerEngineTeardown.Work.Track(Task.Run(() => watcher.Poll(clock.Elapsed, token), token));
                    if (token.IsCancellationRequested || _exiting || _launcher != launcher) break;
                    if (state != report.State) { state = report.State; GD.Print($"ARC-DEV-3519 steam watch state={report.State} bytes={report.Bytes} folder={report.Depot ?? "none"}"); }
                    if (launcher.SteamWatched(report)) _launcherPanel?.RenderSteam(launcher);
                    // A folder dialog in front, or another job, holds the import back until it is gone.
                    if (report.State == SteamWatchState.Finished && !launcher.Busy && _launcherPanel is { SteamDialogOpen: false }) { finished = report.Depot; break; }
                }
                await Task.Delay(options.PollInterval, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            GD.PrintErr($"ARC-DEV-3519 steam watch FAILED: {error.GetType().Name}: {error.Message}");
            if (_launcher == launcher && !_exiting) { launcher.SteamWatchFailed(); _launcherPanel?.RenderSteam(launcher); }
        }
        finally { if (_steamWatchCancel == cancel) _steamWatchCancel = null; }
        GD.Print($"ARC-DEV-3519 steam watch end found={finished is not null}");
        if (finished is not null) LauncherSteamImport(finished);
    }

    /// <summary>"Import the download": the downloaded depot at its usual folders is copied; without one the screen names where it looked.</summary>
    private void LauncherSteamImportRequested()
    {
        if (_launcher is not { Busy: false } launcher) return;
        var platform = SteamMachine();
        var found = SteamDepot.Find(platform);
        GD.Print($"ARC-DEV-3515 steam download folder={found ?? "none"}");
        if (found is null)
        {
            launcher.SteamDownloadNotFound(SteamDepot.Candidates(platform));
            _launcherPanel?.Render(launcher);
            return;
        }
        LauncherSteamImport(found);
    }

    /// <summary>Copies <paramref name="source"/> into the panel's folder. The one way into an import, from the watch and from the buttons; on
    /// the main thread, so the busy screen refuses a second one.</summary>
    private void LauncherSteamImport(string source)
    {
        if (_launcher is not { Busy: false } launcher) return;
        var usual = SteamDepot.DefaultTarget(SteamMachine());
        if ((launcher.SteamTarget ?? usual) is not { } target)
        {
            launcher.SteamTargetMissing();
            _launcherPanel?.Render(launcher);
            return;
        }
        if (target == usual)
        {
            // The importer wants an existing parent; the usual folder's own parent (Applications, Games) may not be there yet.
            try { System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!); }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-DEV-3519 steam target parent not created: " + error.Message); }
        }
        _ = LauncherSteamImportAsync(source, target);
    }

    /// <summary>Copies the download <paramref name="source"/> into <paramref name="target"/> off the main thread, shows its progress, and on
    /// success chooses the checked folder like a folder the player picked. The watch ends here.</summary>
    private async Task LauncherSteamImportAsync(string source, string target)
    {
        if (_launcher is not { } launcher || launcher.Busy) return;
        _steamWatchCancel?.Cancel();
        var importer = SteamImporter();
        launcher.BeginSteamImport(source, target);
        _launcherPanel?.Render(launcher);
        GD.Print($"ARC-DEV-3515 steam import start source={source} target={target}");
        using var cancel = _installCancel = new CancellationTokenSource();
        SteamImportResult result;
        try
        {
            var stage = (SteamImportStage?)null;
            result = await ViewerEngineTeardown.Work.Track(Task.Run(() => importer.ImportAsync(source, target, progress =>
            {
                // Progress comes from the copying thread: the screen is updated on the main thread, the log line only at a stage change.
                if (stage != progress.Stage) { stage = progress.Stage; GD.Print($"ARC-DEV-3515 steam import stage={progress.Stage} files={progress.FilesTotal} bytes={progress.BytesTotal}"); }
                Callable.From(() =>
                {
                    if (_exiting || _launcher != launcher || !launcher.Busy) return;
                    launcher.SteamImportProgress(progress);
                    _launcherPanel?.Render(launcher);
                }).CallDeferred();
            }, cancel.Token)));
        }
        catch (OperationCanceledException) { result = new(SteamImportStatus.Cancelled); }
        catch (Exception error)
        {
            // Whatever escapes must still end the busy state, or Play and the folder buttons stay off for good.
            result = new(SteamImportStatus.CopyFailed, error.GetType().Name + ": " + error.Message, Partial: true);
        }
        finally { _installCancel = null; }
        GD.Print($"ARC-DEV-3515 steam import result status={result.Status} detail={result.Detail ?? "none"} folder={result.Folder?.Path ?? "none"}");
        if (_exiting || _launcher != launcher) return; // the screen closed (Play cannot run while busy, so this is a quit)
        launcher.SteamImportDone(result);
        if (result.Succeeded || result.Partial) launcher.SetSteamTarget(SteamDepot.DefaultTarget(SteamMachine())); // that folder holds files now
        if (result.Folder is { } folder) PrintGameFolder("imported", folder);
        _launcherPanel?.Render(launcher);
    }
}
