using System.Text.Json;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-5204 (#3271): the per-state pictures of the big round buttons the kit smoke wires into the windows (the world map's Travel 813 and compass 139, the loot window's Take all 808). With ARC_STEAMWOVEN_BIGBUTTONS=1 and
    // ARC_AREA_BAR_CAPTURE=PREFIX each button is captured in three looks (the original's own art with the HD option off in the centred composition, "now" = the HD pack's frame (the kit's face left out), "after" = the kit's face) and in
    // three states (idle, hover, pressed): a crop of the button's art box with an 8 unit margin, PREFIX-big-TAG-NAME-LOOK-STATE.png, and its box in a JSON beside it (px per unit and the art box in the crop).
    private static bool BigButtonsOn => System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_BIGBUTTONS") == "1" && System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is { Length: > 0 };

    private const int BigButtonMargin = 8;

    private static InputEventMouseMotion BigMotion(Vector2 at) => new() { Position = at, GlobalPosition = at };
    private static InputEventMouseButton BigClick(Vector2 at, bool pressed) => new() { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 };

    /// <summary>One big button in one window: its art, its art box in the window's units, where a unit point is in the viewport, and how the pointer reaches it (<paramref name="at"/> takes viewport points).</summary>
    private sealed record BigButtonTarget(string Window, string Name, int Art, Rect2 Units, Func<Vector2, Vector2> Viewport, Action<Vector2> Hover, Action<Vector2, bool> Press, Action Redraw)
    {
        /// <summary>ARC-UI-5368: other arts the "now" look leaves to their own frames too (a box shows another art in each state).</summary>
        internal IReadOnlyList<int> OtherArts { get; init; } = [];

        /// <summary>ARC-UI-3348: the "now" look keeps the kit's face and changes only what <see cref="Posed"/> changes.</summary>
        internal bool KitFaceNow { get; init; }

        /// <summary>The units kept round the art box in the crop.</summary>
        internal int Margin { get; init; } = BigButtonMargin;

        /// <summary>ARC-UI-5666: the looks taken; a look of another name than "now" and "original" is the kit's with what <see cref="Posed"/> changes.</summary>
        internal IReadOnlyList<string> Looks { get; init; } = ["after", "now", "original"];

        /// <summary>ARC-UI-3348: run with the look's name after the view drew the state, right before the picture.</summary>
        internal Func<string, Task>? Posed { get; init; }
    }

    private async Task CaptureBigButtonStatesAsync(string tag, Vector2I size, AreaGameBarPanel? panel, BigButtonTarget target, Func<int, Task> frames, Action<bool, string> require, string[]? states = null, bool whole = false)
    {
        // ARC-UI-5368: ARC_STEAMWOVEN_BIGBUTTONS_ONLY=REGEX captures only the buttons whose WINDOW-NAME matches.
        if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_BIGBUTTONS_ONLY") is { Length: > 0 } only && !System.Text.RegularExpressions.Regex.IsMatch($"{target.Window}-{target.Name}", only)) return;
        var capture = System.IO.Path.GetFullPath(System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE")!);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(capture)!);
        var window = GetWindow();
        var (savedHd, savedSuspended) = (_gameSettings.HdInterface, SteamwovenHud.Suspended);
        var (savedMode, savedAspect, savedContentSize, savedContentFactor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var rows = new List<Dictionary<string, object>>();
        async Task SetLookAsync(string look)
        {
            var original = look == "original";
            AreaKitRingFaces.SuppressedForSelfTest.Clear();
            AreaKitFlatFaces.SuppressedForSelfTest.Clear();
            if (look == "now" && !target.KitFaceNow) { AreaKitRingFaces.SuppressedForSelfTest.UnionWith([target.Art, .. target.OtherArts]); AreaKitFlatFaces.SuppressedForSelfTest.UnionWith([target.Art, .. target.OtherArts]); }
            _gameSettings = _gameSettings with { HdInterface = !original };
            SteamwovenHud.Suspended = original ? false : savedSuspended;
            SyncInterfaceHd();
            if (original)
            {
                _composition._forced = true; _composition._target = size;
                var (width, height) = OriginalComposition.VirtualSize(size.X, size.Y);
                SyncComposition();
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != new Vector2I(width, height) && SmokeWaiting(ref until);) { SyncComposition(); await frames(1); }
                require((Vector2I)window.GetVisibleRect().Size == new Vector2I(width, height), $"[{tag}] the original look's viewport is {width}x{height}, got {window.GetVisibleRect().Size}");
            }
            else
            {
                _composition._forced = null; _composition._target = null;
                SyncComposition();
                window.ContentScaleMode = savedMode; window.ContentScaleAspect = savedAspect; window.ContentScaleSize = savedContentSize; window.ContentScaleFactor = savedContentFactor;
                await frames(2);
            }
            panel?.Relayout();
            target.Redraw();
            await WaitFramesResampledAsync(frames);
            target.Redraw();
            await frames(3);
        }
        try
        {
            foreach (var look in target.Looks)
            {
                await SetLookAsync(look);
                var centre = target.Units.GetCenter();
                var away = new Vector2(target.Units.Position.X - 40, target.Units.Position.Y - 40);
                var held = false;
                foreach (var state in states ?? ["idle", "hover", "pressed"])
                {
                    if (held) { target.Press(away, false); held = false; }
                    target.Hover(state == "idle" ? away : centre);
                    if (state == "pressed") { target.Press(centre, true); held = true; }
                    target.Redraw();
                    await frames(4);
                    if (target.Posed is { } posed) await posed(look);
                    using var shot = GetViewport().GetTexture().GetImage();
                    using var composed = _composition._target is { } composition && OriginalCompositionFactor > 0 ? ComposeOriginalCapture(shot, composition) : null;
                    var image = composed ?? shot;
                    // The art box in the saved picture: the viewport's points through the composition's reduction when it is on.
                    Vector2 Saved(Vector2 point)
                    {
                        if (composed is null) return point;
                        var zone = OriginalComposition.Zone(image.GetWidth(), image.GetHeight());
                        return new Vector2(zone.X + point.X * zone.Width / shot.GetWidth(), zone.Y + point.Y * zone.Height / shot.GetHeight());
                    }
                    var (a, b) = (Saved(target.Viewport(target.Units.Position)), Saved(target.Viewport(target.Units.End)));
                    var perUnit = (b.X - a.X) / target.Units.Size.X;
                    var margin = target.Margin * perUnit;
                    var crop = new Rect2I((int)Math.Floor(a.X - margin), (int)Math.Floor(a.Y - margin), (int)Math.Ceiling(b.X - a.X + 2 * margin) + 1, (int)Math.Ceiling(b.Y - a.Y + 2 * margin) + 1);
                    crop = crop.Intersection(new Rect2I(0, 0, image.GetWidth(), image.GetHeight()));
                    var name = $"{capture}-big-{tag}-{target.Window}-{target.Name}-{look}-{state}";
                    if (whole && state == "idle" && image.SavePng(name + "-whole.png") != Error.Ok) throw new InvalidOperationException("ARC-UI-5253 whole frame not saved: " + name);
                    using var part = image.GetRegion(crop);
                    if (part.SavePng(name + ".png") != Error.Ok) throw new InvalidOperationException("ARC-UI-5204 big button crop not saved: " + name);
                    rows.Add(new()
                    {
                        ["file"] = System.IO.Path.GetFileName(name) + ".png", ["window"] = target.Window, ["name"] = target.Name, ["art"] = target.Art, ["look"] = look, ["state"] = state, ["size"] = new[] { size.X, size.Y },
                        ["perUnit"] = perUnit, ["box"] = new[] { a.X - crop.Position.X, a.Y - crop.Position.Y, b.X - a.X, b.Y - a.Y }, ["crop"] = new[] { crop.Position.X, crop.Position.Y, crop.Size.X, crop.Size.Y },
                    });
                }
                if (held) target.Press(away, false);
                target.Hover(away);
            }
        }
        finally
        {
            AreaKitRingFaces.SuppressedForSelfTest.Clear();
            AreaKitFlatFaces.SuppressedForSelfTest.Clear();
            _composition._forced = null; _composition._target = null;
            SyncComposition();
            window.ContentScaleMode = savedMode; window.ContentScaleAspect = savedAspect; window.ContentScaleSize = savedContentSize; window.ContentScaleFactor = savedContentFactor;
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SteamwovenHud.Suspended = savedSuspended;
            SyncInterfaceHd();
            panel?.Relayout();
            target.Redraw();
            await frames(4);
        }
        System.IO.File.WriteAllText($"{capture}-big-{tag}-{target.Window}-{target.Name}.json", JsonSerializer.Serialize(rows));
        GD.Print($"ARC-UI-5204 big button {tag} {target.Window} {target.Name}: {rows.Count} pictures");
    }

    /// <summary>ARC-UI-5204, ARC-UI-6769: the world map's Travel, compass, Zoom and Whole map buttons, open now over the kit background: the kit's face in the layer in every state, then the three looks of each.</summary>
    private async Task CheckKitWorldMapBigButtonsAsync(string tag, Vector2I size, AreaGameBarPanel panel, AreaWorldMapArtView view, Func<int, Task> frames, Action<bool, string> require)
    {
        // The smoke's map is no start map, where the game shows no Travel button: the check shows it, as the walkable map does.
        view._travelShownForSelfTest = true;
        view.Redraw();
        await frames(3);
        try
        {
        foreach (var (button, name, art, units) in new[] { (AreaWorldMapArtButton.Travel, "travel", AreaWorldMapArtLayout.TravelArt, new Vector2(57, 57)), (AreaWorldMapArtButton.Compass, "compass", AreaWorldMapArtLayout.CompassArt, new Vector2(45, 45)),
            (AreaWorldMapArtButton.Zoom, "zoom", AreaWorldMapArtLayout.ZoomArt, new Vector2(111, 56)), (AreaWorldMapArtButton.Whole, "whole", AreaWorldMapArtLayout.WholeArt, new Vector2(106, 56)) })
        {
            if (!view.Shown(button)) { GD.Print($"ARC-UI-5204 {tag} the world map does not show the {name} button here (not captured)"); continue; }
            var (_, x, y) = AreaWorldMapArtLayout.Button(button);
            var target = new BigButtonTarget("map", name, art, new Rect2(new Vector2(x, y), units), point => view.WindowPointForSelfTest(point.X, point.Y),
                at => view.PointerForSelfTest(at), (at, on) => view.LeftForSelfTest(at, on), () => view.Redraw());
            await frames(3);
            bool FromKit() => view._rings._shown.Contains(art) || view._faces._items.Any(item => item.Art == art);
            require(FromKit(), $"[{tag}] the world map draws the {name} button (art {art}) from the kit's face (the layers show {string.Join(",", view._rings._shown.Concat(view._faces._items.Select(item => item.Art)))})");
            await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require);
            require(FromKit(), $"[{tag}] the world map's {name} button is the kit's face again after the looks");
        }
        }
        finally { view._travelShownForSelfTest = null; view.Redraw(); }
    }

    /// <summary>ARC-UI-5204: the loot window's Take all, open now over the kit background.</summary>
    private async Task CheckKitLootTakeAllAsync(string tag, Vector2I size, AreaGameBarPanel panel, AreaInventoryGridArea area, Func<int, Task> frames, Action<bool, string> require)
    {
        require(area.RingsShownForSelfTest().Contains(AreaLootArtLayout.TakeAllArt) == AreaLootArtLayout.TakeAllShown(area.Mode), $"[{tag}] the loot window's Take all is the kit's face (from the kit {string.Join(",", area.RingsShownForSelfTest())})");
        if (!AreaLootArtLayout.TakeAllShown(area.Mode)) return;
        var (x, y) = (AreaLootArtLayout.TakeAll.X, AreaLootArtLayout.TakeAll.Y);
        // The area takes pointer events in its own pixels: a frame point times its scale.
        var target = new BigButtonTarget("loot", "takeall", AreaLootArtLayout.TakeAllArt, new Rect2(x, y, 51, 50), point => area.GetGlobalTransform() * (point * area._scale),
            at => area._GuiInput(BigMotion(at * area._scale)), (at, on) => area._GuiInput(BigClick(at * area._scale, on)), () => area.QueueRedraw());
        await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require);
    }

    /// <summary>
    /// ARC-UI-5204: the magick weapon button (art 563) of the bottom strip. The smoke's hero wields no weapon that shows it, so the check puts the weapon bar's own view over the real strip (as the game does) bound with the button's frames,
    /// then takes the three looks of it. A kit face is asserted in the layer.
    /// </summary>
    private async Task CheckKitWeaponButtonAsync(string tag, Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        if (Art(Arcanum.Presentation.Hud.MagickWeaponPaneRules.ButtonArt) is not { Length: > 0 } buttonFrames) { GD.Print($"ARC-UI-5204 {tag} the weapon button's art did not read (not captured)"); return; }
        var view = new AreaWeaponBarView();
        panel.AddPartUnderMessageLog(view);
        try
        {
            view.Bind(new AreaWeaponBarLook(buttonFrames, true, null, false, []));
            await frames(4);
            var (bx, by) = (Arcanum.Presentation.Hud.MagickWeaponPaneRules.ButtonX, Arcanum.Presentation.Hud.MagickWeaponPaneRules.ButtonY - AreaGameBarLayout.BottomTop);
            require(view._rings._shown.Contains(Arcanum.Presentation.Hud.MagickWeaponPaneRules.ButtonArt), $"[{tag}] the weapon button (art 563) is the kit's face (the layer shows {string.Join(",", view._rings._shown)})");
            await MeasureRoundCentresAsync("weapon", size, frames, require, view);
            if (!BigButtonsOn) return;
            var (hover, held) = (false, false);
            var units = new Rect2(bx, by, 35, 36);
            var target = new BigButtonTarget("strip", "weapon", Arcanum.Presentation.Hud.MagickWeaponPaneRules.ButtonArt, units, point => view.GetGlobalTransform() * point,
                at => { hover = units.HasPoint(at); view.SetButtonStateForSelfTest(hover, held); }, (at, on) => { held = on && units.HasPoint(at); view.SetButtonStateForSelfTest(hover, held); }, () => view.QueueRedraw());
            await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require);
            require(view._rings._shown.Contains(Arcanum.Presentation.Hud.MagickWeaponPaneRules.ButtonArt), $"[{tag}] the weapon button is the kit's face again after the looks");
        }
        finally { view.QueueFree(); await frames(2); }
    }
}
