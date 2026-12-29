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

        panel.HdPackForSelfTest(HdPackSourceMode.Auto);
        require(panel.HdArchive is null && !panel._hdArchive.Visible && !panel._hdArchiveMessage.Visible, "an automated run offers no install");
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
                     ("hd-8-no-space", Screen(Old, Begin, screen => screen.Ended(new(HdArchiveStatus.NoSpace, null, null, 3_950_000_000))), true),
                 })
        {
            panel.HdArchive = screen;
            require(panel._hdArchive.Visible && panel._hdArchive.Text == screen.Button && panel._hdArchive.Disabled != enabled && panel._hdArchiveLine.Text == screen.Line
                && panel._hdArchiveMessage.Visible == screen.Message.Length > 0, $"the archive's part of the row shows ({name})");
            require(panel.PlayEnabledForSelfTest == (play && !screen.Working) && panel.HdEnabledForSelfTest() == !screen.Working, $"no Play and no other choice of HD during an install ({name})");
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
            var host = _launcherHd!.Archive = new LauncherHdArchive(panel, InstalledHd.InstallerFor(user), HdArchiveRepair.Nothing, _launcherHd.LetGo, _launcherHd.ArchiveInstalled);
            await host.InstallAsync(archive);
            require(panel.HdArchive is { Working: false, MessageIsProblem: true } && panel._hdArchiveMessage.Text.StartsWith("This is not an archive of the HD", StringComparison.Ordinal), "a wrong file is refused: " + panel._hdArchiveMessage.Text);
            require(!System.IO.Directory.Exists(user), "and nothing was written");
        }
        finally { System.IO.Directory.Delete(folder, recursive: true); }

        panel.HdForSelfTest(false);
        panel.HdPackForSelfTest(HdPackSourceMode.GameFolder);
        require(_launcherHd!.ArchiveInstalled(Archive(29)).Count == 0 && _gameSettings is { HdInterface: true, HdPackSource: HdPackSourceMode.Auto }
            && System.IO.File.ReadAllText(settingsPath).Contains("hd=1", StringComparison.Ordinal), "after an install HD is On with the pack source Auto, and saved");
        panel.HdPackForSelfTest(HdPackSourceMode.GameFolder);
        panel.HdArchive = null;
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
        var line = panel._hdArchiveLine;
        require(line.GetThemeFont("font").GetStringSize(line.Text, fontSize: line.GetThemeFontSize("font_size")).X <= line.Size.X, $"the archive's line is not cut ({state}): {line.Size.X} wide");
        window.Size = was;
    }
}
