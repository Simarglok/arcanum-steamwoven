using Arcanum.Data.Content;
using Arcanum.Data.Hd;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// The launcher's list and details on a panel of the test's own: what the model gives is what is drawn, every control is reached with the cross and whole in view, nothing is cut or too small in two windows and three sizes of the
// text, and the presses the layout was chosen for are counted. (ARC-UI-6744)
public partial class ViewerToolsApp
{
    /// <summary>The panel of these tests, with states made by hand and what it asked of a host.</summary>
    private sealed class LauncherStage(SubViewport window, LauncherPanel panel, HandClock clock)
    {
        public readonly List<string> Asked = [];
        public SubViewport Window => window;
        public LauncherPanel Panel => panel;
        public HandClock Clock => clock;
        public GlyphFamily? Pad = GlyphFamily.Xbox;
        public LauncherScreen Screen = null!;
        public string Folders = "";
        public async Task Frames(int count = 3) { for (var frame = 0; frame < count; frame++) await panel.ToSignal(panel.GetTree(), SceneTree.SignalName.ProcessFrame); }
        /// <summary>One press of a button of the pad, long after the one before.</summary>
        public async Task Press(JoyButton button)
        {
            clock.Pass(LauncherQuestion.Quiet);
            foreach (var down in new[] { true, false }) window.PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId }, inLocalCoords: true);
            await Frames(2);
        }
        public async Task Hit(Key key)
        {
            clock.Pass(LauncherQuestion.Quiet);
            foreach (var down in new[] { true, false }) window.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down }, inLocalCoords: true);
            await Frames(2);
        }
        public async Task Click(Control at, bool finger = false)
        {
            clock.Pass(LauncherQuestion.Quiet);
            // The engine makes one press of a finger and its mouse; both ends of both, pushed by hand, would be two.
            var (place, device) = (at.GetGlobalRect().GetCenter(), finger ? (int)InputEvent.DeviceIdEmulation : 0);
            foreach (var down in new[] { true, false })
            {
                if (finger && down) window.PushInput(new InputEventScreenTouch { Position = place, Pressed = down }, inLocalCoords: true);
                window.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Device = device, Position = place, GlobalPosition = place, Pressed = down }, inLocalCoords: true);
                await Frames(1); // the button is down for a frame, as in a real hand
            }
            await Frames(2);
        }
        /// <summary>What has the engine's focus, among the rows of the screen.</summary>
        public LauncherFocus? Focus => panel._view.Rows.FirstOrDefault(row => row.Focused)?.Key;
        public LauncherPageView Page => LauncherModel.Page(panel.PageShown, panel.State!);
    }

    private static readonly LauncherPage[] FivePages = [LauncherPage.Play, LauncherPage.Screen, LauncherPage.Hd, LauncherPage.Game, LauncherPage.Advanced];
    private static readonly LauncherPage[] EveryPage = [.. FivePages, LauncherPage.HdEffects, LauncherPage.HdFonts, LauncherPage.Steam, LauncherPage.Folders];
    private static readonly string ExampleFolder = @"D:\GOG Games\Arcanum";

    private static GameFolderCheck ExampleGame(string path, GameFolderOrigin origin = GameFolderOrigin.DefaultFolder) => new(GameFolderStatus.Ready, path, origin, Identity: new("1.0.7.4", 13, new string('a', 64), true, []));

    private static LauncherScreen ExampleScreen(GameFolderCheck? folder, LauncherShowReason reason = LauncherShowReason.Requested, params GameFolderCheck[] found)
    {
        var settings = LauncherSettings.Defaults;
        var ready = folder is { Ready: true };
        return new(new(LauncherSettingsReadStatus.Read, settings, [], []), new(ready ? GameFolderStartupStatus.Ready : GameFolderStartupStatus.NotFound, ready ? folder : null, null, folder, new(found), false, true, settings, false), reason);
    }

    private static HdArchiveDescription ExampleHd(int day) => new(new(2026, 12, day, 12, 0, 0, TimeSpan.Zero), "p", new('0', 64), null, new('0', 64), 69_099, 3_410_000_000);

    private static LauncherHdArchiveScreen ExampleArchive(int? newer = null)
    {
        var archive = new LauncherHdArchiveScreen(windows: true);
        archive.Installed(ExampleHd(20), null, HdArchiveRepair.Nothing);
        archive.Look(@"D:\Cloud\Steamwoven");
        archive.Looked(newer is { } day ? new(HdArchiveLookStatus.Newer, @"D:\Cloud\Steamwoven\steamwoven-hd.zip", ExampleHd(day)) : new(HdArchiveLookStatus.Current, @"D:\Cloud\Steamwoven\steamwoven-hd.zip", ExampleHd(20)));
        return archive;
    }

    private static LauncherUpdateScreen ExampleUpdate(params Action<LauncherUpdateScreen>[] steps)
    {
        var build = new LauncherUpdateManifest("nightly-2026-12-28", new string('a', 40), "2026-12-28", new(2026, 12, 28, 1, 2, 3, TimeSpan.Zero), [new(LauncherUpdateSystem.WindowsX64, "a.zip", 114_000_000, new string('0', 64))]);
        var update = new LauncherUpdateScreen(new ViewerBuildInfo(new string('b', 40), "2026-12-27") { Time = build.Time.AddDays(-1) }, new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.WindowsX64, @"D:\Games", LauncherUpdateExchange.Product + ".exe"));
        update.Looked(new(LauncherUpdateStatus.Done, build));
        foreach (var step in steps) step(update);
        return update;
    }

    private static LauncherMonitorList ExampleMonitors(int count)
    {
        LauncherScreenInfo[] attached = [LauncherScreenInfo.Create(0, "Built-in Display", 0, 0, 1, new(0, 0, 1920, 1080)), LauncherScreenInfo.Create(1, "DELL U2720Q", 1920, 0, 1, new(1920, 0, 3840, 2110))];
        return LauncherMonitors.List(LauncherMonitor.System, attached[..count]);
    }

    /// <summary>With ARC_LAUNCHER_SCREEN_SHOTS=DIR the pages are saved at 1920x1080 and 1280x800.</summary>
    private async Task LauncherScreenForSelfTest(string directory, Action<bool, string> require)
    {
        // All that is wrong is told at once: a page that is too narrow is so for many of its lines.
        var wrong = new List<string>();
        try { await LauncherScreenForSelfTestAsync(directory, (value, why) => { if (!value) wrong.Add(why); }); }
        catch (Exception error) when (wrong.Count > 0) { wrong.Add("then " + error.Message); }
        foreach (var why in wrong.Take(40)) GD.PrintErr("launcher screen: " + why);
        require(wrong.Count == 0, $"{wrong.Count} checks of the screen failed, the first: {wrong.FirstOrDefault()}");
    }

    private async Task LauncherScreenForSelfTestAsync(string directory, Action<bool, string> require)
    {
        var window = new SubViewport { Size = new(1920, 1080), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(window);
        LauncherStage stage = null!;
        var clock = new HandClock();
        var panel = new LauncherPanel { Clock = clock, Pad = () => stage.Pad, Build = new ViewerBuildInfo("1a2b3c4d5e" + new string('f', 30), "2026-12-27") };
        stage = new(window, panel, clock);
        window.AddChild(panel);
        panel.PlayRequested += () => stage.Asked.Add("play");
        panel.QuitRequested += () => stage.Asked.Add("quit");
        panel.ResetRequested += () => stage.Asked.Add("reset");
        panel.HdArchivePressed += () => stage.Asked.Add("hd archive");
        panel.UpdateActionRequested += () => stage.Asked.Add("update");
        panel.CandidateRequested += at => stage.Asked.Add("candidate " + at);
        panel.HdPackRequested += mode => { stage.Asked.Add("pack " + mode); panel.Hd = panel.Hd with { Pack = mode }; };
        panel.HdRequested += on => { stage.Asked.Add("hd " + on); panel.Hd = panel.Hd with { Hd = on }; };
        panel.ChoiceRequested += change => { stage.Asked.Add("choice"); stage.Screen.Choose(change); panel.Render(stage.Screen); };
        panel.WindowRequested += kind =>
        {
            stage.Asked.Add("window " + (kind?.ToString() ?? "Windowed"));
            stage.Screen.SetWindowMode(kind is null ? LauncherWindowMode.Windowed : LauncherWindowMode.Fullscreen, kind ?? stage.Screen.Settings.Display.Kind);
            panel.Render(stage.Screen);
        };
        panel.EffectsRequested += effects => { stage.Asked.Add("effects"); panel.Hd = panel.Hd with { Effects = effects }; };
        panel._fonts.Asked += change => { stage.Asked.Add("fonts"); change(stage.Screen); panel._fonts.Fill(panel._shown); };
        panel.PageTurned += () => { if (panel.Shows(LauncherPage.HdFonts)) panel._fonts.Fill(panel._shown); };
        // The folders of the launcher's own list.
        var many = System.IO.Path.Combine(directory, "to pick from");
        foreach (var name in Enumerable.Range(0, 14).Select(at => $"Folder {at:00}").Append("A folder with a long name that does not fit beside anything else")) System.IO.Directory.CreateDirectory(System.IO.Path.Combine(many, name));
        stage.Folders = many;
        void Show(LauncherScreen screen, bool hd = true, int monitors = 1, LauncherHdArchiveScreen? archive = null, LauncherUpdateScreen? update = null)
        {
            if (panel.IsOpen) panel.CloseView();
            stage.Screen = screen;
            panel.Hd = new(hd, HdPackSourceMode.Auto, WorldZoomCap: 2, Reads: "HD pack: installed, of 2026-12-20", Theme: PadKitFiles.Theme == PadThemes.Glass ? PadTheme.Glass : PadTheme.Wood);
            (panel.Monitors, panel.HdArchive, panel.Update) = (ExampleMonitors(monitors), archive, update);
            panel.Render(screen);
            stage.Asked.Clear();
        }
        LauncherScreen Ready() => ExampleScreen(ExampleGame(ExampleFolder), found: [ExampleGame(ExampleFolder), ExampleGame(@"C:\Program Files (x86)\Steam\steamapps\common\Arcanum")]);
        try
        {
            if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_PROBE") == "shots") { await LauncherScreenShots(stage, Show, Ready, require); return; }
            LauncherColoursAreRead(require);
            await LauncherPressesAreCounted(stage, () => Show(Ready(), monitors: 2), require);
            await LauncherValuesAndPresses(stage, screen => Show(screen ?? Ready(), monitors: 2, archive: ExampleArchive()), require);
            await LauncherWorkHasTheScreen(stage, () => Show(Ready(), archive: ExampleArchive(30)), require);
            await LauncherTallLineIsWhole(stage, () => Show(Ready()), require);
            await LauncherScreenShots(stage, Show, Ready, require);

            // Every page whole and reached, in the states that change what stands on them.
            foreach (var (name, screen, hd, monitors, archive, update) in new (string, LauncherScreen, bool, int, LauncherHdArchiveScreen?, LauncherUpdateScreen?)[]
                     {
                         ("ready, HD on, two monitors", Ready(), true, 2, ExampleArchive(30), ExampleUpdate()),
                         ("ready, HD off, one monitor", Ready(), false, 1, null, null),
                         ("no game folder", ExampleScreen(null, LauncherShowReason.FirstRun), true, 1, ExampleArchive(), null),
                         ("a folder that is gone", ExampleScreen(new(GameFolderStatus.MissingFolder, System.IO.Path.Combine(directory, "a game that was moved to another disk"), GameFolderOrigin.Chosen), LauncherShowReason.FolderGone), false, 2, ExampleArchive(), ExampleUpdate(update => update.Begin(), update => update.Ended(LauncherUpdateStatus.CannotWrite))),
                     })
            {
                Show(screen, hd, monitors, archive, update);
                await LauncherFitsForSelfTest(panel, name, require, stage, hd && monitors == 2 ? EveryPage : null);
            }
        }
        finally { RemoveChild(window); window.QueueFree(); }
        GD.Print("ARC-UI-6744 self-test launcher screen PASS pages drawn from the model, presses counted, values, window rest, back, installation, reach and fit at two windows and three sizes of the text, with and without the margin of a television");
    }

    /// <summary>The presses the layout was chosen for, from the focus the launcher opens with.</summary>
    private static async Task LauncherPressesAreCounted(LauncherStage stage, Action show, Action<bool, string> require)
    {
        show(); await stage.Frames(4);
        require(stage.Focus is { Spot: LauncherSpot.Play } && stage.Page.CanPlay, "a game that is ready: the focus is on Play: " + stage.Focus);
        var facts = stage.Panel._view.FindChild("Facts", true, false).ChildList().OfType<HBoxContainer>().Select(row => ((Label)row.GetChild(0)).Text).ToArray();
        require(facts.SequenceEqual(["Build", "HD", "Rules", "Window", "Game folder"]), "beside it stands what Play starts: " + string.Join(", ", facts));
        await stage.Press(JoyButton.A);
        require(stage.Asked.SequenceEqual(["play"]), "one A plays: " + string.Join(", ", stage.Asked));
        stage.Asked.Clear();
        await stage.Press(JoyButton.RightShoulder);
        require(stage.Focus is { Spot: LauncherSpot.Line, Line.Id: LauncherLineId.Window }, "one RB leads to the line Window: " + stage.Focus);
        await stage.Press(JoyButton.DpadRight); await stage.Press(JoyButton.DpadRight);
        require(stage.Page.Line(new(LauncherLineId.Window))!.Value == "Windowed" && stage.Asked.Count == 0, "RB, right, right: Windowed is chosen, and nothing switched on the way: " + string.Join(", ", stage.Asked));
        stage.Clock.Pass(LauncherPanel.WindowRest); await stage.Frames();
        require(stage.Asked.SequenceEqual(["window Windowed"]) && stage.Focus is { Spot: LauncherSpot.Line }, "after its rest the window changes once: " + string.Join(", ", stage.Asked));
        stage.Asked.Clear();
        // Play does not wait for the rest.
        await stage.Press(JoyButton.DpadLeft); await stage.Press(JoyButton.B); await stage.Press(JoyButton.A);
        require(stage.Asked.SequenceEqual(["window Borderless", "play"]), "Play takes the value that still rests: " + string.Join(", ", stage.Asked));
        show(); await stage.Frames();
        await stage.Press(JoyButton.RightShoulder); await stage.Press(JoyButton.RightShoulder); await stage.Press(JoyButton.DpadLeft);
        require(stage.Asked.SequenceEqual(["hd False"]), "RB, RB, left turns HD off: " + string.Join(", ", stage.Asked));
    }

    private async Task LauncherValuesAndPresses(LauncherStage stage, Action<LauncherScreen?> show, Action<bool, string> require)
    {
        var (panel, view) = (stage.Panel, stage.Panel._view);
        string Signs() => string.Join(' ', view.Rows.Where(row => row.Key.Spot == LauncherSpot.Line && row.Text is { } text && stage.Page.Line(row.Key.Line)!.Choices.Count > 0 && (text.Before || text.After)).Select(row => $"{row.Key.Line.Id}{(row.Text.Before ? "<" : "")}{(row.Text.After ? ">" : "")}"));
        show(null); await stage.Frames(4);
        await stage.Press(JoyButton.RightShoulder);
        await stage.Press(JoyButton.DpadLeft); await stage.Press(JoyButton.DpadLeft);
        require(stage.Page.Line(new(LauncherLineId.Window))!.Chosen == 0 && Signs() == "Window>", "at the first value only the sign to the right stands, at this line alone: " + Signs());
        await stage.Press(JoyButton.DpadRight);
        require(Signs() == "Window<>", "in the middle both: " + Signs());
        // The stick, whose one move is many events; and a key that is held.
        foreach (var at in new[] { .3f, .6f, .9f, 1f, .7f, .2f }) stage.Window.PushInput(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = at, Device = SimulatedPadId }, inLocalCoords: true);
        await stage.Frames();
        require(stage.Page.Line(new(LauncherLineId.Window))!.Chosen == 2 && Signs() == "Window<", "one move of the stick is one step: " + Signs());
        foreach (var echo in new[] { false, true, true, true }) stage.Window.PushInput(new InputEventKey { Keycode = Key.Left, PhysicalKeycode = Key.Left, Pressed = true, Echo = echo }, inLocalCoords: true);
        await stage.Frames();
        require(stage.Page.Line(new(LauncherLineId.Window))!.Chosen == 0, "a held key goes on through the values and stops at the end");
        stage.Window.PushInput(new InputEventKey { Keycode = Key.Left, PhysicalKeycode = Key.Left, Pressed = false }, inLocalCoords: true);
        await LauncherHeldGoesOn(stage, require);
        stage.Clock.Pass(LauncherPanel.WindowRest); await stage.Frames();
        // A to the choices, B back.
        await stage.Press(JoyButton.DpadDown); await stage.Press(JoyButton.DpadDown);
        require(stage.Focus is { Line.Id: LauncherLineId.WorldZoom } && panel.PromptsForSelfTest() == "A Choices   B To Play   LB RB Pages", $"the prompts of a line: {stage.Focus}, {panel.PromptsForSelfTest()}");
        await stage.Press(JoyButton.A);
        require(stage.Focus is { Spot: LauncherSpot.Choice, At: 0 } && panel.PromptsForSelfTest() == "B To the list   LB RB Pages", $"A leads to the value that is taken, where A does nothing: {stage.Focus}, {panel.PromptsForSelfTest()}");
        await stage.Press(JoyButton.DpadDown); await stage.Press(JoyButton.DpadDown); await stage.Press(JoyButton.DpadDown);
        require(stage.Focus is { At: 3 } && ((Label)view.FindChild("Help", true, false)).Text.Contains("Needs a larger window", StringComparison.Ordinal), "a value that cannot be had says why");
        await stage.Press(JoyButton.A);
        require(stage.Focus is { At: 3 } && stage.Asked.All(asked => asked.StartsWith("window", StringComparison.Ordinal)), "and is not taken: " + string.Join(", ", stage.Asked));
        await stage.Press(JoyButton.B);
        require(stage.Focus is { Spot: LauncherSpot.Line, Line.Id: LauncherLineId.WorldZoom }, "B leads back to the line: " + stage.Focus);
        await stage.Press(JoyButton.B);
        require(panel.PageShown == LauncherPage.Play && stage.Focus is { Spot: LauncherSpot.Play }, "then to Play");
        await stage.Press(JoyButton.B); await stage.Press(JoyButton.B);
        require(stage.Focus is { Spot: LauncherSpot.Quit } && !stage.Asked.Contains("quit"), "then to Quit, which it does not press");

        // The keys do the same, with their own names.
        stage.Pad = null;
        await stage.Hit(Key.E);
        require(panel.PageShown == LauncherPage.Screen && panel.PromptsForSelfTest() == "Enter Choices   Esc To Play   Q E Pages", "E turns the page: " + panel.PromptsForSelfTest());
        await stage.Hit(Key.E); await stage.Hit(Key.Q); await stage.Hit(Key.Escape);
        require(panel.PageShown == LauncherPage.Play, "Q turns back and Esc leads to Play");
        stage.Window.PushInput(new InputEventKey { Keycode = (Key)0x0423, PhysicalKeycode = Key.E, Pressed = true }, inLocalCoords: true); await stage.Frames();
        require(panel.PageShown == LauncherPage.Screen, "the key of E turns the page on a keyboard without Latin letters");

        // Mouse and finger press a tab, a line and a value directly, and no prompt is shown.
        foreach (var finger in new[] { false, true })
        {
            show(null); await stage.Frames(4);
            await stage.Click(view.Row(new(LauncherSpot.Tab, (int)LauncherPage.Game))!, finger);
            require(panel.PageShown == LauncherPage.Game && panel.PromptsNow.Count == 0, $"a tab opens its page (finger {finger})");
            await stage.Click(view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.Rules)))!, finger);
            require(view.Row(new(LauncherSpot.Choice, 1, new(LauncherLineId.Rules))) is not null, $"a line shows its values (finger {finger})");
            var other = 1 - stage.Page.Line(new(LauncherLineId.Rules))!.Chosen;
            await stage.Click(view.Row(new(LauncherSpot.Choice, other, new(LauncherLineId.Rules)))!, finger);
            require(stage.Asked.SequenceEqual(["choice"]) && stage.Page.Line(new(LauncherLineId.Rules))!.Chosen == other, $"one press takes the value (finger {finger}): {string.Join(", ", stage.Asked)}");
            await stage.Click(view.Row(new(LauncherSpot.Tab, (int)LauncherPage.Play))!, finger);
            await stage.Click(view.Row(new(LauncherSpot.Play))!, finger);
            require(stage.Asked[^1] == "play", $"and one press plays (finger {finger})");
        }
        // Another folder that was found, and the two presses of the archives.
        stage.Pad = GlyphFamily.Xbox;
        show(null); await stage.Frames();
        panel.Open(LauncherPage.Game); await stage.Frames();
        await stage.Press(JoyButton.DpadDown); await stage.Press(JoyButton.DpadRight); await stage.Press(JoyButton.A);
        require(stage.Asked.SequenceEqual(["candidate 1"]), "right leads to the press beside a line: " + string.Join(", ", stage.Asked));
        // HD source: left and right pass over Custom, which asks for a folder.
        show(null); panel.Open(LauncherPage.Hd); await stage.Frames();
        view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.HdSource)))!._button.GrabFocus(); await stage.Frames();
        for (var press = 0; press < 3; press++) await stage.Press(JoyButton.DpadRight);
        require(stage.Asked.SequenceEqual(["pack GameFolder"]), "Custom is passed over: " + string.Join(", ", stage.Asked));
        await stage.Press(JoyButton.A); await stage.Press(JoyButton.DpadDown); await stage.Press(JoyButton.A);
        require(stage.Asked[^1] == "pack Custom", "and taken with A");
        // Reset asks, with the focus on what keeps everything.
        panel.Open(LauncherPage.Advanced); await stage.Frames();
        view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.Reset)))!._button.GrabFocus(); await stage.Frames();
        await stage.Press(JoyButton.A);
        require(panel._question.Asked == LauncherModel.ResetQuestion && panel._question._keep.HasFocus() && panel.PromptsForSelfTest() == "A Keep them   B Keep them", "Reset asks first: " + panel.PromptsForSelfTest());
        await stage.Press(JoyButton.B);
        require(panel._question.Asked is null && stage.Focus is { Line.Id: LauncherLineId.Reset } && !stage.Asked.Contains("reset"), "B keeps the settings, with the focus where it was: " + stage.Focus);
        await stage.Press(JoyButton.A); await stage.Press(JoyButton.DpadRight); await stage.Press(JoyButton.A);
        require(stage.Asked[^1] == "reset", "Reset resets");
        // What was not stored is named for both, HD and the launcher's own file.
        panel.Hd = panel.Hd with { Problem = "the HD settings could not be saved" };
        stage.Screen.Kept(LauncherSettingsSaveStatus.Failed);
        panel.Render(stage.Screen); panel.Open(LauncherPage.Screen); await stage.Frames();
        stage.Screen.Kept(LauncherSettingsSaveStatus.RefusedUnreadable); panel.Render(stage.Screen); await stage.Frames();
        var said = (Label)view.FindChild("Said", true, false);
        require(said.IsVisibleInTree() && said.Text.Contains("The HD settings could not be saved.", StringComparison.Ordinal) && said.Text.Contains("cannot be read", StringComparison.Ordinal), "both failures are named: " + said.Text);
        await stage.Press(JoyButton.DpadDown);
        require(!said.Visible, "until the focus moves");
        // Without a game the focus is on what is missing; when it is there, on Play.
        show(ExampleScreen(null, LauncherShowReason.FirstRun)); await stage.Frames();
        require(stage.Focus is { Spot: LauncherSpot.Sentence, At: 0 } && view.Row(new(LauncherSpot.Play)) is null && panel.PromptsForSelfTest().StartsWith("A Choose folder", StringComparison.Ordinal), "without a game the focus is on what is missing: " + panel.PromptsForSelfTest());
        stage.Screen.UseFolder(ExampleGame(ExampleFolder)); panel.Render(stage.Screen); await stage.Frames();
        require(stage.Focus is { Spot: LauncherSpot.Play }, "and on Play once the game is there: " + stage.Focus);
        // A page below another: B leads to its line.
        await stage.Press(JoyButton.RightShoulder); await stage.Press(JoyButton.RightShoulder); await stage.Press(JoyButton.RightShoulder);
        panel.PressLineForSelfTest(LauncherPage.Game, LauncherLineId.SteamCopy); await stage.Frames();
        require(stage.Focus is { Line.Id: LauncherLineId.SteamConsole } && panel.PromptsForSelfTest() == "A Open   B To Game   LB RB Pages", $"the steps for Steam have the focus: {stage.Focus}, {panel.PromptsForSelfTest()}");
        await stage.Press(JoyButton.B);
        require(panel.PageShown == LauncherPage.Game && stage.Focus is { Line.Id: LauncherLineId.SteamCopy }, "B leads back to the line that opened them: " + stage.Focus);
        // The signs at the ends of the pages are the pad's or the keys', and keep their places.
        string Sides() => string.Join(' ', view.FindChild("Tabs", true, false).ChildList().OfType<PanelContainer>().Select(sign => (sign.Modulate.A > 0 ? "" : "no ") + sign.Descendants<Label>()[0].Text));
        require(Sides() == "LB RB", "LB and RB stand beside the pages: " + Sides());
        panel.Open(LauncherPage.Advanced); await stage.Frames();
        require(Sides() == "LB no RB", "nothing after the last page: " + Sides());
        stage.Pad = null; await stage.Hit(Key.Q); await stage.Hit(Key.Q); await stage.Hit(Key.Q); await stage.Hit(Key.Q);
        require(Sides() == "no Q E", "and Q and E with the keys: " + Sides());
        // The mouse and a finger have a button in their place at the bottom, on a page below another only.
        foreach (var finger in new[] { false, true })
        {
            await stage.Click(view.Row(new(LauncherSpot.Tab, (int)LauncherPage.Hd))!, finger);
            require(Sides() == "" && !view._leave.Visible, $"no signs with the mouse or a finger, and no way out of a page of the row (finger {finger})");
            await stage.Click(view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.HdFonts)))!, finger);
            require(panel.PageShown == LauncherPage.HdFonts && view._leave is { Visible: true, Text.Name: "To HD" } && view._leave.Size.Y >= 48 * 1080 / 1728f, $"the page of the fonts has its way out: {panel.PageShown}, {view._leave.Text.Name}, {view._leave.Size}");
            await stage.Click(view._leave, finger);
            require(panel.PageShown == LauncherPage.Hd && stage.Focus is { Line.Id: LauncherLineId.HdFonts }, $"which leads to its line (finger {finger}): {panel.PageShown}, {stage.Focus}");
        }
        stage.Pad = GlyphFamily.Xbox;
    }

    /// <summary>The cross and the stick held to a side go on through the values as they do through a list, and stop where they are let go.</summary>
    private async Task LauncherHeldGoesOn(LauncherStage stage, Action<bool, string> require)
    {
        int Chosen() => stage.Page.Line(new(LauncherLineId.Window))!.Chosen;
        stage.Clock.Pass(LauncherQuestion.Quiet); stage.Asked.Clear();
        void Cross(bool down) => stage.Window.PushInput(new InputEventJoypadButton { ButtonIndex = JoyButton.DpadRight, Pressed = down, Device = SimulatedPadId }, inLocalCoords: true);
        void Stick(float to) => stage.Window.PushInput(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = to, Device = SimulatedPadId }, inLocalCoords: true);
        var began = Time.GetTicksMsec();
        Cross(true);
        require(Chosen() == 1, "the press takes the next value: " + Chosen());
        await LauncherWaitForSelfTest(() => Chosen() == 2, "the held cross does not go on", require);
        require(Time.GetTicksMsec() - began >= PadSteps.RepeatAfter * 1000 - 50, "but only after the wait of the lists");
        Cross(false);
        require(stage.Asked.Count == 0, "the window waits for the rest: " + string.Join(", ", stage.Asked));
        Stick(-1); await LauncherWaitForSelfTest(() => Chosen() == 0, "the held stick does not go on", require);
        Stick(0); Stick(1); Stick(0);
        for (var until = Time.GetTicksMsec() + (ulong)(PadSteps.RepeatAfter * 1500); Time.GetTicksMsec() < until;) await stage.Frames(1);
        require(Chosen() == 1, "a stick that was let go changes nothing more: " + Chosen());
        // Down with a little to the side is down.
        stage.Window.PushInput(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = .9f, Device = SimulatedPadId }, inLocalCoords: true);
        Stick(.6f); Stick(0);
        stage.Window.PushInput(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = 0, Device = SimulatedPadId }, inLocalCoords: true);
        require(stage.Page.Line(new(LauncherLineId.Window))!.Chosen == 1, "a slanted push down changes no value");
        // Down goes on through the rows, and up does not leave them for the pages.
        void Way(JoyButton to, bool down) => stage.Window.PushInput(new InputEventJoypadButton { ButtonIndex = to, Pressed = down, Device = SimulatedPadId }, inLocalCoords: true);
        var rows = stage.Page.Lines;
        Way(JoyButton.DpadDown, true);
        await LauncherWaitForSelfTest(() => stage.Focus?.Line == rows[^1].Key, "the held cross does not go down the list", require);
        Way(JoyButton.DpadDown, false); await stage.Frames();
        Way(JoyButton.DpadUp, true);
        await LauncherWaitForSelfTest(() => stage.Focus?.Line == rows[0].Key, "the held cross does not go up the list", require);
        for (var until = Time.GetTicksMsec() + (ulong)(PadSteps.RepeatEvery * 3000); Time.GetTicksMsec() < until;) await stage.Frames(1);
        Way(JoyButton.DpadUp, false); await stage.Frames();
        require(stage.Focus is { Spot: LauncherSpot.Line, Line.Id: LauncherLineId.Window }, "and stops at the first row: " + stage.Focus);
        for (var until = Time.GetTicksMsec() + 100; Time.GetTicksMsec() < until;) await stage.Frames(1);
        // Held while another page opens, or by a pad that went away, it moves nothing.
        async Task Rests(string what)
        {
            var from = stage.Focus;
            for (var until = Time.GetTicksMsec() + (ulong)(PadSteps.RepeatAfter * 1500); Time.GetTicksMsec() < until;) await stage.Frames(1);
            require(stage.Focus == from && from is { Spot: LauncherSpot.Line }, $"{what}: {from}, then {stage.Focus}");
        }
        Way(JoyButton.DpadDown, true); await stage.Press(JoyButton.RightShoulder);
        await Rests("a direction held from the page before does not run on");
        Way(JoyButton.DpadDown, false); await stage.Frames();
        Way(JoyButton.DpadDown, true); await stage.Frames();
        stage.Panel.PadChanged(SimulatedPadId, false);
        await Rests("a pad that went away holds nothing");
        await stage.Press(JoyButton.LeftShoulder);
    }

    /// <summary>An installation: its own screen, the focus on Cancel, nothing else to press, and afterwards the place it began at.</summary>
    private static async Task LauncherWorkHasTheScreen(LauncherStage stage, Action show, Action<bool, string> require)
    {
        var panel = stage.Panel;
        show(); await stage.Frames();
        await stage.Press(JoyButton.DpadDown);
        require(stage.Focus is { Spot: LauncherSpot.Sentence }, "the offer of the HD is a sentence: " + stage.Focus);
        var archive = panel.HdArchive!;
        archive.Begin(); panel.HdArchive = archive;
        await stage.Frames();
        require(stage.Focus is { Spot: LauncherSpot.Cancel } && panel._view.Rows.Count() == 1 && panel._view._progress.IsVisibleInTree(), "the installation has the screen to itself, the focus on Cancel: " + stage.Focus);
        await stage.Press(JoyButton.RightShoulder);
        require(panel.PageShown == LauncherPage.Play && stage.Focus is { Spot: LauncherSpot.Cancel } && panel.PromptsForSelfTest() == "A Cancel", "the other pages wait: " + panel.PromptsForSelfTest());
        stage.Asked.Clear();
        await stage.Press(JoyButton.A);
        require(stage.Asked.SequenceEqual(["hd archive"]), "Cancel goes to who runs the installation, which asks");
        archive.Ended(new(HdArchiveStatus.Damaged)); panel.HdArchive = archive; await stage.Frames();
        require(stage.Page.Sentences.Any(sentence => sentence.Problem) && stage.Focus is { Spot: LauncherSpot.Sentence or LauncherSpot.Play }, "a failure is a sentence of the first page: " + stage.Focus);
        // The download of a build leaves Play usable.
        panel.HdArchive = null;
        panel.Update = ExampleUpdate(update => update.Begin(), update => update.Downloaded(47_000_000)); await stage.Frames();
        await stage.Press(JoyButton.DpadUp);
        require(stage.Focus is { Spot: LauncherSpot.Play } && panel.PromptsForSelfTest() == "A Play   B To Cancel", $"Play stays during a download: {stage.Focus}, {panel.PromptsForSelfTest()}");
        // A moment that is not cut off.
        panel.Update = ExampleUpdate(update => update.Begin(), update => update.Ended(LauncherUpdateStatus.Done), update => update.Restarting()); await stage.Frames();
        stage.Asked.Clear(); await stage.Press(JoyButton.A);
        require(stage.Focus is { Spot: LauncherSpot.Cancel } && stage.Asked.Count == 0, "what cannot be stopped is not: " + stage.Focus);
        panel.Update = null;
        // An unpacked game is chosen by itself, and Play is next.
        panel.Open(LauncherPage.Game); await stage.Frames();
        stage.Screen.BeginInstall("setup.exe", @"D:\Games\New"); panel.Render(stage.Screen); await stage.Frames();
        stage.Screen.InstallDone(new(GogInstallStatus.Unpacked, null, ExampleGame(@"D:\Games\New"))); panel.Render(stage.Screen); await stage.Frames();
        require(panel.PageShown == LauncherPage.Play && stage.Focus is { Spot: LauncherSpot.Play }, $"after the unpacking Play is next: {panel.PageShown}, {stage.Focus}");
        // A press right after a page came by a press does nothing.
        void Console() => stage.Asked.Add("console");
        panel.SteamConsoleRequested += Console;
        show(); panel.Open(LauncherPage.Game); await stage.Frames();
        panel._view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.SteamCopy)))!._button.GrabFocus();
        stage.Clock.Pass(LauncherQuestion.Quiet);
        foreach (var down in new[] { true, false, true, false })
            stage.Window.PushInput(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = down, Device = SimulatedPadId }, inLocalCoords: true);
        await stage.Frames();
        require(panel.PageShown == LauncherPage.Steam && !stage.Asked.Contains("console"), $"a double press opens the page and presses nothing on it: {panel.PageShown}, {string.Join(", ", stage.Asked)}");
        await stage.Press(JoyButton.A);
        require(stage.Asked.Contains("console"), "a later press does");
        panel.SteamConsoleRequested -= Console;
        // F11 while a value of Window rests: the window stays as F11 made it.
        show(); panel.Open(LauncherPage.Screen); await stage.Frames(); await stage.Press(JoyButton.DpadRight);
        stage.Screen.SetWindowMode(LauncherWindowMode.Windowed, LauncherFullscreenKind.Exclusive); panel.Render(stage.Screen);
        stage.Clock.Pass(TimeSpan.FromSeconds(2)); await stage.Frames();
        require(!stage.Asked.Any(asked => asked.StartsWith("window", StringComparison.Ordinal)), "a value that rested gives way to F11: " + string.Join(", ", stage.Asked));
    }

    private static double LauncherContrast(Color one, Color other)
    {
        static double Light(Color colour) { static double Part(double value) => value <= .03928 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4); return .2126 * Part(colour.R) + .7152 * Part(colour.G) + .0722 * Part(colour.B); }
        var (a, b) = (Light(one), Light(other));
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }

    /// <summary>Without the kit everything that is read has 4.5 : 1 against what lies under it, and the frame of the focus 3 : 1.</summary>
    private static void LauncherColoursAreRead(Action<bool, string> require)
    {
        foreach (var (name, ink, under, least) in new[]
                 {
                     ("a line", LauncherLook.Light, LauncherLook.Plate, 4.5), ("a value", LauncherLook.Dim, LauncherLook.Plate, 4.5), ("a failure", LauncherLook.Red, LauncherLook.Plate, 4.5), ("what cannot be had", LauncherLook.Off, LauncherLook.Ground, 4.5),
                     ("what cannot be had, beside the list", LauncherLook.Off, LauncherLook.Plate, 4.5), ("the line in the details", LauncherLook.Light, LauncherLook.Marked, 4.5), ("its value", LauncherLook.Dim, LauncherLook.Marked, 4.5), ("the focus", LauncherLook.Dark, LauncherLook.Light, 4.5),
                     ("the prompts", LauncherLook.Light, LauncherLook.Ground, 4.5), ("the build", LauncherLook.Dim, LauncherLook.Ground, 4.5), ("the frame", LauncherLook.Light, LauncherLook.Ground, 3), ("the frame beside the list", LauncherLook.Light, LauncherLook.Plate, 3),
                 }) require(LauncherContrast(ink, under) >= least, $"{name} has {LauncherContrast(ink, under):0.0} : 1, not {least} : 1");
    }

    /// <summary>
    /// Every page of an open launcher at 1920x1080 and 1280x800 with the text at 100, 125 and 150 %: every line of the model is drawn with its value, nothing is cut, lies over another or is too small, and with the cross every line
    /// and every value or press beside it is reached and whole in view.
    /// </summary>
    /// <param name="stage">Null for the panel of the host, which is only looked at at one size.</param>
    private async Task LauncherFitsForSelfTest(LauncherPanel panel, string what, Action<bool, string> require, LauncherStage? stage = null, LauncherPage[]? pages = null)
    {
        var window = (SubViewport)panel.GetViewport();
        var (was, look, page) = (window.Size, panel.Look, panel.PageShown);
        async Task Frames(int count) { for (var frame = 0; frame < count; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        foreach (var size in stage is null ? new Vector2I[] { new(1280, 800) } : [new(1920, 1080), new(1280, 800)])
            foreach (var chosen in stage is null ? new[] { PadLook.Usual } : [PadLook.Usual, new(1.25), new(1.5), new(1, true), new(1.25, true), new(1.5, true)])
            {
                (window.Size, panel.Look) = (size, chosen);
                foreach (var shown in pages ?? FivePages)
                {
                    // The lower pages have the longest lists: they are gone through at each size of the text, the middle one with the margin of a television alone.
                    if (stage is not null && !FivePages.Contains(shown) && (chosen == new PadLook(1.25) || chosen == new PadLook(1, true))) continue;
                    var at = $"{what}, {shown}, {size.X}x{size.Y}, text {chosen.Text * 100:0} %{(chosen.Television ? ", television" : "")}";
                    if (shown == LauncherPage.Folders) { panel.Open(LauncherPage.Game); panel.PickFromList(new("Choose a new or empty folder to unpack the game into", NewFolder: "Arcanum"), stage!.Folders, _ => { }); }
                    else panel.Open(shown);
                    await Frames(5);
                    LauncherIsWhole(panel, size, at, require);
                    if (stage is not null) await LauncherIsReached(stage, at, require);
                }
            }
        (window.Size, panel.Look) = (was, look);
        panel.Open(page);
        await Frames(2);
    }

    private static void LauncherIsWhole(LauncherPanel panel, Vector2 size, string at, Action<bool, string> require)
    {
        var (view, state) = (panel._view, panel.State!);
        var (scale, page) = (Math.Min(size.X / 1728f, size.Y / 1080f), LauncherModel.Page(panel.PageShown, state));
        foreach (var line in page.Lines)
        {
            var row = view.Row(new(LauncherSpot.Line, Line: line.Key));
            require(row is not null && row.Text.Name == line.Name && row.Text.Value == (line.Refused.Length > 0 ? line.Refused.TrimEnd('.') : line.Value), $"the line {line.Name} is drawn as the model has it: {row?.Text} ({at})");
        }
        require(!view._aside.Visible || view._aside.GetGlobalRect().End.Y <= view._details.GetGlobalRect().Position.Y + 1 && view._details.Size.Y >= 200 * scale, $"what stays in sight leaves the details their place: {view._aside.GetGlobalRect()}, {view._details.GetGlobalRect()} ({at})");
        require(page.Page != LauncherPage.Steam || view._aside._status.IsVisibleInTree(), $"the stage of the steps for Steam is in sight ({at})");
        if (page.Page == LauncherPage.Play)
            require(view.Rows.Count(row => row.Key.Spot == LauncherSpot.Sentence) == page.Sentences.Count && view.Row(new(LauncherSpot.Play)) is not null == page.CanPlay, $"the sentences and Play are drawn ({at})");
        var (tall, screen) = (LetterHeights(), new Rect2(Vector2.Zero, size).GrowIndividual(-(float)panel.Look.Side * scale + 1, panel.Look.Television ? -54 * scale + 1 : 0, -(float)panel.Look.Side * scale + 1, panel.Look.Television ? -54 * scale + 1 : 0));
        foreach (var label in view.Descendants<Label>().Where(label => label.IsVisibleInTree() && label.Text.Trim().Length > 0))
        {
            var (needs, rect) = (label.GetMinimumSize(), label.GetGlobalRect());
            require(needs.X <= label.Size.X + 1 && needs.Y <= label.Size.Y + 1, $"'{label.Text}' is not cut: needs {needs}, has {label.Size} ({at})");
            var scroll = Above(label);
            require(scroll is null ? screen.Encloses(rect) : rect.Position.X >= scroll.GetGlobalRect().Position.X - 1 && rect.End.X <= scroll.GetGlobalRect().End.X + 1, $"'{label.Text}' lies in its box: {rect} ({at})");
            var least = label.Name.ToString() switch { "Help" or "Remark" => 26, "Heading" or "DetailsTitle" => 34, _ => 22 };
            var grows = label.Name == "BuildInfo" || label.Name == "Letter" ? 1 : panel.Look.Text; // the letter on a disc is as large as the disc has room for
            var units = label.GetThemeFontSize("font_size") * tall(label.GetThemeFont("font")) / scale;
            require(units >= least * grows - .8, $"'{label.Text}' is {units:0.0} high, not {least * grows:0.0} ({at})"); // whole pixels: less than one of them
        }
        var rows = view.Rows.ToArray();
        foreach (var row in rows)
        {
            var rect = row._button.GetGlobalRect();
            require(rect.Size.X >= 48 * scale && rect.Size.Y >= 48 * scale, $"{row.Key} is large enough for a finger: {rect.Size / scale} ({at})");
            foreach (var other in rows) if (other != row && Above(row) == Above(other)) require(!rect.Grow(-1).Intersects(other._button.GetGlobalRect()), $"{row.Key} does not lie over {other.Key} ({at})");
        }
        foreach (var scroll in new[] { view._list, view._details })
            require(!scroll.Visible || scroll.GetChild<Control>(0).Size.Y <= scroll.Size.Y + 1 || scroll.GetVScrollBar().Visible, $"what does not fit has a bar: {scroll.Name} ({at})");
        // The parts that stand beside each other on one line.
        Rect2 Ink(string name, bool right) { var label = (Label)view.FindChild(name, true, false); var (rect, width) = (label.GetGlobalRect(), label.GetMinimumSize().X); return new(right ? rect.End.X - width : rect.Position.X, rect.Position.Y, width, rect.Size.Y); }
        require(((Control)view.FindChild("Tabs", true, false)).GetGlobalRect().End.X < Ink("Title", true).Position.X, $"the pages leave the title free ({at})");
        var first = view.FindChild("Prompts", true, false).ChildList().OfType<Control>().FirstOrDefault();
        require(first is null || first.GetGlobalRect().Position.X > ((Control)view.FindChild("BuildInfo", true, false)).GetGlobalRect().End.X, $"the prompts leave the name of the build free ({at})");

        static ScrollContainer? Above(Node node) { for (var up = node.GetParent(); up is not null; up = up.GetParent()) if (up is ScrollContainer scroll) return scroll; return null; }
    }

    /// <summary>The same for each font, asked once.</summary>
    private static Func<Font, float> LetterHeights()
    {
        var known = new Dictionary<ulong, float>();
        return font => known.TryGetValue(font.GetInstanceId(), out var height) ? height : known[font.GetInstanceId()] = LetterHeight(font);
    }

    /// <summary>From the top of a tall letter to the bottom of a hanging one, as a part of the font's size.</summary>
    private static float LetterHeight(Font of)
    {
        var text = TextServerManager.GetPrimaryInterface();
        var font = of.FindVariation(of is FontVariation cut ? cut.VariationOpentype : new Godot.Collections.Dictionary());
        var size = new Vector2I(100, 0);
        float Edge(char letter, bool bottom)
        {
            var glyph = text.FontGetGlyphIndex(font, 100, letter, 0);
            text.FontRenderGlyph(font, size, glyph);
            var top = text.FontGetGlyphOffset(font, size, glyph).Y;
            return bottom ? top + text.FontGetGlyphSize(font, size, glyph).Y : top;
        }
        return (Edge('p', true) - Edge('l', false)) / 100;
    }

    /// <summary>A line that just fits its list stands whole in it: the room kept below a line does not push its top out. (ARC-UI-6756)</summary>
    private static async Task LauncherTallLineIsWhole(LauncherStage stage, Action show, Action<bool, string> require)
    {
        show();
        stage.Panel.Open(LauncherPage.Game); await stage.Frames(5);
        var (list, row) = (stage.Panel._view._list, stage.Panel._view.Rows.First(row => row.Key.Spot == LauncherSpot.Line));
        row.CustomMinimumSize = new(0, MathF.Floor(list.Size.Y) - 1);
        await stage.Frames(5);
        require(row.Focused && row.Size.Y <= list.Size.Y && list.GetGlobalRect().Grow(1).Encloses(row.GetGlobalRect()), $"a line as high as its list is whole in view: {row.GetGlobalRect()} in {list.GetGlobalRect()}");
        show(); await stage.Frames(5);
    }

    /// <summary>With the cross alone: down the list, into the values and presses of each line and back, up to the pages and along them.</summary>
    private async Task LauncherIsReached(LauncherStage stage, string at, Action<bool, string> require)
    {
        var (view, panel) = (stage.Panel._view, stage.Panel);
        void Seen()
        {
            var row = view.Rows.FirstOrDefault(row => row.Focused);
            require(row is not null, $"the focus is never lost: {stage.Window.GuiGetFocusOwner()?.Name} ({at})");
            var scroll = view._list.IsAncestorOf(row) ? view._list : view._details.IsAncestorOf(row) ? view._details : null;
            require(scroll is null || !scroll.GetVScrollBar().Visible || row!.GetGlobalRect().End.X < scroll.GetVScrollBar().GetGlobalRect().Position.X, $"the bar lies over {row!.Key} ({at})");
            require(scroll is null || scroll.GetGlobalRect().Grow(1).Encloses(row!.GetGlobalRect()) || row.Size.Y > scroll.Size.Y, $"{row!.Key} is whole in view: {row.GetGlobalRect()} in {scroll?.GetGlobalRect()} ({at})");
        }
        var (page, asked) = (stage.Page, stage.Asked.Count);
        var wanted = view.Rows.Where(row => row.Key.Spot is LauncherSpot.Line or LauncherSpot.Sentence or LauncherSpot.Play or LauncherSpot.Quit).Select(row => row.Key).ToHashSet();
        // frames: each turn is one press, at most one for each row
        for (var up = 0; up < wanted.Count && stage.Focus != wanted.First(); up++) await stage.Press(JoyButton.DpadUp);
        var reached = new HashSet<LauncherFocus>();
        for (LauncherFocus? last = null; stage.Focus is { } focus && focus != last; last = focus, await stage.Press(JoyButton.DpadDown))
        {
            await stage.Frames(2);
            Seen(); reached.Add(focus);
            // What is longer than its place is read with the right stick, and the focus stays.
            if (view._details.GetVScrollBar() is { Visible: true } bar)
            {
                void Stick(float to) => stage.Window.PushInput(new InputEventJoypadMotion { Axis = JoyAxis.RightY, AxisValue = to, Device = SimulatedPadId }, inLocalCoords: true);
                Stick(1);
                await LauncherWaitForSelfTest(() => view._details.ScrollVertical >= bar.MaxValue - bar.Page - 1, $"the right stick reads the details of {focus} to their end ({at})", require);
                Stick(0);
                require(stage.Focus == focus, $"the right stick leaves the focus on {focus}, not on {stage.Focus} ({at})");
            }
            if (focus.Spot != LauncherSpot.Line || page.Line(focus.Line) is not { Refused.Length: 0 } line) continue;
            var beside = line.Choices.Count + line.Actions.Count;
            if (beside == 0) continue;
            await stage.Press(line.Choices.Count > 0 ? JoyButton.A : JoyButton.DpadRight);
            // frames: each turn is one press, at most one for each row
            for (var back = 0; back < beside && stage.Focus is { At: > 0 }; back++) await stage.Press(JoyButton.DpadUp);
            for (var next = 0; next < beside; next++)
            {
                await stage.Frames(2);
                Seen();
                require(stage.Focus is { } on && on.Spot == (line.Choices.Count > 0 ? LauncherSpot.Choice : LauncherSpot.Action) && on.At == next && on.Line == line.Key, $"{line.Name}: the cross reaches {next}, not {stage.Focus} ({at})");
                await stage.Press(JoyButton.DpadDown);
            }
            await stage.Press(JoyButton.DpadLeft);
            require(stage.Focus == focus, $"left leads back to {line.Name}, not to {stage.Focus} ({at})");
        }
        require(wanted.SetEquals(reached), $"the cross does not reach {string.Join(", ", wanted.Except(reached))} ({at})");
        // frames: each turn is one press, at most one for each row
        for (var up = 0; up <= wanted.Count && stage.Focus is not { Spot: LauncherSpot.Tab }; up++) await stage.Press(JoyButton.DpadUp);
        require(stage.Focus is { Spot: LauncherSpot.Tab } tab && tab.At == view.Rows.First(row => row.Key.Spot == LauncherSpot.Tab && row.Text.Marked).Key.At, $"up leads to the page's own tab: {stage.Focus} ({at})");
        for (var left = 0; left < 5; left++) await stage.Press(JoyButton.DpadLeft);
        for (var next = 0; next < 5; next++) { require(stage.Focus is { Spot: LauncherSpot.Tab } on && on.At == next, $"the cross goes along the pages: {stage.Focus} ({at})"); await stage.Press(JoyButton.DpadRight); }
        require(stage.Asked.Count == asked && panel.PageShown == page.Page, $"looking changes nothing: {string.Join(", ", stage.Asked)} ({at})");
    }

    private async Task LauncherScreenShots(LauncherStage stage, Action<LauncherScreen, bool, int, LauncherHdArchiveScreen?, LauncherUpdateScreen?> show, Func<LauncherScreen> ready, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_SCREEN_SHOTS") is not { Length: > 0 } folder) return;
        System.IO.Directory.CreateDirectory(folder);
        var installing = ExampleArchive(30);
        installing.Begin(); installing.Report(1_230_000_000, 3_410_000_000, false, TimeSpan.FromSeconds(1));
        foreach (var size in new Vector2I[] { new(1920, 1080), new(1280, 800) })
            foreach (var text in new[] { 1, 1.25, 1.5 }) // 125 % with the margin of a television
            {
                (stage.Window.Size, stage.Panel.Look) = (size, new(text, text == 1.25));
                async Task Shot(string name, bool settle = true)
                {
                    await stage.Frames(6);
                    await LauncherWaitForSelfTest(() => stage.Panel.Kit.Settled, "the parts for the window are not made", require);
                    await stage.Frames(2);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = stage.Window.GetTexture().GetImage();
                    require(image.SavePng(System.IO.Path.Combine(folder, $"{name}-{size.X}x{size.Y}-{text * 100:0}.png")) == Error.Ok, "a picture of the launcher is saved");
                }
                show(ready(), true, 2, ExampleArchive(30), null); await Shot("play");
                show(ExampleScreen(null, LauncherShowReason.FirstRun), true, 1, ExampleArchive(), null); await Shot("play-no-game");
                show(ready(), true, 2, ExampleArchive(), null);
                foreach (var page in new[] { LauncherPage.Screen, LauncherPage.Hd, LauncherPage.Game, LauncherPage.Advanced }) { stage.Panel.Open(page); await Shot(page.ToString().ToLowerInvariant()); }
                stage.Panel.Open(LauncherPage.Screen); await stage.Press(JoyButton.A); await Shot("screen-values");
                stage.Panel.Open(LauncherPage.Screen); await stage.Frames(); stage.Panel._view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.Theme)))!._button.GrabFocus(); await Shot("screen-theme");
                stage.Panel.Open(LauncherPage.Hd); stage.Panel.Open(LauncherPage.HdEffects); await Shot("hd-effects");
                stage.Panel.Open(LauncherPage.HdFonts); await Shot("hd-fonts");
                foreach (var scroll in new[] { stage.Panel._view._list, stage.Panel._view._details }) scroll.ScrollVertical = 100_000;
                await Shot("hd-fonts-end");
                stage.Screen.SetSteamTarget(@"C:\Users\Player\Games\Arcanum"); stage.Panel.Open(LauncherPage.Game); await stage.Frames(); stage.Panel.Open(LauncherPage.Steam); await Shot("steam");
                stage.Panel.Open(LauncherPage.Game); stage.Panel.PickFromList(new("Choose the folder of the installed game"), stage.Folders, _ => { }); await Shot("folders");
                stage.Panel.Open(LauncherPage.Advanced); await stage.Frames(); stage.Panel.PressForSelfTest(new(LauncherSpot.Line, Line: new(LauncherLineId.Reset))); await Shot("reset"); await stage.Press(JoyButton.B);
                if (text == 1)
                {
                    show(ready(), false, 2, null, null); await Shot("play-without-hd"); // a picture for the README
                    show(ready(), true, 2, ExampleArchive(), null);
                    // What no page shows by itself: a page in focus, a value that is not taken and one that cannot be had in focus, what is wrong, and with the mouse the element under it and the way out.
                    var view = stage.Panel._view;
                    async Task Under(Control at) { stage.Window.PushInput(new InputEventMouseMotion { Position = at.GetGlobalRect().GetCenter(), GlobalPosition = at.GetGlobalRect().GetCenter() }, inLocalCoords: true); await stage.Frames(2); }
                    stage.Panel.Open(LauncherPage.Screen); await stage.Frames(); await stage.Press(JoyButton.DpadUp); await Shot("state-page-in-focus");
                    stage.Panel.Open(LauncherPage.Screen); await stage.Frames(); await stage.Press(JoyButton.A); await stage.Press(JoyButton.DpadDown); await Shot("state-value-in-focus"); await stage.Press(JoyButton.B);
                    view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.WorldZoom)))!._button.GrabFocus(); await stage.Frames(); await Shot("state-value-refused");
                    view.Row(new(LauncherSpot.Choice, 3, new(LauncherLineId.WorldZoom)))!._button.GrabFocus(); await stage.Frames(); await Shot("state-value-refused-in-focus");
                    show(ExampleScreen(new(GameFolderStatus.MissingFolder, @"D:\Games\Arcanum", GameFolderOrigin.Chosen), LauncherShowReason.FolderGone), false, 2, ExampleArchive(), null); stage.Panel.Open(LauncherPage.Game); await Shot("state-wrong");
                    show(ready(), true, 2, ExampleArchive(), null); stage.Pad = null;
                    stage.Panel.Open(LauncherPage.Screen); await stage.Frames(); await Under(view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.WorldZoom)))!); await Shot("state-line-under-mouse");
                    await Under(view.Row(new(LauncherSpot.Tab, (int)LauncherPage.Game))!); await Shot("state-page-under-mouse");
                    stage.Panel.Open(LauncherPage.Play); await stage.Frames(); view.Row(new(LauncherSpot.Quit))!._button.GrabFocus(); await stage.Frames(); await Under(view.Row(new(LauncherSpot.Play))!); await Shot("state-play-under-mouse");
                    stage.Panel.Open(LauncherPage.Hd); await stage.Frames(); await stage.Click(view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.HdFonts)))!); await Shot("state-way-out");
                    await Under(view._leave); await Shot("state-way-out-under-mouse");
                    stage.Pad = GlyphFamily.Xbox; await Under((Control)view.FindChild("BuildInfo", true, false));
                }
                show(ready(), true, 1, installing, null); await Shot("installing");
                show(ready(), true, 1, null, ExampleUpdate(update => update.Begin(), update => update.Downloaded(47_000_000))); await Shot("downloading");
            }
    }
}
