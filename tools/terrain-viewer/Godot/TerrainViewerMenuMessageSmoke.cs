using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const string MenuMessageCapture = "ARC_AREA_MENU_MESSAGE_CAPTURE";

    /// <summary>The bottom message window under the pre-made browser and the new-character screen, with the real pointer: the frame at rest, the hints of
    /// Accept and Back and their clearing, a silent arrow, the refusal of the default name, and no old text after going back and opening again. With
    /// ARC_AREA_MENU_MESSAGE_CAPTURE=PREFIX the same checks run at each of ARC_STEAMWOVEN_SIZES (default 1024x768,1920x1080,2560x1440) with the HD
    /// option off and on (ARC_HD_PACK needed) and PREFIX-SCREEN-hdoff|hdon-WxH-STATE.png is saved (local, never in git). (ARC-UI-6132)</summary>
    private async Task MenuMessagesForSmoke(Action<bool, string> require)
    {
        await MenuMessageStatesAsync("as shown", null, require);
        if (System.Environment.GetEnvironmentVariable(MenuMessageCapture) is { Length: > 0 } prefix) await MenuMessageLooksAsync(prefix, require);
        // Going back with a hint shown, and opening the screen again.
        var panel = _mainMenuPanel!;
        var log = panel.MessageLog;
        var message = _mainMenu!.Window == AreaMenuWindow.PickCharacter ? 420 : 421;
        MenuMessageMove(AreaPremadeBrowserArtLayout.BackHint);
        require(log.Shown is { Kind: AreaMessageKind.Hover }, "Back shows its hint before it is pressed");
        MenuMessageClick(AreaPremadeBrowserArtLayout.BackHint);
        require(_mainMenu!.Window == AreaMenuWindow.NewGame && !panel.MessageWindowShownForSelfTest, $"Back left the screen and the message window with it: {_mainMenu.Window}");
        var index = _mainMenu.Shown.ToList().FindIndex(shown => shown.Message == message);
        MainMenuCommand(() => _mainMenu!.Activate(index));
        require(panel.MessageWindowShownForSelfTest && log.Shown is null && panel._messageView.ShownTextForSelfTest().Length == 0, $"the screen opens again without the old hint: '{log.Shown?.Title}'");
        GD.Print($"ARC-UI-6132 native-smoke menu messages PASS window={_mainMenu.Window}");
    }

    private Vector2 MenuMessagePoint(double x, double y) =>
        _mainMenuPanel!._premadeArt.Visible ? _mainMenuPanel._premadeArt.ScreenPointForSelfTest(x, y) : _mainMenuPanel._newCharacterArt.ScreenPointForSelfTest(x, y);

    /// <summary>The middle of the button with this hint (Accept and Back stand at the same places on both screens); null: the portrait's right arrow, which has none; 0: the empty top strip.</summary>
    private Vector2 MenuMessageSpot(int? hint)
    {
        if (hint == 0) return MenuMessagePoint(400, 20);
        var (_, x, y) = AreaPremadeBrowserArtLayout.Button(hint switch
        {
            AreaPremadeBrowserArtLayout.StartHint => AreaPremadeBrowserButton.Start, AreaPremadeBrowserArtLayout.BackHint => AreaPremadeBrowserButton.Back, _ => AreaPremadeBrowserButton.Next,
        });
        return MenuMessagePoint(x + 15, y + 15);
    }

    private void MenuMessageMove(int? hint)
    {
        var at = MenuMessageSpot(hint);
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
    }

    private void MenuMessageClick(int? hint)
    {
        var at = MenuMessageSpot(hint);
        foreach (var pressed in new[] { true, false })
            GetViewport().PushInput(new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0,
            }, true);
    }

    /// <summary>The states of the window one after another; <paramref name="save"/> keeps a picture of each. As in the browser's part no frame runs between a motion and what it writes
    /// (a smoke window is a real one, and its engine can take a hover away at any frame), so a picture's own motion comes again right before its frame.</summary>
    private async Task MenuMessageStatesAsync(string tag, Func<string, Action, Task>? save, Action<bool, string> require)
    {
        const int accept = AreaPremadeBrowserArtLayout.StartHint, back = AreaPremadeBrowserArtLayout.BackHint, beside = 0;
        var panel = _mainMenuPanel!;
        var (log, view) = (panel.MessageLog, panel._messageView);
        string Hint(int number) => _mainMenu!.Texts.Original(AreaMainMenuTexts.ButtonHintTitle) + "\n" + _mainMenu.Texts.Original(number);
        void Shows(int number) => require(log.Shown is { Kind: AreaMessageKind.Hover } shown && shown.Title == Hint(number) && view.ShownTextForSelfTest() == Hint(number)
            && view.IconForSelfTest() == AreaMessageLayout.Icon(AreaMessageKind.Hover), $"[{tag}] the pointer on the button writes hint {number}: '{view.ShownTextForSelfTest()}' icon={view.IconForSelfTest()}");
        void Blank(string when) => require(panel.MessageWindowShownForSelfTest && log.Shown is null && view.ShownTextForSelfTest().Length == 0 && view.IconForSelfTest() is null && view.BackgroundShownForSelfTest(),
            $"[{tag}] {when}: the frame alone, got '{view.ShownTextForSelfTest()}' background={view.BackgroundShownForSelfTest()}");
        MenuMessageMove(beside);
        Blank("at rest");
        require(log.Count == 0, $"[{tag}] nothing of an earlier game is in the history: {log.Count}");
        var corner = MenuMessagePoint(AreaMessageLayout.Window.X, AreaMessageLayout.Window.Y);
        var end = MenuMessagePoint(AreaMessageLayout.Window.X + AreaMessageLayout.Window.Width, AreaMessageLayout.Window.Y + AreaMessageLayout.Window.Height);
        var area = view._clear.GetGlobalRect();
        require(area.Position.DistanceTo(corner) < .05f && area.End.DistanceTo(end) < .05f, $"[{tag}] the text area stands at the screen's (211, 503), 383 x 82: {area} for {corner}, {end}");
        if (save is not null) await save("rest", () => MenuMessageMove(beside));
        foreach (var number in new[] { accept, back })
        {
            MenuMessageMove(number);
            Shows(number);
            if (save is not null) await save(number == accept ? "accept" : "back", () => { MenuMessageMove(beside); MenuMessageMove(number); });
            MenuMessageMove(null);
            Blank("on an arrow");
        }
        if (_mainMenu!.Window != AreaMenuWindow.NewCharacter) return;
        var refusal = _mainMenu.Texts.Text(CharacterNameRules.RefusalMessage);
        void Refuse()
        {
            MenuMessageMove(accept);
            var sounds = _interfaceSoundsPlayed;
            MenuMessageClick(accept);
            require(_mainMenu!.Window == AreaMenuWindow.NewCharacter && log.Shown is { Kind: AreaMessageKind.Name } shown && shown.Title == refusal && view.ShownTextForSelfTest().Length > 0
                && view.IconForSelfTest() is null && log.Count == 0 && panel.ArtNoteForSelfTest().Length == 0,
                $"[{tag}] Accept writes the refusal of the default name into the window: '{view.ShownTextForSelfTest()}' kind={log.Shown?.Kind} icon={view.IconForSelfTest()} note='{panel.ArtNoteForSelfTest()}'");
            require(_audio is null || _interfaceSoundsPlayed == sounds + 2, $"[{tag}] the refusal has no sound beside the button's press and release: {_interfaceSoundsPlayed - sounds}; {_cueNotice}{BusyVoices()}");
        }
        // Each refusal plays the button's press and release: two voices, free before the motion, as no frame may run after it.
        await FreeVoicesAsync(2);
        Refuse();
        if (save is not null) { await FreeVoicesAsync(2); await save("refusal", Refuse); }
        await FreeVoicesAsync(2);
        MenuMessageMove(back);
        Shows(back);
        Refuse();
        MenuMessageMove(beside);
        Blank("after leaving Accept");
    }

    /// <summary>The states at each size with the HD option off and on; a picture of a text differs from the one at rest only in the text area and on the strip's two buttons.</summary>
    private async Task MenuMessageLooksAsync(string prefix, Action<bool, string> require)
    {
        var window = GetWindow();
        var pack = _canvas?.HdSource?.Pack;
        require(pack is not null, "the captures with HD on need ARC_HD_PACK");
        var (mode, aspect, scaled, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var (settings, suspended, options, savedPack, savedOn) = (_gameSettings, SteamwovenHud.Suspended, SteamwovenHud.Options, InterfaceHd.Pack, InterfaceHd.Enabled);
        var sizes = System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_SIZES") is { Length: > 0 } ? ColumnMenuSizes() : [new(1024, 768), new(1920, 1080), new(2560, 1440)];
        try
        {
            window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
            window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore;
            window.ContentScaleFactor = 1;
            SteamwovenHud.Options = SteamwovenLayoutOptions.ColumnOriginal;
            foreach (var on in new[] { false, true })
                foreach (var size in sizes)
                {
                    _gameSettings = _gameSettings with { HdInterface = on };
                    SteamwovenHud.Suspended = !on;
                    SyncInterfaceHd();
                    InterfaceHd.Configure(pack, on);
                    window.ContentScaleSize = size;
                    for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await HdSmokeFrames(1);
                    InterfaceHd.RedrawAll(GetTree().Root);
                    await WaitFramesResampledAsync(HdSmokeFrames);
                    await HdSmokeFrames(4);
                    var tag = $"{(_mainMenu!.Window == AreaMenuWindow.PickCharacter ? "pick" : "new")}-hd{(on ? "on" : "off")}-{size.X}x{size.Y}";
                    var kit = _mainMenuPanel!._premadeArt.Visible ? _mainMenuPanel._premadeArt._kit.Active : _mainMenuPanel._newCharacterArt._kit.Active;
                    require(kit == on, $"[{tag}] the screen stands on the {(on ? "kit" : "original's arts")}");
                    require(_mainMenuPanel._messageView._background.SelfModulate.A == (on ? 0 : 1) && !_mainMenuPanel._messageView._kit.Shown, $"[{tag}] one frame is drawn: {(on ? "the kit's" : "art 354")}");
                    Image? rest = null;
                    await MenuMessageStatesAsync(tag, async (state, again) =>
                    {
                        await HdSmokeFrames(2);
                        again();
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        var image = GetViewport().GetTexture().GetImage();
                        require(image.GetSize() == size && image.SavePng($"{prefix}-{tag}-{state}.png") == Error.Ok, $"[{tag}] the {state} capture saved at {image.GetSize()}");
                        if (rest is null) { rest = image; return; }
                        MenuMessageInside(tag + "-" + state, rest, image, require);
                        image.Dispose();
                    }, require);
                    rest?.Dispose();
                }
        }
        finally
        {
            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor) = (mode, aspect, scaled, factor);
            (_gameSettings, SteamwovenHud.Suspended, SteamwovenHud.Options) = (settings, suspended, options);
            SyncInterfaceHd();
            InterfaceHd.Configure(savedPack, savedOn);
            InterfaceHd.RedrawAll(GetTree().Root);
            await HdSmokeFrames(4);
        }
    }

    private void MenuMessageInside(string tag, Image rest, Image image, Action<bool, string> require)
    {
        Rect2 Screen(double x, double y, double wide, double high)
        {
            var from = MenuMessagePoint(x, y);
            return new Rect2(from, MenuMessagePoint(x + wide, y + high) - from).Grow(1);
        }
        var (tx, ty, tw, th) = AreaMessageLayout.Window;
        // The two round buttons light under the pointer: the strip's outer thirds.
        Rect2[] allowed = [Screen(tx, ty, tw, th), Screen(0, 441, 200, 159), Screen(600, 441, 200, 159)];
        var (outside, inside) = (0, 0);
        var width = image.GetWidth();
        var (before, after) = (Bytes(rest), Bytes(image));
        for (var pixel = 0; pixel < after.Length / 4; pixel++)
        {
            if (before.AsSpan(pixel * 4, 3).SequenceEqual(after.AsSpan(pixel * 4, 3))) continue;
            var at = new Vector2(pixel % width + .5f, pixel / width + .5f);
            if (allowed[0].HasPoint(at)) inside++; else if (!allowed[1].HasPoint(at) && !allowed[2].HasPoint(at)) outside++;
        }
        static byte[] Bytes(Image picture)
        {
            if (picture.GetFormat() != Image.Format.Rgba8) picture.Convert(Image.Format.Rgba8);
            return picture.GetData();
        }
        require(inside > 100 && outside == 0, $"[{tag}] the text is drawn, and only in its area: inside={inside} outside={outside}");
    }
}
