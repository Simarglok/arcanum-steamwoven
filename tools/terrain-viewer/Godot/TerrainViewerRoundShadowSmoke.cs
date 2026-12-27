using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private static IEnumerable<AreaKitRoundPartsLayer> RoundPartLayers(Node from)
    {
        if (from is AreaKitRoundPartsLayer layer && layer.IsVisibleInTree()) yield return layer;
        foreach (var child in from.GetChildren())
            foreach (var found in RoundPartLayers(child)) yield return found;
    }

    /// <summary>
    /// Every round part drawn under <paramref name="from"/> casts its own shadow (<c>AreaKitRoundParts.OwnShadows</c>) or the shared one: the offset 13/3.6 and the sigma 16/3.6 units of a part 23.5 units across in proportion to its cut's diameter, and none under a socket dome or a part whose table row says so.
    /// <paramref name="arts"/> are the arts that must cast one here.
    /// </summary>
    private static void RequireRoundPartShadows(string tag, string name, Node from, Action<bool, string> require, params int[] arts)
    {
        var cast = new HashSet<int>();
        foreach (var layer in RoundPartLayers(from))
            foreach (var (art, offset, sigma) in layer.ShadowsForSelfTest())
            {
                var part = AreaKitRoundParts.Of(art);
                require(part is { Shadowless: false } && !AreaKitRoundParts.IsSocketDome(art), $"[{tag}] the {name} casts no shadow under art {art}");
                var diameters = 2f * part!.Value.CutRadius / 23.5f;
                var (wantedOffset, wantedSigma) = part.Value.Own is { } own ? (own.Offset, own.Sigma) : (13f / 3.6f * diameters, 16f / 3.6f * diameters);
                require(Math.Abs(offset - wantedOffset) < 1e-3f && Math.Abs(sigma - wantedSigma) < 1e-3f, $"[{tag}] the {name}'s shadow under art {art}, {2f * part.Value.CutRadius:F2} units across, is {wantedOffset:F3}, {wantedSigma:F3} (offset {offset:F3}, sigma {sigma:F3})");
                cast.Add(art);
            }
        require(arts.All(cast.Contains), $"[{tag}] the {name} casts the round-part shadow under {string.Join(",", arts)} (got {string.Join(",", cast.Order())})");
    }

    /// <summary>ARC-UI-3348: the target of a button that a view draws through a round-part layer; "now" is the kit's face with the one shadow of before the rule. <paramref name="view"/> takes the pointer in its own coordinates, <paramref name="scale"/> of them to the unit.</summary>
    private static BigButtonTarget RoundShadowTarget(string window, string name, int art, (int X, int Y) place, Control view, AreaKitRoundPartsLayer layer, Func<int, Task> frames, Action<bool, string> require, Action? redraw = null, Func<float>? scale = null,
        Action<Vector2>? hover = null, Action<Vector2, bool>? press = null)
    {
        var part = AreaKitRoundParts.Of(art)!.Value;
        float Scale() => scale?.Invoke() ?? 1f;
        return new BigButtonTarget(window, name, art, new Rect2(place.X, place.Y, part.Width, part.Height), point => view.GetGlobalTransformWithCanvas() * (point * Scale()),
            hover ?? (at => view._GuiInput(BigMotion(at * Scale()))), press ?? ((at, on) => view._GuiInput(BigClick(at * Scale(), on))), redraw ?? view.QueueRedraw)
        {
            KitFaceNow = true, Margin = (int)MathF.Ceiling(1.1f * part.CutRadius),   // the offset and two sigma
            Posed = async look =>
            {
                if (look == "original") return;
                require(layer.ShadowsForSelfTest().Any(shadow => shadow.Art == art) != part.Shadowless, $"the {window}'s {name} casts {(part.Shadowless ? "no" : "the")} round-part shadow in the look {look}");
                if (look != "now" || part.Shadowless) return;
                // A view that redraws in between has the rule's shadows again, so the old one is put back until the picture's frame holds it.
                bool Held() => layer.ShadowsForSelfTest().All(shadow => shadow.Offset == AreaKitRoundParts.BaseShadowOffset);
                async Task PutAsync() { layer.UseOneShadowForSelfTest(AreaKitRoundParts.BaseShadowOffset, AreaKitRoundParts.BaseShadowSigma); await frames(2); }
                await PutAsync();
                for (long until = 0; !Held() && SmokeWaiting(ref until);) await PutAsync();
                require(Held(), $"the {window} holds the one shadow of before the rule");
            },
        };
    }

    /// <summary>
    /// ARC-UI-3348: the variant "roundshadow" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): one button of every size that casts the round-part shadow, at each size of ARC_STEAMWOVEN_SIZES, in the three looks of <see cref="CaptureBigButtonStatesAsync"/>
    /// ("now": the kit with the one shadow of before the rule) and the whole window, with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE. The menu strips' Back 323 is captured by the menu stage (<see cref="CaptureMenuRoundShadowAsync"/>).
    /// </summary>
    private async Task CaptureRoundShadowLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && _areaSession is not null, "the variant roundshadow needs ARC_STEAMWOVEN_BIGBUTTONS=1 and a session");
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
                var tag = $"kit-{size.X}x{size.Y}";
                Task Take(BigButtonTarget target) => CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, whole: true);

                OpenSheet();
                await frames(5);
                require(SheetOpen, "the sheet opened");
                var sheet = _sheetPanel!._artView!;
                // A press selects the tab, so the first one is selected again for the next look.
                async Task Page(AreaSheetTab tab, string name, int art, (int X, int Y) place, (int X, int Y) first, Control pages, AreaKitRoundPartsLayer layer)
                {
                    _sheetPanel.SelectTabForSelfTest(tab);
                    await frames(4);
                    void Click(Vector2 at, bool on)
                    {
                        pages._GuiInput(BigClick(at, on));
                        if (on) return;
                        var other = new Vector2(first.X + 12, first.Y + 12);
                        pages._GuiInput(BigClick(other, true)); pages._GuiInput(BigClick(other, false));
                    }
                    await Take(RoundShadowTarget(name, name == "spells" ? "college" : "tab", art, place, pages, layer, frames, require, press: Click));
                }
                await Page(AreaSheetTab.Spells, "spells", AreaCharacterSheetSpellsLayout.CollegeArt(1), AreaCharacterSheetSpellsLayout.CollegeTab(1), AreaCharacterSheetSpellsLayout.CollegeTab(0), sheet.Spells, sheet.Spells._round);
                await Page(AreaSheetTab.Skills, "skills", AreaCharacterSheetPagesLayout.GroupTabArtBase + 1, AreaCharacterSheetPagesLayout.GroupTab(1), AreaCharacterSheetPagesLayout.GroupTab(0), sheet.Pages, sheet.Pages._round);
                await Page(AreaSheetTab.Tech, "tech", AreaCharacterSheetPagesLayout.DisciplineArtBase + 3, AreaCharacterSheetPagesLayout.DisciplineTab(3), AreaCharacterSheetPagesLayout.DisciplineTab(0), sheet.Pages, sheet.Pages._round);
                EndSheet();
                await frames(3);

                OpenInventory();
                await frames(6);
                require(InventoryOpen && _inventoryPanel?._area is not null, "the inventory opened");
                var area = _inventoryPanel!._area!;
                await Take(RoundShadowTarget("inventory", "arrange", AreaInventoryArtLayout.ArrangeArt, AreaInventoryArtLayout.ArrangeButton, area, area._rings, frames, require, scale: () => area._scale));
                EndInventory();
                await frames(3);

                OpenWorldMap();
                await frames(5);
                require(WorldMapOpen && _worldMapPanel?._artView is not null, "the world map opened");
                var map = _worldMapPanel!._artView!;
                map._travelShownForSelfTest = true;
                try
                {
                    map.SetKind(AreaWorldMapKind.Map); map.Redraw();
                    await frames(3);
                    foreach (var (button, name) in new[] { (AreaWorldMapArtButton.Travel, "travel"), (AreaWorldMapArtButton.Compass, "compass") })
                    {
                        var (art, x, y) = AreaWorldMapArtLayout.Button(button);
                        await Take(RoundShadowTarget("map", name, art, (x, y), map, map._rings, frames, require, redraw: map.Redraw, hover: map.PointerForSelfTest, press: (at, on) => map.LeftForSelfTest(at, on)));
                    }
                }
                finally { map._travelShownForSelfTest = null; CloseWorldMapByPlayer(); }
                await frames(3);

                // The quantity pane and the dialog box stand over a state the smoke has not, so each is a view of the check's own, bound with the original's arts, in the strip and in the middle of the screen as the game puts them.
                var pane = new AreaQuantityPaneView();
                panel.AddPart(AreaBarStrip.Bottom, pane);
                var dialogs = new CanvasLayer { Name = "RoundShadowDialog", Layer = 60 };
                AddChild(dialogs);
                try
                {
                    void Bind() => pane.Bind(new(Art(QuantityPaneRules.BackgroundArt)?.FirstOrDefault(), [.. QuantityPaneRules.Buttons.Select(button => Art(button.Art))], null));
                    Bind();
                    var all = QuantityPaneRules.Buttons.Single(button => button.Art == 299);
                    var rect = pane.GetNode<TextureRect>("QuantityAll");
                    var over = false;
                    void Hover(Vector2 at)
                    {
                        var now = new Rect2(all.X, all.Y - AreaGameBarLayout.BottomTop, 23, 23).HasPoint(at);
                        if (now == over) return;
                        over = now;
                        rect.EmitSignal(now ? Control.SignalName.MouseEntered : Control.SignalName.MouseExited);
                    }
                    await Take(RoundShadowTarget("quantity", "all", 299, (all.X, all.Y - AreaGameBarLayout.BottomTop), pane, pane._rings, frames, require, redraw: Bind, hover: Hover,
                        press: (at, on) => rect.EmitSignal(Control.SignalName.GuiInput, BigClick(at - rect.Position, on))));
                    pane.Visible = false;

                    require(DialogBoxArt() is not null, "the dialog box art loads");
                    var dialog = new AreaDialogBoxView();
                    dialogs.AddChild(dialog);
                    dialog.SetArt(DialogBoxArt()!);
                    dialog.Show("?", AreaDialogBoxKind.YesNo, (0, 0));
                    void Stand()
                    {
                        var screen = dialog.GetViewportRect().Size;
                        var unit = screen.Y / 600f;
                        dialog.Scale = new Vector2(unit, unit);
                        dialog.Position = ((screen - new Vector2(AreaDialogBoxLayout.Width, AreaDialogBoxLayout.Height) * unit) / 2).Floor();
                        dialog.QueueRedraw();
                    }
                    var accept = AreaDialogBoxLayout.Buttons(AreaDialogBoxKind.YesNo).Single(button => button.Yes);
                    await Take(RoundShadowTarget("dialog", "accept", accept.Art, (accept.X, accept.Y), dialog, dialog._rings, frames, require, redraw: Stand));
                }
                finally { pane.QueueFree(); dialogs.QueueFree(); }
                await frames(3);
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }

    /// <summary>ARC-UI-3348: the menu strips' Back 323 on the new character screen, in the looks and states of <see cref="RoundShadowTarget"/>, with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE.</summary>
    private Task CaptureMenuRoundShadowAsync(Vector2I size, AreaNewCharacterArtView view, Func<int, Task> frames, Action<bool, string> require)
    {
        var (art, x, y) = AreaNewCharacterArtLayout.Button(AreaNewCharacterArtButton.Cancel);
        return CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, null, RoundShadowTarget("newcharacter", "back", art, (x, y), view, view._rings, frames, require, redraw: () => { view.Place(); view.QueueRedraw(); }), frames, require, whole: true);
    }
}
