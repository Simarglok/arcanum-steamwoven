using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// The question before the unpacking, the copy and the game data are stopped, and the way into the launcher at a start. The buttons of the HD and of the update are pressed in the
// test of the double press. (ARC-UI-6737, ARC-UI-6743)
public partial class ViewerToolsApp
{
    /// <summary>With ARC_LAUNCHER_QUESTION_SHOTS=DIR the screen is saved before the press, with the question and after the stop, at 1280x800.</summary>
    private async Task LauncherQuestionForSelfTest(Action<bool, string> require)
    {
        var window = (SubViewport)GetViewport();
        var was = window.Size;
        window.Size = new(1280, 800);
        var clock = new HandClock();
        var family = (Arcanum.Input.GlyphFamily?)null;
        var panel = new LauncherPanel { Clock = clock, Pad = () => family };
        AddChild(panel);
        panel.Layer++; // over the launcher that is open, which would keep the focus for itself
        LauncherUnderneath(false);
        var stops = 0;
        panel.CancelInstallRequested += () => stops++;
        var box = panel._question;
        Button Cancel() => panel._view.Row(new(LauncherSpot.Cancel))!._button;
        async Task Frames() { for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Press(Func<bool, InputEvent> input) { foreach (var down in new[] { true, false }) window.PushInput(input(down), inLocalCoords: true); await Frames(); }
        Task Pad(JoyButton button) => Press(down => new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId });
        Task Hit(Key key) => Press(down => new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
        Task Click(Control at) => Press(down => new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = at.GetGlobalRect().GetCenter(), GlobalPosition = at.GetGlobalRect().GetCenter(), Pressed = down });
        async Task Shot(string name)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_QUESTION_SHOTS") is not { Length: > 0 } folder) return;
            await Frames();
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = window.GetTexture().GetImage();
            require(image.SavePng(System.IO.Path.Combine(folder, name + ".png")) == Error.Ok, "the picture of the question was not written");
        }
        try
        {
            foreach (var kind in new[] { LauncherWorkKind.Unpack, LauncherWorkKind.Copy, LauncherWorkKind.GameData })
            {
                var screen = new LauncherScreen(new(LauncherSettingsReadStatus.Read, _launcherSettings, [], []), GameFolderStartup.Resolve(_launcherSettings, _launcherPlatformForSelfTest!), LauncherShowReason.Requested);
                void Begin()
                {
                    if (kind == LauncherWorkKind.Unpack) { screen.BeginInstall("setup.exe", "Games/Arcanum"); screen.InstallProgress(new(GogInstallStage.Unpacking, 3120, 5034, 745L << 20, 1201L << 20, null)); }
                    else if (kind == LauncherWorkKind.Copy) screen.BeginSteamImport("depot", "Games/Arcanum");
                    else screen.BeginPrototypes();
                    panel.Render(screen);
                }
                Begin();
                await Frames();
                clock.Pass(LauncherSecondPress.Moment);
                var before = stops;
                if (kind == LauncherWorkKind.Unpack) await Shot("cancel-before");
                await Click(Cancel());
                require(stops == before && box.Asked is not null && box.Asked == LauncherModel.Work(panel.State!)!.Question && box._keep.HasFocus() && box.IsVisibleInTree(), $"Cancel of {kind} asks: {box.Asked}");
                if (kind == LauncherWorkKind.Unpack)
                {
                    await Shot("cancel-asks");
                    family = Arcanum.Input.GlyphFamily.Xbox;
                    await Frames();
                    await Shot("cancel-asks-pad");
                    require(panel.PromptsForSelfTest() == "A Go on   B Go on", "the prompts name the answers: " + panel.PromptsForSelfTest());
                    family = null;
                }
                // Tab and the arrows stay between the answers, and nothing under the box is pressed.
                clock.Pass(LauncherQuestion.Quiet);
                foreach (var key in new[] { Key.Tab, Key.Tab, Key.Up, Key.Down, Key.Left })
                {
                    await Hit(key);
                    require(box._keep.HasFocus() || box._do.HasFocus(), $"the focus stays in the box after {key}: {window.GuiGetFocusOwner()?.Name}");
                }
                await Pad(JoyButton.RightShoulder);
                require(panel.PageShown == LauncherPage.Play && box.Asked is not null, "RB turns no page under the box");
                // Esc and B are Go on.
                await Hit(Key.Escape);
                require(box.Asked is null && stops == before, "Esc goes on");
                clock.Pass(LauncherQuestion.Quiet);
                Cancel().GrabFocus();
                await Hit(Key.Enter);
                clock.Pass(LauncherQuestion.Quiet);
                await Pad(JoyButton.B);
                require(box.Asked is null && stops == before && Cancel().HasFocus(), "B goes on, with the focus on Cancel again");
                clock.Pass(LauncherQuestion.Quiet);
                await Pad(JoyButton.A);
                clock.Pass(LauncherQuestion.Quiet);
                await Pad(JoyButton.DpadRight);
                await Pad(JoyButton.A);
                require(box.Asked is null && stops == before + 1, $"Stop stops {kind}: {stops - before}");
                // The work ends while the question stands: the box goes, and the press that was meant for it lands on nothing.
                clock.Pass(LauncherQuestion.Quiet);
                await Click(Cancel());
                require(box.Asked is not null, "asked again");
                clock.Pass(LauncherQuestion.Quiet);
                var played = 0;
                void Played() => played++;
                panel.PlayRequested += Played;
                if (kind == LauncherWorkKind.Unpack) screen.InstallDone(new(GogInstallStatus.Cancelled));
                else if (kind == LauncherWorkKind.Copy) screen.SteamImportDone(new(SteamImportStatus.Cancelled));
                else screen.PrototypesDone(new(PrototypeProvisionStatus.Cancelled));
                panel.Render(screen);
                await Frames();
                require(box.Asked is null && !box.Visible, "the question goes with the work");
                if (kind == LauncherWorkKind.Unpack) await Shot("cancel-stopped"); // what one press of Cancel gave before it asked
                await Pad(JoyButton.A);
                await Hit(Key.Enter);
                require(played == 0 && stops == before + 1, "a press meant for the box starts nothing");
                panel.PlayRequested -= Played;
            }
        }
        finally
        {
            LauncherUnderneath(true);
            RemoveChild(panel);
            panel.QueueFree();
            window.Size = was;
        }
        GD.Print("ARC-UI-6743 launcher question: Cancel of the unpacking, the copy and the game data asks, by mouse, keys and pad; Go on, Esc and B leave the work alone, a double press answers nothing, and the box goes with the work");
    }

    /// <summary>A start that would pass the launcher over: which held button asks for it, on which pad and when. (ARC-UI-6737)</summary>
    private async Task LauncherStartHoldForSelfTest(Action<bool, string> require)
    {
        var shown = "";
        // The pads come and go by the frame of the wait; the engine's own state of the buttons is not touched.
        async Task<bool> Asked(Func<int, (int Pad, JoyButton Button)[]> held, bool shift = false, bool focused = true, Func<int, int[]>? pads = null)
        {
            var frame = 0;
            return await LauncherStartHold.Asked(this, new(() => { frame++; return focused; }, () => shift, () => pads?.Invoke(frame) ?? [0], (pad, button) => held(frame).Contains((pad, button))), line => shown = line, () => false, wait: 150);
        }
        require(await Asked(_ => [(0, JoyButton.Back)]), "View held from the start");
        require(shown.EndsWith("hold Shift, or View on a gamepad, to open the launcher", StringComparison.Ordinal), "the line of the wait names both ways: " + shown);
        require(await Asked(_ => [(3, JoyButton.Back)], pads: frame => frame < 5 ? [] : [3]), "View on a pad that comes late");
        require(await Asked(_ => [(2, JoyButton.Back)], pads: _ => [0, 2]), "View on another pad than the first");
        require(await Asked(_ => [], shift: true), "Shift held");
        require(!await Asked(_ => [(0, JoyButton.A), (0, JoyButton.B), (0, JoyButton.Start), (0, JoyButton.Guide)]), "A and B, held from the shell, ask for nothing, nor does another button");
        require(!await Asked(_ => [(0, JoyButton.Back)], focused: false), "View while another window has the focus");
        require(!await Asked(_ => []), "nothing held");
        GD.Print("ARC-UI-6737 launcher at a start: View from the start, on a late pad and on another pad, and Shift open it; A, B, no focus and nothing do not");
    }
}
