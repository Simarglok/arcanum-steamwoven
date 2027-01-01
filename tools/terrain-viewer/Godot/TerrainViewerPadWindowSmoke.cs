using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Session.Settings;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>What the stage "pad" gives the checks of its window: the two devices, and time without an event.</summary>
    private sealed record PadHands(Action<bool, string> Require, Func<int, Task> Frames, Func<JoyButton, Task> Press, Func<Task> Key, Func<double, Task> Wait)
    {
        public async Task Pad() { await Press(JoyButton.LeftStick); await Wait(PadWindow.Settles + .1); }
        public async Task Keyboard() { await Key(); await Wait(PadWindow.Settles + .1); }
    }

    /// <summary>
    /// No 4:3 picture with the pad in hand, at the two sizes of the handhelds, HD off and on: the picture is the window's, the smallest text keeps its height, the hero stays in the middle of the view, an open window lies whole in the
    /// middle, and an item in the hand, the pointer and the settings are kept. With a key in hand the 4:3 picture is back as it was. Two devices touched in turn change nothing.
    /// </summary>
    private async Task PadWholeWindowAsync(PadHands hands)
    {
        var (panel, settings, suspended, window) = (_gameBarPanel!, _gameSettings, SteamwovenHud.Suspended, GetWindow());
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        try
        {
            // At the third size a wide view of the Original look may not be zoomed out as far as the 4:3 one.
            foreach (var (size, looks) in new[] { (new Vector2I(1920, 1080), new[] { false, true }), (new Vector2I(1280, 800), [false, true]), (new Vector2I(2560, 1440), [false]) })
                foreach (var hd in looks)
                {
                    var tag = $"[{size.X}x{size.Y} HD {(hd ? "on" : "off")}]";
                    void Require(bool value, string why) => hands.Require(value, tag + " " + why);
                    await hands.Keyboard();
                    await HdScreenAsync(panel, hands.Frames, Require, size, HdScreen.Original, hd);
                    var chosen = _gameSettings;
                    if (_areaSession!.QueryGold() < 1) _areaSession.GiveGoldToHero(_areaSession.Version, 5);
                    _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
                    await hands.Frames(2);
                    var before = Now();
                    Require(_composition.PlayViewCentred && !_composition.Wide && before.View.X * size.Y < before.View.Y * size.X, $"the mouse and the keyboard have the 4:3 picture: {before}");
                    Require(before.Hero.DistanceTo(PlayMiddle()) < 2, $"the hero stands in its play view's middle: {before}");

                    for (var turn = 0; turn < 4; turn++)
                    {
                        await hands.Press(JoyButton.LeftStick);
                        Require(_pad.Plays, "the pad is in hand");
                        await hands.Key();
                        Require(!_pad.Plays && Now() == before, $"two devices touched in turn change nothing: {Now()}");
                    }

                    Require(HoldItemOnGameCursor(SessionHeroGrid.GoldEntity, "pad smoke") is null, "coins are on the cursor: " + _heldThrowNotice);
                    WorldPointerForSelfTest(new(30, 200));
                    await ToPad();
                    var wide = Now();
                    Require(wide.Hero.DistanceTo(PlayMiddle()) < 2, $"the hero stays in the middle of the view: {wide}");
                    var border = (wide.View - before.View) / 2;
                    Require(_worldPointer is { } at && at.DistanceTo(new Vector2(30, 200) + border) < .01f, $"the pointer keeps its place on the screen: {_worldPointer}, {border}");
                    Require(_gameCursorItem?.Item == SessionHeroGrid.GoldEntity, "the coins stay on the cursor");
                    if (hd) Require(_camera.ZoomScale == 1 && _camera.ViewShift == 0, "HD stands as at full width");
                    else Require(wide.Zoom == before.Zoom && wide.Hero.DistanceTo(before.Hero + border) < .01f && FixedSightStands(false), $"nothing but the border is new: {before} -> {wide}");
                    Require(_gameSettings == chosen, "no setting is written");
                    await PadTextAsync(hands, size, Require);

                    await hands.Keyboard(); await Laid(before.View);
                    Require(Now() == before && _worldPointer is { } back && back.DistanceTo(new(30, 200)) < .01f, $"the picture and the pointer are back: {before} -> {Now()}, {_worldPointer}");
                    Require(FixedSightStands(!hd), "and the original's fixed view with it");
                    Require(_gameCursorItem?.Item == SessionHeroGrid.GoldEntity, "the coins are still on the cursor");
                    PutBackGameCursorItem("pad smoke");
                    WorldPointerForSelfTest(null);
                    if (size.X == 2560)
                    {
                        var zoom = _camera.State.Zoom;
                        _camera.SetWorldZoom(CameraPolicy.MinimumZoom, WorldAnchor, WorldViewport);
                        var far = _camera.State.Zoom;
                        await ToPad();
                        Require(_camera.State.Zoom > far, $"the wide view is limited: {far} -> {_camera.State.Zoom}");
                        await hands.Keyboard(); await Laid(before.View);
                        Require(_camera.State.Zoom == far, $"the zoom is back: {far} -> {_camera.State.Zoom}");
                        _camera.SetWorldZoom(zoom, WorldAnchor, WorldViewport);
                    }

                    OpenInventory(); await hands.Frames(2);
                    var held = new AreaInventoryHeld(_inventoryPanel!._area._view!.Grid[0].Entity, null, 0);
                    _inventoryPanel._area.Hold(held);
                    var own = _inventoryPanel._area.GetGlobalRect();
                    await ToPad();
                    var place = _inventoryPanel._area.GetGlobalRect();
                    Require(InventoryOpen && _inventoryPanel.Visible && _inventoryPanel._area.Held == held, "the open window and the item in it stay");
                    Require(new Rect2(Vector2.Zero, wide.View).Encloses(place) && Math.Abs(place.GetCenter().X - wide.View.X / 2) < 2, $"the window lies whole in the middle: {place}");
                    await hands.Keyboard(); await Laid(before.View);
                    Require(_inventoryPanel._area.GetGlobalRect() == own && _inventoryPanel._area.Held == held, $"the window is back at its place: {own} -> {_inventoryPanel._area.GetGlobalRect()}");
                    _inventoryPanel._area.Hold(null);
                    await ToPad();
                    await hands.Press(JoyButton.B);
                    Require(!InventoryOpen, "B leads back from it");
                    GD.Print($"ARC-GPAD-6646 pad window {tag} 4:3 {before.View} -> {wide.View}, hero {before.Hero} -> {wide.Hero}");

                    async Task ToPad()
                    {
                        await hands.Pad();
                        Require(!_composition.FixedSight && _composition.Hd is null && _composition.Factor > 0 == !hd, "with the pad there is no 4:3");
                        if (hd)
                        {
                            Require(window.ContentScaleMode == Window.ContentScaleModeEnum.Disabled, "HD takes the window's own pixels");
                            // The size the window cannot have, as HdScreenAsync has it.
                            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = (Window.ContentScaleModeEnum.Viewport, Window.ContentScaleAspectEnum.Ignore, size);
                        }
                        else Require(window.ContentScaleAspect == Window.ContentScaleAspectEnum.Ignore, "the picture lies over the whole window");
                        var (width, height) = hd ? (size.X, size.Y) : OriginalComposition.WholeWindow(size.X, size.Y);
                        await Laid(new(width, height));
                        Require(Math.Abs((double)width / height - (double)size.X / size.Y) < .002, $"the picture has the window's shape: {width}x{height}");
                    }
                    async Task Laid(Vector2 view)
                    {
                        for (long until = 0; WorldViewport != view && SmokeWaiting(ref until);) await hands.Frames(1);
                        Require(WorldViewport == view, $"the game is laid out for {view}: {WorldViewport}");
                        await hands.Frames(4);
                    }
                    bool FixedSightStands(bool wanted) => AreaGameWindow() is { } sight && (sight.Width == OriginalComposition.ViewWidth && sight.Height == OriginalComposition.ViewHeight) == wanted;
                    (Vector2 View, Vector2 Hero, float Zoom) Now() =>
                        (WorldViewport, _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)WorldAnchor.X, (float)WorldAnchor.Y), _camera!.Camera.Zoom.X);
                    Vector2 PlayMiddle() => WorldViewport / 2 - new Vector2(0, (float)_composition.ViewShift);
                }
        }
        finally
        {
            PutBackGameCursorItem("pad smoke"); WorldPointerForSelfTest(null);
            if (InventoryOpen) EndInventory();
            await hands.Keyboard();
            await RestoreHdScreenAsync(panel, hands.Frames, settings, suspended, mode, aspect, content, factor);
        }
    }

    // The smallest text of the pad's interface in pixels of the window, not of the picture that is laid over it.
    private async Task PadTextAsync(PadHands hands, Vector2I size, Action<bool, string> require)
    {
        var page = PadSamplePage.List();
        _pad.Layers.Open(page); await hands.Press(JoyButton.LeftStick);
        var canvas = _pad.Canvas!;
        var pixels = canvas.Pixels(18) * size.X / WorldViewport.X;
        var least = size.X >= 1920 ? 18 : 12;
        require(canvas.Visible && pixels >= least, $"a text of 18 units is {pixels:0.0} pixels high, {least} are asked");
        GD.Print($"ARC-GPAD-6646 {size.X}x{size.Y} view {WorldViewport} text 18={pixels:0.0}px");
        _pad.Layers.Close(page.Layer.Id);
        await hands.Frames(1);
    }

    /// <summary>ARC_PAD_WINDOW_CAPTURE=PREFIX: the world, a window, the menu, a talk, the loading picture and a movie with the mouse and with the pad, HD off and HD "Original 4:3", each as the whole window shows it.</summary>
    private async Task PadWindowCapturesAsync(string prefix, PadHands hands)
    {
        var (panel, settings, suspended, window, hud) = (_gameBarPanel!, _gameSettings, SteamwovenHud.Suspended, GetWindow(), _hud?.Visible ?? false);
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        if (System.Environment.GetEnvironmentVariable("ARC_PAD_WINDOW_RULES") is { Length: > 0 } rules) hands.Require(_areaSession!.SelectRules(Enum.Parse<RuleMode>(rules, true)) != GameSessionDisposition.Rejected, "the rules " + rules);
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var size in new[] { new Vector2I(1920, 1080), new Vector2I(1280, 800) })
                foreach (var hd in new[] { false, true })
                    foreach (var pad in new[] { false, true })
                    {
                        await hands.Keyboard();
                        await HdScreenAsync(panel, hands.Frames, hands.Require, size, HdScreen.Original, hd);
                        async Task Hand()
                        {
                            if (!pad) return;
                            await hands.Pad();
                            if (hd) (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize) = (Window.ContentScaleModeEnum.Viewport, Window.ContentScaleAspectEnum.Ignore, size);
                            await hands.Frames(6); await WaitFramesResampledAsync(hands.Frames);
                        }
                        async Task Shot(string place)
                        {
                            await hands.Frames(4); await WaitFramesResampledAsync(hands.Frames);
                            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                            using var image = GetViewport().GetTexture().GetImage();
                            using var shown = _composition.FixedSight ? ComposeOriginalCapture(image, size) : _composition.Hd is not null ? OnBlack(image, size) : (Image)image.Duplicate();
                            if (shown.GetSize() != size) shown.Resize(size.X, size.Y, Image.Interpolation.Bilinear);
                            var path = System.IO.Path.GetFullPath($"{prefix}-{size.X}x{size.Y}-{(hd ? "hd" : "original")}-{(pad ? "pad" : "mouse")}-{place}.png");
                            hands.Require(shown.SavePng(path) == Error.Ok, "saved " + path);
                        }
                        // The question of a closed window, over what is open.
                        async Task Question(string over)
                        {
                            HandleCloseRequest();
                            hands.Require(QuitAsking, "the game asks before it ends");
                            await Shot(over + "-question");
                            _quitPanel!.Answer(false);
                        }
                        await Hand();
                        await Shot("world");
                        OpenInventory(); await Shot("inventory"); EndInventory();
                        OpenWorldMap(); await Shot("map"); CloseWorldMapByPlayer();
                        OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!)); await Shot("menu"); await Question("menu"); EndMainMenu("pad pictures");
                        if (_companionTemplates.FirstOrDefault(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker)) is { } talker)
                        {
                            _smokeTakesScriptedConversations = true;
                            AreaSmokePlace(_mapTransfers!.Map, AreaSmokeStandable(_mapTransfers.Map, talker.HomeOrigin, 2));
                            await hands.Frames(4);
                            BeginConversation(talker.Speaker); AreaSmokeFramesUntilConversation();
                            await Shot("talk"); await Question("talk");
                            if (ConversationOpen) EndConversation();
                            _floaters?.Bubbles.Remove(AreaConversationState.EntityId(talker.Speaker.Row)); _floaters?.Redraw();
                        }
                        if (_soundContent?.Stack is { } stack)
                        {
                            _moviesForSelfTest = true;
                            _startupPictureForSelfTest = new StartupPictureCheck(AreaStartupPicture.Paths(stack), path => AreaStartupPicture.Read(stack, path), 0);
                            if (PlayMovieItems([new MovieItem(0, null, Picture: true)], 0, null, "capture"))
                            {
                                _startup.LoadTask = new TaskCompletionSource().Task; // the picture stays while something loads
                                await Shot("loading");
                                _startup.LoadTask = null; AbortMovies();
                            }
                            if (PlayMovies([8], 0, null, "capture")) { await hands.Frames(40); await Shot("movie"); AbortMovies(); }
                            (_startupPictureForSelfTest, _moviesForSelfTest) = (null, false);
                        }
                    }
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hud;
            await hands.Keyboard();
            await RestoreHdScreenAsync(panel, hands.Frames, settings, suspended, mode, aspect, content, factor);
        }
    }
}
