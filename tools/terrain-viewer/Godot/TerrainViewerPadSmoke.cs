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
    /// The stage "pad" (--hero, the main map): "A Direct" with a simulated pad, whose button and stick events go the way of a real one. B leads back once out of each window the original draws and out of a choice of a target;
    /// a talk that waits for an answer keeps its rule. A sample layer is drawn on the canvas, hides the open window behind it, goes when a mouse or a key is in hand, leaves the window as it was, and comes back with its focus.
    /// Another scheme gets no canvas. ARC_PAD_CAPTURE=PREFIX (with a window) saves the canvas at 1920 x 1080 and 1280 x 800.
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
        var clock = 3000.0; const int pad = SimulatedPadId;
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        // An event as the machine sends it, and the frames in which the device in hand changes and the layers get it.
        async Task Send(InputEvent input) { GetViewport().PushInput(input); clock += .3; await Frames(2); }
        async Task Press(JoyButton button)
        {
            // The frames an automated run does not poll: the pad at rest, after which its next press counts for the original's windows too.
            for (var i = 0; i < 3; i++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, new(-1, default), new[] { new RawInputFrame(pad, default) }, "pad smoke: at rest"));
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = true, Device = pad });
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = false, Device = pad });
        }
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
            _gameSettings = settings with { Pad = PadScheme.Direct, Touch = TouchScheme.Off, PadPreferences = PadPreferences.Default }; ConfigureControllers();
            await Press(JoyButton.LeftStick);
            Require(PromptStripForSelfTest.EndsWith("A Direct, unfinished", StringComparison.Ordinal) && !Drawn(), $"the world has no layer yet: '{PromptStripForSelfTest}'");
            var seen = await PadWindowsAsync(Require, Frames, Press);
            await PadTargetChoiceAsync(Require, Frames, Press, Shift);
            await PadCanvasAsync(Require, Frames, Press, Stick, Mouse, Shift, Drawn);
            _gameSettings = _gameSettings with { Pad = PadScheme.Pointer }; ConfigureControllers();
            _pad.Layers.Open(PadSamplePage.List());
            await Press(JoyButton.DpadDown);
            Require(!Drawn(), "another scheme draws no layer");
            _pad.Layers.Close("sample list");
            if (System.Environment.GetEnvironmentVariable("ARC_PAD_CAPTURE") is { Length: > 0 } prefix) await PadCapturesAsync(prefix, Frames, Press, Require);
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
            require(PromptStripForSelfTest == "B Back" && _pad.Canvas is not { Visible: true }, $"{mode} is the original's and names the way back: '{PromptStripForSelfTest}'");
            await press(JoyButton.B);
            require(!AnyWindowOpen, $"B closed {mode}: {StackText()}");
            seen.Add(mode.ToString());
        }
        if (_companionTemplates.FirstOrDefault(template => template.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(template.Speaker)) is { } talker)
        {
            _smokeTakesScriptedConversations = true;
            AreaSmokePlace(_mapTransfers!.Map, AreaSmokeStandable(_mapTransfers.Map, talker.HomeOrigin, 2));
            await frames(2);
            BeginConversation(talker.Speaker);
            AreaSmokeFramesUntilConversation();
            await frames(2);
            require(ConversationOpen, "the talk opened: " + _conversationNotice);
            var leaves = _conversationPanel!.LeaveOffered;
            require(PromptStripForSelfTest.Contains("B Back", StringComparison.Ordinal) == leaves, $"the talk names a way back only when it has one ({leaves}): '{PromptStripForSelfTest}'");
            await press(JoyButton.B);
            require(ConversationOpen != leaves, $"B leaves the talk only then: {StackText()}");
            if (ConversationOpen) EndConversation();
            _floaters?.Bubbles.Remove(AreaConversationState.EntityId(talker.Speaker.Row));
            seen.Add(nameof(InterfaceMode.Dialog));
        }
        require(seen.Count == windows.Length + 1, "the map has somebody to talk to");
        return seen;
    }

    // The skill's choice stands for the four: each leaves through CancelTargetModes.
    private async Task PadTargetChoiceAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> shift)
    {
        require(OpenTargetMode(InterfaceMode.SkillTarget), "a choice of a target opened");
        await frames(2);
        require(PromptStripForSelfTest == "B Back", $"the choice names the way back: '{PromptStripForSelfTest}'");
        await shift(); await press(JoyButton.B);
        require(TargetModeOpen(InterfaceMode.SkillTarget), "the press that takes the pad in hand does not drop the choice");
        OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!), AreaMenuWindow.InPlay); await frames(2);
        require(MainMenuOpen && TargetModeOpen(InterfaceMode.SkillTarget), "the game menu lies over the choice");
        await press(JoyButton.B);
        require(!MainMenuOpen && TargetModeOpen(InterfaceMode.SkillTarget), "B closes the menu and leaves the choice behind it: " + StackText());
        await press(JoyButton.B);
        require(!TargetModeOpen(InterfaceMode.SkillTarget), "B drops the choice: " + StackText());
        _gameSettings = _gameSettings with { Pad = PadScheme.Pointer }; ConfigureControllers();
        require(OpenTargetMode(InterfaceMode.SkillTarget), "the choice opened again");
        await press(JoyButton.B);
        require(TargetModeOpen(InterfaceMode.SkillTarget), "with another scheme B does there what it did before: nothing");
        CancelTargetModes("pad smoke");
        _gameSettings = _gameSettings with { Pad = PadScheme.Direct }; ConfigureControllers();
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
            OpenInventory(); await frames(2);
            require(WindowOpen(InterfaceMode.Inventory) && !drawn(), $"{look}: the inventory is the original's");
            var page = PadSamplePage.List();
            // A layer that was open before has the focus where it was left.
            _pad.Layers.Open(page); await frames(1);
            require(_pad.Layers.Focus == (first ? "row 1" : "row 2"), $"{look}: the focus is where it was left: {_pad.Layers.Focus}");
            first = false;
            _pad.Layers.SetFocus("row 1"); await press(JoyButton.DpadDown); await stick(1);
            var canvas = _pad.Canvas!;
            require(drawn() && _pad.Layers.Focus == "row 3" && PromptStripForSelfTest.Length == 0, $"{look}: the layer is drawn and D-pad and stick moved its focus: {_pad.Layers.Focus} '{PromptStripForSelfTest}'");
            require(canvas.Marks[0].Kind == PadMarkKind.Cover && canvas.Marks[0].Colour.A == 255 && canvas.Layer > _inventoryPanel!.Layer && canvas.Layer > _gameBarPanel!.Layer, $"{look}: it covers the bars and the window");
            require(canvas.OwnFont && canvas.Writes("Abcxyz 0189 …—·×% Привет, щёголь! Ёжъ"), "the font of the project draws Latin and Cyrillic");
            require(!canvas.Marks.Any(mark => mark.Text == "Sell"), "a prompt without an effect is not shown");
            await press(JoyButton.Y);
            require(page.Done.Count == 0, "and its button does nothing: " + string.Join(",", page.Done));
            await press(JoyButton.DpadUp); await press(JoyButton.Y);
            require(page.Done.SequenceEqual(["sell row 2"]) && InventoryOpen, "a press goes to the layer alone: " + string.Join(",", page.Done));

            require(PointerHidden(), $"{look}: no pointer over the canvas");
            _restHidesCursor = true; await frames(2);
            require(!_restHidesCursor && PointerHidden(), $"{look}: the end of a rest's black does not bring the pointer over the canvas");

            // Without the window's focus nothing is pressed, and a screen that changes takes the layer away.
            _worldFocused = false; EndInventory(); await frames(2);
            require(!drawn() && !PointerHidden(), $"{look}: the layer went with its screen while the window had no focus");
            _worldFocused = true; OpenInventory(); await frames(2);
            _pad.Layers.Open(page); await press(JoyButton.LeftStick);

            var marks = canvas.Marks;
            foreach (var (device, change) in new[] { ("the mouse", mouse), ("a key", shift) })
            {
                await change();
                require(!drawn() && WindowOpen(InterfaceMode.Inventory) && _inventoryPanel!.Visible && _gameBarPanel!.Visible, $"{look}: with {device} in hand the original's window stands there");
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
            require(!drawn() && InventoryOpen && PromptStripForSelfTest == "B Back", $"{look}: B takes the layer away and the window is there: '{PromptStripForSelfTest}'");
            await press(JoyButton.B);
            require(!InventoryOpen, $"{look}: B closed the window");
        }
    }

    // The sizes of the handhelds: 1920 x 1080 and 1280 x 800 with HD, and the Original look, which stands in a 4:3 picture.
    private async Task PadCapturesAsync(string prefix, Func<int, Task> frames, Func<JoyButton, Task> press, Action<bool, string> require)
    {
        var panel = _gameBarPanel!;
        var (settings, suspended, window, hud) = (_gameSettings with { Pad = PadScheme.Direct }, SteamwovenHud.Suspended, GetWindow(), _hud?.Visible ?? false);
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        if (_hud is not null) _hud.Visible = false;
        _gameSettings = settings; ConfigureControllers();
        try
        {
            foreach (var (size, hd) in new[] { (new Vector2I(1920, 1080), true), (new Vector2I(1280, 800), true), (new Vector2I(1920, 1080), false) })
            {
                await HdScreenAsync(panel, frames, require, size, HdScreen.Full, hd);
                var name = $"{size.X}x{size.Y}{(hd ? "" : "-original")}";
                foreach (var (part, pages) in new (string, PadSamplePage[])[] { ("list", [PadSamplePage.List()]), ("question", [PadSamplePage.List(), PadSamplePage.Question()]), ("world", [PadSamplePage.OverWorld()]) })
                {
                    foreach (var page in pages) _pad.Layers.Open(page);
                    await press(JoyButton.LeftStick);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    var canvas = _pad.Canvas!;
                    // What the window shows: the Original look's picture is reduced to the height of the window.
                    var shown = hd ? 1 : size.Y / canvas.GetViewport().GetVisibleRect().Size.Y;
                    require(canvas.Visible && canvas.Pixels(18) * shown >= 9, $"{name}: the smallest text is {canvas.Pixels(18) * shown:0.0} pixels high");
                    GD.Print($"ARC-GPAD-6639 capture {name}-{part} text 18={canvas.Pixels(18) * shown:0.0}px 22={canvas.Pixels(22) * shown:0.0}px 26={canvas.Pixels(26) * shown:0.0}px");
                    using var image = GetViewport().GetTexture().GetImage();
                    using var composed = hd ? null : ComposeOriginalCapture(image, size);
                    var path = System.IO.Path.GetFullPath($"{prefix}-{name}-{part}.png");
                    require((composed ?? image).SavePng(path) == Error.Ok, "saved " + path);
                    _pad.Layers.Close(pages[0].Layer.Id);
                }
            }
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hud;
            await RestoreHdScreenAsync(panel, frames, settings, suspended, mode, aspect, content, factor);
        }
    }
}
