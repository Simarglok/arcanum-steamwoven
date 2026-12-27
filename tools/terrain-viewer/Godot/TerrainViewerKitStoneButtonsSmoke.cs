using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The pages with an Add and a Remove at once: the hero's own rows with three degrees or spells of the shown list, all of which may be taken back.
    private const int StoneRank = 3;

    /// <summary>One stone button of a sheet page: its art, its rectangle in the page's units and the page.</summary>
    private readonly record struct StoneButton(string Name, int Art, Rect2 Place, Control Page, Func<AreaKitFaceLayer.Item[]> Shown);

    private StoneButton[] PoseStonePages()
    {
        var sheet = _sheetPanel!._artView!;
        var (pages, spells) = (sheet.Pages, sheet.Spells);
        // A page rendered again looks for the pointer's own place, so a page that stands right is only drawn again.
        if (pages.Visible && pages._tech is { } tech && tech.Rows.Any(row => row is not { Degree: StoneRank, FloorDegree: 0 })) pages.Render(pages._skills, tech with { Rows = [.. tech.Rows.Select(row => row with { Degree = StoneRank, FloorDegree = 0 })] });
        if (spells.Visible && spells._spells is { } known and not { Rank: StoneRank, FloorRank: 0 }) spells.Render(known with { Rank = StoneRank, FloorRank = 0 });
        pages.QueueRedraw(); spells.QueueRedraw();
        Rect2 Tech(int row) { var (x, y) = AreaCharacterSheetPagesLayout.DegreeSlot(row); return new(x, y, 32, 32); }
        Rect2 Spell(int row) { var (x, y) = AreaCharacterSheetSpellsLayout.Icon(row); return new(x, y, 32, 32); }
        const int plus = AreaCharacterSheetPagesLayout.TechPlusArt, minus = AreaCharacterSheetPagesLayout.TechMinusArt;
        return pages.Visible ? [new("tech-add", plus, Tech(StoneRank), pages, () => pages._kitStones._items), new("tech-remove", minus, Tech(StoneRank - 1), pages, () => pages._kitStones._items)]
            : [new("spells-add", plus, Spell(StoneRank), spells, () => spells._kitStones._items), new("spells-remove", minus, Spell(StoneRank - 1), spells, () => spells._kitStones._items)];
    }

    /// <summary>The stone Add and Remove of the technology and spells pages in each look: the kit's face in the art's rectangle while the set holds it (<paramref name="kitFaces"/>), nothing of the kit otherwise. The sheet is open. (ARC-UI-5960)</summary>
    private async Task CheckStonePagesAsync(string tag, Func<int, Task> frames, Action<bool, string> require, bool kitFaces)
    {
        foreach (var tab in new[] { AreaSheetTab.Tech, AreaSheetTab.Spells })
        {
            _sheetPanel!.SelectTabForSelfTest(tab);
            await frames(4);
            foreach (var stone in PoseStonePages())
            {
                foreach (var frame in new[] { 0, 2, 1 })
                {
                    void Input(InputEvent input) { if (stone.Page is AreaCharacterSheetPageView page) page._GuiInput(input); else ((AreaCharacterSheetSpellsView)stone.Page)._GuiInput(input); }
                    Input(BigMotion(frame == 0 ? new Vector2(150, 4) : stone.Place.GetCenter()));
                    if (frame == 1) Input(BigClick(stone.Place.GetCenter(), true));
                    PoseStonePages();
                    await frames(2);
                    var shown = stone.Shown().Where(item => item.Art == stone.Art).ToArray();
                    require(kitFaces ? shown is [var item] && ReferenceEquals(item.Texture, AreaKitSheets.Face(stone.Art, frame)) && item.Rect == stone.Place : shown.Length == 0,
                        $"[{tag}] {stone.Name} in frame {frame} is {(kitFaces ? "the kit's face in the art's rectangle" : "the art's own frame")} (kit faces {shown.Length})");
                    if (frame == 1) { Input(BigMotion(new Vector2(150, 4))); Input(BigClick(new Vector2(150, 4), false)); }
                }
            }
        }
    }

    // A panel of the check's own with eight followers, the list scrolled by one, so both arrows are lit.
    private async Task<AreaFollowerPortraits> StonePanelAsync(IReadOnlyDictionary<int, Texture2D> art, IReadOnlyDictionary<int, Texture2D> held, Func<int, Task> frames)
    {
        var portraits = new AreaFollowerPortraits();
        AddChild(portraits);
        await frames(1);
        portraits.Bind(art, held);
        ShowStoneFollowers(portraits);
        portraits._offset = 1;
        ShowStoneFollowers(portraits);
        await frames(3);
        return portraits;
    }

    private static void ShowStoneFollowers(AreaFollowerPortraits portraits) =>
        portraits.Show(Enumerable.Range(0, 8).Select(i => ($"stone:{i}", $"F{i}", (AreaLife?)new AreaLife(100, 100, 50, 60, 0), (Texture2D?)null)).ToArray());

    // Holds the panel's two arrows down or lets them go: a toggled button is drawn as a held one.
    private static void HoldArrows(AreaFollowerPortraits portraits, bool held)
    {
        foreach (var arrow in new[] { portraits._up!, portraits._down! }) { arrow.ToggleMode = held; arrow.SetPressedNoSignal(held); arrow.QueueRedraw(); }
    }

    /// <summary>The stone buttons under the portraits are the kit's while the set holds them, the pressed arrow with its pressed face, and the arts without the part or with the HD option off, never both. (ARC-UI-5960)</summary>
    private async Task CheckFollowerButtonLooksAsync(string tag, Func<int, Task> frames, Action<bool, string> require)
    {
        using var image = Image.CreateEmpty(67, 13, false, Image.Format.Rgba8);
        image.Fill(Colors.Gray);
        var picture = ImageTexture.CreateFromImage(image);
        // The arts' second frame, which only the two lit arrows have.
        var second = ImageTexture.CreateFromImage(image);
        var portraits = await StonePanelAsync(AreaFollowerPanelRules.ArtNumbers.ToDictionary(art => art, _ => (Texture2D)picture),
            new[] { AreaFollowerPanelRules.UpArt, AreaFollowerPanelRules.DownArt }.ToDictionary(art => art, _ => (Texture2D)second), frames);
        var viewport = GetViewport().GetVisibleRect().Size;
        void Look(string when, bool kit, params int[] arts)
        {
            var own = new[] { portraits._toggleArt, portraits._upArt, portraits._downArt }.OfType<TextureRect>().ToArray();
            require(portraits._kitButtons.Count == arts.Length && own.Length == arts.Length && portraits._kitButtons.Select((button, i) => kit ? ReferenceEquals(button.Face, AreaKitFlatFaces.Face(arts[i], 0, viewport)) : button.Face is null).All(right => right)
                && own.All(shown => shown.Visible != kit), $"[{tag}] {when}: the follower buttons {string.Join(",", arts)} are {(kit ? "the kit's" : "the arts")}");
        }
        // With the arts drawn: a held arrow shows the second frame, a released one the first again, an arrow at its end the one frame it has (0x537E20).
        async Task HeldArts(string when)
        {
            foreach (var (offset, up, down) in new[] { (1, true, true), (0, false, true), (2, true, false) })
            {
                portraits._offset = offset; ShowStoneFollowers(portraits); await frames(2);
                HoldArrows(portraits, true); await frames(2);
                require(portraits._upArt!.Visible && portraits._downArt!.Visible && portraits._upArt.Texture == (up ? second : picture) && portraits._downArt.Texture == (down ? second : picture),
                    $"[{tag}] {when}: the held arrows at offset {offset} show their arts' pressed frame");
                HoldArrows(portraits, false); await frames(2);
                require(portraits._upArt!.Texture == picture && portraits._downArt!.Texture == picture, $"[{tag}] {when}: the released arrows at offset {offset} show their arts' first frame");
            }
            portraits._offset = 1; ShowStoneFollowers(portraits); await frames(2);
        }
        var settings = _gameSettings;
        int[] lit = [AreaFollowerPanelRules.ShownArt, AreaFollowerPanelRules.UpArt, AreaFollowerPanelRules.DownArt];
        try
        {
            Look("both ways to scroll", true, lit);
            require(AreaKitFlatFaces.Face(AreaFollowerPanelRules.UpArt, 1, viewport) is { } pressed && !ReferenceEquals(pressed, AreaKitFlatFaces.Face(AreaFollowerPanelRules.UpArt, 0, viewport)), $"[{tag}] the set holds the arrow's pressed face");
            portraits._offset = 0; ShowStoneFollowers(portraits); await frames(2);
            Look("at the list's top", true, AreaFollowerPanelRules.ShownArt, AreaFollowerPanelRules.UpEndArt, AreaFollowerPanelRules.DownArt);
            portraits._offset = 2; ShowStoneFollowers(portraits); await frames(2);
            Look("at the list's end", true, AreaFollowerPanelRules.ShownArt, AreaFollowerPanelRules.UpArt, AreaFollowerPanelRules.DownEndArt);
            portraits._panelShown = false; ShowStoneFollowers(portraits); await frames(2);
            Look("hidden", true, AreaFollowerPanelRules.HiddenArt);
            portraits._panelShown = true; portraits._offset = 1; ShowStoneFollowers(portraits); await frames(2);
            AreaKitFlatFaces.SuppressedForSelfTest.UnionWith(AreaFollowerPanelRules.ArtNumbers);
            portraits.LayFrames(); await frames(2);
            Look("without the parts", false, lit);
            await HeldArts("without the parts");
            AreaKitFlatFaces.SuppressedForSelfTest.ExceptWith(AreaFollowerPanelRules.ArtNumbers);
            _gameSettings = settings with { HdInterface = false }; SyncInterfaceHd(); await frames(2);
            Look("with the HD option off", false, lit);
            await HeldArts("with the HD option off");
            _gameSettings = settings; SyncInterfaceHd(); await frames(3);
            Look("with the HD option on again", true, lit);
            GD.Print($"ARC-UI-5960 follower-button-looks PASS {tag}");
        }
        finally { AreaKitFlatFaces.SuppressedForSelfTest.ExceptWith(AreaFollowerPanelRules.ArtNumbers); _gameSettings = settings; SyncInterfaceHd(); portraits.QueueFree(); }
        await frames(2);
    }

    /// <summary>
    /// The variant "stones" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS), with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE, at each size of ARC_STEAMWOVEN_SIZES: the stone Add and Remove of the technology and spells pages in three states,
    /// and the three buttons under the portraits of eight followers at rest and with each arrow held, in the looks "original" (HD off) and "after" (the kit the run was given). (ARC-UI-5960)
    /// </summary>
    private async Task CaptureStoneButtonsAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && _areaSession is not null, "the variant stones needs ARC_STEAMWOVEN_BIGBUTTONS=1, ARC_AREA_BAR_CAPTURE and a session");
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
                OpenSheet(); await frames(5);
                require(SheetOpen && _sheetPanel is not null, $"[{tag}] the sheet opens");
                try
                {
                    foreach (var tab in new[] { AreaSheetTab.Tech, AreaSheetTab.Spells })
                    {
                        _sheetPanel!.SelectTabForSelfTest(tab); await frames(4);
                        foreach (var stone in PoseStonePages())
                        {
                            void Input(InputEvent input) { if (stone.Page is AreaCharacterSheetPageView page) page._GuiInput(input); else ((AreaCharacterSheetSpellsView)stone.Page)._GuiInput(input); }
                            var target = new BigButtonTarget("stone", stone.Name, stone.Art, stone.Place, point => stone.Page.GetGlobalTransformWithCanvas() * point, at => Input(BigMotion(at)), (at, on) => Input(BigClick(at, on)),
                                () => PoseStonePages()) { Looks = ["original", "after"], Margin = 10 };
                            await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, whole: stone.Art == AreaCharacterSheetPagesLayout.TechPlusArt);
                        }
                    }
                }
                finally { EndSheet(); await frames(3); }
                await CaptureFollowerButtonsAsync(tag, size, panel, frames, require);
                GD.Print($"ARC-UI-5960 stone-buttons PASS {tag}");
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }

    private async Task CaptureFollowerButtonsAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        require(HolderPortraitTexture(FollowerLookPortraits[0]) is not null && _portraitContent is not null, "the portraits' content is read");
        var second = InterfaceTextures(_portraitContent!.Art, frame: 1);
        require(AreaFollowerPanelRules.ArtNumbers.Where(second.ContainsKey).SequenceEqual([AreaFollowerPanelRules.UpArt, AreaFollowerPanelRules.DownArt]), $"[{tag}] only the two lit arrows have a pressed frame");
        var portraits = await StonePanelAsync(InterfaceTextures(_portraitContent.Art), second, frames);
        try
        {
            async Task Buttons(string name, int offset, bool shown)
            {
                void Pose() { portraits._panelShown = shown; portraits._offset = offset; ShowStoneFollowers(portraits); }
                Pose(); await frames(3);
                Vector2 Point(Vector2 unit) => portraits._root.GetGlobalTransformWithCanvas() * unit;
                Rect2 Units() => shown ? new Rect2(portraits._up!.Position, new Vector2(67, 26)) : new Rect2(portraits._toggle!.Position, portraits._toggle.Size);
                // The rectangle hangs from the window's bottom, so each look asks for it anew.
                foreach (var look in new[] { "original", "after" })
                {
                    var units = Units();
                    var target = new BigButtonTarget("followers", name, AreaFollowerPanelRules.UpArt, units, unit => Point(unit - units.Position + Units().Position), _ => { }, (_, _) => { }, Pose) { Looks = [look], Margin = 8 };
                    await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle"], whole: name == "scroll");
                }
            }
            await Buttons("scroll", 1, true);
            await Buttons("top", 0, true);
            await Buttons("end", 2, true);
            await Buttons("hidden", 1, false);
            // The two arrows held down.
            foreach (var button in new[] { portraits._up, portraits._down }) require(button is null, $"[{tag}] the hidden panel has no arrows");
            void Held() { portraits._panelShown = true; portraits._offset = 1; ShowStoneFollowers(portraits); HoldArrows(portraits, true); portraits.LayFrames(); }
            Held(); await frames(3);
            var place = new Rect2(portraits._up!.Position, new Vector2(67, 26));
            var held = new BigButtonTarget("followers", "held", AreaFollowerPanelRules.UpArt, place, unit => portraits._root.GetGlobalTransformWithCanvas() * unit, _ => { }, (_, _) => { }, Held) { Looks = ["original", "after"], Margin = 8 };
            await CaptureBigButtonStatesAsync(tag, size, panel, held, frames, require, ["idle"]);
            require(portraits._kitButtons.Count == 3 && ReferenceEquals(portraits._kitButtons[1].Face, AreaKitFlatFaces.Face(AreaFollowerPanelRules.UpArt, 1, GetViewport().GetVisibleRect().Size)), $"[{tag}] the held arrow shows the kit's pressed face");
        }
        finally { portraits.QueueFree(); await frames(2); }
    }
}
