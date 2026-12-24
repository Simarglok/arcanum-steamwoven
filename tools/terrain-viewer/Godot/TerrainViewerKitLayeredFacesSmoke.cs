using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-5666 (#3323): the round buttons whose kit face is layers (SteamwovenKitTable.LayeredFaces): the skills page's plus and minus (624, 625).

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
}
