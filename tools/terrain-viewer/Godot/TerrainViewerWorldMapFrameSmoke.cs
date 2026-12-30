using System.Linq;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-6769: the set holds the pressed face (the lamp lit) of the Zoom and Whole map buttons; a missing one would show the idle face without a word (<see cref="AreaKitFlatFaces.Face"/>).</summary>
    private static void RequireMapButtonsLit(string tag, AreaWorldMapArtView view, Action<bool, string> require)
    {
        var viewport = view.GetViewportRect().Size;
        foreach (var art in new[] { AreaWorldMapArtLayout.ZoomArt, AreaWorldMapArtLayout.WholeArt })
            require(AreaKitFlatFaces.Face(art, 1, viewport) is { } pressed && !ReferenceEquals(pressed, AreaKitFlatFaces.Face(art, 0, viewport)), $"[{tag}] the set holds the pressed face of the map button {art}");
    }

    /// <summary>ARC-UI-3112: the step, in window units, at which a letter's red paint in the frame's picture is sampled; an edge of the paint may lie off its box by this step and one device pixel.</summary>
    private const double CompassInkStep = 0.25;

    /// <summary>The boxes, in window units, of the red pixels of the letters painted in art 138.</summary>
    private static readonly IReadOnlyDictionary<string, (double X0, double Y0, double X1, double Y1)> CompassLetterBoxes =
        new Dictionary<string, (double, double, double, double)> { ["N"] = (724, 32, 731, 41), ["W"] = (689, 70, 699, 79), ["E"] = (759, 70, 763, 79), ["S"] = (726, 105, 730, 114) };

    /// <summary>
    /// ARC-UI-2932, ARC-UI-3112: the variant "worldmap" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): the map window alone, in its three views with a route and the readouts, at each size of ARC_STEAMWOVEN_SIZES, over the kit the run was
    /// given (look <c>kit</c>) and with the HD option off (<c>original</c>, captured and not judged). Over the kit both readouts stand in black wells with a gilt line round them and each of the letters N E S W is sunk into its badge at the original's place.
    /// With ARC_AREA_BAR_CAPTURE=PREFIX the pictures are PREFIX-hud-steamwoven-worldmap-WxH-LOOK-VIEW.png.
    /// </summary>
    private async Task CheckWorldMapFrameLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        var (hudWasShown, savedHd) = (_hud?.Visible ?? false, _gameSettings.HdInterface);
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var look in new[] { "kit", "original" })
            {
                require(look != "kit" || SteamwovenKitStore.Root is not null, "the variant worldmap judges the kit's frame: give the run a kit (ARC_STEAMWOVEN_KIT)");
                _gameSettings = _gameSettings with { HdInterface = look != "original" };
                SyncInterfaceHd();
                foreach (var size in SteamwovenSizes())
                {
                    window.ContentScaleSize = size;
                    await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                    for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                    panel.Relayout();
                    await CheckWorldMapFrameAsync($"worldmap-{size.X}x{size.Y}-{look}", look == "kit", frames, require);
                }
            }
        }
        finally
        {
            if (WorldMapOpen) CloseWorldMapByPlayer();
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd();
            if (_hud is not null) _hud.Visible = hudWasShown;
            panel.Relayout();
            await frames(3);
        }
        GD.Print("ARC-UI-2932 native-smoke worldmap-frame PASS");
    }

    private async Task CheckWorldMapFrameAsync(string tag, bool kit, Func<int, Task> frames, Action<bool, string> require)
    {
        for (long until = 0; !WorldMapOpen && SmokeWaiting(ref until);) { OpenWorldMap(); await frames(2); }
        require(WorldMapOpen && _worldMapPanel?._artView is not null && _worldMap is not null && _areaSession is not null, $"[{tag}] the world map opens ({_worldMapStatus})");
        var (view, own, session) = (_worldMapPanel!._artView!, _worldMap!, _areaSession!);
        for (long until = 0; kit && !view.KitBackgroundShown && SmokeWaiting(ref until);) await frames(1);
        require(view.KitBackgroundShown == kit, $"[{tag}] the window stands on the kit's frame in the look kit alone");
        var town = view._town;
        // The first place of the picture's inner part from which a leg of about 70 pixels goes through: the party of the check stands there, the session's own map is not touched.
        var data = own.Data;
        AreaWorldMap? routed = null;
        foreach (var place in Enumerable.Range(1, data.TravelAreas.Count - 1).Select(area => WorldTravelGeometry.Pixel(data.TravelAreas[area].Location, data.Width)).Where(at => Math.Min(at.X, at.Y) > 300 && Math.Max(at.X, at.Y) < 1700))
        {
            routed = new AreaWorldMap(data, session, WorldTravelGeometry.Location(place, data.Width));
            foreach (var (dx, dy) in new[] { (70, 30), (-70, 30), (60, 60), (-60, 60), (0, 70), (50, 20), (-50, 20) })
                if (routed.Waypoints.Count == 0) routed.AddWaypoint(new WorldMapPixel(place.X + dx, place.Y + dy));
            if (routed.Waypoints.Count > 0) break;
        }
        require(routed is { Waypoints.Count: > 0 }, $"[{tag}] the check's map holds a route");
        var map = routed!;
        try
        {
            view.Open(map, session.IsAreaKnown, town);
            foreach (var (kind, name) in new[] { (AreaWorldMapKind.Map, "map"), (AreaWorldMapKind.Continent, "continent"), (AreaWorldMapKind.Town, "town") })
            {
                if (kind == AreaWorldMapKind.Town && !view.HasTown) { GD.Print($"ARC-UI-2932 {tag} no town map here (not captured)"); continue; }
                view.SetKind(kind);
                if (kind == AreaWorldMapKind.Map)
                {
                    var end = AreaWorldMapArtLayout.ToWindow(map.Waypoints[^1].Pixel.X, map.Waypoints[^1].Pixel.Y, view.Offset);
                    view.PointerForSelfTest(new Vector2(end.X, end.Y));
                }
                view.Redraw();
                await frames(6);
                await WaitFramesResampledAsync(frames);
                await CaptureHudAsync($"steamwoven-{tag}-{name}", frames);
                if (!kit)
                {
                    require(view._faces._items.Length == 0, $"[{tag}] without the kit the {name} view draws the Zoom and Whole map buttons from their arts");
                    continue;
                }
                RequireLensPlace(tag, name, view, require);
                require(view._coverFromKit, $"[{tag}] the {name} view's brass cover is the kit's part");
                var flat = view._faces._items.Select(item => item.Art).Order();
                require(flat.SequenceEqual([AreaWorldMapArtLayout.ZoomArt, AreaWorldMapArtLayout.WholeArt]), $"[{tag}] the {name} view draws the Zoom and Whole map buttons from the kit (from the kit {string.Join(",", flat)})");
                RequireMapButtonsLit(tag, view, require);
                require(view.ReadoutForSelfTest() is not null, $"[{tag}] the {name} view writes the readouts");
                using var image = GetViewport().GetTexture().GetImage();
                Color Pixel(double x, double y) { var at = view.WindowPointForSelfTest(x, y); return image.GetPixel(Math.Clamp((int)at.X, 0, image.GetWidth() - 1), Math.Clamp((int)at.Y, 0, image.GetHeight() - 1)); }
                RequireCoverJoin(tag, name, view, image, require);
                foreach (var (box, which) in new[] { (AreaWorldMapArtLayout.ReadoutWest, "west"), (AreaWorldMapArtLayout.ReadoutSouth, "south") })
                {
                    var middle = box.Y + box.Height / 2.0;
                    var (left, right, line) = (Pixel(690, middle), Pixel(box.X + box.Width + 3, middle), Pixel(681, middle));
                    require(left.V < 0.03f && right.V < 0.03f, $"[{tag}] the {which} readout stands in a black well (left of it {left}, right of it {right})");
                    require(line.R > 0.25f && line.R > line.B * 1.4f, $"[{tag}] a gilt line closes the {which} well (got {line})");
                }
                // The frame's own letters, sunk into the badges: the red paint stands where art 138 has it, and the wall at its left is dark.
                foreach (var (letter, (x0, y0, x1, y1)) in CompassLetterBoxes)
                {
                    var ink = new List<(double X, double Y)>();
                    for (var y = y0 - 2; y <= y1 + 2; y += CompassInkStep)
                        for (var x = x0 - 1.5; x <= x1 + 1.5; x += CompassInkStep)
                            if (Pixel(x, y) is var c && c.R > c.G * 2.8f && c.R > 0.25f) ink.Add((x, y));
                    require(ink.Count > 40, $"[{tag}] the letter {letter} is red on its badge ({ink.Count} samples of paint)");
                    var allowed = CompassInkStep + 1 / (view.WindowPointForSelfTest(1, 0).X - view.WindowPointForSelfTest(0, 0).X);
                    var off = new[] { ink.Min(at => at.X) - x0, ink.Min(at => at.Y) - y0, ink.Max(at => at.X) - x1, ink.Max(at => at.Y) - y1 };
                    if (kind == AreaWorldMapKind.Map) GD.Print($"ARC-UI-2932 {tag} letter {letter} paint off the original's box by ({string.Join(", ", off.Select(v => v.ToString("F2")))}) units");
                    require(off.All(v => Math.Abs(v) <= allowed), $"[{tag}] the letter {letter} stands in the original's box within {allowed:F2} unit (off {string.Join(", ", off.Select(v => v.ToString("F2")))})");
                }
                var (wall, metal) = (Pixel(758.6, 73), Pixel(757, 73));
                require(wall.V < metal.V * 0.75f, $"[{tag}] the cut of the letter E is dark at its left (wall {wall}, metal {metal})");
            }
            if (kit)
            {
                view.SetKind(AreaWorldMapKind.Map);
                require(map.Start() == AreaWorldMapRefusal.None, $"[{tag}] the check's journey starts");
                await frames(4);
                await CaptureHudAsync($"steamwoven-{tag}-travel", frames);
                require(view.LensFrozen && !_worldMapPanel!.RoundViewShown, $"[{tag}] the journey blackens the lens");
                using (var image = GetViewport().GetTexture().GetImage())
                    foreach (var (x, y) in new[] { (69.5, 67.5), (69.5, 27.0), (69.5, 108.0), (29.0, 67.5), (110.0, 67.5) })
                    {
                        var at = view.WindowPointForSelfTest(x, y);
                        var c = image.GetPixel((int)at.X, (int)at.Y);
                        require(c.V < 0.03f, $"[{tag}] the travel lens is black at window ({x}, {y}) (got {c})");
                    }
                map.Cancel();
            }
        }
        finally
        {
            view.Open(own, session.IsAreaKnown, town);
            CloseWorldMapByPlayer();
            await frames(4);
        }
        if (kit) await CheckWorldMapLensClickAsync(tag, frames, require);
    }

    /// <summary>
    /// The bracket under the map is one piece of metal: its upper half is the live cover, its lower half the window's background, and they meet at unit row 376. A row that stands out from the two rows beside it, averaged over the two brass
    /// capsules, may not do so more at the join than the rows a little above and below do.
    /// </summary>
    private static void RequireCoverJoin(string tag, string name, AreaWorldMapArtView view, Image image, Action<bool, string> require)
    {
        const int Beside = 5;
        var join = (int)Math.Round(view.WindowPointForSelfTest(0, 376).Y);
        var columns = new[] { (From: 304.0, To: 358.0), (From: 436.0, To: 490.0) }
            .SelectMany(part => { var (a, b) = ((int)view.WindowPointForSelfTest(part.From, 0).X, (int)view.WindowPointForSelfTest(part.To, 0).X); return Enumerable.Range(a, b - a); }).ToArray();
        double Light(int x, int y) => image.GetPixel(x, y) is var c ? (.299 * c.R + .587 * c.G + .114 * c.B) * 255 : 0;
        double StandsOut(int y) => Math.Abs(columns.Average(x => Light(x, y) - (Light(x, y - 1) + Light(x, y + 1)) / 2));
        var at = Math.Max(StandsOut(join - 1), StandsOut(join));
        var beside = Enumerable.Range(2, Beside).SelectMany(off => new[] { StandsOut(join - 1 - off), StandsOut(join + off) }).Max();
        GD.Print($"{tag} {name} view: a row at the cover's lower edge stands out by {at:F2} of 255, the rows beside it by up to {beside:F2}");
        require(at <= beside + .5, $"[{tag}] the {name} view's brass cover joins the frame's bracket without a line (the join stands out by {at:F2} of 255, the rows beside it by up to {beside:F2})");
    }

    /// <summary>The live lens stands on the ring the original paints in art 138: its square's corner at (25, 24) of the window, 89 units wide.</summary>
    private static void RequireLensPlace(string tag, string name, AreaWorldMapArtView view, Action<bool, string> require)
    {
        var (from, to) = (view.WindowPointForSelfTest(25, 24), view.WindowPointForSelfTest(114, 113));
        var shown = AreaRoundView.VisibleRects();
        require(shown.Count == 1 && shown[0].Position.DistanceTo(from) < 1.5f && shown[0].End.DistanceTo(to) < 1.5f, $"[{tag}] the {name} view's lens stands at (25, 24) of the window (expected {from} to {to}, got {string.Join(", ", shown)})");
    }

    /// <summary>A left click in the lens at its place closes the window; one on the wood left of it, inside the kit's former common place (11, 9), does not.</summary>
    private async Task CheckWorldMapLensClickAsync(string tag, Func<int, Task> frames, Action<bool, string> require)
    {
        for (long until = 0; !WorldMapOpen && SmokeWaiting(ref until);) { OpenWorldMap(); await frames(2); }
        var view = _worldMapPanel!._artView!;
        for (long until = 0; !view.KitBackgroundShown && SmokeWaiting(ref until);) await frames(1);
        await frames(2);
        // No frame runs between a press and its release (ARC-UI-3902).
        void Click(double x, double y)
        {
            var at = view.WindowPointForSelfTest(x, y);
            foreach (var pressed in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 }, inLocalCoords: true);
        }
        Click(18, 50); await frames(2);
        require(WorldMapOpen, $"[{tag}] a click on the wood left of the lens leaves the map open");
        Click(69.5, 105); await frames(2);
        require(!WorldMapOpen, $"[{tag}] a click in the lower part of the lens closes the map");
    }
}
