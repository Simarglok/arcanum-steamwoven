using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The stage "pad" (--hero, the main map): the gamepad interface with a simulated pad, whose button and stick events go the way of a real one. B leads back once out of each window the original draws and out of a choice of a target;
    /// the eight pages are gone through both ways, with the logbook and the quantity box in the pad's own picture; a talk is played by its own layer in both rule modes, with HD on and off. A sample layer is drawn on the canvas, hides the open window behind it, goes when a mouse or a key is in hand, leaves the window as it was, and comes back with its focus.
    /// The window is <see cref="PadWholeWindowAsync"/>'s. Another scheme gets no canvas. ARC_PAD_CAPTURE=PREFIX (with a window) saves the canvas at 1920 x 1080 and 1280 x 800, and the logbook in a window of an odd size too; ARC_PAD_CAPTURE_ONLY=rest takes the rest and the fate points alone, in all three, and the stage ends red by its own word.
    /// </summary>
    private async Task RunPadStageAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-GPAD-6639 pad smoke FAIL: " + why);
            throw new InvalidOperationException("PAD_SMOKE_FAILED");
        }
        if (_areaSession?.QueryHero() is null) { GD.Print($"ARC-GPAD-6639 native-smoke pad NONE map={_readyMapName} (needs --hero)"); return; }
        var settings = _gameSettings; var (focused, simulated, scripted) = (_worldFocused, _worldFocusSimulationForSelfTest, _smokeTakesScriptedConversations);
        var rules = _areaSession.Rules.Mode; var bars = _gameBarForSelfTest; // an automated run shows the bars only on request
        var (clock, step) = (3000.0, .3); const int pad = SimulatedPadId;
        async Task Frames(int count) { for (var i = 0; i < count; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); if (i > 0) PadScreenHolds(Require); } } // the first frame is the one before
        // An event as the machine sends it, and the frames in which the device in hand changes and the layers get it.
        async Task Send(InputEvent input, int count = 2) { GetViewport().PushInput(input); clock += step; await Frames(count); }
        async Task Press(JoyButton button)
        {
            // The frames an automated run does not poll: the pad at rest, after which its next press counts for the original's windows too.
            for (var i = 0; i < 3; i++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, new(-1, default), new[] { new RawInputFrame(pad, default) }, "pad smoke: at rest"));
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = true, Device = pad });
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = false, Device = pad }, 1); PadScreenHolds(Require); // one frame sees the button up; the device in hand does not change
        }
        // Two presses of A as a hasty finger gives them.
        async Task Twice() { step = .03; await Press(JoyButton.A); await Press(JoyButton.A); step = .3; clock += step; await Frames(2); }
        async Task Stick(float y) { await Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = y, Device = pad }); await Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = 0, Device = pad }); }
        // A motion soon after a press of the pad counts as the pad's own pointer (ActiveDeviceOptions.PointerFromPadWindow).
        Task Mouse() { clock += 2.5; return Send(new InputEventMouseMotion { Position = new(400, 300), GlobalPosition = new(400, 300), Relative = new(40, 0) }); }
        Task Shift() => Send(new InputEventKey { Keycode = Key.Shift, PhysicalKeycode = Key.Shift, Pressed = true });
        bool Drawn() => _pad.Canvas is { Visible: true };
        ResetControllersForSelfTest();
        try
        {
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused) = (() => clock, true, true);
            _gameBarForSelfTest = true;
            for (long until = 0; _gameBarPanel is not { Visible: true } && SmokeWaiting(ref until);) await Frames(1);
            Require(_gameBarPanel is { Visible: true }, "the bars show");
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadPreferences.Default }; ConfigureControllers();
            await Press(JoyButton.LeftStick);
            Require(PromptStripForSelfTest.Length == 0 && Drawn() && _pad.Layers.Top is PadWorldPage, $"the world has its layer: '{PromptStripForSelfTest}'");
            // Pictures alone are quick and check nothing, so the stage never passes by them.
            if (System.Environment.GetEnvironmentVariable("ARC_PAD_CAPTURE_ONLY") is { Length: > 0 } alone && System.Environment.GetEnvironmentVariable("ARC_PAD_CAPTURE") is { Length: > 0 } quick)
            {
                await PadCapturesAsync(quick, Frames, Press, Mouse, Shift, Require);
                Require(false, $"the pictures of '{alone}' are saved, and nothing was checked");
            }
            await PadSticksAsync(Require, Frames, Press, async seconds => { for (var i = 0; i < seconds / .2; i++) { clock += .2; await Frames(1); } });
            var seen = await PadWindowsAsync(Require, Frames, Press);
            await PadTalkAsync(Require, Frames, Press, Mouse, Shift, Drawn);
            seen.Add(nameof(InterfaceMode.Dialog));
            await PadTalkWindowsAsync(Require);
            await PadPagesAsync(Require, Frames, Press, Mouse, Shift, Drawn, Twice);
            await PadSpellsAsync(Require, Frames, Press, Shift, Drawn);
            await PadHudAsync(Require, Frames, Press, Mouse, Shift);
            await PadReadingAsync(Require, Frames, Press, Mouse, Drawn);
            await PadTargetChoiceAsync(Require, Frames, Press, Shift);
            await PadOrdersAsync(Require, Frames, Press, Shift);
            await PadMenusAsync(Require, Frames, Press, Mouse);
            await PadTypingAsync(Require, Frames, Press, Shift, Twice);
            await PadTouchPagesAsync(Require, Frames, async seconds => { clock += seconds; await Frames(2); }, Press);
            await PadCanvasAsync(Require, Frames, Press, Stick, Mouse, Shift, Drawn);
            var hands = new PadHands(Require, Frames, Press, Shift, async seconds => { await Frames(1); clock += seconds; await Frames(2); });
            await PadWholeWindowAsync(hands);
            if (System.Environment.GetEnvironmentVariable("ARC_PAD_WINDOW_CAPTURE") is { Length: > 0 } pictures) await PadWindowCapturesAsync(pictures, hands);
            _gameSettings = _gameSettings with { Control = ControlChoice.Original }; ConfigureControllers();
            _pad.Layers.Open(PadSamplePage.List());
            await Press(JoyButton.DpadDown);
            Require(!Drawn(), "with the original's windows no layer is drawn");
            _pad.Layers.Close("sample list");
            if (System.Environment.GetEnvironmentVariable("ARC_PAD_CAPTURE") is { Length: > 0 } prefix) await PadCapturesAsync(prefix, Frames, Press, Mouse, Shift, Require);
            _gameSettings = _gameSettings with { Control = ControlChoice.Gamepad }; ConfigureControllers();
            await PadPocketsAsync(Require, Frames, Press, save: null, Mouse);
            seen.Add(nameof(InterfaceMode.Steal));
            foreach (var screen in new[] { PadLayer.World, PadPages.Of(InterfaceMode.Dialog), PadPages.Of(InterfaceMode.Book), PadPages.Choice, PadPages.PlayMenu }) Require(_padScreens.Contains(screen), $"the layer {screen} was seen over the world: {string.Join(", ", _padScreens)}");
            GD.Print("ARC-GPAD-6719 nothing of the original's behind " + string.Join(", ", _padScreens));
            GD.Print("ARC-GPAD-6639 native-smoke pad PASS " + string.Join(",", seen));
        }
        finally
        {
            _pad.Layers.Close("sample list"); _pad.Layers.Close("sample question"); _pad.Layers.Close("sample target");
            (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest, _smokeTakesScriptedConversations) = (settings, focused, simulated, scripted);
            _gameBarForSelfTest = bars; _areaSession?.SelectRules(rules);
            ReleaseSimulatedPadForSelfTest(); ResetControllersForSelfTest();
            await Frames(1);
        }
    }

    // The sticks pressed in the world, and the triggers, which zoom only without the pad's interface.
    private async Task PadSticksAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<double, Task> wait)
    {
        var settings = _gameSettings; var concealed = HeroConcealed;
        await press(JoyButton.LeftStick);
        require(HeroConcealed != concealed, "the left stick pressed prowls: " + _skillBarOutcome);
        await press(JoyButton.LeftStick);
        require(HeroConcealed == concealed, "and ends it: " + _skillBarOutcome);
        _gameSettings = settings with { PadPreferences = settings.PadPreferences with { Gait = PadGaitChoice.Switch } }; ConfigureControllers();
        require(_pad.StickRuns(1) == false, "by the switch a full push walks at first");
        await press(JoyButton.LeftStick);
        require(HeroConcealed == concealed && _pad.StickRuns(.1) == true, "the left stick is the switch then and does not prowl");
        _gameSettings = settings; ConfigureControllers();
        foreach (var hd in new[] { true, false })
        {
            _gameSettings = settings with { HdInterface = hd }; SyncInterfaceHd(); await frames(2);
            var look = hd ? "HD" : "Original look"; var steps = SteamwovenWorldZoomActive ? SteamwovenWorldZoom.Steps(SteamwovenWorldScale()) : WorldZoomPolicy.PadSteps;
            var start = _camera!.State.Zoom; var shown = new List<double>();
            for (var i = 0; i < steps.Count; i++)
            {
                var next = WorldZoomPolicy.NextStep(_camera.State.Zoom, steps, _camera.ZoomFloor(WorldViewport) / _camera.ZoomScale) ?? _camera.State.Zoom;
                await press(JoyButton.RightStick);
                require(Math.Abs(_camera.State.Zoom - next) < 1e-6, $"{look}: the right stick pressed zooms to {next}: {_camera.State.Zoom}");
                shown.Add(next);
            }
            require(shown.Distinct().Count() == steps.Count, $"{look}: it goes through every step: {string.Join(",", shown)}");
            void Level(double trigger) => WorldObservation(() => ApplyWorldObservedFrame(.1, true, new(-1, default), new[] { new RawInputFrame(SimulatedPadId, default) { RightTrigger = trigger } }, "pad smoke: a trigger"));
            // A small window offers the HD look one step only, so there is nothing to zoom to.
            foreach (var (scheme, zooms) in steps.Count == 1 ? [] : new[] { (ControlChoice.Gamepad, false), (ControlChoice.Original, true) })
            {
                SetPreferredWorldZoom(1); _gameSettings = _gameSettings with { Control = scheme }; ConfigureControllers();
                for (var i = 0; i < 4; i++) Level(0);
                require(_worldGate.IsOpen, $"{look}, {scheme}: the world listens to the pad");
                var before = _camera.State.Zoom;
                for (var i = 0; i < 12; i++) Level(1);
                require(_camera.State.Zoom > before == zooms, $"{look}, {scheme}: the trigger zooms ({zooms}): {before} to {_camera.State.Zoom}");
                Level(0);
            }
            SetPreferredWorldZoom(start);
        }
        _gameSettings = settings; ConfigureControllers(); SyncInterfaceHd(); await frames(2);
        ((IPadWorldHost)this).CentreView();
        var centre = (_camera!.State.X, _camera.State.Y);
        _camera.UpdateWorld(WorldAnchor, new(120, 60), false, true, WorldViewport);
        require((_camera.State.X, _camera.State.Y) != centre, "the view went away from the hero");
        var zoom = _camera.State.Zoom;
        for (var i = 0; i < 3; i++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, new(-1, default), new[] { new RawInputFrame(SimulatedPadId, default) }, "pad smoke: at rest"));
        GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = JoyButton.RightStick, Pressed = true, Device = SimulatedPadId });
        await wait(.8);
        require((_camera.State.X, _camera.State.Y) == centre, $"the right stick held centres the view: {_camera.State.X},{_camera.State.Y} for {centre}");
        GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = JoyButton.RightStick, Pressed = false, Device = SimulatedPadId });
        await wait(.2);
        require(_camera.State.Zoom == zoom, "and does not zoom when it is let go");
    }

    // Every window mode this map can open. The pocket of a victim is the loot window in another mode.
    private async Task<List<string>> PadWindowsAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        for (long until = 0; (_barterData is null || _readingData is null) && SmokeWaiting(ref until);) { AdoptBarterData(); AdoptReadingData(); await frames(1); }
        (InterfaceMode Mode, Action Open)[] windows =
        [
            (InterfaceMode.Inventory, () => OpenInventory()), (InterfaceMode.Character, OpenSheet), (InterfaceMode.Logbook, OpenLogbook), (InterfaceMode.Schematic, () => OpenSchematics()),
            (InterfaceMode.WorldMap, OpenWorldMap), (InterfaceMode.Sleep, () => OpenSleep()), (InterfaceMode.Loot, () => { if (SteamwovenLootTarget() is { } target) OpenContainerContents(target); }),
            (InterfaceMode.Barter, () => { if (SteamwovenBarter() is { } barter) OpenBarterWindow(barter); }),
            (InterfaceMode.Book, () => { if (SteamwovenReading() is { } document) OpenReading(document, "pad", replaceWindows: true); }),
        ];
        var seen = new List<string>();
        foreach (var (mode, open) in windows)
        {
            open(); await frames(2);
            require(WindowOpen(mode), $"{mode} opened: {StackText()}");
            // The pages of the frame name its buttons too; those that are built, a search, trade and the reading have their own picture.
            var page = PadPageFrame.TabOf(PadPages.Of(mode)) is not null;
            require(mode is InterfaceMode.Loot or InterfaceMode.Barter or InterfaceMode.Book || PadPageShown() is { } tab && PadDraws(tab) ? _pad.Canvas is { Visible: true } && PromptStripForSelfTest.Length == 0
                : PromptStripForSelfTest == (page ? "B Back | LB Previous page | RB Next page | View Close" : "B Back") && _pad.Canvas is not { Visible: true }, $"{mode} names the way back: '{PromptStripForSelfTest}'");
            await press(JoyButton.B);
            require(!AnyWindowOpen, $"B closed {mode}: {StackText()}");
            seen.Add(mode.ToString());
        }
        return seen;
    }

    private string[] PadPrompts => [.. _pad.Layers.Prompts(_pad.Controllers.PadFamily, _pad.Controllers.Settings.Preferences.Holds).Select(prompt => prompt.Line)];

    // The skill's choice stands for the four: each leaves through CancelTargetModes.
    private async Task PadTargetChoiceAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> shift)
    {
        require(OpenTargetMode(InterfaceMode.SkillTarget), "a choice of a target opened");
        await frames(2);
        require(PromptStripForSelfTest.Length == 0 && PadPrompts.Contains("B Back"), $"the choice names the way back on the canvas: '{string.Join(" | ", PadPrompts)}'");
        await shift(); await press(JoyButton.B);
        require(TargetModeOpen(InterfaceMode.SkillTarget), "the press that takes the pad in hand does not drop the choice");
        OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!), AreaMenuWindow.InPlay); await frames(2);
        require(MainMenuOpen && TargetModeOpen(InterfaceMode.SkillTarget), "the game menu lies over the choice");
        await press(JoyButton.B);
        require(!MainMenuOpen && TargetModeOpen(InterfaceMode.SkillTarget), "B closes the menu and leaves the choice behind it: " + StackText());
        await press(JoyButton.B);
        require(!TargetModeOpen(InterfaceMode.SkillTarget), "B drops the choice: " + StackText());
        _gameSettings = _gameSettings with { Control = ControlChoice.Original }; ConfigureControllers();
        require(OpenTargetMode(InterfaceMode.SkillTarget), "the choice opened again");
        await press(JoyButton.B);
        require(TargetModeOpen(InterfaceMode.SkillTarget), "with the original's windows B does there what it did before: nothing");
        CancelTargetModes("pad smoke");
        _gameSettings = _gameSettings with { Control = ControlChoice.Gamepad }; ConfigureControllers();
    }

    private async Task PadCanvasAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<float, Task> stick, Func<Task> mouse, Func<Task> shift, Func<bool> drawn)
    {
        static bool PointerHidden() => Godot.Input.MouseMode == Godot.Input.MouseModeEnum.Hidden;
        var first = true;
        foreach (var (hd, rules) in new[] { (true, RuleMode.Steamwoven), (false, RuleMode.Original), (true, RuleMode.Original), (false, RuleMode.Steamwoven) })
        {
            _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd();
            require(_areaSession!.SelectRules(rules) != GameSessionDisposition.Rejected, $"the rules {rules} are chosen");
            await frames(3);
            var look = $"{(hd ? "HD" : "Original look")}, rules {rules}";
            OpenSheet(); await frames(2);
            require(WindowOpen(InterfaceMode.Character) && drawn() && _pad.Layers.Top is PadCharacterPage, $"{look}: the character sheet has its page");
            var page = PadSamplePage.List([.. PadThings(require)]);
            // A layer that was open before has the focus where it was left.
            _pad.Layers.Open(page); await frames(1);
            require(_pad.Layers.Focus == (first ? "row 1" : "row 2"), $"{look}: the focus is where it was left: {_pad.Layers.Focus}");
            first = false;
            _pad.Layers.SetFocus("row 1"); await press(JoyButton.DpadDown); await stick(1);
            var canvas = _pad.Canvas!;
            require(drawn() && _pad.Layers.Focus == "row 3" && PromptStripForSelfTest.Length == 0, $"{look}: the layer is drawn and D-pad and stick moved its focus: {_pad.Layers.Focus} '{PromptStripForSelfTest}'");
            require(canvas.Marks[0].Kind == PadMarkKind.Cover && canvas.Marks[0].Colour.A == 255 && canvas.Layer > _sheetPanel!.Layer && canvas.Layer > _gameBarPanel!.Layer, $"{look}: it covers the bars and the window");
            require(canvas.Marks.Any(mark => mark.Kind == PadMarkKind.Picture && canvas.Picture(mark.Text) is not null), $"{look}: a row of a thing has its picture");
            require(canvas.OwnFont && canvas.Writes("Abcxyz 0189 …—−·×% Привет, щёголь! Ёжъ"), "the font of the project draws Latin and Cyrillic");
            require(!canvas.Marks.Any(mark => mark.Text == "Sell"), "a prompt without an effect is not shown");
            await press(JoyButton.Y);
            require(page.Done.Count == 0, "and its button does nothing: " + string.Join(",", page.Done));
            await press(JoyButton.DpadUp); await press(JoyButton.Y);
            require(page.Done.SequenceEqual(["sell row 2"]) && SheetOpen, "a press goes to the layer alone: " + string.Join(",", page.Done));

            require(PointerHidden(), $"{look}: no pointer over the canvas");
            _restHidesCursor = true; await frames(2);
            require(!_restHidesCursor && PointerHidden(), $"{look}: the end of a rest's black does not bring the pointer over the canvas");

            // Without the window's focus nothing is pressed, and a screen that changes takes the layer away.
            _worldFocused = false; EndSheet(); await frames(2);
            require(_pad.Layers.Top is PadWorldPage && _pad.Hud.Stands, $"{look}: the layer went with its screen while the window had no focus");
            _worldFocused = true; OpenSheet(); await frames(2);
            _pad.Layers.Open(page); await press(JoyButton.LeftStick);

            var marks = canvas.Marks;
            foreach (var (device, change) in new[] { ("the mouse", mouse), ("a key", shift) })
            {
                await change();
                require(!drawn() && WindowOpen(InterfaceMode.Character) && _sheetPanel!.Visible && _gameBarPanel!.Visible, $"{look}: with {device} in hand the original's window stands there");
                require(!PointerHidden(), $"{look}: and the pointer");
                _restHidesCursor = true; SyncPointer();
                require(PointerHidden(), $"{look}: a rest's black hides it without the canvas too");
                await frames(2);
                require(!PointerHidden(), $"{look}: and brings it back");
                await press(JoyButton.LeftStick);
                require(drawn() && _pad.Layers.Focus == "row 2" && canvas.Marks.SequenceEqual(marks), $"{look}: with the pad the layer is back with its focus: {_pad.Layers.Focus}");
            }
            _pad.Layers.Open(PadSamplePage.Question()); await frames(2);
            require(canvas.Marks.Count(mark => mark.Kind == PadMarkKind.Cover) == 2 && _pad.Layers.Focus == "no", $"{look}: a question lies over the layer");
            await press(JoyButton.B);
            require(_pad.Layers.Top == page, $"{look}: B takes the question away");
            await press(JoyButton.B);
            require(drawn() && SheetOpen && _pad.Layers.Top is PadCharacterPage, $"{look}: B takes the layer away and the page of the window is there: '{PromptStripForSelfTest}'");
            await press(JoyButton.B);
            require(!SheetOpen, $"{look}: B closed the window");
        }
    }

    // Things the hero has whose picture the canvas finds, for a list with pictures.
    private string[] PadThings(Action<bool, string> require)
    {
        string[] things = [.. _areaSession!.QueryHeroGrid().Items.Select(entry => entry.Entity).Where(item => _pad.EnsureCanvas().Picture(item) is not null).Take(7)];
        require(things.Length > 0, "a thing of the hero has a picture");
        return things;
    }

    // The sizes of the handhelds, over the whole window.
    private async Task PadCapturesAsync(string prefix, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> shift, Action<bool, string> require)
    {
        var panel = _gameBarPanel!;
        var (settings, suspended, window, hud) = (_gameSettings with { Control = ControlChoice.Gamepad, PadPreferences = PadLookForCaptures(_gameSettings.PadPreferences) }, SteamwovenHud.Suspended, GetWindow(), _hud?.Visible ?? false);
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        if (_hud is not null) _hud.Visible = false;
        _gameSettings = settings; ConfigureControllers();
        try
        {
            var odd = new Vector2I(1987, 1118);
            foreach (var size in new[] { new Vector2I(1920, 1080), new Vector2I(1280, 800), odd })
            {
                await HdScreenAsync(panel, frames, require, size, HdScreen.Full);
                var name = $"{size.X}x{size.Y}";
                async Task Save(string part)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    var canvas = _pad.Canvas!;
                    require(canvas.Visible != part.EndsWith("-mouse", StringComparison.Ordinal) && canvas.Pixels(18) >= 9, $"{name}: the smallest text is {canvas.Pixels(18):0.0} pixels high");
                    GD.Print($"ARC-GPAD-6639 capture {name}-{part} text 18={canvas.Pixels(18):0.0}px 22={canvas.Pixels(22):0.0}px 26={canvas.Pixels(26):0.0}px");
                    using var image = GetViewport().GetTexture().GetImage();
                    if (canvas.Visible) RequirePadPixels($"{name}-{part}", image, require);
                    var path = System.IO.Path.GetFullPath($"{prefix}-{name}-{part}.png");
                    require(image.SavePng(path) == Error.Ok, "saved " + path);
                }
                if (System.Environment.GetEnvironmentVariable("ARC_PAD_CAPTURE_ONLY") == "rest") { await PadRestFateCapturesAsync(require, frames, press, mouse, Save); continue; }
                if (System.Environment.GetEnvironmentVariable("ARC_PAD_CAPTURE_ONLY") == "menu")
                {
                    if (size == odd) continue;
                    await PadMenuCapturesAsync(System.IO.Path.GetFullPath($"{prefix}-{name}"), frames, press, require);
                    await PadTypingCapturesAsync(System.IO.Path.GetFullPath($"{prefix}-{name}"), frames, press, require);
                    continue;
                }
                if (size == odd) { await PadLogbookCapturesAsync(require, frames, press, mouse, Save); continue; }
                foreach (var (part, pages) in new (string, PadSamplePage[])[] { ("list", [PadSamplePage.List([.. PadThings(require)])]), ("question", [PadSamplePage.List(), PadSamplePage.Question()]), ("world", [PadSamplePage.OverWorld()]) })
                {
                    foreach (var page in pages) _pad.Layers.Open(page);
                    await press(JoyButton.LeftStick);
                    await Save(part);
                    _pad.Layers.Close(pages[0].Layer.Id);
                }
                await PadPicturesKeptAsync(name, require, frames, press, mouse, shift, () => _pad.Canvas is { Visible: true });
                await PadPageCapturesAsync(require, frames, press, mouse, Save);
                await PadReadingCapturesAsync(require, frames, press, mouse, Save);
                await PadSpellsCaptureAsync(require, frames, press, mouse, Save);
                await PadTalkCaptureAsync(require, frames, press, mouse, Save);
                await PadMenuCapturesAsync(System.IO.Path.GetFullPath($"{prefix}-{name}"), frames, press, require);
                await PadHudCapturesAsync(prefix, name, frames, press, mouse, require);
                await PadTypingCapturesAsync(System.IO.Path.GetFullPath($"{prefix}-{name}"), frames, press, require);
            }
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hud;
            await RestoreHdScreenAsync(panel, frames, settings, suspended, mode, aspect, content, factor);
        }
    }
}
