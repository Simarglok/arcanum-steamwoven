using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

// The launcher's install from an archive in the self-test: every state fits the screen, keys and a gamepad reach the button, nothing else of HD and no Play
// is offered meanwhile, a wrong file is refused through the whole way, and a finished install turns HD on. The states are set by hand; the unpacking itself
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
        require(!panel._hdFolder.Visible && panel.HdArchive is null && !panel._hdArchive.Visible && !panel._hdArchiveMessage.Visible, "an automated run offers no install");
        await UpdateShot("hd-0-before", require);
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
            panel.HdArchive = screen;
            require(panel._hdArchive.Visible && panel._hdArchive.Text == screen.Button && panel._hdArchive.Disabled != enabled && panel._hdArchiveLine.Text == screen.Line
                && panel._hdArchiveMessage.Visible == screen.Message.Length > 0, $"the archive's part of the row shows ({name})");
            require(panel.PlayEnabledForSelfTest == (play && !screen.Working) && panel.HdEnabledForSelfTest() == !screen.Working, $"no Play and no other choice of HD during an install ({name})");
            require(panel._hdArchive.GetThemeFont("font").GetStringSize(panel._hdArchive.Text, fontSize: panel._hdArchive.GetThemeFontSize("font_size")).X + 16 <= panel._hdArchive.Size.X, $"the button's text has margins ({name})");
            require(panel._hdFolder.Visible && panel._hdFolderLine.Text == screen.FolderLine && panel._hdFolderChoose.Disabled == screen.Working && panel._hdFolderForget.Visible == screen.HasFolder, $"the row of the folder shows ({name})");
            await HdArchiveFits(name, require);
            if (enabled)
            {
                panel.HdArchivePressed += Count;
                await HdArchiveButtonIsReached(name, () => presses, require);
                panel.HdArchivePressed -= Count;
            }
            await UpdateShot(name, require);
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
            require(panel.HdArchive is { Working: false, MessageIsProblem: true } && panel._hdArchiveMessage.Text.StartsWith("This is not an archive of the HD", StringComparison.Ordinal), "a wrong file is refused: " + panel._hdArchiveMessage.Text);
            require(!System.IO.Directory.Exists(user), "and nothing was written");
            require(!panel.HdArchive!.HasFolder, "a refused file changes no folder");
            await HdFolderByPad(folder, require);
            // An install that begins before the start knows the installed HD and is refused: the look still comes to its end. (ARC-DEV-6659)
            _launcherHd.ArchiveFolder.Set(folder);
            host = _launcherHd.Archive = new LauncherHdArchive(panel, InstalledHd.InstallerFor(user), HdArchiveRepair.Nothing, _launcherHd.LetGo, _launcherHd.ArchiveInstalled, _launcherHd.ArchiveFolder);
            await host.InstallAsync(archive);
            await host.Ready;
            await HdLookEnds();
            require(panel._hdFolderLine.Text.EndsWith("no HD archive in it", StringComparison.Ordinal) && panel.HdArchive is { Offer: null }, "the look ends after an early install: " + panel._hdFolderLine.Text);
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

    /// <summary>A chosen folder is looked into and stored; the gamepad's cross comes from the pack row down to the folder's buttons, and its lower button forgets the folder. (ARC-DEV-6659)</summary>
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
        require(panel._hdFolderLine.Text.EndsWith("no HD archive in it", StringComparison.Ordinal), "a foreign zip is no archive: " + panel._hdFolderLine.Text);
        panel._hdArchive.GrabFocus();
        await Pad(JoyButton.DpadDown);
        require(panel._hdFolderChoose.HasFocus() || panel._hdFolderForget.HasFocus(), $"the cross goes down to the folder's row, at {GetViewport().GuiGetFocusOwner()?.Name}");
        await Pad(JoyButton.DpadLeft);
        require(panel._hdFolderChoose.HasFocus(), "left comes to the change of the folder");
        await Pad(JoyButton.DpadRight);
        require(panel._hdFolderForget.HasFocus(), "right comes to its clearing");
        await Pad(JoyButton.A);
        require(panel.HdArchive is { HasFolder: false } && panel._shown.HdArchiveFolder is null && panel._hdFolderChoose.HasFocus(), "the pad forgets the folder and keeps the focus in the row");
    }

    /// <summary>From the pack row's first choice the right arrow, then the gamepad's cross, come to the button, and Enter, then the pad's lower button, press it.</summary>
    private async Task HdArchiveButtonIsReached(string state, Func<int> presses, Action<bool, string> require)
    {
        var panel = _launcherPanel!;
        foreach (var pad in new[] { false, true })
        {
            InputEvent Press(bool accept, bool down) => pad
                ? new InputEventJoypadButton { ButtonIndex = accept ? JoyButton.A : JoyButton.DpadRight, Pressed = down }
                : new InputEventKey { Keycode = accept ? Key.Enter : Key.Right, PhysicalKeycode = accept ? Key.Enter : Key.Right, Pressed = down };
            async Task Push(bool accept)
            {
                GetViewport().PushInput(Press(accept, true));
                GetViewport().PushInput(Press(accept, false));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            panel._hdPack.GetChildren().OfType<Button>().First().GrabFocus();
            for (var step = 0; step < 4; step++) if (!panel._hdArchive.HasFocus()) await Push(accept: false);
            require(panel._hdArchive.HasFocus(), $"{(pad ? "the gamepad's cross" : "the arrow key")} reaches the archive button ({state}), at {GetViewport().GuiGetFocusOwner()?.Name}");
            var before = presses();
            await Push(accept: true);
            require(presses() == before + 1, $"{(pad ? "the gamepad's lower button" : "Enter")} presses the archive button once ({state})");
        }
    }

    private async Task HdArchiveFits(string state, Action<bool, string> require)
    {
        var panel = _launcherPanel!;
        var window = (SubViewport)GetViewport();
        var was = window.Size;
        window.Size = new(1280, 800);
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var (_, content, view) = panel.LayoutForSelfTest();
        // A sentence under the row may push the end of the help text out of the window; the button and the sentence stay.
        require(content.X <= view.X + 1 && (content.Y <= view.Y + 1 || panel._hdArchiveMessage.Visible), $"the screen with the archive button ({state}) fits 1280x800: {content} in {view}");
        foreach (var line in new[] { panel._hdArchiveLine, panel._hdFolderLine })
            require(line.GetThemeFont("font").GetStringSize(line.Text, fontSize: line.GetThemeFontSize("font_size")).X <= line.Size.X, $"{line.Name} is not cut ({state}): {line.Size.X} wide");
        window.Size = was;
    }
}
