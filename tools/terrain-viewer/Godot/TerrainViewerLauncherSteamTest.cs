using Arcanum.Data.Content;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session;
using Arcanum.World;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-3515: the launcher self-test's "Install from Steam…" section, over synthetic Steam folders; no Steam is asked for anything and
// no dialog opens.
public partial class ViewerToolsApp
{
    private async Task LauncherSteamForSelfTest(string directory, string settingsPath, Action<bool, string> require, Func<bool, Task> start,
        Func<Task> play, Func<TerrainViewerArguments?> started)
    {
        string[] Lines() => [.. _launcherPanel!.LinesForSelfTest()];
        var home = System.IO.Path.Combine(directory, "steam-home");
        var platform = new SteamPlatform(GameFolderPlatformKind.MacOS, home, null, () => null);
        string? opened = null, copied = null;
        System.Threading.ManualResetEventSlim? holdImport = null;
        var imports = 0;
        _launcherSteamPlatformForSelfTest = platform;
        _launcherOpenUriForSelfTest = uri => { opened = uri; return true; };
        _launcherClipboardForSelfTest = text => copied = text;
        _launcherSteamWatchForSelfTest = new SteamWatchOptions { PollInterval = TimeSpan.FromMilliseconds(20), SettlePeriod = TimeSpan.FromMilliseconds(200), FullBytes = 1 };
        _launcherImporterForSelfTest = () => new SteamDepotImporter(new SteamImportOptions { MinimumBytes = 1, FreeSpace = _ => long.MaxValue, 
            VerifyArchives = (_, progress, cancel) =>
            {
                // Only the import passes a progress callback; it is held so the busy screen can be looked at.
                if (progress is not null && holdImport is { } wait) { System.Threading.Interlocked.Increment(ref imports); progress(0, 1); wait.Wait(cancel); }
                return null;
            }, OpenContent = _ => null });
        try
        {
            await start(true);
            require(Lines()[14] == "Steam steps: hidden", "the Steam steps are hidden at first: " + Lines()[14]);
            // The watch's first look comes late, as on a loaded machine: the screen says that it waits long before. (ARC-DEV-5804)
            var (firstLook, looksBefore) = (new TaskCompletionSource(), _steamLooksForSelfTest);
            _steamWatchTask = firstLook.Task;
            _launcherPanel!.Open(LauncherPage.Steam);
            require(Lines()[14] == "Steam steps: shown", "Install from Steam shows the steps: " + Lines()[14]);
            await SteamStepsFit("HD Off", require);
            _launcherPanel.SteamConsoleForSelfTest();
            require(opened == "steam://open/console" && Lines()[18] == "Steam remark: Asked Steam to open its console.", "the console is asked for: " + Lines()[18]);
            _launcherPanel.SteamCopyForSelfTest();
            var shots = System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_STEAM_SHOTS");
            await SteamShot(shots, "waiting", require);
            require(copied == "download_depot 500810 500811" && Lines()[18].StartsWith("Steam remark: Copied", StringComparison.Ordinal), "the command is copied: " + copied);
            _launcherPanel.SteamImportRequestForSelfTest();
            require(!_launcher!.Busy && Lines()[5].StartsWith("No downloaded depot was found", StringComparison.Ordinal), "no download is said: " + Lines()[5]);
            require(Lines()[17] == "Copy into: " + SteamDepot.DefaultTarget(platform), "the usual folder is named: " + Lines()[17]);
            Task Until(Func<bool> done, string what) => LauncherWaitForSelfTest(done, what, require);
            await Until(() => Lines()[16] == "Steam status: Waiting for the download to start in Steam.", "the watch waits");
            _ = Task.Delay(250).ContinueWith(_ => firstLook.SetResult(), TaskScheduler.Default);
            // What lies there at the first look is a download from before, not one that goes on.
            await Until(() => _steamLooksForSelfTest > looksBefore, "the watch looks");

            // Steam writes the depot while the watch looks; the player presses nothing more (ARC-DEV-3519).
            var depot = SteamDepot.Candidates(platform)[0];
            var game = System.IO.Path.Combine(depot, "Arcanum");
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(game, "modules"));
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(game, "tig.dat"), [1, 2, 3]);
            await Until(() => _launcher.SteamStage == SteamInstallStage.Downloading, "the download is seen");
            require(Lines()[5].Length == 0, "the remark that nothing was found is gone: " + Lines()[5]);
            if (!string.IsNullOrEmpty(shots))
            {
                // A sparse file, so the picture shows a size like a real download's; it is gone before the import.
                var part = System.IO.Path.Combine(game, "part.tmp");
                using (var big = System.IO.File.Create(part)) big.SetLength(412L * 1024 * 1024);
                await Until(() => Lines()[16].Contains(" 412 of", StringComparison.Ordinal), "the size is shown");
                await SteamShot(shots, "downloading", require);
                System.IO.File.Delete(part);
            }
            await SteamLooksPass(() => !_launcher.Busy && _launcher.SteamStage == SteamInstallStage.Downloading, "an unfinished download is not imported", require);
            // The button pressed too early: refused, and the watch goes on.
            _launcherPanel.SteamImportRequestForSelfTest();
            await Until(() => !_launcher.Busy, "the early import did not end");
            require(Lines()[18].Contains("The download is not complete", StringComparison.Ordinal) && _launcher.SteamStage == SteamInstallStage.Downloading
                    && _steamWatchCancel is { IsCancellationRequested: false }, "an early import is refused and the watch goes on: " + string.Join(" | ", Lines()));
            var target = System.IO.Path.Combine(directory, "from-steam");
            _launcherPanel.SteamTargetForSelfTest(target);
            require(Lines()[17] == "Copy into: " + target, "another folder is chosen: " + Lines()[17]);
            var hold = new System.Threading.ManualResetEventSlim();
            var seen = new List<SteamInstallStage>();
            holdImport = hold;
            foreach (var name in new[] { "arcanum1.dat", "arcanum2.dat", "modules/Arcanum.dat" }) System.IO.File.WriteAllBytes(System.IO.Path.Combine(game, name), [1, 2, 3]);
            // An open dialog of the screen holds the import back.
            _launcherPanel.DialogOpen = true;
            await Until(() => _launcher.SteamStage == SteamInstallStage.Found, "the finished download is found");
            await SteamLooksPass(() => !_launcher.Busy, "no import starts behind an open dialog", require);
            _launcherPanel.DialogOpen = false;
            try
            {
                await Until(() => { if (seen.Count == 0 || seen[^1] != _launcher.SteamStage) seen.Add(_launcher.SteamStage); return _launcher.Busy; }, "the finished download is imported by itself");
                require(seen.Contains(SteamInstallStage.Found), "the finished download was shown as found: " + string.Join(", ", seen));
                require(_launcher is { Busy: true, CanPlay: false } && !_launcherPanel.PlayEnabledForSelfTest && LauncherModel.Work(_launcherPanel.State!) is { Kind: LauncherWorkKind.Copy, CanStop: true },
                    "while copying Play is off and Cancel shows: " + string.Join(" | ", Lines()));
                await Until(() => System.Threading.Volatile.Read(ref imports) == 1, "the import runs");
                _launcherPanel.SteamImportRequestForSelfTest();
                _launcherPanel.SteamSourceForSelfTest(depot);
                require(_launcher.Import?.Target == target && imports == 1, $"the button starts no second import: {imports}");
                await SteamShot(shots, "importing", require);
            }
            finally { hold.Set(); }
            await Until(() => !_launcher.Busy, "the copy did not end");
            holdImport = null;
            require(_launcher is { CanPlay: true } && _launcher.Folder?.Path == target && Lines()[14] == "Steam steps: hidden"
                    && _launcherPanel.PageShown == LauncherPage.Play && _launcherPanel.FocusNow.Spot == LauncherSpot.Play, "the copied folder is chosen and Play is next: " + string.Join(" | ", Lines()));
            await SteamShot(shots, "done", require);
            require(System.IO.File.Exists(System.IO.Path.Combine(game, "tig.dat")), "the download is left as it was");
            await SteamNoLooksPass(() => imports == 1, "the watch ended with the import", require);
            // A Play that fails starts no second import of the same download.
            var provision = _launcherProvisionForSelfTest;
            _launcherProvisionForSelfTest = (_, _, _) => new(PrototypeProvisionStatus.BuildFailed, Detail: "synthetic");
            _launcherPanel.PlayForSelfTest();
            await Until(() => !_launcher.Busy, "the failed start did not end");
            _launcherProvisionForSelfTest = provision;
            await SteamNoLooksPass(() => imports == 1 && !_launcher.Busy && _launcher.Folder?.Path == target, "a failed Play imports nothing again", require);
            // The page opened again watches again; the same download is one from before now and waits for the button.
            _launcherPanel.Open(LauncherPage.Steam);
            await Until(() => Lines()[16].StartsWith("Steam status: A download from before", StringComparison.Ordinal), "the earlier download is offered");
            await SteamShot(shots, "found", require);
            require(imports == 1, "an earlier download is not imported unasked");
            // A cancelled import stays cancelled, also when a wrong folder is picked after it (that refusal resumes the watch).
            _launcherPanel.SteamTargetForSelfTest(System.IO.Path.Combine(directory, "from-steam-2"));
            holdImport = hold = new System.Threading.ManualResetEventSlim();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(game, "arcanum1.dat"), [1, 2, 3, 4]);
            await Until(() => System.Threading.Volatile.Read(ref imports) == 2, "the changed download is imported by itself");
            _launcherPanel.CancelInstallForSelfTest();
            await Until(() => !_launcher.Busy, "the cancel did not end the import");
            holdImport = null;
            require(Lines()[16].Contains("Copying was cancelled.", StringComparison.Ordinal), "the cancel is said: " + Lines()[16]);
            var wrong = System.IO.Path.Combine(directory, "no-game");
            System.IO.Directory.CreateDirectory(wrong);
            _launcherPanel.SteamSourceForSelfTest(wrong);
            await Until(() => !_launcher.Busy && Lines()[16].StartsWith("Steam status: A download from before", StringComparison.Ordinal), "the watch goes on and offers the download");
            await SteamLooksPass(() => !_launcher.Busy && !System.IO.Directory.Exists(System.IO.Path.Combine(directory, "from-steam-2")), "the cancelled import did not start again", require);
            // Leaving the page ends the watch, opening it starts one, and Play ends it.
            _launcherPanel.Open(LauncherPage.Game);
            require(_steamWatchCancel is null or { IsCancellationRequested: true }, "the hidden panel has no watch");
            _launcherPanel.Open(LauncherPage.Steam);
            require(_steamWatchCancel is { IsCancellationRequested: false }, "the shown panel has a watch");
            // A copy that failed for good keeps its words when the page is left; opened again the page begins anew.
            _launcher!.BeginSteamImport(game, target);
            _steamWatchCancel!.Cancel();
            _launcher.SteamImportDone(new(SteamImportStatus.NotEnoughSpace));
            _launcherPanel.Render(_launcher);
            _launcherPanel.Open(LauncherPage.Play);
            require(_launcher is { SteamFailed: true, SteamGuideOpen: true }, "the failure stays when the page is left: " + Lines()[16]);
            _launcherPanel.Open(LauncherPage.Steam);
            require(_launcher is { SteamFailed: false, SteamGuideOpen: true } && _steamWatchCancel is { IsCancellationRequested: false }, "the page opened again has no failure and a watch: " + Lines()[16]);
            await play();
            require(_steamWatchCancel is null or { IsCancellationRequested: true }, "Play ends the watch");
            require(started()?.GameRoot is { } root && System.IO.Path.GetFullPath(root) == target && LauncherSettingsFile.Load(settingsPath).Settings.GameRoot == root,
                "Play opens and stores the copied folder: " + started()?.GameRoot);
        }
        finally
        {
            (_launcherSteamPlatformForSelfTest, _launcherOpenUriForSelfTest, _launcherClipboardForSelfTest) = (null, null, null);
            (_launcherSteamWatchForSelfTest, _launcherImporterForSelfTest) = (null, null);
        }
    }

    /// <summary>ARC-DEV-5499: the looks in which a watch with <paramref name="options"/> surely gets past its settle period and would import:
    /// a look follows the one before by at least the poll interval; the rest is the first look, the check, the import and early timers.</summary>
    private static int SteamLooksToImport(SteamWatchOptions options) => (int)Math.Ceiling(options.SettlePeriod / options.PollInterval) + 5;

    /// <summary>Something that must not happen while the watch runs: <paramref name="holds"/> stays true in every frame until the watch has
    /// looked often enough to have done it. A watch that does not look fails after <see cref="LauncherWaitLimit"/>.</summary>
    private async Task SteamLooksPass(Func<bool> holds, string what, Action<bool, string> require)
    {
        var until = _steamLooksForSelfTest + SteamLooksToImport(_launcherSteamWatchForSelfTest!);
        await LauncherWaitForSelfTest(() =>
        {
            require(holds(), $"{what}: {string.Join(" | ", _launcherPanel!.LinesForSelfTest())}");
            return _steamLooksForSelfTest >= until;
        }, what + ": the watch does not look", require);
    }

    /// <summary>The same where no watch may run: <paramref name="holds"/> stays true, no watch runs and nothing looks for as many pauses as the watch would
    /// have made to import.</summary>
    private async Task SteamNoLooksPass(Func<bool> holds, string what, Action<bool, string> require)
    {
        var (looks, options) = (_steamLooksForSelfTest, _launcherSteamWatchForSelfTest!);
        for (var pause = SteamLooksToImport(options); pause > 0; pause--)
        {
            await Task.Delay(options.PollInterval);
            // A running watch is refused by itself: on a loaded machine its first look may take longer than all the pauses.
            var running = _steamWatchCancel is { IsCancellationRequested: false };
            require(holds() && !running && _steamLooksForSelfTest == looks,
                $"{what} (watch running: {running}, looks since: {_steamLooksForSelfTest - looks}): {string.Join(" | ", _launcherPanel!.LinesForSelfTest())}");
        }
    }

    /// <summary>With <c>ARC_LAUNCHER_STEAM_SHOTS</c> (a folder) writes the screen at 1280x800, for the owner's composite.</summary>
    private async Task SteamShot(string? folder, string name, Action<bool, string> require)
    {
        if (string.IsNullOrEmpty(folder)) return;
        var window = (SubViewport)GetViewport();
        var was = window.Size;
        window.Size = new(1280, 800);
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = window.GetTexture().GetImage();
        require(image.SavePng(System.IO.Path.Combine(folder, name + ".png")) == Error.Ok, "the Steam panel screenshot was not written");
        window.Size = was;
    }

    /// <summary>The page with the steps fits 1280x800 without scrolling.</summary>
    private async Task SteamStepsFit(string state, Action<bool, string> require)
    {
        var window = (SubViewport)GetViewport();
        var was = window.Size;
        window.Size = new(1280, 800);
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var (content, view) = _launcherPanel!.KeptForSelfTest();
        require(content.X <= view.X + 1 && content.Y <= view.Y + 1, $"the screen with the Steam steps ({state}) fits 1280x800: lines {content}, shown {view}");
        window.Size = was;
    }
}
