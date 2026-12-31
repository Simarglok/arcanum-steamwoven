using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The values the gauges are read at: the ends, one step inside them and between.
    private static readonly int[] GaugePercents = [0, 1, 37, 50, 99, 100];

    /// <summary>
    /// The gauges and scroll bars whose arts the kit holds (<see cref="KitGauges"/>): the clock's needle, the hovered critter's bars, the sheet's aptitude pointer and skill gauges, the scroll thumb and arrows of the schemes page and of the
    /// save and load lists and the options sliders. Each stands in its art's own rectangle at the original's steps of its value, from the kit while <paramref name="kit"/>, and from the art's own frames otherwise. (ARC-UI-6768)
    /// </summary>
    private async Task CheckKitGaugesAsync(string tag, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require, bool kit)
    {
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }
        static string Said(IEnumerable<AreaKitFaceLayer.Item> items) => string.Join("; ", items.Select(item => $"{item.Art} {item.Rect} of {item.Part}"));
        void Same(string what, IReadOnlyList<AreaKitFaceLayer.Item> got, params (int Art, Rect2 Place, (float From, float To, float Width)? Shown)[] wanted)
        {
            if (!kit) { require(got.Count == 0, $"[{tag}] {what} is drawn from the arts' own frames (kit: {Said(got)})"); return; }
            require(got.Count == wanted.Length && got.Zip(wanted).All(pair => pair.First.Art == pair.Second.Art && pair.First.Rect == pair.Second.Place
                && (KitGauges.Parts.TryGetValue(pair.First.Art, out var spec) ? SteamwovenKitStore.PartOf(pair.First.Texture) == spec.Part : SteamwovenKitStore.PartOf(pair.First.Texture)?.StartsWith(SteamwovenKitTable.WindowFaces[pair.First.Art].Part, StringComparison.Ordinal) == true)
                && (pair.Second.Shown is not { } shown ? pair.First.Part is null : pair.First.Part is { } part && Math.Abs(part.Position.X - shown.From / shown.Width * pair.First.Texture.GetWidth()) < .01f
                    && Math.Abs(part.End.X - shown.To / shown.Width * pair.First.Texture.GetWidth()) < .01f && part.Size.Y == pair.First.Texture.GetHeight())),
                $"[{tag}] {what} is the kit's at the original's place and step: {string.Join("; ", wanted.Select(one => $"{one.Art} {one.Place} units {one.Shown}"))} (got {Said(got)})");
        }

        panel._clock.QueueRedraw();
        await frames(3);
        require(panel._clock.NeedleForSelfTest, $"[{tag}] the clock has its needle");
        Same("the clock's needle", panel._clock._kitNeedle._items, (AreaClockLayout.NeedleArt, new Rect2(60, 1, 5, 29), null));

        // The load screen's watch: the frame of the moment, at the art's own place and size.
        EnsureTransitionClock();
        var cover = TransitionPanel();
        require(cover.HasClockArt, $"[{tag}] the load screen has its watch");
        var load = new AreaTransitionScreen();
        load.BeginLoad();
        try
        {
            Rect2? place = null;
            foreach (var frame in new[] { 0, 7, 29 })
            {
                while (load.IndicatorFrame(30, 15) != frame) load.Advance(10);
                // The host clears the cover every frame; the picture is taken from this one.
                cover.Apply(load);
                var at = new Rect2(cover._clock.Position, cover._clock.Size);
                place ??= at;
                require(cover.ClockFrame == frame && cover._clock.Visible && at == place && Math.Abs(at.Size.X / at.Size.Y - 40f / 50f) < .001f, $"[{tag}] the watch's frame {frame} stands at the art's place: {at}");
                var cell = cover._clock.Texture as AtlasTexture;
                require(kit ? cell is not null && SteamwovenKitStore.PartOf(cover._clock.Texture) == "hardware.loadwatch" && cell.Region == new Rect2(new Vector2(frame % 6, frame / 6) * cell.Atlas.GetSize() / new Vector2(6, 5), cell.Atlas.GetSize() / new Vector2(6, 5)) : cell is null,
                    $"[{tag}] the watch's frame {frame} is {(kit ? "the kit's own cell" : "the art's")}: {cell?.Region}");
            }
        }
        finally { cover.Apply(new AreaTransitionScreen()); }
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is { Length: > 0 })
        {
            // The picture is of the host's own load screen, which it draws by itself every frame; at a frame a second every look shows the same hands.
            var rate = cover._framesPerSecond;
            cover._framesPerSecond = 1;
            _transitionScreen.BeginLoad();
            _transitionScreen.Advance(7100);
            try { await CaptureHudAsync($"gauges-{tag}-watch", frames); }
            finally { cover._framesPerSecond = rate; _transitionScreen.Clear(); await frames(2); }
        }

        // The hero's vials: the liquids and the empty glass, all of one source, at the art's own cut.
        if (_heroGauges is { } gauges)
        {
            var life = gauges._life;
            var (clock, noting) = (StripGlow.Clock, AreaSourceProbe.On);
            StripGlow.Clock = () => 10;
            try
            {
                foreach (var (name, shown) in new (string, AreaLife)[] { ("full", new(100, 100, 100, 100, 0)), ("half", new(50, 100, 50, 100, 0)), ("low", new(7, 100, 7, 100, 0)), ("poisoned", new(50, 100, 50, 100, 5)) })
                {
                    gauges.Show(shown, panel, false, (null, -7000 - shown.Health));
                    AreaSourceProbe.On = true;
                    AreaSourceProbe.Clear();
                    foreach (var gauge in new[] { gauges._health, gauges._fatigue }) { gauge.QueueRedraw(); foreach (var child in gauge.GetChildren()) ((CanvasItem)child).QueueRedraw(); }
                    await frames(2);
                    foreach (var (gauge, liquid) in new[] { (gauges._health, shown.Poisoned ? AreaGameBarLayout.PoisonedVialArt : AreaGameBarLayout.HealthVialArt), (gauges._fatigue, AreaGameBarLayout.FatigueVialArt) })
                    {
                        require(gauge._fillArt is not null && gauge._emptyArt is not null && gauge.FillArt == liquid
                            && SteamwovenKitStore.PartOf(gauge._fillArt) == (kit ? KitGauges.Parts[liquid].Part : null) && SteamwovenKitStore.PartOf(gauge._emptyArt) == (kit ? KitGauges.Parts[AreaGameBarLayout.EmptyVialArt].Part : null),
                            $"[{tag}] the {gauge.Name} at {name} takes its liquid and its glass from {(kit ? "the kit" : "the arts' own frames")}");
                        var notes = new[] { (CanvasItem)gauge }.Concat(gauge.GetChildren().OfType<CanvasItem>()).SelectMany(view => AreaSourceProbe.Of(view.GetCanvasItem()) ?? []).Where(note => note.Label.StartsWith("gauge.", StringComparison.Ordinal)).ToArray();
                        var filled = LifeBarRules.GaugeFill(shown.Fatigue, 100, LifeBarRules.GaugeHeight);
                        // The liquid's picture begins at its level, or in a still vial at the art's lip over it.
                        require(kit ? notes.Any(note => note.Label == KitGauges.Parts[liquid].Part && note.Rect.End.Y == LifeBarRules.GaugeHeight && note.Rect.Size.X == 28 && note.Rect.Size.Y >= filled - .5f && note.Rect.Size.Y <= filled + LifeBarRules.GaugeLip + .5f) : notes.Length == 0,
                            $"[{tag}] the {gauge.Name} at {name} is {filled} units of the liquid high: {string.Join("; ", notes.Select(note => $"{note.Label} {note.Rect}"))}");
                    }
                    AreaSourceProbe.On = noting;
                    await CaptureHudAsync($"gauges-{tag}-vials-{name}", frames);
                }
            }
            finally { AreaSourceProbe.On = noting; StripGlow.Clock = clock; gauges.Show(life, panel, false, (null, -7999)); }
        }
        else require(false, $"[{tag}] the hero has his vials");

        var bars = new AreaWindowLifeBars { Art = panel.ArtFrames };
        panel.AddPart(AreaBarStrip.Bottom, bars);
        try
        {
            bars.SetFont(TextFonts()?.Text);
            foreach (var poisoned in new[] { false, true })
                foreach (var percent in GaugePercents)
                {
                    bars.Show((new AreaLife(percent, 100, 100 - percent, 100, poisoned ? 5 : 0), false));
                    bars.QueueRedraw();
                    await frames(2);
                    var (full, empty) = poisoned ? (KitGauges.PoisonedFull, KitGauges.PoisonedEmpty) : (KitGauges.HealthFull, KitGauges.HealthEmpty);
                    // The original's own numbers (0x554640): the full bar's share plus one, the empty one's share from the right.
                    IEnumerable<(int, Rect2, (float, float, float)?)> Bar(int value, float y, int filled, int left)
                    {
                        var (on, off) = (value == 0 ? 0 : Math.Min(235, 235 * value / 100 + 1), 235 * (100 - value) / 100);
                        if (on > 0) yield return (filled, new Rect2(290, y, on, 11), (0, on, 235));
                        if (off > 0) yield return (left, new Rect2(525 - off, y, off, 11), (235 - off, 235, 235));
                    }
                    Same($"the hovered critter's bars at {percent} %{(poisoned ? ", poisoned" : "")}", bars._kitBars._items,
                        [.. Bar(percent, 546 - AreaGameBarLayout.BottomTop, full, empty), .. Bar(100 - percent, 564 - AreaGameBarLayout.BottomTop, KitGauges.FatigueFull, KitGauges.FatigueEmpty)]);
                    // Without the kit the art's own frames stand there, cut in the art's pixels. (ARC-UI-6793)
                    (int, Rect2, (float, float, float)?)[] own = kit ? [] : [.. Bar(percent, 546 - AreaGameBarLayout.BottomTop, full, empty), .. Bar(100 - percent, 564 - AreaGameBarLayout.BottomTop, KitGauges.FatigueFull, KitGauges.FatigueEmpty)];
                    var drawn = bars._artBars._items;
                    require(drawn.Length == own.Length && drawn.Zip(own).All(pair => pair.First.Art == pair.Second.Item1 && pair.First.Texture == panel.ArtFrame(pair.First.Art) && pair.First.Texture.GetSize() == new Vector2(235, 11)
                        && pair.First.Rect == pair.Second.Item2 && pair.Second.Item3 is var (from, to, _) && pair.First.Part == new Rect2(from, 0, to - from, 11)),
                        $"[{tag}] the hovered critter's bars at {percent} % are {(kit ? "not " : "")}the arts' own frames: {Said(drawn)}");
                    require(!bars._health.Visible && !bars._fatigue.Visible, $"[{tag}] the plain bars give way to the pictures");
                    if (percent == 37) await CaptureHudAsync($"gauges-{tag}-hover{(poisoned ? "-poisoned" : "")}", frames);
                }
        }
        finally { bars.GetParent()?.RemoveChild(bars); bars.QueueFree(); }

        OpenSheet();
        await frames(4);
        require(SheetOpen && _sheetPanel?._artView is not null, $"[{tag}] the character sheet opens for its gauges");
        var sheet = _sheetPanel!._artView!;
        var aptitude = sheet._view!.MagickAptitude - sheet._view.TechAptitude;
        Same("the aptitude pointer", [.. sheet._kitFaces._items.Where(item => item.Art == AreaCharacterSheetArtLayout.AptitudeArt)], (AreaCharacterSheetArtLayout.AptitudeArt, new Rect2(775, 221 - aptitude * 128 / 100, 14, 6), null));
        await CaptureHudAsync($"gauges-{tag}-sheet", frames);
        _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Skills);
        var pages = sheet.Pages;
        // Levels of the picture's own: the smoke's hero may have learned nothing.
        int[] levels = [1, 7, 13, 20];
        var learned = pages._skills!;
        pages._skills = learned with { Rows = [.. learned.Rows.Select((row, index) => row with { Level = levels[index % 4] })] };
        pages.QueueRedraw();
        await frames(3);
        Same("the skill gauges", [.. pages._kitStones._items.Where(item => item.Art == AreaCharacterSheetPagesLayout.GaugeArt)],
            [.. levels.Select((level, row) => (AreaCharacterSheetPagesLayout.GaugeArt, new Rect2(59, 87 + 66 * row, 6 * level, 27), ((float, float, float)?)(0, 6 * level, 120)))]);
        await CaptureHudAsync($"gauges-{tag}-skills", frames);
        pages._skills = learned;
        _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Schemes);
        await frames(3);
        require(sheet.Schemes._bar is not null, $"[{tag}] the schemes page has its scroll bar");
        // The page takes its arrows with the window's own kit faces (CheckKitSchemesArrowsAsync), so only the thumb is asked for without the gauges.
        await ScrollAsync("schemes", sheet.Schemes, sheet.Schemes._bar!, () => kit ? sheet.Schemes._kitArrows._items : [.. sheet.Schemes._kitArrows._items.Where(item => KitGauges.Thumb.Contains(item.Art))], part => sheet.Schemes._hoverPart = part);
        EndSheet();
        await frames(3);

        foreach (var mode in new[] { AreaSaveListMode.Save, AreaSaveListMode.Load })
        {
            OpenSaveList(mode);
            await frames(4);
            require(SaveListOpen && _saveListPanel?._art._bar is not null, $"[{tag}] the {mode} list opens with its scroll bar");
            var list = _saveListPanel!._art;
            await ScrollAsync(mode.ToString().ToLowerInvariant(), list, list._bar!, () => [.. list._faces._items.Where(item => KitGauges.Thumb.Contains(item.Art) || item.Art is AreaSaveListArtLayout.UpArrowArt or AreaSaveListArtLayout.DownArrowArt)], part => list._hoverPart = part);
            EndSaveList();
            await frames(3);
        }

        if (MainMenuOpen) EndMainMenu("gauges");
        OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!)); MenuLetters("o");
        await frames(4);
        var sliders = 0;
        var probing = AreaSourceProbe.On;
        try
        {
            foreach (var page in Enum.GetValues<AreaOptionsPage>())
            {
                if (page != AreaOptionsPage.Game) ShowOptionsPageForSmoke(page, require);
                await frames(3);
                var view = _mainMenuPanel!._art;
                var shown = view._controls.Select((control, index) => (control, index)).Where(one => one.control.Kind == AreaOptionKind.Slider)
                    .Select(one => (Place: AreaOptionsControlLayout.Field(AreaOptionsControlLayout.Place(one.index)), Filled: AreaOptionsControlLayout.Filled(Math.Clamp(one.control.Value, 0, one.control.Top), one.control.Top, 120))).Where(one => one.Filled > 0).ToArray();
                AreaSourceProbe.On = true;
                AreaSourceProbe.Clear();
                view.QueueRedraw();
                await frames(1);
                var drawn = (AreaSourceProbe.Of(view.GetCanvasItem()) ?? []).Where(note => note.Label == "gauge.skilgauge").Select(note => note.Rect).Distinct().ToArray();
                AreaSourceProbe.On = probing;
                require(drawn.ToHashSet().SetEquals(kit ? shown.Select(one => new Rect2(one.Place.X, one.Place.Y, one.Filled, 27)) : []), $"[{tag}] the {page} options' sliders are filled from {(kit ? "the kit" : "the art's own frame")} at their values (kit: {string.Join("; ", drawn)})");
                if (shown.Length > sliders) { sliders = shown.Length; await CaptureHudAsync($"gauges-{tag}-options", frames); }
            }
        }
        finally { AreaSourceProbe.On = probing; EndMainMenu("gauges"); }
        require(sliders > 0, $"[{tag}] a page of the options has a filled slider");
        await frames(3);
        GD.Print($"ARC-UI-6768 native-smoke kit-gauges PASS {tag} kit={kit}");

        async Task ScrollAsync(string window, Control view, AreaSheetScrollBar bar, Func<IReadOnlyList<AreaKitFaceLayer.Item>> items, Action<AreaSheetScrollBar.Part> hover)
        {
            foreach (var part in new[] { AreaSheetScrollBar.Part.None, AreaSheetScrollBar.Part.Up, AreaSheetScrollBar.Part.Down })
            {
                hover(part);
                view.QueueRedraw();
                await frames(2);
                var (x, top, width, length) = (bar.X, bar.DrawnThumbTop(0), bar.Width, bar.ThumbLength);
                var wanted = new List<(int, Rect2, (float, float, float)?)> { (KitGauges.Thumb[0], new(x, top, width, 5), null) };
                if (length > 12) wanted.Add((KitGauges.Thumb[1], new(x, top + 5, width, length - 12), null));
                wanted.Add((KitGauges.Thumb[2], new(x, top + length - 7, width, 7), null));
                foreach (var (art, at, height, own) in new[] { (AreaSaveListArtLayout.UpArrowArt, bar.UpArrow, 15, AreaSheetScrollBar.Part.Up), (AreaSaveListArtLayout.DownArrowArt, bar.DownArrow, 14, AreaSheetScrollBar.Part.Down) })
                    for (var layer = 0; layer < (part == own ? 2 : 1); layer++) wanted.Add((art, new(at.X, at.Y, 11, height), null));
                Same($"the {window} scroll bar with {part} hovered", items(), [.. wanted]);
                if (part != AreaSheetScrollBar.Part.Down) await CaptureHudAsync($"gauges-{tag}-{window}{(part == AreaSheetScrollBar.Part.Up ? "-hover" : "")}", frames);
            }
            hover(AreaSheetScrollBar.Part.None);
        }
    }

    /// <summary>
    /// The variant "gauges" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): <see cref="CheckKitGaugesAsync"/> at each size of ARC_STEAMWOVEN_SIZES over the kit the run was given, then with the parts left out (the HD pack's frames) and with the HD
    /// option off; ARC_AREA_BAR_CAPTURE keeps the pictures (<c>-hud-gauges-WxH-LOOK-WINDOW.png</c>). (ARC-UI-6768)
    /// </summary>
    private async Task CheckKitGaugeLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        var (hudWasShown, settings) = (_hud?.Visible ?? false, _gameSettings);
        if (_hud is not null) _hud.Visible = false;
        int[] arts = [.. KitGauges.Parts.Keys, AreaSaveListArtLayout.UpArrowArt, AreaSaveListArtLayout.DownArrowArt];
        SteamwovenKitStore.ClearOverride();
        try
        {
            foreach (var size in SteamwovenSizes())
            {
                var gauges = _heroGauges!;
                // The vials follow the window's size and the option by themselves: nothing shows them anew here.
                void Own(string when, bool kit)
                {
                    foreach (var (gauge, liquid) in new[] { (gauges._health, AreaGameBarLayout.HealthVialArt), (gauges._fatigue, AreaGameBarLayout.FatigueVialArt) })
                        foreach (var (held, art) in new[] { (gauge._fillArt, liquid), (gauge._emptyArt, AreaGameBarLayout.EmptyVialArt) })
                            require(held is not null && (kit ? AreaKitGauges.Texture(art, panel.GetViewport().GetVisibleRect().Size) is { } wanted && SteamwovenKitStore.PartOf(held) == SteamwovenKitStore.PartOf(wanted) && held.GetSize() == wanted.GetSize() : held == panel.ArtFrame(art)), $"[{size.X}x{size.Y}] {when} the {gauge.Name} holds the {(kit ? "kit's" : "art's own")} picture of {art}");
                }
                gauges.Show(new AreaLife(50, 100, 50, 100, 0), panel, false, (null, -8000));
                await EnterSteamwovenSizeAsync(panel, window, size, frames, require);
                Own("after the window changed", kit: true);
                foreach (var hd in new[] { false, true })
                {
                    _gameSettings = settings with { HdInterface = hd };
                    SyncInterfaceHd();
                    await frames(2);
                    Own($"with the HD option switched {(hd ? "on" : "off")}", kit: hd);
                }
                foreach (var look in new[] { "kit", "pack", "off" })
                {
                    if (look == "kit") AreaKitGauges.SuppressedForSelfTest.Clear(); else AreaKitGauges.SuppressedForSelfTest.UnionWith(arts);
                    _gameSettings = settings with { HdInterface = look != "off" };
                    SyncInterfaceHd();
                    await frames(3);
                    await WaitFramesResampledAsync(frames);
                    await CheckKitGaugesAsync($"{size.X}x{size.Y}-{look}", panel, frames, require, kit: look == "kit");
                }
                AreaKitGauges.SuppressedForSelfTest.Clear();
                _gameSettings = settings; SyncInterfaceHd(); await frames(3);
            }
        }
        finally
        {
            AreaKitGauges.SuppressedForSelfTest.Clear();
            _gameSettings = settings; SyncInterfaceHd();
            _heroGaugeStamp = null;
            if (_hud is not null) _hud.Visible = hudWasShown;
        }
    }
}
