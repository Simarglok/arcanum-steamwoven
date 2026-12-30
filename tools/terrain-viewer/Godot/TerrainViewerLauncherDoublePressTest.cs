using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// The buttons of the launcher that turn into Cancel, pressed twice at once: the install goes on, and a later press asks, whose Stop cancels it and begins no other, by the mouse, a finger, a key
// and the pad. On a launcher panel of its own, with installs that run until they are cancelled and a clock moved by hand. (ARC-DEV-6724)
public partial class ViewerToolsApp
{
    private sealed class HandClock : TimeProvider
    {
        private long _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now;
        public void Pass(TimeSpan time) => _now += time.Ticks;
    }

    /// <summary>The launcher that is open under a panel of a test: at rest it leaves the focus and the presses to that panel.</summary>
    private void LauncherUnderneath(bool awake) { if (_launcherPanel is { } under) { under.SetProcess(awake); under.SetProcessInput(awake); } }

    private async Task LauncherDoublePressForSelfTest(Action<bool, string> require)
    {
        var window = (SubViewport)GetViewport();
        var was = window.Size;
        window.Size = new(1280, 800);
        var clock = new HandClock();
        var panel = new LauncherPanel { Clock = clock };
        AddChild(panel);
        panel.Layer++; // over the launcher that is open, which would keep the focus for itself
        LauncherUnderneath(false);
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "arc-double-press-" + Guid.NewGuid().ToString("N"));
        try
        {
            panel.Render(_launcher!);
            var installs = 0;
            var host = new LauncherHdArchive(panel, InstalledHd.InstallerFor(folder), HdArchiveRepair.Nothing, () => { }, _ => [], new(() => null, _ => { }))
            {
                InstallForSelfTest = cancel => { System.Threading.Interlocked.Increment(ref installs); cancel.WaitHandle.WaitOne(); return new(HdArchiveStatus.Cancelled); },
            };
            await host.Ready;
            var screen = panel.HdArchive!;
            screen.Look(folder);
            screen.Looked(new(HdArchiveLookStatus.Newer, System.IO.Path.Combine(folder, "steamwoven-hd.zip"),
                new(new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero), "p", new('0', 64), null, new('0', 64), 69_099, 3_410_000_000), null, HdFilePlace.Here));
            panel.HdArchive = screen;
            await Twice("the archive's button", () => panel.SentenceForSelfTest("Install it"), () => screen.State is LauncherHdArchiveState.Checking or LauncherHdArchiveState.Unpacking, () => !screen.Working, () => installs);

            var downloads = 0;
            var package = new LauncherUpdatePackageInfo(LauncherUpdateSystem.WindowsX64, "a.zip", 114_000_000, new string('0', 64));
            var build = new LauncherUpdateManifest("nightly-2026-12-28", new string('a', 40), "2026-12-28", new(2026, 12, 28, 1, 2, 3, TimeSpan.Zero), [package]);
            var updates = new LauncherUpdateHost(new ViewerBuildInfo(new string('b', 40), "2026-12-27") { Time = build.Time.AddDays(-1) },
                new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.WindowsX64, folder, LauncherUpdateExchange.Product + ".exe"), folder,
                _ => Task.FromResult(new LauncherUpdateLook(LauncherUpdateStatus.Done, build)))
            {
                PrepareForSelfTest = cancel => { System.Threading.Interlocked.Increment(ref downloads); cancel.WaitHandle.WaitOne(); return Task.FromResult((LauncherUpdateStatus.Cancelled, (string?)null)); },
            };
            LauncherUpdater.Attach(panel, null, LauncherSettings.Defaults with { LookForUpdates = true }, updates, _ => { });
            bool Offered() => panel.Update is { State: LauncherUpdateState.Offered };
            await LauncherWaitForSelfTest(Offered, "the update is offered", require);
            await Twice("the update's button", () => panel.SentenceForSelfTest("Download it"), () => panel.Update is { State: LauncherUpdateState.Downloading }, Offered, () => downloads);
        }
        finally
        {
            LauncherUnderneath(true);
            RemoveChild(panel);
            panel.QueueFree();
            window.Size = was;
        }

        async Task Twice(string what, Func<LauncherFocus?> begins, Func<bool> runs, Func<bool> ended, Func<int> begun)
        {
            var expected = begun();
            foreach (var by in new[] { "mouse", "finger", "key", "pad" })
            {
                for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                require(begins() is { } sentence && panel._view.Row(sentence) is not null, $"{what} is on the screen ({by}): {begins()} on {panel.PageShown}, only {string.Join(", ", panel._view.Rows.Select(row => row.Key + " " + row.Text.Name))}");
                var button = panel._view.Row(begins()!.Value)!._button;
                button.GrabFocus();
                clock.Pass(LauncherQuestion.Quiet);
                var from = button.GetGlobalRect().GetCenter();
                await Push(by, from, second: false);
                expected++;
                for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                button = panel._view.Row(new(LauncherSpot.Cancel))!._button;
                var at = button.GetGlobalRect().GetCenter();
                require(runs() && button.HasFocus(), $"{what} begins the install, with the focus on Cancel ({by}): {panel.FocusNow}");
                await LauncherWaitForSelfTest(() => begun() == expected, $"{what}: the install runs ({by})", require);
                clock.Pass(LauncherSecondPress.Moment / 2);
                await Push(by, from, second: true); // the mouse and the finger are where they were
                await Push(by, at, second: true);
                require(runs() && panel._question.Asked is null, $"the second press of a double one on {what} does nothing ({by})");
                clock.Pass(LauncherSecondPress.Moment / 2);
                await Push(by, at, second: false);
                var box = panel._question;
                require(runs() && box.Asked is { Keep: "Go on", Do: "Stop" } && box._keep.HasFocus(), $"a later press on {what} asks first, with the focus on Go on ({by}): {box.Asked}");
                await Push(by, box._do.GetGlobalRect().GetCenter(), second: true);
                require(runs() && box.Asked is not null, $"the second press of a double one does not answer the question on {what} ({by})");
                clock.Pass(LauncherQuestion.Quiet);
                await Push(by, box._keep.GetGlobalRect().GetCenter(), second: false);
                require(runs() && box.Asked is null && button.HasFocus(), $"Go on leaves {what} at work and the focus where it was ({by})");
                await Push(by, at, second: true);
                require(runs() && box.Asked is null, $"the second press of a double Go on does not ask again ({by})");
                clock.Pass(LauncherQuestion.Quiet);
                await Push(by, at, second: false);
                clock.Pass(LauncherQuestion.Quiet);
                if (by is "key" or "pad") await Aside(by);
                require(runs() && (by is not ("key" or "pad") || box.OnDo), $"right goes to Stop ({by}): {box.Asked}, {window.GuiGetFocusOwner()?.GetPath()}");
                await Push(by, box._do.GetGlobalRect().GetCenter(), second: false);
                await LauncherWaitForSelfTest(ended, $"Stop cancels {what} ({by})", require);
                require(box.Asked is null, "the box went with the answer");
                clock.Pass(LauncherSecondPress.Moment / 2);
                for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                require(panel._view.Row(begins()!.Value) is { Focused: true }, $"the focus is on {what} again ({by}): {panel.FocusNow}");
                await Push(by, from, second: true);
                require(ended() && begun() == expected, $"the second press of a double one that cancels on {what} begins nothing ({by}): {begun() - expected}");
                clock.Pass(LauncherSecondPress.Moment / 2);
            }
        }

        async Task Aside(string by)
        {
            foreach (var down in new[] { true, false })
                window.PushInput(by == "key" ? new InputEventKey { Keycode = Key.Right, PhysicalKeycode = Key.Right, Pressed = down } : new InputEventJoypadButton { ButtonIndex = JoyButton.DpadRight, Pressed = down }, inLocalCoords: true);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        async Task Push(string by, Vector2 at, bool second)
        {
            // The engine gives a finger to the buttons as a mouse of its own number.
            var mouse = by == "finger" ? (int)InputEvent.DeviceIdEmulation : 0;
            if (by is "mouse" or "finger") window.PushInput(new InputEventMouseMotion { Device = mouse, Position = at, GlobalPosition = at }, inLocalCoords: true);
            foreach (var down in new[] { true, false })
                window.PushInput(by switch
                {
                    "key" => new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down },
                    "pad" => new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = down },
                    _ => new InputEventMouseButton { Device = mouse, ButtonIndex = MouseButton.Left, Position = at, GlobalPosition = at, Pressed = down, DoubleClick = second && down },
                }, inLocalCoords: true);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
