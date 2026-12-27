using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The variant "inventorykit" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS), with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE, at each size of ARC_STEAMWOVEN_SIZES: every window with the hero's round view whole (the crop is the
    /// view), the loot window on the bag and on the doll, the schemes page's two scroll arrows and the quantity box's plus and minus in three states, and six follower portraits of different health. Looks "original" (HD off) and "after" (the kit the run was
    /// given); the loot and barter windows also with the round view at the original's own place ("originalplace"). But for the pixel check of the portraits it uses only what older versions have too, so the same file takes their picture. (ARC-UI-5922, ARC-UI-5982, ARC-UI-5984, ARC-UI-5986, ARC-UI-5940)
    /// </summary>
    private async Task CaptureInventoryKitLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && _areaSession is not null, "the variant inventorykit needs ARC_STEAMWOVEN_BIGBUTTONS=1, ARC_AREA_BAR_CAPTURE and a session");
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                await WaitFramesResampledAsync(frames);
                var tag = $"kit-{size.X}x{size.Y}";
                await CaptureLensWindowsAsync(tag, size, panel, frames, require);
                await CaptureQuantitySignsAsync(tag, size, panel, frames, require);
                await CaptureFollowerFramesAsync(tag, size, panel, frames, require);
                GD.Print($"ARC-UI-5922 inventory-kit-looks PASS {tag}");
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }

    private async Task CaptureLensWindowsAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        // The whole window, the crop round the round view's square, whose corner is asked at each picture.
        async Task Lens(string name, Control view, Func<float> scale, Func<(int X, int Y)> corner, bool place = false)
        {
            var kitPlace = AreaLensPlace.Surface;
            var (x, y) = corner();
            var target = new BigButtonTarget("lens", name, 0, new Rect2(x, y, AreaLensPlace.Side, AreaLensPlace.Side), point => view.GetGlobalTransformWithCanvas() * (point * scale()), _ => { }, (_, _) => { }, view.QueueRedraw)
            {
                Looks = place ? ["original", "after", "originalplace"] : ["original", "after"], Margin = 12,
                Posed = !place ? null : async look =>
                {
                    AreaLensPlace.Surface = look switch { "original" => null, "originalplace" => (16, 17), _ => kitPlace };
                    view.QueueRedraw();
                    await frames(4);
                },
            };
            await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle"], whole: true);
            AreaLensPlace.Surface = kitPlace;
            view.QueueRedraw();
            await frames(2);
        }
        OpenInventory(); await frames(6);
        require(InventoryOpen, "the inventory opens");
        await Lens("inventory", _inventoryPanel!._area, () => _inventoryPanel._area._scale, () => AreaInventoryHole.Corner(AreaInventoryMode.Own));
        await CaptureInventoryFillsAsync(tag, frames, require);
        EndInventory(); await frames(3);
        require(await WithPartnerWindowsAsync(frames, require, async (name, area) =>
        {
            foreach (var doll in new[] { false, true })
            {
                area.SetHeroDoll(false); area.SetBodyDoll(doll);
                area.QueueRedraw();
                await frames(3);
                require(area.BodyDoll == doll, $"the {name} window shows the {(doll ? "doll" : "bag")}");
                if (name == "loot") await Lens(doll ? "loot-doll" : "loot-bag", area, () => area._scale, () => AreaInventoryHole.Corner(AreaInventoryMode.Loot), place: true);
            }
            area.SetBodyDoll(false);
        }), "the map has an NPC with worn items for the loot window");
        for (long until = 0; _barterData is null && SmokeWaiting(ref until);) { AdoptBarterData(); await frames(1); }
        require(SteamwovenBarter() is not null, "the map has a trading NPC");
        OpenBarterWindow(SteamwovenBarter()!); await frames(6);
        require(BarterOpen, "the barter window opens");
        var barter = _barterPanel!._area;
        await Lens("barter", barter, () => barter._scale, () => AreaInventoryHole.Corner(AreaInventoryMode.Barter), place: true);
        var (plain, shown) = (_barterPanel.ArtForSelfTest()!.Value, _barterPanel.View!);
        _barterPanel.Render(shown, null, (plain.Inventory, plain.Frame with { Background = AreaBarterArtLayout.FollowerArt }));
        await frames(6);
        await Lens("barter-follower", barter, () => barter._scale, () => AreaInventoryHole.Corner(AreaInventoryMode.Barter), place: true);
        _barterPanel.Render(shown, null, plain);
        CloseBarterByPlayer(); await frames(3);

        OpenSheet(); await frames(6);
        require(SheetOpen && _sheetPanel?._artView is { Visible: true }, "the character sheet opens");
        var sheet = _sheetPanel!._artView!;
        await Lens("character", sheet, () => 1f, () => (AreaCharacterSheetArtLayout.Lens.X, AreaCharacterSheetArtLayout.Lens.Y));
        _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Schemes);
        await frames(5);
        var schemes = sheet.Schemes;
        require(schemes._bar is not null, "the schemes page has its scroll bar");
        foreach (var (name, art, at, height) in new[] { ("arrow-up", AreaCharacterSheetSchemesLayout.UpArrowArt, schemes._bar!.UpArrow, 15), ("arrow-down", AreaCharacterSheetSchemesLayout.DownArrowArt, schemes._bar.DownArrow, 14) })
        {
            var units = new Rect2(at.X, at.Y, 11, height);
            await CaptureBigButtonStatesAsync(tag, size, panel, new BigButtonTarget("schemes", name, art, units, point => schemes.GetGlobalTransformWithCanvas() * point,
                point => schemes._GuiInput(BigMotion(point)), (point, on) => schemes._GuiInput(BigClick(point, on)), schemes.QueueRedraw) { Looks = ["original", "after"], Margin = 12 }, frames, require, whole: true);
        }
        EndSheet(); await frames(3);

        OpenLogbook(); await frames(6);
        require(LogbookOpen, "the logbook opens");
        await Lens("logbook", _logbookPanel!._artView!, () => 1f, () => (AreaLogbookArtLayout.Lens.X, AreaLogbookArtLayout.Lens.Y));
        CloseLogbookByPlayer(); await frames(3);
        OpenSchematics(); await frames(6);
        require(SchematicsOpen, "the schematics open");
        await Lens("schematics", _schematicsPanel!._artView!, () => 1f, () => (AreaSchematicWindowLayout.RoundView.X, AreaSchematicWindowLayout.RoundView.Y));
        CloseSchematicsByPlayer(); await frames(3);
        OpenWorldMap(); await frames(6);
        require(WorldMapOpen, "the world map opens");
        await Lens("worldmap", _worldMapPanel!._artView!, () => 1f, () => (AreaWorldMapArtLayout.Lens.X, AreaWorldMapArtLayout.Lens.Y));
        CloseWorldMapByPlayer(); await frames(3);
        if (SteamwovenReading() is { } document)
        {
            OpenReading(document, "looks", replaceWindows: true); await frames(6);
            require(ReadingOpen, "the reading window opens");
            await Lens("reading", _readingPanel!._artView!, () => 1f, () => (AreaReadingArtLayout.Lens.X, AreaReadingArtLayout.Lens.Y));
            CloseReadingByPlayer(); await frames(3);
        }
        else GD.Print($"ARC-UI-5982 {tag} the map's data has no readable document (the reading window is not captured)");
    }

    private async Task CaptureQuantitySignsAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        for (long until = 0; Art(QuantityPaneRules.BackgroundArt) is null && SmokeWaiting(ref until);) await frames(1);
        var root = panel._strips[AreaBarStrip.Bottom];
        var (_, _, view, bind, _) = StripPanes().Single(pane => pane.Name == "quantity");
        panel.AddPart(AreaBarStrip.Bottom, view);
        try
        {
            bind();
            await frames(3);
            var quantity = (AreaQuantityPaneView)view;
            foreach (var (name, index, art) in new[] { ("plus", 1, 805), ("minus", 2, 804) })
            {
                var rect = quantity._buttons[index];
                var (hover, held) = (false, false);
                var units = rect.GetRect();
                await CaptureBigButtonStatesAsync(tag, size, panel, new BigButtonTarget("quantity", name, art, units, point => root.GetGlobalTransformWithCanvas() * point,
                    at => { hover = units.HasPoint(at); PoseStripButton(rect, hover, held); }, (_, on) => { held = on; hover &= on; PoseStripButton(rect, hover, held); }, bind) { Looks = ["original", "after"], Margin = 16 }, frames, require, whole: true);
            }
        }
        finally { view.QueueFree(); await frames(2); }
    }

    // A panel of the check's own over the real play screen: the hero's portrait and the next five of the catalogue, from full health to a wounded, a poisoned and a dying follower.
    private async Task CaptureFollowerFramesAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        var pictures = FollowerLookPortraits.Select(HolderPortraitTexture).ToArray();
        require(_portraitContent is not null, "the portraits' content is read");
        var portraits = new AreaFollowerPortraits();
        AddChild(portraits);
        try
        {
            await frames(1);
            portraits.Bind(InterfaceTextures(_portraitContent!.Art));
            AreaLife[] lives = [new(100, 100, 100, 100, 0), new(62, 100, 40, 100, 0), new(30, 100, 85, 100, 0), new(75, 100, 55, 100, 5), new(15, 100, 20, 100, 0), new(1, 100, 3, 100, 0)];
            void Show() => portraits.Show([.. lives.Select((life, i) => ($"look:{i}", "Look", (AreaLife?)life, pictures[i]))]);
            Show();
            await frames(4);
            require(portraits.EntitiesForSelfTest.Count == 6 && portraits._art.ContainsKey(AreaFollowerFrameLayout.FrameArt), "six portraits are drawn with the frame's art");
            var units = new Rect2(AreaFollowerFrameLayout.X, AreaFollowerFrameLayout.FirstY, AreaFollowerFrameLayout.Width, 5 * AreaFollowerFrameLayout.Step + AreaFollowerFrameLayout.Height);
            await CaptureBigButtonStatesAsync(tag, size, panel, new BigButtonTarget("followers", "column", AreaFollowerFrameLayout.FrameArt, units, point => portraits._root.GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { }, Show)
                { Looks = ["original", "after"], Margin = 6 }, frames, require, ["idle"], whole: true);
            await frames(2);
            CheckFollowerPixels(tag, portraits, require);
        }
        finally { portraits.QueueFree(); await frames(2); }
    }

    /// <summary>The portrait's frame is the kit's while the set holds the part, and art 503 with the bars at the art's places without the part, with the HD option off, and never both; the same entries go there and back. (ARC-UI-5940)</summary>
    private async Task CheckFollowerFrameLooksAsync(string tag, Func<int, Task> frames, Action<bool, string> require)
    {
        using var image = Image.CreateEmpty(AreaFollowerFrameLayout.Width, AreaFollowerFrameLayout.Height, false, Image.Format.Rgba8);
        image.Fill(Colors.Gray);
        var portraits = new AreaFollowerPortraits();
        AddChild(portraits);
        await frames(1);
        portraits.Bind(new Dictionary<int, Texture2D> { [AreaFollowerFrameLayout.FrameArt] = ImageTexture.CreateFromImage(image) });
        portraits.Show(Enumerable.Range(0, 2).Select(i => ($"smoke:{i}", $"F{i}", (AreaLife?)new AreaLife(100, 100, 50, 60, 0), (Texture2D?)null)).ToArray());
        await frames(3);
        void Look(string when, bool kit)
        {
            foreach (var (entity, entry) in portraits._entries)
            {
                var places = kit ? (Vector2.Zero, Vector2.Zero) : (new Vector2(AreaFollowerFrameLayout.BarX, AreaFollowerFrameLayout.HealthBarY), new Vector2(AreaFollowerFrameLayout.BarX, AreaFollowerFrameLayout.FatigueBarY));
                require(entry.KitFrame.Shown == kit && entry.Frame.Visible != kit && entry.Health.Pixels is not null == kit && entry.Fatigue.Pixels is not null == kit && (entry.Health.Position, entry.Fatigue.Position) == places,
                    $"[{tag}] {when}, {entity}: the portrait's frame is {(kit ? "the kit's" : "art 503")} with its bars (kit frame {entry.KitFrame.Shown}, art {entry.Frame.Visible}, bars at {entry.Health.Position}, {entry.Fatigue.Position})");
            }
        }
        var held = AreaKitFlatFaces.Face(AreaFollowerFrameLayout.FrameArt, 0, GetViewport().GetVisibleRect().Size) is not null;
        var settings = _gameSettings;
        try
        {
            require(held, $"[{tag}] the set holds the follower portrait's frame");
            Look("with the part", true);
            AreaKitFlatFaces.SuppressedForSelfTest.Add(AreaFollowerFrameLayout.FrameArt);
            portraits.LayFrames(); await frames(2);
            Look("without the part", false);
            AreaKitFlatFaces.SuppressedForSelfTest.Remove(AreaFollowerFrameLayout.FrameArt);
            portraits.LayFrames(); await frames(2);
            Look("with the part again", true);
            _gameSettings = settings with { HdInterface = false }; SyncInterfaceHd(); await frames(2);
            Look("with the HD option off", false);
            _gameSettings = settings; SyncInterfaceHd(); await frames(3);
            Look("with the HD option on again", true);
            GD.Print($"ARC-UI-5940 follower-frame-looks PASS {tag}");
        }
        finally { AreaKitFlatFaces.SuppressedForSelfTest.Remove(AreaFollowerFrameLayout.FrameArt); _gameSettings = settings; SyncInterfaceHd(); portraits.QueueFree(); }
        await frames(2);
    }

    // The frame's black on the rendered screen, for every portrait: the line round the picture and the black above both bars are the layout's whole pixels, with metal before them and the bar after. (ARC-UI-5940)
    private void CheckFollowerPixels(string tag, AreaFollowerPortraits portraits, Action<bool, string> require)
    {
        using var image = GetViewport().GetTexture().GetImage();
        foreach (var (entity, entry) in portraits._entries)
        {
            require(entry.KitFrame.Drawn is not null, $"[{tag}] {entity}: the kit draws the portrait's frame");
            var layout = entry.KitFrame.Drawn!.Value.Pixels;
            var origin = (Vector2I)(AreaThinBarDraw.Device(entry.Button).Origin + new Vector2(.5f, .5f)).Floor();
            bool Black(int x, int y) { var pixel = image.GetPixel(origin.X + x, origin.Y + y); return pixel.R8 + pixel.G8 + pixel.B8 == 0; }
            var middle = (layout.Portrait.Top + layout.Portrait.Bottom) / 2;
            require(!Black(layout.Ring.Left - 1, middle) && Enumerable.Range(layout.Ring.Left, layout.Line).All(x => Black(x, middle))
                && !Black(layout.Ring.Right, middle) && Enumerable.Range(layout.Portrait.Right, layout.Line).All(x => Black(x, middle)), $"[{tag}] {entity}: {layout.Line} black pixels stand on both sides of the picture");
            foreach (var (name, slot, full, bar) in new[] { ("health", layout.HealthSlot, layout.HealthBar, entry.Health), ("fatigue", layout.FatigueSlot, layout.FatigueBar, entry.Fatigue) })
            {
                var x = slot.Left;
                require(!Black(x, slot.Top - 1) && Enumerable.Range(slot.Top, full.Top - slot.Top).All(y => Black(x, y)) && (bar.Filled <= 0 || !Black(x, full.Top)), $"[{tag}] {entity}: the {name} bar begins {full.Top - slot.Top} black pixels under the metal");
            }
        }
    }

    // Small portraits of six races and both genders; a missing one shows the initials.
    private static readonly int[] FollowerLookPortraits = [1001, 1004, 1007, 1010, 1013, 1016];
}
