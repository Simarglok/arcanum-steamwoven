using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// The launcher's install from an archive in the self-test: every state is told on its line, keys and a gamepad press it, the installation has the screen to itself, a wrong file is refused through the whole way, and a finished install turns HD on. The states are set by hand; the unpacking itself
// has tests of its own. (ARC-DEV-6658)
public partial class ViewerToolsApp
{
    private async Task LauncherHdArchiveForSelfTest(string settingsPath, Action<bool, string> require)
    {
        var panel = _launcherPanel!;
        var play = panel.PlayEnabledForSelfTest;
        HdArchiveDescription Archive(int day) => new(new(2026, 12, day, 12, 0, 0, TimeSpan.Zero), "p", new('0', 64), null, new('0', 64), 69_099, 3_410_000_000);
        LauncherHdArchiveScreen Screen(params Action<LauncherHdArchiveScreen>[] steps)
        {
            var screen = new LauncherHdArchiveScreen(windows: true);
            foreach (var step in steps) step(screen);
            return screen;
        }
        void Begin(LauncherHdArchiveScreen screen) => require(screen.Begin(), "the install begins");
        void Old(LauncherHdArchiveScreen screen) => screen.Installed(Archive(20), null, HdArchiveRepair.Nothing);

        var watched = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Steamwoven");
        LauncherHdArchiveScreen Looked(HdArchiveLookStatus status, HdFilePlace place = HdFilePlace.Here) => Screen(Old, screen => screen.Look(watched), screen => screen.Looked(status is HdArchiveLookStatus.Newer or HdArchiveLookStatus.Current
            ? new(status, System.IO.Path.Combine(watched, "steamwoven-hd.zip"), Archive(30), null, place)
            : new(status, System.IO.Path.Combine(watched, "steamwoven-hd.zip"), null, new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero))));

        panel.HdPackForSelfTest(HdPackSourceMode.Auto);
        LauncherLine Line(LauncherLineId id) => LauncherModel.Page(LauncherPage.Hd, panel.State!).Line(new(id))!;
        require(panel.HdArchive is null && Line(LauncherLineId.InstalledHd).Refused.Length > 0 && Line(LauncherLineId.HdArchives).Refused.Length > 0, "an automated run offers no install");
        var presses = 0;
        void Count() => presses++;
        foreach (var (name, screen, enabled) in new (string, LauncherHdArchiveScreen, bool)[]
                 {
                     ("hd-1-none", Screen(), true),
                     ("hd-2-installed", Screen(Old), true),
                     ("hd-3-unpacking", Screen(Old, Begin, screen => screen.Report(1_230_000_000, 3_410_000_000, false, TimeSpan.FromSeconds(1))), true),
                     ("hd-4-waiting", Screen(Old, Begin, screen => screen.Report(1_230_000_000, 3_410_000_000, false, TimeSpan.FromSeconds(1)), screen => screen.Report(1_230_000_000, 3_410_000_000, false, TimeSpan.FromSeconds(9))), true),
                     ("hd-5-exchanging", Screen(Old, Begin, screen => screen.Report(3_410_000_000, 3_410_000_000, true, TimeSpan.FromSeconds(9))), false),
                     ("hd-6-done", Screen(Old, Begin, screen => screen.Ended(new(HdArchiveStatus.Installed, Archive(29)))), true),
                     ("hd-7-damaged", Screen(Old, Begin, screen => screen.Ended(new(HdArchiveStatus.Damaged))), true),
                     ("hd-9-none-watched", Screen(Old, screen => screen.Look(null)), true),
                     ("hd-10-newer", Looked(HdArchiveLookStatus.Newer), true),
                     ("hd-18-newer-maybe-cloud", Looked(HdArchiveLookStatus.Newer, HdFilePlace.Unknown), true),
                     ("hd-19-newer-cloud", Looked(HdArchiveLookStatus.Newer, HdFilePlace.CloudOnly), true),
                     ("hd-11-cloud", Looked(HdArchiveLookStatus.CloudOnly), true),
                     ("hd-12-no-telling", Looked(HdArchiveLookStatus.CannotTell), true),
                     ("hd-13-unfinished", Looked(HdArchiveLookStatus.Unfinished), true),
                     ("hd-14-unusable", Looked(HdArchiveLookStatus.Unusable), true),
                     ("hd-15-no-folder", Looked(HdArchiveLookStatus.NoFolder), true),
                     ("hd-16-current", Looked(HdArchiveLookStatus.Current), true),
                     ("hd-17-installing", Screen(Old, screen => screen.Look(watched), Begin), true),
                     ("hd-8-no-space", Screen(Old, Begin, screen => screen.Ended(new(HdArchiveStatus.NoSpace, null, null, 3_950_000_000))), true),
                 })
        {
            panel.Open(LauncherPage.Hd);
            panel.HdArchive = screen;
            var (installed, archives, work) = (Line(LauncherLineId.InstalledHd), Line(LauncherLineId.HdArchives), LauncherModel.Work(panel.State!));
            require(work is { Kind: LauncherWorkKind.Hd } == screen.Working && (work is null || work.CanStop == enabled && work.Count == screen.Line), $"an installation has the screen to itself ({name})");
            require(panel.PlayEnabledForSelfTest == (play && !screen.Working), $"no Play during an install ({name})");
            require(screen.Working || installed.Actions.Single().Text == screen.Button && installed.Help.StartsWith(screen.Message, StringComparison.Ordinal) && installed.Problem == screen.MessageIsProblem, $"the line tells how it ended ({name}): {installed.Help}");
            require(archives.Value == screen.FolderLine && archives.Actions.Count == (screen.HasFolder ? 2 : 1), $"the line of the folder tells what was found ({name}): {archives.Value}");
            if (!screen.Working) await LauncherFitsForSelfTest(panel, "the HD " + name, require, pages: [LauncherPage.Play, LauncherPage.Hd]);
            if (!enabled) continue;
            panel.HdArchivePressed += Count;
            await PressedOnce(name, () => screen.Working ? new(LauncherSpot.Cancel) : new(LauncherSpot.Line, Line: new(LauncherLineId.InstalledHd)), () => presses, require);
            panel.HdArchivePressed -= Count;
        }

        // The whole way through the host, with a folder of the test's own as the user folder.
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "arc-hd-archive-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            var archive = System.IO.Path.Combine(folder, "wrong.zip");
            System.IO.File.WriteAllText(archive, new string('x', 100));
            var user = System.IO.Path.Combine(folder, "user");
            var host = _launcherHd!.Archive = new LauncherHdArchive(panel, InstalledHd.InstallerFor(user), HdArchiveRepair.Nothing, _launcherHd.LetGo, _launcherHd.ArchiveInstalled, _launcherHd.ArchiveFolder);
            await host.Ready;
            await host.InstallAsync(archive);
            require(panel.HdArchive is { Working: false, MessageIsProblem: true } && panel.HdArchive.Message.StartsWith("This is not an archive of the HD", StringComparison.Ordinal), "a wrong file is refused: " + panel.HdArchive!.Message);
            require(!System.IO.Directory.Exists(user), "and nothing was written");
            require(!panel.HdArchive!.HasFolder, "a refused file changes no folder");
            await HdFolderByPad(folder, require);
            // An install that begins before the start knows the installed HD and is refused: the look still comes to its end. (ARC-DEV-6659)
            _launcherHd.ArchiveFolder.Set(folder);
            host = _launcherHd.Archive = new LauncherHdArchive(panel, InstalledHd.InstallerFor(user), HdArchiveRepair.Nothing, _launcherHd.LetGo, _launcherHd.ArchiveInstalled, _launcherHd.ArchiveFolder);
            await host.InstallAsync(archive);
            await host.Ready;
            await HdLookEnds();
            require(panel.HdArchive!.FolderLine.EndsWith("no HD archive in it", StringComparison.Ordinal) && panel.HdArchive is { Offer: null }, "the look ends after an early install: " + panel.HdArchive!.FolderLine);
            _launcherHd.ArchiveFolder.Set(null);
        }
        finally { System.IO.Directory.Delete(folder, recursive: true); }

        panel.HdForSelfTest(false);
        panel.HdPackForSelfTest(HdPackSourceMode.GameFolder);
        require(_launcherHd!.ArchiveInstalled(Archive(29)).Count == 0 && _gameSettings is { HdInterface: true, HdPackSource: HdPackSourceMode.Auto }
            && System.IO.File.ReadAllText(settingsPath).Contains("hd=1", StringComparison.Ordinal), "after an install HD is On with the pack source Auto, and saved");
        panel.HdPackForSelfTest(HdPackSourceMode.GameFolder);
        panel.HdArchive = null;
    }

    private async Task HdLookEnds()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (_launcherPanel!.HdArchive is { Looking: true } && clock.Elapsed < TimeSpan.FromSeconds(20)) await Task.Delay(20);
    }

    /// <summary>A chosen folder is looked into and stored; the gamepad's cross comes down to the folder's line, and its lower button forgets the folder. (ARC-DEV-6659)</summary>
    private async Task HdFolderByPad(string folder, Action<bool, string> require)
    {
        var panel = _launcherPanel!;
        async Task Pad(JoyButton button)
        {
            foreach (var down in new[] { true, false }) GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down });
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        var play = panel.PlayEnabledForSelfTest;
        panel.ChooseHdFolderForSelfTest(folder);
        require(panel.HdArchive is { HasFolder: true, Looking: true } && panel._shown.HdArchiveFolder == folder, "the folder is stored and looked into, and the screen waits for nothing");
        require(panel.PlayEnabledForSelfTest == play, "Play waits for no look");
        await HdLookEnds();
        require(panel.HdArchive!.FolderLine.EndsWith("no HD archive in it", StringComparison.Ordinal), "a foreign zip is no archive: " + panel.HdArchive!.FolderLine);
        panel.Open(LauncherPage.Hd);
        for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        panel._view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.InstalledHd)))!._button.GrabFocus();
        await Pad(JoyButton.DpadDown);
        require(panel.FocusNow is { Spot: LauncherSpot.Line, Line.Id: LauncherLineId.HdArchives }, $"the cross goes down to the folder's line: {panel.FocusNow}");
        await Task.Delay(LauncherQuestion.Quiet + TimeSpan.FromMilliseconds(20)); // the install that was refused has just given the screen back
        await Pad(JoyButton.A); await Pad(JoyButton.DpadDown);
        require(panel.FocusNow is { Spot: LauncherSpot.Action, At: 1 }, $"A and down come to its clearing: {panel.FocusNow}");
        await Pad(JoyButton.A);
        for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(panel.HdArchive is { HasFolder: false } && panel._shown.HdArchiveFolder is null && panel.FocusNow is { Line.Id: LauncherLineId.HdArchives } && GetViewport().GuiGetFocusOwner() is not null, $"the pad forgets the folder and keeps the focus on its line: {panel.FocusNow}");
    }
}
