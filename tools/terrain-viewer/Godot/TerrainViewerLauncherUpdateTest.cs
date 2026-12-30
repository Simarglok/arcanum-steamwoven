using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// The launcher's update in the self-test: every state is a sentence of the first page, a line of the page Advanced or the screen of an installation, keys and a gamepad press it once, and turning the look off is stored at
// once. No request is sent: the states are set by hand. (ARC-DEV-6399)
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

        LauncherLine This() => LauncherModel.Page(LauncherPage.Advanced, panel.State!).Line(new(LauncherLineId.ThisBuild))!;
        require(panel.Update is null && panel.SentenceForSelfTest("Download it") is null, "a source run offers no build");
        void Count() => _updatePresses++;
        panel.UpdateActionRequested += Count;
        foreach (var (name, screen, button, work) in new (string, LauncherUpdateScreen, string?, bool)[]
                 {
                     ("newest", Screen(build with { Commit = running.Commit! }), null, false),
                     ("offered", Screen(build), "Download it", false),
                     ("downloading", Screen(build, Begin, screen => screen.Downloaded(47_000_000)), null, true),
                     ("ready", Screen(build, Begin, screen => screen.Ended(LauncherUpdateStatus.Done)), "Restart now", false),
                     ("failed", Screen(build, Begin, screen => screen.Ended(LauncherUpdateStatus.CannotWrite)), "Try again", false),
                 })
        {
            panel.Open(LauncherPage.Play);
            panel.Update = screen;
            require(LauncherModel.Work(panel.State!) is null != work, $"only a download has the screen to itself ({name})");
            require(work || (button is null ? This().Value.EndsWith(": the newest", StringComparison.Ordinal) : panel.SentenceForSelfTest(button) is not null), $"the state of the update shows ({name})");
            if (!work) await LauncherFitsForSelfTest(panel, "the update " + name, require, pages: [LauncherPage.Play, LauncherPage.Advanced]);
            if (work) await PressedOnce(name, () => new(LauncherSpot.Cancel), () => _updatePresses, require);
            else if (button is not null) await PressedOnce(name, () => panel.SentenceForSelfTest(button)!.Value, () => _updatePresses, require);
        }
        panel.UpdateActionRequested -= Count;
        panel.Update = Screen(build, Begin, screen => screen.Ended(LauncherUpdateStatus.Done), screen => screen.Restarting());
        require(!panel.PlayEnabledForSelfTest && LauncherModel.Work(panel.State!) is { CanStop: false, PlayStays: false }, "nothing can be played while the launcher hands over");
        panel.Update = null;

        require(LauncherSettingsFile.Load(settingsPath).Settings.LookForUpdates && LauncherModel.Page(LauncherPage.Advanced, panel.State!).Line(new(LauncherLineId.LookForBuilds))!.Value == "On", "the look is on by default");
        panel.LookForUpdatesForSelfTest(false);
        require(!LauncherSettingsFile.Load(settingsPath).Settings.LookForUpdates && _launcher is { Settings.LookForUpdates: false }, "turning the look off is stored at once");
        panel.LookForUpdatesForSelfTest(true);
        require(LauncherSettingsFile.Load(settingsPath).Settings.LookForUpdates, "and on again");
    }

    /// <summary>With the focus on it Enter, then the gamepad's lower button, press the row <paramref name="at"/> once each.</summary>
    private async Task PressedOnce(string state, Func<LauncherFocus> at, Func<int> presses, Action<bool, string> require)
    {
        var panel = _launcherPanel!;
        foreach (var pad in new[] { false, true })
        {
            await Task.Delay(LauncherQuestion.Quiet + TimeSpan.FromMilliseconds(20)); // this panel goes by the real clock, and a new screen takes no press at once
            for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            panel._view.Row(at())!._button.GrabFocus();
            var before = presses();
            foreach (var down in new[] { true, false })
                GetViewport().PushInput(pad ? new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = down } : new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down });
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            require(presses() == before + 1, $"{(pad ? "the gamepad's lower button" : "Enter")} presses it once ({state}): {presses() - before}");
        }
    }
}
