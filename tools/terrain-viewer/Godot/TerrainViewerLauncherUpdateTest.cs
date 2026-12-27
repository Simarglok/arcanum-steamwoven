using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// The launcher's update line in the self-test: every state fits the screen, keys and a gamepad reach its button, and turning the look off is stored
// at once. No request is sent: the states are set by hand. (ARC-DEV-6399)
public partial class ViewerToolsApp
{
    private int _updatePresses;

    private async Task LauncherUpdateForSelfTest(string settingsPath, Action<bool, string> require)
    {
        var panel = _launcherPanel!;
        var system = LauncherUpdateSystem.WindowsX64;
        var package = new LauncherUpdatePackageInfo(system, "a.zip", 114_000_000, new string('0', 64));
        var build = new LauncherUpdateManifest("nightly-2026-12-28", new string('a', 40), "2026-12-28", new(2026, 12, 28, 1, 2, 3, TimeSpan.Zero), [package]);
        var running = new ViewerBuildInfo(new string('b', 40), "2026-12-27") { Time = build.Time.AddDays(-1) };
        LauncherUpdateScreen Screen(LauncherUpdateManifest found, params Action<LauncherUpdateScreen>[] steps)
        {
            var screen = new LauncherUpdateScreen(running, new(LauncherUpdatePlaceStatus.Ready, system, @"C:\Program Files\Arcanum Steamwoven", LauncherUpdateExchange.Product + ".exe"));
            screen.Looked(new(LauncherUpdateStatus.Done, found));
            foreach (var step in steps) step(screen);
            return screen;
        }
        void Begin(LauncherUpdateScreen screen) => require(screen.Begin(), "the download begins");

        require(panel.Update is null && !panel._updateAction.Visible && !panel._updateMessage.Visible, "a source run shows no update line");
        void Count() => _updatePresses++;
        panel.UpdateActionRequested += Count;
        foreach (var (name, screen, button) in new (string, LauncherUpdateScreen, string?)[]
                 {
                     ("1-newest", Screen(build with { Commit = running.Commit! }), null),
                     ("2-offered", Screen(build), "Download and install"),
                     ("3-downloading", Screen(build, Begin, screen => screen.Downloaded(47_000_000)), "Cancel"),
                     ("4-ready", Screen(build, Begin, screen => screen.Ended(LauncherUpdateStatus.Done)), "Restart now"),
                     ("5-failed", Screen(build, Begin, screen => screen.Ended(LauncherUpdateStatus.CannotWrite)), "Try again"),
                 })
        {
            panel.Update = screen;
            require(panel._updateAction.Visible == button is not null && (button is null || panel._updateAction.Text == button) && panel._updateLine.Text == screen.Line, $"the update line shows ({name})");
            await UpdateScreenFits(name, require);
            if (button is not null) await UpdateButtonIsReached(name, require);
            await UpdateShot(name, require);
        }
        panel.UpdateActionRequested -= Count;
        panel.Update = Screen(build, Begin, screen => screen.Ended(LauncherUpdateStatus.Done), screen => screen.Restarting());
        require(!panel.PlayEnabledForSelfTest && !panel._updateAction.Visible, "nothing can be played while the launcher hands over");
        panel.HdForSelfTest(false);
        panel.Update = Screen(build);
        await UpdateShot("6-offered-hd-off", require);
        panel.HdForSelfTest(true);
        panel.Update = null;

        require(LauncherSettingsFile.Load(settingsPath).Settings.LookForUpdates && panel._lookForUpdates.ButtonPressed, "the look is on by default");
        panel._lookForUpdates.ButtonPressed = false;
        require(!LauncherSettingsFile.Load(settingsPath).Settings.LookForUpdates && _launcher is { Settings.LookForUpdates: false }, "turning the look off is stored at once");
        panel._lookForUpdates.ButtonPressed = true;
        require(LauncherSettingsFile.Load(settingsPath).Settings.LookForUpdates, "and on again");
    }

    /// <summary>From Play the right arrow, then the gamepad's cross, come to the button, and Enter, then the pad's lower button, press it.</summary>
    private async Task UpdateButtonIsReached(string state, Action<bool, string> require)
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
            panel._contents.FindChild("Play", owned: false).GetParent().GetChild<Button>(1).GrabFocus(); // Reset: Play may be off
            for (var step = 0; step < 4; step++) if (!panel._updateAction.HasFocus()) await Push(accept: false);
            require(panel._updateAction.HasFocus(), $"{(pad ? "the gamepad's cross" : "the arrow key")} reaches the update button ({state}), at {GetViewport().GuiGetFocusOwner()?.Name}");
            var before = _updatePresses;
            await Push(accept: true);
            require(_updatePresses == before + 1, $"{(pad ? "the gamepad's lower button" : "Enter")} presses the update button once ({state}): {_updatePresses - before}");
        }
    }

    private async Task UpdateScreenFits(string state, Action<bool, string> require)
    {
        var panel = _launcherPanel!;
        var window = (SubViewport)GetViewport();
        var was = window.Size;
        window.Size = new(1280, 800);
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var (_, content, view) = panel.LayoutForSelfTest();
        // A long explanation may push the end of the help text out of the window; it is never pushed out itself.
        var message = panel._updateMessage;
        require(content.X <= view.X + 1 && (content.Y <= view.Y + 1 || message.Visible && message.GetGlobalRect().End.Y <= panel._scroll.GetGlobalRect().End.Y), $"the screen with the update line ({state}) fits 1280x800: lines {content}, shown {view}");
        var line = panel._updateLine;
        require(line.GetThemeFont("font").GetStringSize(line.Text, fontSize: line.GetThemeFontSize("font_size")).X <= line.Size.X - LauncherPanel.UpdateLineGap, $"the update line is not cut ({state}): {line.Size.X} wide");
        window.Size = was;
    }

    /// <summary>With <c>ARC_LAUNCHER_UPDATE_SHOTS</c> (a folder) writes the screen as a 1920x1080 display shows it: the fixed 1280x800 area at 1.35.</summary>
    private async Task UpdateShot(string name, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_UPDATE_SHOTS") is not { Length: > 0 } folder) return;
        var window = (SubViewport)GetViewport();
        var was = window.Size;
        (window.Size, window.Size2DOverride, window.Size2DOverrideStretch) = (new(1728, 1080), new(1280, 800), true);
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = window.GetTexture().GetImage();
        require(image.SavePng(System.IO.Path.Combine(folder, name + ".png")) == Error.Ok, "the update line's screenshot was not written");
        (window.Size, window.Size2DOverride, window.Size2DOverrideStretch) = (was, Vector2I.Zero, false);
    }
}
