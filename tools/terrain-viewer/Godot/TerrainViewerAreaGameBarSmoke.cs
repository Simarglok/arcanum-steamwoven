using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC_AREA_MAP_SMOKE_ONLY=bar, map mode on the start map with --main-menu true; an automated run, which
    // draws the bars only because this smoke asks): pointer events go through the window's GUI. In the main menu the pointer over
    // Single Player plays 3026 and a press 3027. After a new game as the first pre-made hero the bars show the game's art; each
    // window button is hovered (its name and hover frame), pressed (down frame, 3000) and released (3001), opening its window, and a
    // second press closes it; Inventory over the open sheet switches to it. Combat and Spells toggle the hero's combat mode and the
    // spell pane, Fate Points says it is not built, and a press on the strip between buttons never reaches the world.
    // ARC-UI-4193: with ARC_AREA_BAR_CAPTURE=PREFIX saves the screen at zero fate points as PREFIX-fatecounter-before.png (the counter not drawn, as it was) and
    // PREFIX-fatecounter-after.png ("00") for the graphics report (ignored local files, original-derived, never committed).
    private async Task CaptureFateCounterAsync(AreaGameBarPanel panel, Func<int, Task> frames)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is not { Length: > 0 } capture) return;
        var strip = panel.StripRectForSelfTest(AreaBarStrip.Top);
        foreach (var (shown, name) in new[] { (false, "fatecounter-before"), (true, "fatecounter-after") })
        {
            _fateCounterOffForSelfTest = !shown;
            await frames(3);
            var fatePath = System.IO.Path.GetFullPath(capture) + $"-{name}.png";
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fatePath)!);
            using var fateImage = GetViewport().GetTexture().GetImage();
            using var fateTop = fateImage?.GetRegion(new Rect2I((int)strip.Position.X, (int)strip.Position.Y, (int)strip.Size.X, (int)strip.Size.Y));
            if (fateTop is null || fateTop.SavePng(fatePath) != Error.Ok) throw new InvalidOperationException("ARC-UI-4193 fate capture not saved: " + fatePath);
        }
        _fateCounterOffForSelfTest = false;
    }

    // ARC-UI-1111: with ARC_AREA_BAR_CAPTURE=PREFIX saves the top strip as PREFIX-clock-before.png (the clock window hidden: the strip's art as
    // it was) and PREFIX-clock-after.png (ignored local files, original-derived, for the graphics report; never committed).
    private async Task CaptureClockAsync(AreaGameBarPanel panel, Func<int, Task> frames)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is not { Length: > 0 } capture) return;
        var strip = panel.StripRectForSelfTest(AreaBarStrip.Top);
        foreach (var (shown, name) in new[] { (false, "before"), (true, "after") })
        {
            panel.SetClockShownForSelfTest(shown);
            await frames(3);
            var path = System.IO.Path.GetFullPath(capture) + $"-clock-{name}.png";
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            using var image = GetViewport().GetTexture().GetImage();
            using var top = image?.GetRegion(new Rect2I((int)strip.Position.X, (int)strip.Position.Y, (int)strip.Size.X, (int)strip.Size.Y));
            if (top is null || top.SavePng(path) != Error.Ok) throw new InvalidOperationException("ARC-UI-1111 clock capture not saved: " + path);
            GD.Print($"ARC-UI-1111 clock capture {name} {top.GetWidth()}x{top.GetHeight()}");
        }
        panel.SetClockShownForSelfTest(true);
        await frames(2);
    }

    // ARC-UI-1111: with ARC_AREA_BAR_CAPTURE also saves the top strip at three later game hours (PREFIX-clock-at-HHMM.png) for the report's
    // variants; the clock refreshes at each jump. Runs after the checks, so a game hour jump here changes nothing they read.
    private async Task CaptureClockTimesAsync(AreaGameBarPanel panel, GameSessionOwner session, Func<int, Task> frames)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is not { Length: > 0 } capture) return;
        var strip = panel.StripRectForSelfTest(AreaBarStrip.Top);
        foreach (var hours in new[] { 5, 8, 7 })
        {
            session.JumpClocks(session.QueryClockSnapshot().Token, hours * AreaClockLayout.RefreshMs);
            await frames(3);
            var stamp = AreaClockText.Time(session.QueryClockSnapshot().GameTimestampMs)[..5].Replace(":", "");
            var path = System.IO.Path.GetFullPath(capture) + $"-clock-at-{stamp}.png";
            using var image = GetViewport().GetTexture().GetImage();
            using var top = image?.GetRegion(new Rect2I((int)strip.Position.X, (int)strip.Position.Y, (int)strip.Size.X, (int)strip.Size.Y));
            if (top is null || top.SavePng(path) != Error.Ok) throw new InvalidOperationException("ARC-UI-1111 clock capture not saved: " + path);
            GD.Print($"ARC-UI-1111 clock capture at {stamp} face={_gameClock.Face}");
        }
    }

    /// <summary>
    /// ARC-DEV-5446: holds a press for 150 ms by the clock from the draw that shows Down. A scene timer also counts the slow frame it starts in, so on a loaded machine the release came within the minimum of the draw and
    /// the button rightly still showed Down.
    /// </summary>
    private static async Task HoldDownAsync(Func<int, Task> frames)
    {
        await frames(1);
        var drawn = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - drawn < 150) await frames(1);
    }

    // ARC-DEV-3371, ARC-DEV-3691: a smoke window is a real window, and its engine can take the hover of a GUI control, and with it the held
    // press, away at any frame (the window's pointer leaving, or a motion the engine itself places at the real pointer). So no press is left
    // held in the window's GUI across a frame. Presses and releases go through the GUI with no frame between them; a held step that outlives
    // frames parks the engine's pointer off the bars and emits the button's own enter, exit and gui_input signals, so a pointer exit finds no
    // hover of the button to take. Every failure of such a step prints the button's state and the trail.
    // The real mouse's events are refused by the run's pointer gate (AutomatedPointerGate); only its crossing of the window's edge still reaches the window. The trail names whose event reached the button: the release that ends GuiDragOut is the test's own, at the middle of the view
    // (285 units right of the Inventory button at every window size). (ARC-DEV-5820)
    private sealed class BarSmokePointer : IDisposable
    {
        private readonly ViewerToolsApp _app;
        private readonly AreaGameBarPanel _panel;
        private readonly AreaBarButton _button;
        private readonly Queue<string> _trail = new();
        private readonly ulong _start = Time.GetTicksMsec();
        private readonly Action _enter, _exit, _focus, _window;
        private readonly Control.GuiInputEventHandler _input;
        private readonly long _dropped = AutomatedPointerGate.Dropped;

        public BarSmokePointer(ViewerToolsApp app, AreaGameBarPanel panel, AreaBarButton button)
        {
            _app = app; _panel = panel; _button = button;
            Control = panel.GetNode<TextureRect>($"{AreaGameBarLayout.Spec(button).Strip}Strip/{button}");
            _enter = () => Trail("enter"); _exit = () => Trail("exit");
            _focus = () => Trail("window focus exited"); _window = () => Trail("window mouse exited");
            _input = input => { if (input is InputEventMouseButton click) Trail($"{(click.Device == InputEvent.DeviceIdMouse ? "the real mouse's" : "the test's")} {(click.Pressed ? "press" : "release")} reached the button at={click.Position}"); };
            Control.MouseEntered += _enter; Control.MouseExited += _exit; Control.GuiInput += _input;
            app.GetWindow().FocusExited += _focus; app.GetWindow().MouseExited += _window;
        }

        public TextureRect Control { get; }

        public string State() =>
            $"button={_button} frame={_panel.FrameForSelfTest(_button)} held={_app._gameBar.Held} hovered={_app._gameBar.Hovered} bars={_panel.Visible} combat={_app.HeroInCombatMode} window-open={_app.AnyWindowOpen} notice='{_app._gameBarNotice}' real-mouse-events-refused={AutomatedPointerGate.Dropped - _dropped} trail=[{string.Join("; ", _trail)}]";

        /// <summary>Parks the engine's pointer in the middle of the view, off the bars.</summary>
        public void Park()
        {
            var away = _app.GetViewport().GetVisibleRect().GetCenter();
            // ARC-DEV-3746: viewport coordinates, so the middle stays the middle in a window scaled down by the content scale (the Steamwoven sizes).
            _app.GetViewport().PushInput(new InputEventMouseMotion { Position = away, GlobalPosition = away }, true);
        }

        public void Hover()
        {
            Park();
            Trail("test: emit enter");
            Control.EmitSignal(Godot.Control.SignalName.MouseEntered);
        }

        /// <summary>The pointer dragged off the button.</summary>
        public void Leave()
        {
            Trail("test: emit exit");
            Control.EmitSignal(Godot.Control.SignalName.MouseExited);
        }

        public void Press() => Send(true, Control.Size / 2);
        public void ReleaseInside() => Send(false, Control.Size / 2);
        public void ReleaseOutside() => Send(false, new Vector2(Control.Size.X + 2, Control.Size.Y / 2));

        // An outside event during a hold: the engine dropping its GUI hover as on a window mouse exit (GUI input switched off and on; with a
        // press held through the GUI that turned the button Idle). A focus loss is not one: it lets the button go (ARC-UI-3690, checked apart).
        public void ProbeOutsideEvents()
        {
            Trail("test: probe hover drop");
            _app.GetViewport().GuiDisableInput = true;
            _app.GetViewport().GuiDisableInput = false;
        }

        /// <summary>The real mouse moves onto the button, clicks and presses again, as the system sends it: the run's pointer gate refuses it, so nothing of the step changes and its own press still goes to the button. Fails by name when an event
        /// gets through: a press the GUI took would hold its mouse focus, and the step's next press would go to that control. (ARC-DEV-5820)</summary>
        public void ProbeRealMouse(Vector2 at)
        {
            Trail("test: probe real mouse");
            var (dropped, held, hovered) = (AutomatedPointerGate.Dropped, _app._gameBar.Held, _app._gameBar.Hovered);
            Godot.Input.ParseInputEvent(new InputEventMouseMotion { Device = (int)InputEvent.DeviceIdMouse, Position = at, GlobalPosition = at });
            foreach (var pressed in new[] { true, false, true })
                Godot.Input.ParseInputEvent(new InputEventMouseButton
                {
                    Device = (int)InputEvent.DeviceIdMouse, ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0,
                });
            Godot.Input.FlushBufferedEvents();
            var (refused, heldNow, hoveredNow) = (AutomatedPointerGate.Dropped - dropped, _app._gameBar.Held, _app._gameBar.Hovered);
            // The engine's own button state follows a parsed event the gate refuses, so the press is let go for the steps that ask it.
            Godot.Input.ParseInputEvent(new InputEventMouseButton { Device = (int)InputEvent.DeviceIdMouse, ButtonIndex = MouseButton.Left, Position = at, GlobalPosition = at });
            Godot.Input.FlushBufferedEvents();
            if (refused < 4 || heldNow != held || hoveredNow != hovered || _app._gameBar.Held != held || _app._gameBar.Hovered != hovered)
                throw new InvalidOperationException($"ARC-DEV-5820: an event of the real mouse reached the bar ({refused} of 4 refused): {State()}");
        }

        public void Dispose()
        {
            Control.MouseEntered -= _enter; Control.MouseExited -= _exit; Control.GuiInput -= _input;
            _app.GetWindow().FocusExited -= _focus; _app.GetWindow().MouseExited -= _window;
        }

        private void Send(bool pressed, Vector2 local)
        {
            Trail($"test: emit {(pressed ? "press" : "release")} at={local}");
            Control.EmitSignal(Godot.Control.SignalName.GuiInput, new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left, Pressed = pressed, Position = local, ButtonMask = pressed ? MouseButtonMask.Left : 0,
            });
        }

        private void Trail(string what)
        {
            _trail.Enqueue($"{Time.GetTicksMsec() - _start}ms {what} held={_app._gameBar.Held} hovered={_app._gameBar.Hovered}");
            while (_trail.Count > 32) _trail.Dequeue();
        }
    }

    private async Task RunAreaGameBarSmokeAsync()
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-018 bar smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-018 bar smoke: " + why); } }
        var savedInterfaceHd = _gameSettings.HdInterface;
        // ARC-UI-2452: ARC_AREA_BAR_STEAMWOVEN=1 runs the Steamwoven layout check (the HD option on, the HD path with the pack). ARC-UI-3143: the generated-chrome check ARC_AREA_BAR_GENERATED_VERIFY is retired.
        var verifySteamwoven = System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_STEAMWOVEN") == "1";
        var windowsOnly = BarWindowsRun(verifySteamwoven, Require);
        var verifyHd = verifySteamwoven || System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_HD_VERIFY") == "1";
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        _gameBarForSelfTest = true; _gameBarSoundsForSelfTest.Clear();
        try
        {
            async Task Frames(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
            }
            // ARC-UI-3902: the engine can take a hover away at any frame (see BarSmokePointer): no frame runs between a motion and what it lights or writes.
            void Move(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            void SendButton(Vector2 at, bool pressed) => GetViewport().PushInput(new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0,
            });
            // A click through the window's GUI at where the engine's pointer was just moved: no frame between press and release (ARC-DEV-3691).
            async Task Tap(Vector2 at)
            {
                SendButton(at, true);
                SendButton(at, false);
                await Frames(1);
            }
            // The GUI's routing of a held press, with no frame in it: the engine's own motion enters the button and drags off it (Idle), and the
            // release outside goes to the button that took the press and acts on nothing.
            void GuiDragOut(BarSmokePointer pointer, AreaBarButton button, Vector2 at)
            {
                var away = GetViewport().GetVisibleRect().GetCenter();
                pointer.Park();
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                SendButton(at, true);
                Require(_gameBar.Held == button && _gameBar.Hovered == button, $"a motion and a press through the GUI hover and hold {button}: {pointer.State()}");
                GetViewport().PushInput(new InputEventMouseMotion { Position = away, GlobalPosition = away, ButtonMask = MouseButtonMask.Left });
                Require(_gameBar.Hovered != button && _gameBarPanel!.FrameForSelfTest(button) == 0, $"{button} goes Idle when the GUI drags the held press off it: {pointer.State()}");
                SendButton(away, false);
                Require(_gameBar.Held is null, $"the GUI gives the release outside to {button}, which took the press: {pointer.State()}");
            }
            void Key(Key key, char unicode = '\0')
            {
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, Pressed = true });
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, Pressed = false });
            }
            void Choose(int message)
            {
                var button = _mainMenu!.Shown.FirstOrDefault(shown => shown.Message == message) ?? throw new InvalidOperationException("ARC-UI-018 bar smoke: no button " + message);
                var letter = _mainMenu.Texts.Hotkey(button) ?? throw new InvalidOperationException("ARC-UI-018 bar smoke: no letter for " + message);
                Key(letter is >= 'A' and <= 'Z' ? (Key)letter : Godot.Key.None, char.ToLowerInvariant(letter));
            }
            bool Sounded(int id) => _gameBarSoundsForSelfTest.Any(sound => sound.Id == id && sound.Started);
            string Sounds() => string.Join(",", _gameBarSoundsForSelfTest.Select(sound => $"{sound.Id}{(sound.Started ? "" : "!")}"));

            Require(_arguments?.MainMenu == true && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.Main, "the menu is open (run with --main-menu true)");
            await Frames(2);
            var single = _mainMenuPanel!.ButtonCentreForSelfTest(0) ?? throw new InvalidOperationException("ARC-UI-018 bar smoke: no menu button");
            await FreeVoicesAsync(4);
            Move(single);
            Require(Sounded(AreaGameBarLayout.MenuHoverSound), "the pointer over a menu button played 3026: " + Sounds());
            SendButton(single, true);
            Require(Sounded(AreaGameBarLayout.MenuPressSound), "a press on it played 3027: " + Sounds());
            SendButton(single, false);
            await Frames(1);
            Require(_mainMenu!.Window == AreaMenuWindow.SinglePlayer, "the release opened Single Player: " + _mainMenu.Window);
            Choose(50); Choose(420);
            MainMenuCommand(() => _mainMenu!.Start());
            await Frames(3);
            Require(!MainMenuOpen && _areaSession?.QueryHero() is not null, "a new game began with a hero");
            Require(_gameBarPanel is { Visible: true } && _gameBarContent is { ArtReady: true } content && content.Texts.GameCount == AreaGameBarTexts.Count,
                "the bars show with the game's art and texts: " + _gameBarContent?.Detail);
            var panel = _gameBarPanel!;
            // ARC-UI-1364: a new game lights nothing (what the session starts with is the baseline, not an event).
            Require(new[] { AreaLightSlot.Character, AreaLightSlot.Logbook, AreaLightSlot.Inventory, AreaLightSlot.WorldMap }.All(slot => !_gameBar.Lights.IsLit(slot)),
                "a new game starts with every button idle");
            if (verifyHd)
            {
                Require(_canvas?.HdSource?.Pack is not null, "HD verification needs ARC_HD_PACK");
                // ARC-UI-2452: the older HD checks and the rest of this smoke measure the whole-factor geometry of the strips, which the Steamwoven layout replaces: it is suspended for them.
                SteamwovenHud.Suspended = true;
                _gameSettings = _gameSettings with { HdInterface = true };
                SyncInterfaceHd();
                if (verifySteamwoven) await VerifySteamwovenLayoutAsync(panel, Frames);
                if (windowsOnly) { GD.Print($"ARC-DEV-5929 bar windows captured: {string.Join(",", ChosenBarWindows()!)} (not the bar stage)"); return; }
                if (verifySteamwoven && SteamwovenVariants() is [{ Name: "sources" }]) { GD.Print("ARC-DEV-5929 bar windows captured: sources (not the bar stage)"); return; }
                if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_VARIANTS") == "screen") { GD.Print("ARC-UI-6535 screens captured (not the bar stage)"); return; } // the talks moved the hero
                await VerifyTopBarHdAsync(panel, Frames);
            }
            await CaptureHudAsync(verifySteamwoven ? "steamwoven" : verifyHd ? "hd" : "legacy", Frames);
            GD.Print($"ARC-UI-018 bar smoke bars factor={panel.Factor} top={panel.StripRectForSelfTest(AreaBarStrip.Top)} bottom={panel.StripRectForSelfTest(AreaBarStrip.Bottom)}");

            // ARC-UI-1111 (GB8-GB11): the clock window draws the game's sky and the needle, the pointer entering it writes the time and the date as a
            // hover entry and a click nothing more (silently), leaving it clears the entry, and the window refreshes an hour of game time after its last refresh.
            {
                var clockSession = _areaSession!;
                var (clockSlices, clockNeedle, clockMoonArt) = panel.ClockForSelfTest();
                var clockFace = _gameClock.Face;
                Require(clockFace is not null && clockSlices.Count is >= 1 and <= 3 && clockSlices.Sum(slice => slice.Width) == AreaClockLayout.WindowWidth && clockNeedle && clockMoonArt == clockFace.Value.MoonArt,
                    $"the clock window draws {clockSlices.Count} sky slices and the needle: face {clockFace}");
                var clockRect = panel.ClockRectForSelfTest();
                Require(Math.Abs(clockRect.Size.X - AreaClockLayout.WindowWidth * panel.Factor) < 0.5f && Math.Abs(clockRect.Size.Y - AreaClockLayout.WindowHeight * panel.Factor) < 0.5f
                    && Math.Abs(clockRect.Position.X - (panel.StripRectForSelfTest(AreaBarStrip.Top).Position.X + AreaClockLayout.WindowX * panel.Factor)) < 0.5f,
                    $"the clock window stands at (648, 5) of the strip, 128 x 30: {clockRect}");
                await CaptureClockAsync(panel, Frames);
                // The pixels: the sky is not left black. The window is read back from the viewport after a frame.
                await Frames(2);
                using (var clockShot = GetViewport().GetTexture().GetImage())
                {
                    Require(clockShot is not null, "the viewport can be read back");
                    var clockLit = 0; var clockTotal = 0;
                    for (var y = (int)clockRect.Position.Y; y < (int)clockRect.End.Y; y++)
                        for (var x = (int)clockRect.Position.X; x < (int)clockRect.End.X; x++)
                        {
                            clockTotal++;
                            var pixel = clockShot!.GetPixel(x, y);
                            if (pixel.R + pixel.G + pixel.B > 0.06f) clockLit++;
                        }
                    Require(clockLit > clockTotal / 8, $"the clock window shows the sky: {clockLit} of {clockTotal} pixels are not dark");
                }
                _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
                ClockDateOrderForSelfTest = AreaClockDateOrder.DayMonthYear;
                _gameBarSoundsForSelfTest.Clear();
                var clockAt = panel.ClockCentreForSelfTest();
                ClockLineForSelfTest = null;
                var clockBefore = clockSession.QueryClockSnapshot();
                Move(clockAt);
                await CaptureHudAsync("clock-entered", Frames);
                var clockAfter = clockSession.QueryClockSnapshot();
                var clockTexts = _gameBarContent!.Texts;
                var clockLines = Enumerable.Range((int)(clockBefore.GameTimestampMs / 1000), (int)(clockAfter.GameTimestampMs / 1000 - clockBefore.GameTimestampMs / 1000) + 1)
                    .Select(second => AreaClockText.Line(clockTexts.Text(AreaClockLayout.TimeMessage), clockTexts.Text(AreaClockLayout.DateMessage), second * 1000L,
                        clockAfter.ProfileBinding.StartYear, AreaClockDateOrder.DayMonthYear)).ToList();
                Require(ClockLineForSelfTest is { } clockLine && clockLines.Contains(clockLine), $"the pointer entering the clock wrote the time and date: hovered {_gameBar.Hovered} '{ClockLineForSelfTest}' (expected one of {clockLines.Count} lines such as '{clockLines[0]}')");
                Require(panel.HoverTextForSelfTest() == ClockLineForSelfTest, $"the message window shows it: '{panel.HoverTextForSelfTest()}'");
                var clockShown = ClockLineForSelfTest; ClockLineForSelfTest = null;
                SendButton(clockAt, true);
                Require(_gameBar.Held == AreaBarButton.Clock, $"a press on the clock holds it: held={_gameBar.Held}");
                SendButton(clockAt, false);
                Move(clockAt + new Vector2(2, 0));
                Require(ClockLineForSelfTest is null && panel.HoverTextForSelfTest() == clockShown, $"a click and a move on the clock write nothing more: '{ClockLineForSelfTest}', shown '{panel.HoverTextForSelfTest()}'");
                Require(_gameBarSoundsForSelfTest.Count == 0, "the clock button is silent: " + Sounds());
                GD.Print($"ARC-UI-1111 clock smoke line='{clockShown}' face={clockFace} slices={string.Join(",", clockSlices.Select(slice => $"{slice.Piece}@{slice.SourceX}+{slice.Width}"))}");
                Move(new Vector2(clockAt.X, panel.StripRectForSelfTest(AreaBarStrip.Top).End.Y + 40));
                Require(_gameBar.Hovered is null && panel.HoverTextForSelfTest() == "", "leaving the clock takes the entry away: '" + panel.HoverTextForSelfTest() + "'");
                ClockDateOrderForSelfTest = null;
                // The checks after this block run an hour of game time on. An hour of game time later the Clock event is due and the window refreshes once (a missed period is not replayed).
                var clockRefreshes = _gameClock.Refreshes;
                var clockJumped = clockSession.JumpClocks(clockSession.QueryClockSnapshot().Token, AreaClockLayout.RefreshMs + 1);
                Require(clockJumped.Disposition == Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, "an hour of game time passes");
                await Frames(2);
                Require(_gameClock.Refreshes == clockRefreshes + 1 && _gameClock.Face!.Value.RefreshedAtMs >= clockFace!.Value.RefreshedAtMs + AreaClockLayout.RefreshMs
                    && panel.ClockForSelfTest().MoonArt == _gameClock.Face.Value.MoonArt, $"the clock refreshed once after an hour: refreshes {_gameClock.Refreshes} (was {clockRefreshes}), face {_gameClock.Face}");
                await CaptureClockTimesAsync(panel, clockSession, Frames);
            }

            // ARC-UI-1365 (GB13, GB14): the experience strip under the hot-key bar draws the pieces the hero's progress asks of its table
            // (none at the start of a level), follows an award of experience, and shows on the pixels. A level is not reached here.
            {
                var xpSession = _areaSession!;
                async Task<Image> XpShotAsync(bool shown)
                {
                    panel.SetExperienceShownForSelfTest(shown);
                    await Frames(3);
                    var shot = GetViewport().GetTexture().GetImage();
                    Require(shot is not null, "the viewport can be read back");
                    return shot!;
                }
                int XpChanged(Image hidden, Image shown)
                {
                    var rect = panel.StripRectForSelfTest(AreaBarStrip.Bottom);
                    var changed = 0;
                    for (var y = (int)(rect.Position.Y + AreaExperienceStripLayout.ClearY * panel.Factor); y < (int)(rect.Position.Y + (AreaExperienceStripLayout.ClearY + 30) * panel.Factor); y++)
                        for (var x = (int)(rect.Position.X + AreaExperienceStripLayout.ClearX * panel.Factor); x < (int)(rect.Position.X + (AreaExperienceStripLayout.ClearX + AreaExperienceStripLayout.ClearWidth) * panel.Factor); x++)
                        {
                            var a = hidden.GetPixel(x, y); var b = shown.GetPixel(x, y);
                            if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 0.05f) changed++;
                        }
                    return changed;
                }
                void XpCheck(string when)
                {
                    var view = xpSession.QueryHeroExperience();
                    Require(view is { Progress: not null }, $"the hero's progress toward the next level is known ({when})");
                    var expected = AreaExperienceStripLayout.Pieces(view!.Progress);
                    var drawn = panel.ExperienceForSelfTest();
                    Require(drawn.Count == expected.Count && drawn.Select(d => d.Piece).SequenceEqual(expected), $"the strip draws {string.Join(",", expected)} at progress {view.Progress} ({when}), drew {drawn.Count}");
                    foreach (var (piece, width) in drawn)
                    {
                        var art = panel.ArtFrame(piece.Art);
                        Require(art is not null && width == (piece.WidthPercent >= 100 ? art.GetWidth() : AreaExperienceStripLayout.CutWidth(art.GetWidth(), piece.WidthPercent)), $"piece art {piece.Art} drew {width} px ({when})");
                    }
                    // ARC-UI-3060: the remainder piece (art 772, no pack frame) is drawn by code under the HD option (three rows, whole device pixels), by its art otherwise.
                    var remainderDrawn = drawn.Any(d => d.Piece.Art == AreaThinBarCode.ExperienceArt);
                    Require((panel.ExperienceCodeRectsForSelfTest() > 0) == (remainderDrawn && AreaThinBarDraw.Active) && panel.ExperienceCodeRectsForSelfTest() <= AreaThinBarCode.Height, $"the remainder piece is {(AreaThinBarDraw.Active ? "drawn by code" : "the art")} ({when}): {panel.ExperienceCodeRectsForSelfTest()} rectangles, remainder {remainderDrawn}, HD {verifyHd}");
                }
                var xpStart = xpSession.QueryHeroExperience();
                Require(xpStart is { Progress: not null, ToNextLevel: > 20 }, $"the hero's progress is known with a next level ahead: {xpStart}");
                var xpStep = xpStart!.ToNextLevel!.Value;
                XpCheck("start");
                var xpHiddenAtStart = await XpShotAsync(false);
                var xpZero = await XpShotAsync(true);
                // A hero that starts a level has nothing to draw; one that starts with experience is checked by XpCheck alone.
                if (xpStart.Progress == 0) Require(panel.ExperienceForSelfTest().Count == 0 && XpChanged(xpHiddenAtStart, xpZero) == 0, "the strip adds nothing at progress 0");
                string? xpCapture = System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is { Length: > 0 } c ? System.IO.Path.GetFullPath(c) : null;
                void XpSave(Image image, string name)
                {
                    if (xpCapture is null) return;
                    var rect = panel.StripRectForSelfTest(AreaBarStrip.Bottom);
                    var path = xpCapture + $"-xp-{name}.png";
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                    using var region = image.GetRegion(new Rect2I((int)rect.Position.X, (int)rect.Position.Y, (int)rect.Size.X, (int)rect.Size.Y));
                    Require(region.SavePng(path) == Error.Ok, "ARC-UI-1365 capture saved: " + path);
                    GD.Print($"ARC-UI-1365 xp capture {name} {region.GetWidth()}x{region.GetHeight()}");
                }
                XpSave(xpHiddenAtStart, "before");
                var awarded = xpSession.AwardHeroExperience(xpSession.Version, xpStep / 2);
                Require(awarded.Disposition == GameSessionDisposition.Changed, "experience is awarded: " + awarded.Disposition);
                await Frames(2);
                XpCheck("half");
                var xpHalf = xpSession.QueryHeroExperience()!;
                Require(xpHalf.Progress is > 0 and < 1000 && xpHalf.Level == xpStart.Level, $"half a level reached no level: {xpHalf}");
                var xpHidden = await XpShotAsync(false);
                var xpShown = await XpShotAsync(true);
                var xpChanged = XpChanged(xpHidden, xpShown);
                Require(xpChanged > 200, $"the strip shows on the pixels at progress {xpHalf.Progress}: {xpChanged} pixels differ");
                XpSave(xpShown, $"after-{xpHalf.Progress}");
                // Difficulty changes an award (easy adds half): three tenths of the remainder keeps every difficulty below the next level.
                var more = xpSession.QueryHeroExperience()!.ToNextLevel!.Value * 3 / 10;
                if (more > 0 && xpSession.AwardHeroExperience(xpSession.Version, more).Disposition == GameSessionDisposition.Changed)
                {
                    await Frames(2);
                    var xpNear = xpSession.QueryHeroExperience()!;
                    Require(xpNear.Level == xpStart.Level, $"no level is reached late in the step: {xpNear}");
                    XpCheck("late in the step");
                    XpSave(await XpShotAsync(true), $"after-{xpNear.Progress}");
                }
                GD.Print($"ARC-UI-1365 experience strip PASS step={xpStep} half={xpHalf.Progress} pieces={string.Join(",", panel.ExperienceForSelfTest().Select(d => $"{d.Piece.Art}x{d.Width}"))}");
                panel.SetExperienceShownForSelfTest(true);
                await CheckStripLevelsAsync(panel, Frames, Require);
                await CheckHdScreenAsync(panel, Frames, Require);
                await Frames(2);
            }

            // Hover, press and release one button, watching its frames and sounds. ARC-UI-023: the name is a hover entry of the message
            // log, drawn only 3 s after the last stored entry (the new game may have posted one).
            _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            var character = panel.ButtonCentreForSelfTest(AreaBarButton.Character);
            // ARC-UI-3902: the motion's enter runs inside the push, so the hover is read at once (the frames the ARC-UI-3108 wait ran were where the engine took it away).
            // The entering lights the button only; the name comes with the pointer's rest (R6445-5).
            Move(character);
            Require(_gameBar.HoverMessage is not null && panel.HoverTextForSelfTest() == "", $"the entering writes no name: '{panel.HoverTextForSelfTest()}'");
            Require(!panel.RestForSelfTest(0) && panel.HoverTextForSelfTest() == "", "a move is no rest");
            Require(panel.RestForSelfTest() && panel.HoverTextForSelfTest() == "Character Editor" && panel.FrameForSelfTest(AreaBarButton.Character) == 2,
                $"hover: '{panel.HoverTextForSelfTest()}' frame {panel.FrameForSelfTest(AreaBarButton.Character)}");
            await CaptureHudAsync("name-rested", Frames);
            // A pointer that keeps moving over the button: a move in every frame, so no frame tells a rest (no wait for a draw: an undrawn window would let the pointer rest).
            // The panel reads this smoke's clock from here to the rest that ends the part, so the Mac's load counts for nothing (#6671). On that clock each frame stalls longer than a rest
            // between the move it brought and the panel's own process: the frame that finds a move tells no rest (#6511, R6452-1).
            var pointerNow = AreaGameBarPanel.HostClock();
            async Task Moving(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    pointerNow += 16;
                    Move(character + new Vector2(i % 2, 0));
                    pointerNow += Arcanum.Presentation.Hud.PointerRest.RestMilliseconds + 4;
                }
            }
            panel._pointerClock = () => pointerNow;
            try
            {
                _messageLog.ClearHover(); panel.MessageLog.Render();
                await Moving(12);
                Require(panel.HoverTextForSelfTest() == "", $"a pointer that keeps moving writes no name: '{panel.HoverTextForSelfTest()}'");
                await CaptureHudAsync("name-moving", Moving);
                Move(character + Vector2.One);
                Require(!panel.RestForSelfTest(0) && panel.HoverTextForSelfTest() == "", "a further move writes nothing");
                Require(panel.RestForSelfTest() && panel.HoverTextForSelfTest() == "Character Editor", "the next rest writes the name again");
            }
            finally { panel._pointerClock = AreaGameBarPanel.HostClock; }
            // Dragged from a held button onto another one, that one takes the pointer with the first move after the release (0x538220).
            using (var pointer = new BarSmokePointer(this, panel, AreaBarButton.Character))
            {
                var there = panel.ButtonCentreForSelfTest(AreaBarButton.Logbook);
                Move(character); SendButton(character, true);
                GetViewport().PushInput(new InputEventMouseMotion { Position = there, GlobalPosition = there, ButtonMask = MouseButtonMask.Left });
                Require(_gameBar.Held == AreaBarButton.Character && _gameBar.Hovered is null, $"Logbook takes no pointer while Character is held: {pointer.State()}");
                SendButton(there, false);
                Move(there + Vector2.One);
                Require(_gameBar.Held is null && _gameBar.Hovered == AreaBarButton.Logbook && !AnyWindowOpen, $"Logbook takes the pointer after the release: {pointer.State()}");
                pointer.Park();
            }
            using (var pointer = new BarSmokePointer(this, panel, AreaBarButton.Character))
            {
                // The production way: the frames tell the rest by the panel's clock, which this smoke moves (#6671; the hover is emitted, so no engine event can take it away).
                panel._pointerClock = () => pointerNow;
                try
                {
                    pointer.Leave(); pointer.Hover();
                    Require(panel.HoverTextForSelfTest() == "", $"no name with the entering: {pointer.State()}");
                    await Frames(2);
                    Require(panel.HoverTextForSelfTest() == "", $"no name while the clock stands: '{panel.HoverTextForSelfTest()}' {pointer.State()}");
                    // More than one step: a motion the engine places itself starts the wait again.
                    for (var step = 0; step < 3; step++) { pointerNow += Arcanum.Presentation.Hud.PointerRest.RestMilliseconds; await Frames(1); }
                }
                finally { panel._pointerClock = AreaGameBarPanel.HostClock; }
                Require(panel.HoverTextForSelfTest() == "Character Editor", $"the frames told the rest: '{panel.HoverTextForSelfTest()}' {pointer.State()}");
                await FreeVoicesAsync(4);
                _gameBarSoundsForSelfTest.Clear();
                pointer.Hover();
                pointer.Press();
                pointer.ProbeOutsideEvents();
                await Frames(1);
                Require(panel.FrameForSelfTest(AreaBarButton.Character) == 1 && Sounded(AreaGameBarLayout.PressSound) && !SheetOpen, $"down: frame 1, 3000, nothing opened yet: {Sounds()} {pointer.State()}");
                pointer.ReleaseInside();
                await Frames(1);
                Require(Sounded(AreaGameBarLayout.ReleaseSound) && SheetOpen, $"the release played 3001 and opened the sheet: {Sounds()} {pointer.State()}");
            }
            // ARC-UI-127/132: the sheet stands on the bottom strip at every window size, centred; in HD it also reaches the top strip (the whole
            // free height at the art's exact scale, aspect ratio kept), the original's bitmaps stand at the largest whole scale that fits.
            // ARC_AREA_SHEET_CAPTURE=DIR saves a readback of the whole viewport per window size (ignored local path, original-derived).
            async Task SheetOnHud(string at)
            {
                await Frames(3);
                var window = _sheetPanel!._artView!;
                var bottom = panel.StripRectForSelfTest(AreaBarStrip.Bottom);
                var top = panel.StripRectForSelfTest(AreaBarStrip.Top);
                var scale = window.Scale.X;
                var end = window.GlobalPosition.Y + AreaCharacterSheetArtLayout.Height * scale;
                var freeHeight = bottom.Position.Y - top.End.Y;
                var side = window.GlobalPosition.X;
                var viewWidth = GetViewport().GetVisibleRect().Size.X;
                Require(Math.Abs(end - bottom.Position.Y) <= 0.51f && window.GlobalPosition.Y >= top.End.Y - 0.5f
                    && Math.Abs(side + AreaCharacterSheetArtLayout.Width * scale + side - viewWidth) < 1.5f
                    && scale == window.Scale.Y && scale >= panel.Factor
                    && (verifyHd ? Math.Abs(scale - Math.Min(freeHeight / AreaCharacterSheetArtLayout.Height, viewWidth / AreaCharacterSheetArtLayout.Width)) < 0.01f
                        : scale == Math.Floor(scale) && (AreaCharacterSheetArtLayout.Height * (scale + 1) > freeHeight || AreaCharacterSheetArtLayout.Width * (scale + 1) > viewWidth)),
                    $"the sheet stands between the strips {at}: window {window.GlobalPosition} scale {window.Scale} end {end}, bottom strip {bottom}, top strip {top}");
                if (System.Environment.GetEnvironmentVariable("ARC_AREA_SHEET_CAPTURE") is { Length: > 0 } sheetCapture)
                {
                    var sheetDir = System.IO.Path.GetFullPath(sheetCapture);
                    System.IO.Directory.CreateDirectory(sheetDir);
                    using var sheetImage = GetViewport().GetTexture().GetImage();
                    Require(sheetImage is not null && sheetImage.SavePng(System.IO.Path.Combine(sheetDir, $"sheet-{(verifyHd ? "hd" : "legacy")}-{sheetImage.GetWidth()}x{sheetImage.GetHeight()}.png")) == Error.Ok, "sheet readback saved");
                }
            }
            var sheetSize = SmokeViewportSize();
            await SheetOnHud($"at {sheetSize}");
            await SetSmokeWindowSizeAsync(new Vector2I(1920, 1080));
            await SheetOnHud("at 1920 x 1080");
            await SetSmokeWindowSizeAsync(sheetSize);
            await SheetOnHud($"back at {sheetSize}");

            async Task Click(AreaBarButton button)
            {
                var at = panel.ButtonCentreForSelfTest(button);
                await FreeVoicesAsync(4); // before the motion: no frame runs between it and the press
                Move(at); await Tap(at);
            }
            await Click(AreaBarButton.Inventory);
            Require(!SheetOpen && InventoryOpen, "Inventory switched from the sheet to the inventory: " + _gameBarNotice);
            await CaptureHudAsync(verifyHd ? "inventory-hd" : "inventory-legacy", Frames);
            await Click(AreaBarButton.Inventory);
            Require(!InventoryOpen, "a second press closed it");
            foreach (var (button, open) in new (AreaBarButton, Func<bool>)[] { (AreaBarButton.Logbook, () => LogbookOpen), (AreaBarButton.Schematics, () => SchematicsOpen) })
            {
                await Click(button);
                Require(open(), $"{button} opened its window: {_gameBarNotice}");
                await Click(button);
                Require(!open() && !WorldModal, $"{button} closed it");
            }
            // ARC-UI-123: the window changes on release, but the button stays visible.
            foreach (var (button, isOpen) in new (AreaBarButton, Func<bool>)[]
            {
                (AreaBarButton.Character, () => SheetOpen),
                (AreaBarButton.Inventory, () => InventoryOpen),
                (AreaBarButton.Logbook, () => LogbookOpen),
                (AreaBarButton.Schematics, () => SchematicsOpen),
            })
            {
                using var pointer = new BarSmokePointer(this, panel, button);
                var control = pointer.Control;
                var at = control.GetGlobalRect().GetCenter();

                await FreeVoicesAsync(12); // the presses and releases of this button and the sounds of its window
                Require(!isOpen(), $"{button} feedback check starts with its window closed: {pointer.State()}");
                pointer.Hover();
                await Frames(1);
                var hoverFrame = panel.FrameForSelfTest(button);
                var soundsBefore = _gameBarSoundsForSelfTest.Count;
                GuiDragOut(pointer, button, at);
                Require(!isOpen(), $"{button} release outside through the GUI opens nothing: {pointer.State()}");
                pointer.Hover();
                pointer.Press();
                pointer.ProbeOutsideEvents();
                pointer.ProbeRealMouse(at);
                await Frames(1);
                var heldFrame = panel.FrameForSelfTest(button);
                var heldTexture = control.Texture;
                Require(_gameBar.Held == button && !isOpen() && heldFrame == 1 && hoverFrame != heldFrame && heldTexture is not null,
                    $"{button} shows Down while held without opening its window (hover frame {hoverFrame}): {pointer.State()}");
                Require((heldTexture is HdInterfaceTexture { IsHd: true }) == verifyHd, $"{button} Down uses the requested art: {pointer.State()}");
                pointer.Leave();
                await Frames(1);
                Require(_gameBar.Held == button && panel.FrameForSelfTest(button) == 0, $"{button} goes Idle when dragged outside: {pointer.State()}");
                pointer.ReleaseOutside();
                await Frames(1);
                Require(_gameBar.Held is null && !isOpen() && panel.FrameForSelfTest(button) == 0, $"{button} cancels outside: {pointer.State()}");

                foreach (var opens in new[] { true, false })
                {
                    pointer.Park();
                    pointer.ProbeRealMouse(at);
                    SendButton(at, true);
                    SendButton(at, false);
                    Require(_gameBar.Held is null && isOpen() == opens, $"{button} release immediately {(opens ? "opens" : "closes")} its window: {pointer.State()}");
                    pointer.Hover();
                    await Frames(1);
                    var quickFrame = panel.FrameForSelfTest(button);
                    Require(panel.Visible && quickFrame == heldFrame && control.Texture == heldTexture,
                        $"{button} first draw after quick {(opens ? "open" : "close")} shows held Down, got frame {quickFrame}: {pointer.State()}");
                    await WaitForSettled(button, hoverFrame);
                    Require(panel.FrameForSelfTest(button) == hoverFrame, $"{button} feedback settles to Hover: {pointer.State()}");
                }

                Require(_gameBarSoundsForSelfTest.Skip(soundsBefore).Select(sound => sound.Id).SequenceEqual(new[]
                {
                    AreaGameBarLayout.PressSound, AreaGameBarLayout.PressSound,
                    AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound,
                    AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound,
                }), $"{button} keeps the press and release sounds for cancellation, opening and closing: {Sounds()} {pointer.State()}");
                var art = verifyHd ? "HD" : "Legacy";
                GD.Print($"ARC-UI-123 native {button} PASS held=Down quick-open=Down quick-close=Down settled=Hover canceled=Idle art={art}");
            }
            // The logbook laid out in the part the bars leave free, and its own close button is pressed with the bars shown.
            await Click(AreaBarButton.Logbook);
            var book = _logbookPanel!.PanelRectForSelfTest();
            Require(book.Position.Y >= AreaGameBarPanel.TopInset && book.End.Y <= GetViewport().GetVisibleRect().Size.Y - AreaGameBarPanel.BottomInset,
                $"the logbook {book} lies between the strips");
            Move(book.GetCenter()); await Tap(book.GetCenter());
            Require(LogbookOpen && _gameBar.Hovered is null, "a press inside the window is the window's");
            // ARC-UI-098 (LB23), through the real pointer route with the player's art: the lens shows the round view of the hero, a tab's hover writes
            // its own message of logbk_ui.mes to the message window and leaving takes it away, and a left release in the lens closes the window.
            var bookView = _logbookPanel!._artView;
            Require(_logbookPanel.ArtMode && bookView.Visible, "the logbook shows the original's book with the player's art");
            await Frames(2);
            Require(_logbookPanel.RoundViewShown && bookView.LensCut, "the lens shows the round view of the hero");
            // ARC-UI-125: the logbook canvas is premultiplied, so every HD art it draws must be (Book_Quests's transparent texels carry RGB).
            Require(_logbookArtTextures is { Count: > 0 } && _logbookArtTextures.Values.SelectMany(frames => frames).All(texture => texture is not HdInterfaceTexture { Premultiplied: false }),
                "the logbook's HD art is premultiplied for its PremultAlpha canvas");
            // ARC-UI-125: ARC_AREA_LOGBOOK_HD_CAPTURE=PATH saves an in-app readback of the whole viewport with the logbook open (ignored local path)
            // and the window's rectangle next to it, to compare the layers the player sees with the pack's frames.
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_LOGBOOK_HD_CAPTURE") is { Length: > 0 } logbookCapture)
            {
                var logbookPath = System.IO.Path.GetFullPath(logbookCapture);
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(logbookPath)!);
                using var logbookImage = GetViewport().GetTexture().GetImage();
                Require(logbookImage.SavePng(logbookPath) == Error.Ok, "logbook readback saved");
                var (lensAt, lensSide) = bookView.LensOnScreen;
                System.IO.File.WriteAllText(logbookPath + ".json", System.Text.Json.JsonSerializer.Serialize(new
                {
                    hd = InterfaceHd.Enabled, panel = new { x = book.Position.X, y = book.Position.Y, w = book.Size.X, h = book.Size.Y },
                    viewport = new { w = logbookImage.GetWidth(), h = logbookImage.GetHeight() }, lens = new { x = lensAt.X, y = lensAt.Y, side = lensSide },
                }));
            }
            var questsTab = bookView.WindowPointForSelfTest(AreaLogbookArtLayout.Tabs[1].X + 5, AreaLogbookArtLayout.Tabs[1].Y + 5);
            Move(questsTab);
            var tabHint = _logbookPanel._view!.HintFor(AreaLogbookTab.Quests);
            Require(tabHint.Length > 0 && _messageLog.Shown is { Kind: AreaMessageKind.Hover } shownHint && shownHint.Title == tabHint, $"the quests tab's hint '{tabHint}' is in the message window");
            Move(bookView.WindowPointForSelfTest(300, 200));
            Require(_messageLog.Shown is not { Kind: AreaMessageKind.Hover }, "leaving the tab took the hint away");
            var lensPoint = bookView.WindowPointForSelfTest(AreaLogbookArtLayout.Lens.X + 40, AreaLogbookArtLayout.Lens.Y + 40);
            // ARC-DEV-3691: the press that stays held over a frame goes to the view itself; the click through the GUI has no frame in it.
            bookView._GuiInput(new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left, Pressed = true, Position = bookView.GetGlobalTransform().AffineInverse() * lensPoint,
            });
            await Frames(1);
            Require(LogbookOpen, "a press in the lens does not close the window");
            Move(lensPoint); SendButton(lensPoint, true);
            Require(LogbookOpen, "a press in the lens through the GUI does not close the window");
            SendButton(lensPoint, false);
            await Frames(1);
            Require(!LogbookOpen && !WorldModal && !_logbookPanel.RoundViewShown, "a release in the lens closed the window");
            CloseLogbookByPlayer();
            // ARC-UI-2306: the world map window lies between the strips (800 × 400 at (0, 41)), so the bars stay up while it is open (its note entry runs on the bottom strip).
            // ARC-DEV-5371: the world-map data load in the background from the map's start and the opener refuses until they are read; on a loaded machine
            // the stage got here first. The town maps load beside them and hold the opener only with the hero in a town map's sector. The wait is bounded: world-map
            // data that do not end or end badly fail the check below, a map that does not open for any other reason fails the one after the press.
            for (long until = 0; (_worldMapData is null || _townMapTask is { IsCompleted: false }) && SmokeWaiting(ref until);) await Frames(1);
            Require(_worldMapData is { Data: not null }, $"the world-map data are read before the Map press: {_worldMapData?.Status.ToString() ?? "still loading"} {_worldMapData?.Detail}");
            await Click(AreaBarButton.Map);
            await Frames(1);
            Require(WorldMapOpen, $"Map opened the world map: {_gameBarNotice ?? _worldMapStatus}");
            Require(_gameBarPanel!.Visible, "the bars stayed up under the world map");
            CloseWorldMapByPlayer();
            await Frames(1);
            Require(!WorldMapOpen && _gameBarPanel!.Visible, "the bars are up after the map closed");
            await RunWorldMapPressSmokeAsync(Click, Frames);
            // ARC-UI-120: route a same-frame click through the GUI, then compare its rendered pixels to a held press.
            var combatControl = panel.GetNode<TextureRect>("BottomStrip/Combat");
            var combatRect = combatControl.GetGlobalRect();
            var combat = combatRect.GetCenter();
            byte[] ButtonPixels(Rect2 rect)
            {
                using var viewportImage = GetViewport().GetTexture().GetImage();
                using var crop = viewportImage.GetRegion(new Rect2I((Vector2I)rect.Position, (Vector2I)rect.Size));
                return crop.GetData();
            }
            Task WaitForDownFeedback() => HoldDownAsync(Frames);
            // ARC-DEV-1193: the panel keeps Down for DownMinimumMs counted from the first frame actually drawn, and the draw can come
            // late on a loaded machine, so a fixed wait after a quick click is not enough. Wait for the settled frame itself (frames
            // keep running); a Down that never ends, or a minimum stretched past the limit, still fails the check.
            async Task WaitForSettled(AreaBarButton button, int frame)
            {
                var started = Time.GetTicksMsec();
                while (panel.FrameForSelfTest(button) != frame && Time.GetTicksMsec() - started < 2000) await Frames(1);
                if (Time.GetTicksMsec() - started >= 200) GD.Print($"ARC-DEV-1193 bar smoke: {button} took {Time.GetTicksMsec() - started} ms to show frame {frame} (a slow draw, waited for)");
            }

            Require(InterfaceHd.Enabled == verifyHd, "the bar smoke is running in the requested interface mode");
            using (var pointer = new BarSmokePointer(this, panel, AreaBarButton.Combat))
            {
                await FreeVoicesAsync(16); // every press and release of this block
                pointer.Hover();
                await Frames(1);
                Require(panel.FrameForSelfTest(AreaBarButton.Combat) == 2, $"Combat starts at Hover: {pointer.State()}");
                Require((combatControl.Texture is HdInterfaceTexture { IsHd: true }) == verifyHd, $"Combat Hover uses the requested art: {pointer.State()}");
                var combatHoverPixels = ButtonPixels(combatRect);
                var releasesBeforeCombat = _gameBarSoundsForSelfTest.Count(sound => sound.Id == AreaGameBarLayout.ReleaseSound);
                SendButton(combat, true);
                Require(!HeroInCombatMode && _gameBar.Held == AreaBarButton.Combat, $"the quick press holds Combat without toggling it: {pointer.State()}");
                SendButton(combat, false);
                Require(HeroInCombatMode && _gameBar.Held is null, $"the quick release immediately entered combat and cleared the hold: {pointer.State()}");
                pointer.Hover();
                await Frames(1);
                Require(panel.FrameForSelfTest(AreaBarButton.Combat) == 1, $"the first draw after a quick click shows Down: {pointer.State()}");
                Require((combatControl.Texture is HdInterfaceTexture { IsHd: true }) == verifyHd, $"Combat Down uses the requested art: {pointer.State()}");
                var quickDownPixels = ButtonPixels(combatRect);
                Require(!quickDownPixels.AsSpan().SequenceEqual(combatHoverPixels), $"quick Down differs from Hover in the viewport: {pointer.State()}");
                await WaitForSettled(AreaBarButton.Combat, 2);
                Require(HeroInCombatMode && panel.FrameForSelfTest(AreaBarButton.Combat) == 2, $"feedback settles to Hover with combat still on: {pointer.State()}");

                // ARC-DEV-5446: a frame drawn between the click and the next process frame still shows the old face, so it must not start the minimum: with a slow frame
                // after it Down ended before it was ever on screen. The extra draw and the slow frame are made here, whatever the machine's speed.
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                SendButton(combat, true);
                SendButton(combat, false);
                pointer.Hover();
                RenderingServer.ForceDraw(false);
                OS.DelayMsec(120);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                Require(!HeroInCombatMode && panel.FrameForSelfTest(AreaBarButton.Combat) == 1, $"a draw before the click's own frame does not use up Down: {pointer.State()}");
                Require(ButtonPixels(combatRect).AsSpan().SequenceEqual(quickDownPixels), $"Down is on screen after that draw: {pointer.State()}");
                await WaitForSettled(AreaBarButton.Combat, 2);
                Require(panel.FrameForSelfTest(AreaBarButton.Combat) == 2, $"Down settles to Hover after that draw: {pointer.State()}");
                ToggleCombatMode();
                Require(HeroInCombatMode, $"combat is on again for the held press: {_combatModeNotice}");

                pointer.Press();
                pointer.ProbeOutsideEvents();
                await WaitForDownFeedback();
                Require(HeroInCombatMode, $"holding does not toggle combat: {pointer.State()}");
                Require(panel.FrameForSelfTest(AreaBarButton.Combat) == 1, $"holding stays Down: {pointer.State()}");
                Require(ButtonPixels(combatRect).AsSpan().SequenceEqual(quickDownPixels), $"the quick click drew the same pixels as held Down: {pointer.State()}");
                pointer.ReleaseInside();
                await Frames(1);
                Require(!HeroInCombatMode && panel.FrameForSelfTest(AreaBarButton.Combat) == 2, $"releasing a held press inside left combat and showed Hover: {pointer.State()}");

                pointer.Press();
                await Frames(1);
                pointer.Leave();
                await Frames(1);
                Require(panel.FrameForSelfTest(AreaBarButton.Combat) == 0, $"dragging away while held shows Idle: {pointer.State()}");
                pointer.ReleaseOutside();
                await Frames(1);
                Require(!HeroInCombatMode && _gameBar.Held is null && panel.FrameForSelfTest(AreaBarButton.Combat) == 0,
                    $"releasing outside clears the hold and leaves combat off: {pointer.State()}");
                GuiDragOut(pointer, AreaBarButton.Combat, combat);
                Require(!HeroInCombatMode, $"a release outside through the GUI leaves combat off: {pointer.State()}");
                // ARC-UI-3690: a focus loss during a press through the GUI lets the button go without acting, and hover works again.
                var soundsBeforeFocus = _gameBarSoundsForSelfTest.Count;
                pointer.Park();
                Move(combat);
                SendButton(combat, true);
                Require(_gameBar.Held == AreaBarButton.Combat, $"the press holds Combat before the focus loss: {pointer.State()}");
                GetWindow().PropagateNotification((int)NotificationWMWindowFocusOut);
                Require(_gameBar.Held is null && !HeroInCombatMode && panel.FrameForSelfTest(AreaBarButton.Combat) != 1, $"the focus loss lets Combat go without acting: {pointer.State()}");
                SendButton(combat, false);
                Require(_gameBar.Held is null && !HeroInCombatMode, $"the release after the focus loss acts on nothing: {pointer.State()}");
                Move(panel.ButtonCentreForSelfTest(AreaBarButton.Character));
                Require(_gameBar.Hovered == AreaBarButton.Character && panel.FrameForSelfTest(AreaBarButton.Character) == 2, $"another button takes the pointer after the focus loss: {pointer.State()}");
                Require(_gameBarSoundsForSelfTest.Skip(soundsBeforeFocus).All(sound => sound.Id != AreaGameBarLayout.ReleaseSound), $"the focus loss played no release: {Sounds()} {pointer.State()}");
                // A held control that is hidden with its bar (F10) is let go too.
                pointer.Park();
                Move(combat);
                SendButton(combat, true);
                Require(_gameBar.Held == AreaBarButton.Combat, $"the press holds Combat before the bar hides: {pointer.State()}");
                Key(Godot.Key.F10);
                await Frames(2);
                Require(!panel.Visible && _gameBar.Held is null && _gameBar.Hovered is null && !HeroInCombatMode, $"the hidden bar holds nothing: {pointer.State()}");
                SendButton(combat, false);
                Key(Godot.Key.F10);
                await Frames(2);
                Require(panel.Visible && _gameBar.Held is null && !HeroInCombatMode, $"the bar comes back holding nothing: {pointer.State()}");
                Require(_gameBarSoundsForSelfTest.Count(sound => sound.Id == AreaGameBarLayout.ReleaseSound) == releasesBeforeCombat + 3,
                    $"only the three inside releases activated Combat, once each: {pointer.State()}");
            }
            GD.Print($"ARC-UI-120 native Combat feedback PASS art={(verifyHd ? "HD" : "Legacy")} first-draw=Down held=Down settled=Hover canceled=Idle");
            await Click(AreaBarButton.Spells);
            if (SpellMapActive)
            {
                Require(_spellPane?.Shown == true && _gameBar.IsOn(AreaBarButton.Spells) && panel.FrameForSelfTest(AreaBarButton.Spells) == 1, "Spells showed the pane and stays down: " + _gameBarNotice);
                await Click(AreaBarButton.Spells);
                Require(_spellPane?.Shown != true && !_gameBar.IsOn(AreaBarButton.Spells), "a second press hid it");
            }
            else Require(!_gameBar.IsOn(AreaBarButton.Spells) && _gameBarNotice is not null, "Spells refused off a cast map: " + _gameBarNotice);
            // ARC-UI-1112: the Fate Point window opens in no other interface window (the inventory of the steps above is still open).
            if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await Frames(2); }
            for (long until = 0; !FateArtReadyForSelfTest && SmokeWaiting(ref until);) await Frames(1);
            Require(FateArtReadyForSelfTest, "the Fate Point window's art read: " + _fateContent?.Detail);
            // ARC-UI-4193: the top bar's fate point counter is drawn at zero fate points as "00" (slot 2 of 0x5C63F8), not left empty.
            var heroFateState = _areaSession?.QueryHeroFate();
            Require(heroFateState is not null, "the fate counter step has a hero with fate state");
            // At zero points the capture is the graphics report's before/after; at any other count the text still follows the rule.
            var heroFate = heroFateState!.Value;
            if (heroFate.Points == 0) await CaptureFateCounterAsync(panel, Frames);
            GD.Print("ARC-UI-4193 fate counter at " + heroFate.Points + ": '" + _fateCounterView?.TextForSelfTest() + "'");
            Require(_fateCounterView is { Visible: true } counter && counter.TextForSelfTest() == Arcanum.Presentation.Hud.BarCounterRules.FateCounterText(heroFate.Points)
                && counter.RectForSelfTest() == new Rect2(190, 17, 24, 12), "the fate counter draws " + Arcanum.Presentation.Hud.BarCounterRules.FateCounterText(heroFate.Points) + " (00 at zero): '" + _fateCounterView?.TextForSelfTest() + "'");
            var topStrip = panel.StripRectForSelfTest(AreaBarStrip.Top);
            var topStripClock = topStrip.Position + new Vector2(720, 20) * panel.Factor;
            foreach (var (button, notice) in new (AreaBarButton, string?)[]
            {
                (AreaBarButton.FatePoints, null), // ARC-UI-1112: the button toggles the Fate Point window (a notice only without a living hero)
                (AreaBarButton.Sleep, null), // ARC-WORLD-1160: the button toggles the sleep window (a notice only without a session hero)
            })
            {
                var spec = AreaGameBarLayout.Spec(button);
                var artFrames = panel.ArtFrames(spec.Art);
                Require(artFrames is { Length: >= 2 }, $"{button} has a Down frame");
                var hoverFrame = AreaGameBarLayout.Frame(AreaBarButtonLook.Hovered, artFrames!.Length);
                using var pointer = new BarSmokePointer(this, panel, button);
                var control = pointer.Control;
                var rect = control.GetGlobalRect();
                var at = rect.GetCenter();
                string TextureSource()
                {
                    Require(control.Texture is not null, $"{button} has a button texture: {pointer.State()}");
                    if (control.Texture is HdInterfaceTexture { IsHd: true }) return "HD";
                    return verifyHd ? "Legacy fallback" : "Legacy";
                }

                await FreeVoicesAsync(12);
                pointer.Hover();
                await Frames(1);
                Require(panel.FrameForSelfTest(button) == hoverFrame, $"{button} starts at Hover: {pointer.State()}");
                var hoverSource = TextureSource();
                var hoverPixels = ButtonPixels(rect);
                var soundsBefore = _gameBarSoundsForSelfTest.Count;
                var previousNotice = _gameBarNotice;
                var sleepWas = SleepOpen;
                var fateWas = FateOpen;
                bool Acted(bool opened) => notice is not null ? _gameBarNotice == notice
                    : button == AreaBarButton.FatePoints ? FateOpen == (opened ? !fateWas : fateWas) : SleepOpen == (opened ? !sleepWas : sleepWas);
                SendButton(at, true);
                Require(_gameBar.Held == button && _gameBarNotice == previousNotice, $"{button} press only holds the button: {pointer.State()}");
                SendButton(at, false);
                Require(_gameBar.Held is null && Acted(true), $"{button} release acts immediately: {pointer.State()}");
                pointer.Hover();
                await Frames(1);
                var firstFrame = panel.FrameForSelfTest(button);
                Require(firstFrame == 1, $"{button} first draw after quick click is Down, got {firstFrame}: {pointer.State()}");
                var downSource = TextureSource();
                var downPixels = ButtonPixels(rect);
                Require(!downPixels.AsSpan().SequenceEqual(hoverPixels), $"{button} Down differs from Hover in the viewport: {pointer.State()}");
                await WaitForSettled(button, hoverFrame);
                Require(panel.FrameForSelfTest(button) == hoverFrame, $"{button} settles to Hover: {pointer.State()}");

                pointer.Press();
                pointer.ProbeOutsideEvents();
                await WaitForDownFeedback();
                Require(_gameBar.Held == button && panel.FrameForSelfTest(button) == 1, $"{button} stays Down while held: {pointer.State()}");
                Require(TextureSource() == downSource && ButtonPixels(rect).AsSpan().SequenceEqual(downPixels),
                    $"{button} quick Down matches held Down in the viewport: {pointer.State()}");
                pointer.ReleaseInside();
                await Frames(1);
                Require(_gameBar.Held is null && Acted(notice is not null) && panel.FrameForSelfTest(button) == hoverFrame,
                    $"{button} held release acts and shows Hover: {pointer.State()}");

                pointer.Press();
                await Frames(1);
                pointer.Leave();
                await Frames(1);
                Require(panel.FrameForSelfTest(button) == 0, $"{button} goes Idle when dragged outside: {pointer.State()}");
                var idleSource = TextureSource();
                pointer.ReleaseOutside();
                await Frames(1);
                Require(_gameBar.Held is null && panel.FrameForSelfTest(button) == 0, $"{button} outside release stays Idle and clears the hold: {pointer.State()}");
                GuiDragOut(pointer, button, at);
                Require(Acted(notice is not null), $"{button} release outside through the GUI acts on nothing: {pointer.State()}");
                Require(_gameBarSoundsForSelfTest.Skip(soundsBefore).Select(sound => sound.Id).SequenceEqual(new[]
                {
                    AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound,
                    AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound,
                    AreaGameBarLayout.PressSound, AreaGameBarLayout.PressSound,
                }), $"{button} plays one press sound per press and one release sound per inside release: {Sounds()} {pointer.State()}");
                GD.Print($"ARC-UI-121 native {button} PASS first-draw=Down ({downSource}) held=Down settled=Hover frame={hoverFrame} ({hoverSource}) canceled=Idle ({idleSource})");
            }

            await RunAreaFateSmokeAsync(panel, Frames, Move, Tap, pressed => Key(pressed), Click);

            await RunAreaMessageLogSmokeAsync(panel);

            // A press on the top strip right of every button (its clock) is the bar's, not the world's.
            var clock = topStripClock;
            var before = _worldRouteClick;
            Move(new Vector2(clock.X, panel.StripRectForSelfTest(AreaBarStrip.Top).End.Y + 40));
            Require(panel.HoverTextForSelfTest() == "", "leaving the buttons cleared the hover name");
            Move(clock);
            await Tap(clock);
            Require(ReferenceEquals(before, _worldRouteClick), "the world took no press from the strip: " + _worldRouteClick);
            Require(_gameBarSoundsForSelfTest.All(sound => sound.Started), "every bar sound started: " + Sounds());
            await RunAreaBarToggleSmokeAsync(Frames, verifySteamwoven);
            // ARC-UI-1364: last, as its level-up and quest writes change the hero and the message window.
            await RunAreaBarLightsSmokeAsync(panel, Frames, Click);
            GD.Print($"ARC-UI-018 native-smoke bar PASS sounds={Sounds()}");
        }
        finally
        {
            if (verifyHd) { _gameSettings = _gameSettings with { HdInterface = savedInterfaceHd }; SyncInterfaceHd(); SteamwovenHud.Suspended = false; _gameBarPanel?.Relayout(); }
            if (verifySteamwoven && InventoryOpen) EndInventory(); // a failed steamwoven check leaves no menu open
            _gameBarForSelfTest = false; _messageClockShiftForSelfTest = 0;
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }
}
