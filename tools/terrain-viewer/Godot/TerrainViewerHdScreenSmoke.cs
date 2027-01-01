using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Session.Settings;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;
using GamepadLab.Core;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private async Task HdScreenAsync(AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require, Vector2I? size, HdScreen screen, bool hd = true)
    {
        _gameSettings = _gameSettings with { HdInterface = hd, HdScreen = screen, WorldZoomStep = SteamwovenWorldZoom.Automatic };
        (_composition._forced, _composition._hdForced, _composition._target) = (hd ? null : size is not null, hd && screen == HdScreen.Original, size);
        SyncInterfaceHd();
        var window = GetWindow();
        var wanted = size is not { } s ? window.Size : !hd ? Of(OriginalComposition.VirtualSize(s.X, s.Y)) : screen == HdScreen.Original && HdScreenComposition.Of(s.X, s.Y) is { } plan ? new(plan.Width, plan.Height) : s;
        if (size is not null && _composition is { Hd: null, Factor: 0 })
        {
            // Full width at a size the window cannot have: the target is the render size, without a composition.
            window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport; window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore; window.ContentScaleSize = wanted;
        }
        for (long until = 0; (Vector2I)window.GetVisibleRect().Size != wanted && SmokeWaiting(ref until);) await frames(1);
        require((Vector2I)window.GetVisibleRect().Size == wanted, $"the game is laid out for {wanted}, got {window.GetVisibleRect().Size}");
        panel.Relayout();
        await frames(4);
        await WaitFramesResampledAsync(frames);

        static Vector2I Of((int Width, int Height) pair) => new(pair.Width, pair.Height);
    }

    /// <summary>
    /// HD with the screen "Original 4:3" at two window sizes, without a kit or a pack: the game is laid out for the composition's own pixels with nothing scaled after it, the strips take its whole width, the play view shows
    /// the original's 800 × 400 with the hero in its middle, a press on the black and a pointer over it do nothing in the world and the pointer there scrolls like the original's at the border; a chosen zoom step stays a whole
    /// one; a 4:3 window has no composition, and Full width neither. (ARC-UI-6535)
    /// </summary>
    private async Task CheckHdScreenAsync(AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        var (settings, suspended, window) = (_gameSettings, SteamwovenHud.Suspended, GetWindow());
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var focused = _worldFocused;
        try
        {
            SteamwovenHud.Suspended = false;
            _worldFocused = true;
            foreach (var size in new[] { new Vector2I(2560, 1440), new Vector2I(1280, 800) })
            {
                var tag = $"[hd 4:3 {size.X}x{size.Y}]";
                await HdScreenAsync(panel, frames, (ok, why) => require(ok, tag + " " + why), size, HdScreen.Original);
                var plan = HdScreenComposition.Of(size.X, size.Y)!;
                require(_composition.Hd == plan && OriginalCompositionFactor == 0 && window.ContentScaleAspect == Window.ContentScaleAspectEnum.Keep, $"{tag} the composition of HD stands: {_composition.Hd}");
                require(panel._plan is { StripLeft: 0 } drawn && Math.Abs(drawn.StripScale - plan.Scale) < 1e-9, $"{tag} the strips take the composition's whole width at its scale {plan.Scale}: {panel._plan}");
                require(!AreaFollowerPortraitsOutside(), $"{tag} the follower group is inside");
                var zoom = _camera!.Camera.Zoom.X;
                require(Math.Abs(plan.Width / zoom - OriginalComposition.ViewWidth) < 1 && Math.Abs(_camera.PlayHeight / zoom - OriginalComposition.ViewHeight) < 1e-3, $"{tag} the play view shows 800 x 400 of the world: {plan.Width / zoom} x {_camera.PlayHeight / zoom}");
                var middle = _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)_camera.State.X, (float)_camera.State.Y);
                require(middle.DistanceTo(new((float)(plan.Width / 2.0), (float)(OriginalComposition.PlayViewCentreY * plan.Scale))) < 2, $"{tag} the camera looks at the play view's middle: {middle}");

                // The black: a place left of the picture, in the picture's own pixels as the window gives it.
                var black = new Vector2(-20, plan.Height / 2f);
                var before = _worldActor.Session!.State;
                var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = black, GlobalPosition = black, ButtonMask = MouseButtonMask.Left };
                var release = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = black, GlobalPosition = black };
                require(!_composition.OnBlack(release, GetViewport()), $"{tag} the release of a press inside the picture passes on the black");
                require(_composition.OnBlack(press, GetViewport()) && _composition.OnBlack(release, GetViewport()) && !_composition.OnBlack(release, GetViewport()), $"{tag} a click on the black belongs to nothing, its release once");
                // The right one too: its release alone would switch the fight off, turn the hero or put a held item back.
                ToggleCombatMode();
                await frames(2);
                var (combat, facing) = (HeroInCombatMode, _worldActor.State.Facing);
                require(combat, $"{tag} the hero is in combat mode");
                foreach (var button in new[] { MouseButton.Left, MouseButton.Right })
                    foreach (var pressed in new[] { true, false })
                        GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Position = black, GlobalPosition = black }, inLocalCoords: true);
                await frames(3);
                require(HeroInCombatMode == combat && _worldActor.State.Facing == facing, $"{tag} a right click on the black changes neither the fight nor the hero's facing");
                ToggleCombatMode();
                require(_worldActor.Session!.State.CommittedCell == before.CommittedCell && _worldActor.Session.State.Phase == before.Phase, $"{tag} the hero did not answer a press on the black: {before.Phase} -> {_worldActor.Session.State.Phase}");
                HoverAtForSelfTest(black);
                require(!_hoverOverWorld, $"{tag} nothing of the world is under a pointer on the black");
                HoverReleaseForSelfTest();
                WorldPointerForSelfTest(black);
                var left = WorldEdgeScrollDirection();
                WorldPointerForSelfTest(new Vector2(plan.Width / 2f, plan.Height / 2f));
                var inside = WorldEdgeScrollDirection();
                WorldPointerForSelfTest(null);
                require(left is { X: -1, Y: 0 } && inside is { X: 0, Y: 0 }, $"{tag} the pointer on the black scrolls to its side, one inside does not: {left}, {inside}");

                // What stands over the world is drawn at the composition's scale, with the bars and without them.
                var over = GetViewport().GetVisibleRect().Size;
                require(Math.Abs(AreaConversationPanel.BandTop(over) - (panel._plan!.BottomStripY - (DialogReplyBand.Height + DialogReplyBand.BarGap) * plan.Scale)) < 1.01, $"{tag} the replies end on the bottom strip: {AreaConversationPanel.BandTop(over)}");
                // The regions are counted from the screen's middle, as in the Original look; the place lies between the strips. (ARC-UI-6568)
                void SpaceStands(string when) => require(FloaterLayer().BubbleSpace!() == new AreaBubbleSpace(AreaGameBarPanel.FreeRect(over), over / 2, Rounded: true), $"{tag} a bubble's regions are counted from the screen's middle {when}: {FloaterLayer().BubbleSpace!()}");
                SpaceStands("with the bars");
                await HdScreenBarsAsync(frames);
                require(_interfaceWindows.Bar.Hidden && !panel.Visible, $"{tag} F10 hides the bars");
                SpaceStands("without the bars");
                var (origin, scale) = AreaOverWorldScreen.Frame(over);
                require(Math.Abs(scale - plan.Scale) < 1e-4 && Math.Abs(AreaGameBarPanel.ScreenScale(over) - plan.Scale) < 1e-4 && origin.Length() < 1.01, $"{tag} without the bars the original's screen is the composition: {origin} x{scale}");
                foreach (var part in new[] { (Node?)_hiddenHotkeys, _messagePopupView }.OfType<Node>())
                    require(part.GetChild<Control>(0) is { } root && Math.Abs(root.Scale.X - plan.Scale) < 1e-4 && root.Position == origin, $"{tag} {part.Name} stands at the composition's scale: {part.GetChild<Control>(0).Scale}");
                await HdScreenBarsAsync(frames);
                require(!_interfaceWindows.Bar.Hidden && panel.Visible, $"{tag} F10 shows the bars");

                _gameSettings = _gameSettings with { WorldZoomStep = 1 };
                await frames(3);
                require(Math.Abs(_camera.Camera.Zoom.X - 1) < 1e-4, $"{tag} a chosen step is a whole one: {_camera.Camera.Zoom.X}");
                await HdScreenAsync(panel, frames, (ok, why) => require(ok, tag + " full width: " + why), size, HdScreen.Full);
                require(_composition is { Hd: null, Factor: 0 } && _camera is { ZoomScale: 1, ViewShift: 0, PlayHeight: 0 } && panel._plan is { StripLeft: > 0 }, $"{tag} Full width has no composition");
                await CheckOverFullWidthAsync(tag + " full width:");
            }
            await HdScreenAsync(panel, frames, require, new Vector2I(1024, 768), HdScreen.Original);
            require(_composition is { Hd: null, Factor: 0 }, "in a 4:3 window both choices are the same");
            await CheckOverFullWidthAsync("[hd 1024x768]");
            foreach (var size in new[] { new Vector2I(2560, 1440), new Vector2I(1024, 1000) }) await CheckOriginalEdgeAsync(panel, frames, require, size);
            await CheckBlackAboveAndBelowAsync(panel, frames, require);
        }
        finally { await RestoreHdScreenAsync(panel, frames, settings, suspended, mode, aspect, content, factor); _worldFocused = focused; WorldPointerForSelfTest(null); HoverReleaseForSelfTest(); }
        GD.Print("ARC-UI-6535 native-smoke hd screen PASS sizes=2 original=2");

        // At full width too what stands over the world keeps the strips' place and scale when F10 hides them. (ARC-UI-6558)
        async Task CheckOverFullWidthAsync(string tag)
        {
            var strips = panel._plan!;
            var size = GetViewport().GetVisibleRect().Size;
            var lines = AreaGameBarPanel.ScreenScale(size);
            var middle = size / 2 + new Vector2(0, 59 * lines);
            // The camera looks at the window's middle, which is the point (400, 241) of the original's screen for a bubble. (ARC-UI-6562)
            void SpaceStands(string when) => require(FloaterLayer().BubbleSpace!() is { Middle: { } at } space && at.DistanceTo(middle) < .01f && space.View == AreaGameBarPanel.FreeRect(size), $"{tag} a bubble's regions are counted from {middle} {when}: {FloaterLayer().BubbleSpace!()}");
            SpaceStands("with the bars");
            require(Math.Abs(AreaConversationPanel.BandTop(size) - (strips.BottomStripY - (DialogReplyBand.Height + DialogReplyBand.BarGap) * strips.StripScale)) < 1.01, $"{tag} the replies end on the bottom strip: {AreaConversationPanel.BandTop(size)}");
            await HdScreenBarsAsync(frames);
            require(_interfaceWindows.Bar.Hidden && !panel.Visible, $"{tag} F10 hides the bars");
            SpaceStands("without the bars");
            var (origin, scale) = AreaOverWorldScreen.Frame(size);
            require(Math.Abs(scale - strips.StripScale) < 1e-4 && origin.DistanceTo(new(strips.StripLeft, strips.TopStripY)) < 1.01, $"{tag} the original's screen is the strips': {origin} x{scale}");
            // The popup is made with its first message; the self-test's stage OverWorldScale places it.
            require(_hiddenHotkeys is not null && _heroGauges is not null, $"{tag} the hidden bars' parts stand: hotkeys {_hiddenHotkeys is not null}, gauges {_heroGauges is not null}");
            foreach (var part in new[] { (Node?)_hiddenHotkeys, _messagePopupView, _heroGauges }.OfType<Node>())
                require(part.GetChild<Control>(0) is { } root && Math.Abs(root.Scale.X - scale) < 1e-4 && root.Position == origin, $"{tag} {part.Name} stands at the strips' scale: {part.GetChild<Control>(0).Position} x{part.GetChild<Control>(0).Scale}");
            require(_followerPortraits is not { } group || Math.Abs(group.ScaleForSelfTest() - scale) < 1e-4 && Math.Abs(group.OriginForSelfTest().X - origin.X) < 1e-3, $"{tag} the follower group keeps its place");
            require(Math.Abs(AreaGameBarPanel.ScreenScale(size) - lines) < 1e-4, $"{tag} the floating lines keep their size: {lines} -> {AreaGameBarPanel.ScreenScale(size)}");
            await HdScreenBarsAsync(frames);
            require(!_interfaceWindows.Bar.Hidden && panel.Visible, $"{tag} F10 shows the bars");
        }

        bool AreaFollowerPortraitsOutside() => _followerPortraits is { Visible: true } group && group.ChildList().OfType<Control>().Any(part => part.Visible && !GetViewport().GetVisibleRect().Grow(1).Encloses(part.GetGlobalRect()));
    }

    /// <summary>The Original look in a window that is not 4:3: a pointer on the black, at a side or a corner, scrolls as one on the nearest border pixel does; one inside, one that left the window and one of a window without
    /// focus do not, and a change of the look forgets the place noted in the old picture's pixels. (ARC-UI-6557)</summary>
    private async Task CheckOriginalEdgeAsync(AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require, Vector2I size)
    {
        var tag = $"[original {size.X}x{size.Y}]";
        await HdScreenAsync(panel, frames, (ok, why) => require(ok, tag + " " + why), size, HdScreen.Full, hd: false);
        var (width, height) = OriginalComposition.VirtualSize(size.X, size.Y);
        require(_composition is { Hd: null, Factor: > 0 }, $"{tag} the Original look's composition stands");
        foreach (var x in new[] { -1, 0, 1 })
            foreach (var y in new[] { -1, 0, 1 })
            {
                var border = Direction(new(x < 0 ? 0 : x > 0 ? width - 1 : width / 2, y < 0 ? 0 : y > 0 ? height - 1 : height / 2));
                var beside = Direction(new(x < 0 ? -40 : x > 0 ? width + 40 : width / 2, y < 0 ? -40 : y > 0 ? height + 40 : height / 2));
                require(border.X == x && border.Y == y && beside == border, $"{tag} the pointer on the black scrolls as on the nearest border pixel ({x}, {y}): {beside}, {border}");
            }
        foreach (var near in new[] { new Vector2(1, height / 2), new Vector2(width - 2, height / 2), new Vector2(width / 2, 1), new Vector2(width / 2, height - 2) })
            require(Direction(near) is { X: 0, Y: 0 }, $"{tag} one pixel inside the border does not scroll: {near}");

        WorldPointerForSelfTest(new Vector2(-40, height / 2));
        _pointerInWindow = false;
        var gone = WorldEdgeScrollDirection();
        (_pointerInWindow, _worldFocused) = (true, false);
        var unfocused = WorldEdgeScrollDirection();
        _worldFocused = true;
        require(gone is { X: 0, Y: 0 } && unfocused is { X: 0, Y: 0 }, $"{tag} a pointer outside the window or a window without focus does not scroll: {gone}, {unfocused}");
        await HdScreenAsync(panel, frames, (ok, why) => require(ok, tag + " HD again: " + why), size, HdScreen.Full);
        require(_worldPointer is null, $"{tag} a change of the look forgets the pointer's old place: {_worldPointer}");

        Vec2 Direction(Vector2 at)
        {
            WorldPointerForSelfTest(at);
            var direction = WorldEdgeScrollDirection();
            WorldPointerForSelfTest(null);
            return direction;
        }
    }

    private async Task HdScreenBarsAsync(Func<int, Task> frames)
    {
        foreach (var pressed in new[] { true, false }) GetViewport().PushInput(new InputEventKey { Keycode = Key.F10, PhysicalKeycode = Key.F10, Pressed = pressed });
        await frames(4);
    }

    private async Task RestoreHdScreenAsync(AreaGameBarPanel panel, Func<int, Task> frames, AreaGameSettings settings, bool suspended, Window.ContentScaleModeEnum mode, Window.ContentScaleAspectEnum aspect, Vector2I content, float factor)
    {
        var window = GetWindow();
        (_composition._forced, _composition._hdForced, _composition._target) = (null, null, null);
        _gameSettings = settings;
        SyncInterfaceHd();
        (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor) = (mode, aspect, content, factor);
        SteamwovenHud.Suspended = suspended;
        await frames(2);
        panel.Relayout();
        await frames(3);
        await WaitFramesResampledAsync(frames);
    }

    /// <summary>
    /// The variant "screen" of the Steamwoven bar smoke: pictures only. At each size of ARC_STEAMWOVEN_SIZES the world by day, the open inventory, the world map and a talk in the Original look, in HD at full width and in HD with the
    /// original's 4:3 (PREFIX-hud-screen-WxH-LOOK-PLACE.png), each as the whole window shows it. (ARC-UI-6535)
    /// </summary>
    private async Task CaptureHdScreensAsync(AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        var (settings, suspended, window) = (_gameSettings, SteamwovenHud.Suspended, GetWindow());
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var hudWasShown = _hud?.Visible ?? false;
        try
        {
            if (_hud is not null) _hud.Visible = false;
            if (System.Environment.GetEnvironmentVariable("ARC_HD_SCREEN_TIMES") == "1") { await MeasureHdScreensAsync(panel, frames, require); return; }
            if (System.Environment.GetEnvironmentVariable("ARC_HD_SCREEN_BUBBLES") == "1") { await CaptureBubbleSlotsAsync(panel, frames, require); return; }
            foreach (var size in SteamwovenSizes())
                foreach (var (look, screen, hd) in new[] { ("original", HdScreen.Full, false), ("full", HdScreen.Full, true), ("43", HdScreen.Original, true) })
                {
                    await HdScreenAsync(panel, frames, require, size, screen, hd);
                    await Shot("world");
                    await CaptureSteamwovenPartsAsync($"screen-{size.X}x{size.Y}-{look}", frames);
                    await HdScreenBarsAsync(frames);
                    if (LevelTexts(TimeSpan.FromSeconds(20)) is { } level) PostMessage(AreaLevelMessages.Encumbrance(2, level), "screens");
                    await CaptureSteamwovenPartsAsync($"screen-{size.X}x{size.Y}-{look}-hidden", frames);
                    await HdScreenBarsAsync(frames);
                    OpenInventory(); await Shot("inventory"); EndInventory();
                    OpenWorldMap(); await Shot("map"); CloseWorldMapByPlayer();
                    if (SteamwovenReading() is { } document) { OpenReading(document, "looks", replaceWindows: true); await Shot("reading"); CloseReadingByPlayer(); }
                    OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!)); await Shot("menu"); EndMainMenu("screens");
                    SteamwovenOpenMenuWindow(421, require); await Shot("newcharacter"); EndMainMenu("screens");
                    if (_soundContent?.Stack is { } stack)
                    {
                        _moviesForSelfTest = true;
                        _startupPictureForSelfTest = new StartupPictureCheck(AreaStartupPicture.Paths(stack), path => AreaStartupPicture.Read(stack, path), 0);
                        if (PlayMovieItems([new MovieItem(0, null, Picture: true)], 0, null, "capture"))
                        {
                            _startup.LoadTask = new TaskCompletionSource().Task; // the picture stays while something loads
                            await frames(6); await CaptureHudAsync($"screen-{size.X}x{size.Y}-{look}-loading", frames);
                            _startup.LoadTask = null; AbortMovies();
                        }
                        if (PlayMovies([8], 0, null, "capture")) { await frames(40); await CaptureHudAsync($"screen-{size.X}x{size.Y}-{look}-movie", frames); AbortMovies(); }
                        (_startupPictureForSelfTest, _moviesForSelfTest) = (null, false);
                    }
                    if (_companionTemplates.FirstOrDefault(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker)) is { } template)
                    {
                        var (focus, takes) = (_worldFocusSimulationForSelfTest, _smokeTakesScriptedConversations);
                        _worldFocusSimulationForSelfTest = _smokeTakesScriptedConversations = true; _worldFocused = true;
                        AreaSmokePlace(_mapTransfers!.Map, AreaSmokeStandable(_mapTransfers.Map, template.HomeOrigin, 2));
                        await frames(6);
                        BeginConversation(template.Speaker);
                        AreaSmokeFramesUntilConversation();
                        GD.Print($"ARC-UI-6535 talk open={ConversationOpen} {_conversationNotice}");
                        await Shot("talk");
                        // The replies by themselves: at full width the speaker's line lies over them. (#6562)
                        _floaters?.Bubbles.Remove(AreaConversationState.EntityId(template.Speaker.Row)); _floaters?.Redraw();
                        await Shot("replies");
                        await PressReplyRowAsync(look);
                        if (ConversationOpen) CloseWindowMode(InterfaceMode.Dialog);
                        _floaters?.Bubbles.Remove(AreaConversationState.EntityId(template.Speaker.Row)); _floaters?.Redraw();
                        (_worldFocusSimulationForSelfTest, _smokeTakesScriptedConversations) = (focus, takes);
                        await frames(3);
                        await PartyShotsAsync(template.Entity, template.HomeOrigin);
                    }
                    // A follower's portrait and the lines over the heads, with the bars and without them. (ARC-UI-6558)
                    async Task PartyShotsAsync(string follower, CellCoord home)
                    {
                        var session = _areaSession!;
                        if (session.ForceJoinParty(session.Version, follower).Disposition == GameSessionDisposition.Rejected) { GD.Print("ARC-UI-6558 party: the companion did not join"); return; }
                        var clock = _floaterClockForSelfTest;
                        try
                        {
                            AreaSmokePlace(_mapTransfers!.Map, AreaSmokeStandable(_mapTransfers.Map, home, 1));
                            for (var f = 0; f < 600 && _followerPortraits?.EntitiesForSelfTest.Contains(follower) != true; f++) AreaSmokeFrame();
                            _floaterClockForSelfTest = true;
                            Bubble(HeroFloater, "Shall we go on?", persistent: true);
                            _floaters!.Field.Add(follower, "Damage 7", FloaterColor.Red);
                            // The line rises to where it draws whole, and stays there: the clock stands.
                            for (var step = 1; _floaters.Field.Lines(follower) is [var line] && line.Offset > 2 * _floaters.LineHeight; step++) _floaters.Field.Advance(step * FloaterRules.StepMs, 2);
                            await Shot("party");
                            await HdScreenBarsAsync(frames);
                            await Shot("party-hidden");
                            await HdScreenBarsAsync(frames);
                        }
                        finally
                        {
                            _floaterClockForSelfTest = clock;
                            _floaters?.Bubbles.Remove(HeroFloater); _floaters?.Field.Clear(); _floaters?.Redraw();
                            session.LeaveParty(session.Version, follower, new PartyLeave(Force: true));
                            BindAreaCompanions();
                            PublishWorldSelection();
                        }
                    }
                    // The row is pressed where it is drawn; its place and size are told in the pixels of the strips' screen, to compare the looks.
                    async Task PressReplyRowAsync(string name)
                    {
                        if (_conversationPanel?.FindChild("Reply2", recursive: true, owned: false) is not Control { } row) { GD.Print($"ARC-UI-6535 talk row {name}: none"); return; }
                        var (rect, (origin, unit), line) = (row.GetGlobalRect(), AreaOverWorldScreen.Frame(GetViewport().GetVisibleRect().Size), row.GetInstanceId());
                        if (panel._plan is { } strips) (origin, unit) = (new(strips.StripLeft, strips.TopStripY), (float)strips.StripScale);
                        var at = rect.Position + new Vector2(rect.Size.X * .9f, rect.Size.Y / 2);
                        foreach (var pressed in new[] { true, false })
                        {
                            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
                            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 }, inLocalCoords: true);
                            await frames(2);
                        }
                        await frames(4);
                        var answered = !IsInstanceIdValid(line) || !ConversationOpen || !row.IsVisibleInTree();
                        GD.Print($"ARC-UI-6535 talk row {name}: at {(rect.Position - origin) / unit} size {rect.Size / unit} answered={answered}");
                    }
                    async Task Shot(string place)
                    {
                        await frames(8);
                        await WaitFramesResampledAsync(frames);
                        await frames(3);
                        await CaptureHudAsync($"screen-{size.X}x{size.Y}-{look}-{place}", frames);
                    }
                }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; await RestoreHdScreenAsync(panel, frames, settings, suspended, mode, aspect, content, factor); }
    }

    /// <summary>The render time of the standing world with both choices on the processor and the graphics chip, one after the other three times (ARC_HD_SCREEN_TIMES=1). (ARC-UI-6535)</summary>
    private async Task MeasureHdScreensAsync(AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        var screenOf = GetViewport().GetViewportRid();
        try
        {
            RenderingServer.ViewportSetMeasureRenderTime(screenOf, true);
            for (var round = 0; round < 3; round++)
                foreach (var screen in new[] { HdScreen.Full, HdScreen.Original })
                {
                    await HdScreenAsync(panel, frames, require, SteamwovenSizes()[0], screen);
                    await frames(120);
                    var (processor, graphics) = (new List<double>(), new List<double>());
                    for (var frame = 0; frame < 480; frame++)
                    {
                        await frames(1);
                        processor.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(screenOf)); graphics.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(screenOf));
                    }
                    processor.Sort(); graphics.Sort();
                    GD.Print(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ARC-UI-6535 render time screen={screen} cpu median={processor[240]:F3} p95={processor[456]:F3} gpu median={graphics[240]:F3} p95={graphics[456]:F3} ms"));
                }
        }
        finally { RenderingServer.ViewportSetMeasureRenderTime(screenOf, false); }
    }
}
