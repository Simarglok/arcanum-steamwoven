using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-5666 (#3323): the round buttons whose kit face is layers (SteamwovenKitTable.LayeredFaces): the skills page's plus and minus (624, 625) and, with the option plates (671, 688), the options controls' arrows (667, 668; ARC-UI-5671).

    /// <summary>The plus and minus the hero's skills page draws over the kit's sheet, row by row, − before +; none when the set lacks their plates.</summary>
    private static IEnumerable<int> SkillSigns(bool held) => held ? Enumerable.Range(0, AreaCharacterSheetPagesLayout.GroupRows).SelectMany(_ => new[] { AreaCharacterSheetPagesLayout.SkillMinusArt, AreaCharacterSheetPagesLayout.SkillPlusArt }) : [];

    /// <summary>The colour of the synthetic set's top layer in a look: the symbol at rest, else the overlay.</summary>
    private static Color LayeredColour(string look) => look switch { "hover" => KitRingHover, "pressed" => KitRingPressed, _ => KitGlyph };

    /// <summary>Requires each look of one button over the synthetic set: two layers at rest and three in the others, the middle of the plate in the top layer's colour, the part's place the same in every look. The press is let go off the button, so nothing is activated.</summary>
    private async Task CheckLayeredLooksAsync(string tag, string name, int art, int index, AreaKitRoundPartsLayer layer, Func<Vector2, Vector2> viewport, Action<Vector2> hover, Action<Vector2, bool> press, Vector2 at, Func<int, Task> frames, Action<bool, string> require)
    {
        var part = AreaKitRoundParts.Of(art)!.Value;
        var away = at - new Vector2(60, 60);
        Rect2? place = null;
        foreach (var look in new[] { "idle", "hover", "pressed" })
        {
            hover(look == "idle" ? away : at);
            if (look == "pressed") press(at, true);
            await frames(3);
            var shown = layer.PartsForSelfTest();
            require(index < shown.Count && shown[index].Art == art && shown[index].Layers == (look == "idle" ? 2 : 3), $"[{tag}] the {name} is drawn from the kit's layers in the look {look} (got {string.Join(",", shown.Select(row => $"{row.Art}x{row.Layers}"))})");
            require(place is null || place == shown[index].Rect, $"[{tag}] the {name} stands at one place in every look");
            place = shown[index].Rect;
            using var shot = GetViewport().GetTexture().GetImage();
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            var middle = viewport(place.Value.Position + new Vector2(part.Cx, part.Cy)) * ratio;
            var got = shot.GetPixel(Math.Clamp((int)middle.X, 0, shot.GetWidth() - 1), Math.Clamp((int)middle.Y, 0, shot.GetHeight() - 1));
            require(Near(got, LayeredColour(look)), $"[{tag}] the {name}'s top layer in the look {look} is the kit's (got {got})");
        }
        hover(away);
        press(away, false);
        await frames(2);
    }

    /// <summary>The hero's skills page over the synthetic kit sheet: every + and − stands in its socket, and one of each is read in the three looks.</summary>
    private async Task CheckKitSkillSignsAsync(string tag, AreaCharacterSheetPageView pages, Func<int, Task> frames, Action<bool, string> require)
    {
        var parts = pages._round.PartsForSelfTest();
        for (var row = 0; row < AreaCharacterSheetPagesLayout.GroupRows; row++)
            foreach (var plus in new[] { false, true })
            {
                var index = AreaCharacterSheetPagesLayout.Groups + 2 * row + (plus ? 1 : 0);
                var part = AreaKitRoundParts.Of(parts[index].Art)!.Value;
                var (x, y) = AreaSheetPlainDomes.Socket(row, plus);
                var centre = parts[index].Rect.Position + new Vector2(part.Cx, part.Cy);
                require(centre.DistanceTo(new Vector2(x, y)) < 0.01f, $"[{tag}] the {(plus ? "+" : "−")} of row {row} is centred on its socket ({x}, {y}) (got {centre})");
            }
        foreach (var plus in new[] { false, true })
        {
            var (x, y) = plus ? AreaCharacterSheetPagesLayout.SkillPlus(1) : AreaCharacterSheetPagesLayout.SkillMinus(1);
            await CheckLayeredLooksAsync(tag, plus ? "skills page's +" : "skills page's −", plus ? AreaCharacterSheetPagesLayout.SkillPlusArt : AreaCharacterSheetPagesLayout.SkillMinusArt, AreaCharacterSheetPagesLayout.Groups + 2 + (plus ? 1 : 0),
                pages._round, point => pages.GetGlobalTransformWithCanvas() * point, at => pages._GuiInput(BigMotion(at)), (at, on) => pages._GuiInput(BigClick(at, on)), new Vector2(x + 14, y + 15), frames, require);
        }
    }

    /// <summary>
    /// ARC-UI-5671: the options window over the synthetic kit: every control's plate and both its arrows are the kit's, at the art's places, on each page; the first control's two arrows are read in the three looks. With
    /// <paramref name="withoutPart"/> (a set lacking the named part) the page draws no plate and no arrow of the kit; <paramref name="restore"/> brings the whole set back.
    /// </summary>
    private async Task CheckKitOptionsControlsAsync(string tag, AreaMenuArtView view, Action<string>? withoutPart, Action restore, Func<int, Task> frames, Action<bool, string> require)
    {
        async Task<Color> PlateAsync()
        {
            view.QueueRedraw();
            await frames(3);
            using var shot = GetViewport().GetTexture().GetImage();
            var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
            // A point of the first plate's border: no label, bar, value or arrow lies there.
            var at = view.GetGlobalTransformWithCanvas() * new Vector2(view._drawnPlaces[0].X + 4, view._drawnPlaces[0].Y + 53) * ratio;
            return shot.GetPixel(Math.Clamp((int)at.X, 0, shot.GetWidth() - 1), Math.Clamp((int)at.Y, 0, shot.GetHeight() - 1));
        }
        foreach (var page in new[] { AreaOptionsPage.Video, AreaOptionsPage.Sound, AreaOptionsPage.Controls, AreaOptionsPage.Gamepad, AreaOptionsPage.Game })
        {
            ShowOptionsPageForSmoke(page, require);
            var plate = await PlateAsync();
            var parts = view._rings.PartsForSelfTest();
            require(view._kitControls && Near(plate, KitFace), $"[{tag}] the {page} page's plates are the kit's (got {plate})");
            require(view._controls.Count > 0 && parts.Count == view._arrows.Count && parts.Count == 2 * view._controls.Count, $"[{tag}] every arrow of the {view._controls.Count} controls of the {page} page is the kit's (got {parts.Count})");
            for (var i = 0; i < parts.Count; i++)
                require(parts[i].Rect == new Rect2(view._arrows[i].X, view._arrows[i].Y, view._arrows[i].Width, view._arrows[i].Height), $"[{tag}] arrow {i} of the {page} page is drawn over its hit area (got {parts[i].Rect})");
        }
        for (var i = 0; i < 2; i++)
            await CheckLayeredLooksAsync(tag, i == 0 ? "options' left arrow" : "options' right arrow", i == 0 ? AreaMenuArtLayout.LessArt : AreaMenuArtLayout.MoreArt, i, view._rings, point => view.GetGlobalTransformWithCanvas() * point,
                at => view._GuiInput(BigMotion(at)), (at, on) => view._GuiInput(BigClick(at, on)), new Vector2(view._arrows[i].X + 14, view._arrows[i].Y + 15), frames, require);
        if (withoutPart is null) return;
        foreach (var gone in new[] { "hardware.optionslider", "hardware.optionmultichoice", "glyph.sldrbutt_l_arrow", "plate.sldrbutt_r_arrow_hover", "plate.sldrbutt_l_arrow_pressed" })
        {
            withoutPart(gone);
            var plate = await PlateAsync();
            require(!view._kitControls && view._rings.PartsForSelfTest().Count == 0 && !Near(plate, KitFace), $"[{tag}] without {gone} the options page keeps its old plates and its old arrows (plate {plate}, kit arrows {view._rings.PartsForSelfTest().Count})");
        }
        restore();
        await PlateAsync();
        require(view._kitControls, $"[{tag}] the whole set back, the options page is the kit's again");
    }

    /// <summary>Shows a page of the open options window by its button.</summary>
    private void ShowOptionsPageForSmoke(AreaOptionsPage page, Action<bool, string> require)
    {
        var index = _mainMenu!.Shown.ToList().FindIndex(button => button.Role == AreaMenuRole.OptionsPage && button.Page == page);
        require(index >= 0, $"the options window offers the page {page}");
        MainMenuCommand(() => _mainMenu.Activate(index));
        require(_mainMenu.Page == page, $"the options window shows the page {page}");
    }

    /// <summary>The picture target of one button: the original's frame, the HD pack's frame ("now"), the kit's layers ("after") and the kit's layers over the round-part shadow of the rule ("shadow", the choice of #3324).</summary>
    private static BigButtonTarget LayeredTarget(string window, string name, int art, (int X, int Y) place, Control view, AreaKitRoundPartsLayer layer, IReadOnlyCollection<int> arts, Func<int, Task> frames, Action<bool, string> require)
    {
        var part = AreaKitRoundParts.Of(art)!.Value;
        return new BigButtonTarget(window, name, art, new Rect2(place.X, place.Y, part.Width, part.Height), point => view.GetGlobalTransformWithCanvas() * point, at => view._GuiInput(BigMotion(at)), (at, on) => view._GuiInput(BigClick(at, on)), view.QueueRedraw)
        {
            Looks = ["after", "shadow", "now", "original"], OtherArts = [.. arts], Margin = 14,
            Posed = async look =>
            {
                if (look == "original") return;
                require(layer._shown.Contains(art) == (look != "now"), $"the {window}'s {name} is {(look == "now" ? "the art's own frame" : "the kit's layers")} in the look {look}");
                if (look != "shadow") return;
                // A view that redraws in between has the table's parts again, so the shadow is put back until the picture's frame holds it.
                bool Cast() => layer.ShadowsForSelfTest().Any(shadow => shadow.Art == art);
                async Task PutAsync() { layer.CastShadowsForSelfTest(arts); await frames(2); }
                await PutAsync();
                for (long until = 0; !Cast() && SmokeWaiting(ref until);) await PutAsync();
                require(Cast(), $"the {window}'s {name} casts the shadow of the choice");
            },
        };
    }

    /// <summary>
    /// The variant "skillsigns" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS), with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE: the plus and minus of the skills page's second row at each size of ARC_STEAMWOVEN_SIZES, in the looks of
    /// <see cref="LayeredTarget"/>, and the whole window.
    /// </summary>
    private async Task CaptureSkillSignsAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && _areaSession is not null, "the variant skillsigns needs ARC_STEAMWOVEN_BIGBUTTONS=1 and a session");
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
                OpenSheet();
                await frames(5);
                require(SheetOpen, "the sheet opened");
                var pages = _sheetPanel!._artView!.Pages;
                _sheetPanel.SelectTabForSelfTest(AreaSheetTab.Skills);
                await frames(4);
                int[] arts = [AreaCharacterSheetPagesLayout.SkillPlusArt, AreaCharacterSheetPagesLayout.SkillMinusArt];
                foreach (var plus in new[] { true, false })
                    await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, LayeredTarget("skills", plus ? "plus" : "minus", plus ? arts[0] : arts[1], plus ? AreaCharacterSheetPagesLayout.SkillPlus(1) : AreaCharacterSheetPagesLayout.SkillMinus(1),
                        pages, pages._round, arts, frames, require), frames, require, whole: true);
                EndSheet();
                await frames(3);
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }

    /// <summary>
    /// ARC-UI-5671: the options window at one size, with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE: the first control's two arrows on the Game page (a list's plate) and on the Video page (a slider's) in the looks of
    /// <see cref="LayeredTarget"/> ("now" = the old plate with the old arrow), and each of the three pages whole.
    /// </summary>
    private async Task CaptureOptionsControlsAsync(Vector2I size, AreaMenuArtView view, Func<int, Task> frames, Action<bool, string> require)
    {
        int[] arts = [.. SteamwovenKitTable.OptionArrowArts, .. SteamwovenKitTable.OptionPlateArts];
        foreach (var page in new[] { AreaOptionsPage.Video, AreaOptionsPage.Sound, AreaOptionsPage.Game })
        {
            ShowOptionsPageForSmoke(page, require);
            await frames(3);
            for (var i = 0; i < (page == AreaOptionsPage.Sound ? 1 : 2); i++)
            {
                var target = LayeredTarget("options" + page.ToString().ToLowerInvariant(), i == 0 ? "less" : "more", SteamwovenKitTable.OptionArrowArts[i], (view._arrows[i].X, view._arrows[i].Y), view, view._rings, arts, frames, require);
                await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, null, target with { Redraw = () => { view.Place(); view.QueueRedraw(); } }, frames, require, page == AreaOptionsPage.Sound ? ["idle"] : null, whole: i == 0);
            }
        }
    }
}
