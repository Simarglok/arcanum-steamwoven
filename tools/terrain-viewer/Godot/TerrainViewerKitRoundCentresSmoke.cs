using System.Text.Json;
using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-4287: where the kit's round parts are DRAWN, read from the rendered frame. With ARC_STEAMWOVEN_ROUND_CENTRES=DIR every window the kit smoke opens is read: each round part is drawn as a red ring on green through its own node, cut and
    // shader, and the same ring is drawn at the part's socket by the canvas item that holds the socket (the window's kit plate, its sheet or the view itself), so both go through the engine's own transforms. The offset is the difference of the two
    // centroids, in original units. One JSON file per window and size; `tools/steamwoven_ui/checks/round_centres.py` judges them. No game art is in the pictures and none is written.
    private static string? RoundCentresFolder => System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_ROUND_CENTRES") is { Length: > 0 } folder ? folder : null;

    private const int RoundRingTexels = 6;        // texels to the unit of the synthetic ring
    private const float RoundMenuRingMaster = 258f; // the side of hardware.menu_ring in master px
    private const float RoundRingRadius = 0.62f;  // of the cut's radius: the soft ring lies whole inside the cut
    private const float RoundRingWidth = 0.09f;   // the sigma of the ring's edge, of the cut's radius
    private const float RoundProofShift = 0.25f;  // device pixels the reference is moved by to prove the resolution

    private static readonly Dictionary<AreaKitRoundParts.Part, ImageTexture> s_roundRings = [];

    /// <summary>The ring of one part: opaque, green, red on a soft circle round the part's own centre.</summary>
    private static ImageTexture RoundRing(AreaKitRoundParts.Part part)
    {
        if (s_roundRings.TryGetValue(part, out var made)) return made;
        var image = Image.CreateEmpty(part.Width * RoundRingTexels, part.Height * RoundRingTexels, false, Image.Format.Rgba8);
        for (var y = 0; y < image.GetHeight(); y++)
            for (var x = 0; x < image.GetWidth(); x++)
            {
                var (dx, dy) = ((x + .5f) / RoundRingTexels - part.Cx, (y + .5f) / RoundRingTexels - part.Cy);
                var off = (MathF.Sqrt(dx * dx + dy * dy) / part.CutRadius - RoundRingRadius) / RoundRingWidth;
                var red = MathF.Exp(-off * off / 2);
                image.SetPixel(x, y, new Color(red, 1 - red, 0));
            }
        return s_roundRings[part] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>The centroid of the red (or, for a shadow's hole, of <paramref name="weight"/>) round <paramref name="at"/> in viewport px, and its whole weight.</summary>
    private static (Vector2 Centre, float Mass) RoundCentroid(Image image, Vector2 at, float radius, Func<Color, float> weight)
    {
        double sum = 0, sx = 0, sy = 0;
        for (var y = Math.Max(0, (int)(at.Y - radius - 1)); y <= Math.Min(image.GetHeight() - 1, (int)(at.Y + radius + 1)); y++)
            for (var x = Math.Max(0, (int)(at.X - radius - 1)); x <= Math.Min(image.GetWidth() - 1, (int)(at.X + radius + 1)); x++)
            {
                if (new Vector2(x + .5f, y + .5f).DistanceTo(at) > radius) continue;
                double w = weight(image.GetPixel(x, y));
                sum += w; sx += w * (x + .5); sy += w * (y + .5);
            }
        return sum <= 0 ? (Vector2.Inf, 0) : (new Vector2((float)(sx / sum), (float)(sy / sum)), (float)sum);
    }

    // One round part of the window: its node's index, its table part in the units of its rectangle, the socket in the carrier's coordinates, the size of a unit there and on the screen, and the socket on the screen by the layout.
    private sealed record RoundPart(int Index, int Art, AreaKitRoundParts.Part Part, Rect2 Rect, Control Carrier, Vector2 Socket, Vector2 CarrierUnit, float Unit, Vector2 Screen);

    private static IEnumerable<T> VisibleNodes<T>(Node from) where T : CanvasItem
    {
        if (from is T item && item.IsVisibleInTree()) yield return item;
        foreach (var child in from.GetChildren())
            foreach (var found in VisibleNodes<T>(child)) yield return found;
    }

    /// <summary>The place in viewport px of the window point (<paramref name="x"/>, <paramref name="y"/>), in units, on the pieces of a plate as they are drawn: a piece holds its share of the plate's 2880 master px and its row's height whatever its
    /// rounded edges are. Read here from the draws and the kit's table alone, so it checks the client's own placing.</summary>
    private static Vector2 OnPlate(IEnumerable<SteamwovenKitDraw> draws, float x, float y, float top)
    {
        var widths = SteamwovenKitTable.Windows.Values.SelectMany(spec => spec.Pieces).DistinctBy(piece => piece.Part).ToDictionary(piece => piece.Part, piece => piece.MasterWidth);
        var master = 0;
        foreach (var draw in draws)
        {
            var width = widths.GetValueOrDefault(draw.PartId, 2880);
            var (left, right) = (master / 3.6f, (master + width) / 3.6f);
            master += width;
            if (x >= left && x < right) return new Vector2(draw.Rect.X + (x - left) / (right - left) * draw.Rect.Width, draw.Rect.Y + (y - top) / 400f * draw.Rect.Height);
        }
        throw new InvalidOperationException($"ARC-UI-4287: no piece of the plate holds ({x}, {y})");
    }

    /// <summary>
    /// The canvas item that draws the sockets under <paramref name="layer"/> and the way from the layer's coordinates to its own. A page's sheet and a pane's background are children beside the layer. A window's kit plate is the bar panel's, a two-strip
    /// screen's is its own (or the screen's under the window), both in pieces on whole pixels. The cup of the assemble dome and the rings of the cycle buttons are fixtures the view draws; else the view draws its own ground in its own units.
    /// </summary>
    private (Control Carrier, Func<Vector2, Vector2> To, string Kind) RoundCarrier(AreaKitRoundPartsLayer layer, int art)
    {
        var view = layer.GetParent<Control>();
        foreach (var child in view.GetChildren())
            if (child is TextureRect { Texture: not null } ground && ground.Visible && (ground is AreaKitSheetView || ground.Name == "Background")) return (ground, at => at - ground.Position, ground.Name);
        if (art == AreaSchematicWindowLayout.AssembleArt || (view is AreaInventoryGridArea && art is 757 or 758)) return (view, at => at, "fixture");
        var unit = view is AreaInventoryGridArea area ? area._scale : 1f;
        var inWindow = view is AreaInventoryGridArea;
        foreach (var screen in VisibleNodes<Control>(GetTree().Root))
        {
            var strips = screen switch { AreaNewCharacterArtView own => own._kit, AreaPremadeBrowserArtView own => own._kit, AreaSaveListArtView own => own._kit, AreaShopArtView own => own.Kit, _ => null };
            if (strips?._parts is not { } parts || (screen != view && !inWindow)) continue;
            // The top strip is 41 units high, the body 400.
            var body = parts.Select(part => part.Draw).Where(draw => draw.PartId.StartsWith("backdrop.", StringComparison.Ordinal)).ToList();
            var rings = parts.Select(part => part.Draw).Where(draw => draw.PartId == "hardware.menu_ring").OrderBy(draw => draw.Rect.X).ToList();
            // Back and Next stand in the ring laid over the strip (ARC-UI-4391): its opening is their socket.
            if (art is AreaPremadeBrowserArtLayout.BackArt or AreaPremadeBrowserArtLayout.StartArt)
            {
                var ring = art == AreaPremadeBrowserArtLayout.BackArt ? rings[0] : rings[^1];
                var opening = new Vector2(ring.Rect.X + (float)SteamwovenKitComposer.MenuRingOpeningX / RoundMenuRingMaster * ring.Rect.Width, ring.Rect.Y + (float)SteamwovenKitComposer.MenuRingOpeningY / RoundMenuRingMaster * ring.Rect.Height);
                return (screen, _ => screen.GetGlobalTransform().AffineInverse() * opening, "ring");
            }
            return (screen, at =>
            {
                var (x, y) = (at.X / unit, at.Y / unit + (inWindow ? AreaShopArtLayout.Window.Y : 0));
                return screen.GetGlobalTransform().AffineInverse() * OnPlate(body, x, y, 41);
            }, "strip");
        }
        if (view is AreaInventoryGridArea or AreaWorldMapArtView or AreaSchematicWindowView && _gameBarPanel is { _kitBackground.Count: > 0 } bars)
        {
            var piece = VisibleNodes<SteamwovenKitPieceView>(bars).Last();
            return (piece, at => piece.GetGlobalTransform().AffineInverse() * OnPlate(bars._kitBackground, at.X / unit, at.Y / unit, 0), "plate");
        }
        return (view, at => at, "view");
    }

    /// <summary>The world map's Travel and compass buttons: the smoke's map is no start map, where the game shows no Travel button, so the check shows it.</summary>
    private async Task MeasureWorldMapRoundCentresAsync(Vector2I size, AreaWorldMapArtView view, Func<int, Task> frames, Action<bool, string> require)
    {
        view._travelShownForSelfTest = true;
        view.Redraw();
        try { await MeasureRoundCentresAsync("worldmap", size, frames, require, view); }
        finally { view._travelShownForSelfTest = null; view.Redraw(); await frames(2); }
    }

    /// <summary>
    /// The variant "roundcentres" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS), with ARC_STEAMWOVEN_ROUND_CENTRES=DIR and the kit of ARC_STEAMWOVEN_KIT: the play screen's windows of the centring capture, the world map and the weapon button at each
    /// size of ARC_STEAMWOVEN_SIZES. The menu screens are read by the `menu` stage.
    /// </summary>
    private async Task CheckRoundCentresAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(RoundCentresFolder is not null && CentringFolder is null && _areaSession is not null, "the variant roundcentres needs ARC_STEAMWOVEN_ROUND_CENTRES, a session and no ARC_STEAMWOVEN_CENTRING");
        var root = System.Environment.GetEnvironmentVariable(SteamwovenKitRoot.EnvName);
        require(root is { Length: > 0 }, "the variant roundcentres needs ARC_STEAMWOVEN_KIT");
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        var (pile, _, skip) = DropGoldPile();
        try
        {
            require(pile is not null, "the loot window has its pile: " + skip);
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                await frames(3);
                await DumpPlayCentringAsync(size, SteamwovenHud.Plan(size.X, size.Y, SteamwovenLayoutOptions.ColumnFitted)!, root!, frames, require);
                OpenWorldMap();
                await frames(5);
                require(WorldMapOpen && _worldMapPanel?._artView is not null, "the world map opened");
                var map = _worldMapPanel!._artView!;
                map.SetKind(AreaWorldMapKind.Map);
                await MeasureWorldMapRoundCentresAsync(size, map, frames, require);
                CloseWorldMapByPlayer();
                await frames(3);
                await CheckKitWeaponButtonAsync($"kit-{size.X}x{size.Y}", size, panel, frames, require);
            }
        }
        finally { ReturnGoldPile(pile); if (_hud is not null) _hud.Visible = hudWasShown; }
    }

    /// <summary>Reads every round part shown now under <paramref name="from"/> (the whole tree when null).</summary>
    private async Task MeasureRoundCentresAsync(string window, Vector2I size, Func<int, Task> frames, Action<bool, string> require, Node? from = null)
    {
        if (RoundCentresFolder is not { } folder) return;
        var tag = $"round centres {window} {size.X}x{size.Y}";
        await frames(3);
        var rows = new List<Dictionary<string, object>>();
        foreach (var layer in RoundPartLayers(from ?? GetTree().Root).ToList())
        {
            if (layer._shown.Count == 0) continue;
            var view = layer.GetParent<Control>();
            var canvas = layer.GetGlobalTransform();
            var parts = new List<RoundPart>();
            var kinds = new List<string>();
            for (var i = 0; i < layer._items.Count; i++)
            {
                var item = layer._items[i];
                var table = item.Cut ?? AreaKitRoundParts.Of(item.Art)!.Value;
                // A dome cut out of a page's picture: the same circle in the units of its own rectangle.
                var part = item.Region is { } region ? table with { Width = (int)region.Size.X, Height = (int)region.Size.Y, Cx = table.Cx - region.Position.X, Cy = table.Cy - region.Position.Y } : table;
                var unit = item.Rect.Size.X / part.Width;
                var centre = item.Rect.Position + new Vector2(part.Cx, part.Cy) * unit;
                // The socket by the tables alone: the button's table place and its dome's shift, without the move onto the drawn plate (AreaKitTwoStripLayer.Seat) that is checked here.
                var place = item.Rect.Position - item.Shift * unit;
                var (domeX, domeY) = AreaKitRoundParts.SocketShift(item.Art, place.X / unit, place.Y / unit);
                var nominal = item.Region is null ? place + (new Vector2(domeX, domeY) + new Vector2(part.Cx, part.Cy)) * unit : centre;
                var (carrier, to, kind) = RoundCarrier(layer, item.Art);
                parts.Add(new(i, item.Art, part, item.Rect, carrier, to(nominal), new Vector2(unit, unit) * canvas.Scale / carrier.GetGlobalTransform().Scale, unit * canvas.Scale.X, canvas * centre));
                kinds.Add(kind);
            }
            var texture = parts.Select(part => new CanvasTexture { DiffuseTexture = RoundRing(part.Part), TextureFilter = CanvasItem.TextureFilterEnum.Linear }).ToList();
            var carriers = parts.Select(part => part.Carrier).Distinct().ToList();
            var others = view.GetChildren().OfType<CanvasItem>().Where(child => !carriers.Contains(child)).Select(child => (Item: child, child.Modulate)).ToList();
            var (viewModulate, viewZ, viewRelative) = (view.Modulate, view.ZIndex, view.ZAsRelative);
            var saved = carriers.Select(carrier => (Carrier: carrier, carrier.ZIndex, carrier.ZAsRelative, carrier.Material, carrier.Modulate)).ToList();
            // A layer of the check's own beside the window's, with the same places: a window that redraws itself every frame does not put its faces back into it. The green lies under it.
            var green = new Control { Name = "RoundCentresGreen", MouseFilter = Control.MouseFilterEnum.Ignore };
            var probe = new AreaKitRoundPartsLayer();
            void Green(Control on, Func<RoundPart, (Vector2 Centre, Vector2 Unit)?> at)
            {
                foreach (var part in parts)
                    if (at(part) is var (centre, unit))
                    {
                        var half = unit * (part.Part.CutRadius + 2);
                        RenderingServer.CanvasItemAddRect(on.GetCanvasItem(), new Rect2(centre - half, half * 2), new Color(0, 1, 0));
                    }
            }
            // The reference: the carrier draws the rings itself, at the sockets, moved by shift device pixels. They are added to the item right before every frame is rendered: its draw signal comes before _Draw, which would paint over them, and a
            // window that redraws itself every frame (the barter window) wipes what was added once.
            Action? paint = null;
            void Paint() => paint?.Invoke();
            async Task SocketsAsync(Control carrier, float shift)
            {
                paint = null;
                carrier.QueueRedraw();
                await frames(2);
                paint = () =>
                {
                    Green(carrier, part => part.Carrier == carrier ? (part.Socket, part.CarrierUnit) : null);
                    var move = new Vector2(shift, shift) / carrier.GetGlobalTransform().Scale;
                    foreach (var part in parts.Where(part => part.Carrier == carrier))
                        texture[part.Index].DrawRect(carrier.GetCanvasItem(), new Rect2(part.Socket - new Vector2(part.Part.Cx, part.Part.Cy) * part.CarrierUnit + move, new Vector2(part.Part.Width, part.Part.Height) * part.CarrierUnit), false);
                };
            }
            static bool Near(float got, float want) => Math.Abs(got / want - 1) < .1f;
            float Side(RoundPart part) => part.Part.CutRadius * part.Unit;
            // The whole ring (or the whole hole of a shadow) is there, not another picture's red or green.
            bool Ring(RoundPart part, float mass) => Near(mass, 2 * MathF.PI * RoundRingRadius * RoundRingWidth * MathF.Sqrt(2 * MathF.PI) * Side(part) * Side(part));
            bool Hole(RoundPart part, float mass) => Near(mass, MathF.PI * Side(part) * Side(part));
            async Task<List<(Vector2 Centre, float Mass)>> ReadAsync(string phase, Func<Task> draw, IReadOnlyList<RoundPart> asked, Func<Color, float> weight, float reach, Func<RoundPart, float, bool> whole)
            {
                // frames: counts redraws of a window that lost the picture, not time
                for (var attempt = 1; ; attempt++)
                {
                    await draw();
                    await frames(2);
                    using var shot = GetViewport().GetTexture().GetImage();
                    require(new Vector2I(shot.GetWidth(), shot.GetHeight()) == size, $"[{tag}] the frame is {size}, got {shot.GetWidth()}x{shot.GetHeight()}");
                    var read = asked.Select(part => RoundCentroid(shot, part.Screen, part.Part.CutRadius * reach * part.Unit, weight)).ToList();
                    var lost = asked.Where((part, i) => !whole(part, read[i].Mass)).ToList();
                    if (lost.Count > 0 && attempt < 6) continue;
                    if (lost.Count > 0 || System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_ROUND_CENTRES_FRAMES") == "1") shot.SavePng(System.IO.Path.Combine(folder, $"{window}-{size.X}x{size.Y}-{view.Name}-{phase}.png"));
                    require(lost.Count == 0, $"[{tag}] {view.Name} {phase}: art {string.Join(",", lost.Select(part => $"{part.Art} on {kinds[part.Index]}"))} is read whole");
                    return read;
                }
            }
            System.IO.Directory.CreateDirectory(folder);
            try
            {
                RenderingServer.FramePreDraw += Paint;
                foreach (var (item, _) in others) item.Modulate = Colors.Transparent;
                var sockets = new (Vector2 Centre, float Mass)[parts.Count];
                var moved = new (Vector2 Centre, float Mass)[parts.Count];
                // One carrier at a time, over everything: a plate and the view over it would cover each other's rings.
                foreach (var (carrier, z, relative, material, _) in saved)
                {
                    var own = parts.Where(part => part.Carrier == carrier).ToList();
                    carrier.ZAsRelative = false; carrier.ZIndex = 1000;
                    if (carrier != view) carrier.Material = null;
                    view.Modulate = carrier == view || carrier.GetParent() == view ? viewModulate : Colors.Transparent;
                    var still = await ReadAsync("socket", () => SocketsAsync(carrier, 0), own, colour => colour.R, .95f, Ring);
                    // The proof of the resolution: the same rings moved by a quarter of a pixel read as moved.
                    var shifted = await ReadAsync("moved", () => SocketsAsync(carrier, RoundProofShift), own, colour => colour.R, .95f, Ring);
                    for (var i = 0; i < own.Count; i++) (sockets[own[i].Index], moved[own[i].Index]) = (still[i], shifted[i]);
                    paint = null;
                    carrier.ZIndex = z; carrier.ZAsRelative = relative; carrier.Material = material; carrier.QueueRedraw();
                    if (carrier.GetParent() == view) carrier.Modulate = Colors.Transparent;
                }
                view.Modulate = viewModulate;
                view.ZAsRelative = false; view.ZIndex = 1000;
                view.AddChild(green);
                view.AddChild(probe);
                await frames(2);
                Green(green, part => (part.Rect.Position + new Vector2(part.Part.Cx, part.Part.Cy) * (part.Rect.Size.X / part.Part.Width), Vector2.One * (part.Rect.Size.X / part.Part.Width)));
                Task Still() => Task.CompletedTask;
                probe.Show([.. parts.Select(part => layer._items[part.Index] with { Texture = texture[part.Index], Kit = true, Cut = part.Part with { Uncut = true, Shadowless = true }, Region = null, Over = null })]);
                var drawn = await ReadAsync("part", Still, parts, colour => colour.R, .95f, Ring);
                // The shadow alone: at full strength and without an edge it darkens all but the part's circle, so the hole it leaves shows where it stands. Shadows reach over their neighbours, so those of one picture stand apart.
                var holes = new (Vector2 Centre, float Mass)[parts.Count];
                Rect2 Reach(RoundPart part) => part.Rect.Grow((part.Part.ShadowReach + 2) * part.Rect.Size.X / part.Part.Width);
                foreach (var node in probe._parts) node.Visible = false;
                for (var left = parts.ToList(); left.Count > 0;)
                {
                    var now = new List<RoundPart>();
                    foreach (var part in left) if (now.All(other => !Reach(other).Intersects(Reach(part)))) now.Add(part);
                    left.RemoveAll(now.Contains);
                    foreach (var node in probe._shadows) node.Visible = false;
                    foreach (var part in now)
                    {
                        var node = probe._shadows[part.Index];
                        node.Place(part.Part, null, part.Rect, false);
                        node._material.SetShaderParameter("shadow_shape", new Vector2(1e6f, 2f));
                    }
                    var read = await ReadAsync("shadow", Still, now, colour => colour.G, 1.08f, Hole);
                    for (var i = 0; i < now.Count; i++) holes[now[i].Index] = read[i];
                }
                for (var i = 0; i < parts.Count; i++)
                {
                    var part = parts[i];
                    var proof = (moved[i].Centre - sockets[i].Centre - new Vector2(RoundProofShift, RoundProofShift)) / part.Unit;
                    var (offset, shadow) = ((drawn[i].Centre - sockets[i].Centre) / part.Unit, (holes[i].Centre - sockets[i].Centre) / part.Unit);
                    rows.Add(new()
                    {
                        ["art"] = part.Art, ["index"] = part.Index, ["view"] = view.GetType().Name, ["ground"] = kinds[i], ["unit"] = part.Unit, ["socket"] = new[] { sockets[i].Centre.X, sockets[i].Centre.Y },
                        ["layout"] = new[] { part.Screen.X, part.Screen.Y }, ["offset"] = new[] { offset.X, offset.Y }, ["shadow"] = new[] { shadow.X, shadow.Y }, ["proof"] = new[] { proof.X, proof.Y },
                    });
                }
            }
            finally
            {
                RenderingServer.FramePreDraw -= Paint;
                probe.QueueFree(); green.QueueFree();
                (view.Modulate, view.ZIndex, view.ZAsRelative) = (viewModulate, viewZ, viewRelative);
                foreach (var (item, modulate) in others) item.Modulate = modulate;
                foreach (var (carrier, z, relative, material, modulate) in saved) { carrier.ZIndex = z; carrier.ZAsRelative = relative; carrier.Material = material; carrier.Modulate = modulate; carrier.QueueRedraw(); }
                await frames(3);
            }
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, $"{window}-{size.X}x{size.Y}.json"), JsonSerializer.Serialize(new Dictionary<string, object> { ["schema"] = 1, ["window"] = window, ["size"] = new[] { size.X, size.Y }, ["parts"] = rows }));
        GD.Print($"ARC-UI-4287 {tag} parts={rows.Count}");
    }

    /// <summary>
    /// ARC-UI-4287: the two strip buttons, Back (323) and Next (321), of a creation screen that the kit draws whole, with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE, in the looks and states of <see cref="CaptureBigButtonStatesAsync"/>: "now" is
    /// the button at the layout's place, "after" in its ring as drawn.
    /// </summary>
    private async Task CaptureStripButtonSeatAsync(Vector2I size, AreaShopArtView view, Func<int, Task> frames, Action<bool, string> require)
    {
        require(view.Kit.Active, "the screen's plate is the kit's");
        foreach (var (button, name) in new[] { (AreaShopArtButton.Back, "back"), (AreaShopArtButton.Accept, "next") })
        {
            var (art, x, y) = AreaShopArtLayout.Button(button);
            var target = new BigButtonTarget("strip", name, art, new Rect2(x, y, 61, 61), point => view.GetGlobalTransformWithCanvas() * point, at => view._GuiInput(BigMotion(at)), (at, on) => view._GuiInput(BigClick(at, on)),
                () => { view.Place(); view.QueueRedraw(); })
            {
                KitFaceNow = true, Margin = 20,
                Posed = async look =>
                {
                    AreaKitTwoStripLayer.UnseatedForSelfTest = look == "now";
                    view.QueueRedraw();
                    await frames(3);
                },
            };
            try { await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, null, target, frames, require, whole: button == AreaShopArtButton.Back); }
            finally { AreaKitTwoStripLayer.UnseatedForSelfTest = false; view.QueueRedraw(); }
        }
    }
}
