using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-4401: is the kit's lens ring concentric with the view circle, in the rendered frame? No edge detector: each layer is isolated by drawing the frame twice with only that layer's colour changed and taking the difference, so a
    // pixel's weight is the layer's own coverage there, whatever lies under or over it, and the layer's centre is the weighted mean of the pixels (thousands of soft edge pixels: a few thousandths of a pixel).
    //   view circle: the round view's copy of the game view painted white, then black, with the ring hidden: the weights are the copy as the window leaves it visible (the background's hole cuts it).
    //   ring: the ring view's own placement and shader over a probe picture (a white annulus, so concentric by construction) modulated white, then black, over the black view. The probe has as many texels as the ring's square has
    //   pixels and edges two texels wide, so the read measures where the ring stands and not the sampling of a step: with a probe of the baked part's size, minified at 1024 x 768, a planted 0.1 unit read 0.06 to 0.08.
    // The same read of a ring moved by a known 0.1 unit on each axis proves in every case that the read resolves it.
    private const double LensRingLimit = 0.05, LensPlantedShift = 0.1, LensReadTolerance = 0.02;
    private readonly List<string> _lensRingFailures = [];

    private sealed record LensRead(Vector2 Centre, double Area);

    /// <summary>A white annulus between 159 and 177 of the ring part's 378 px in a picture of <paramref name="size"/> px, its two edges ramped over two texels.</summary>
    private static ImageTexture ProbeRing(int size)
    {
        using var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        double texel = size / (double)AreaKitLens.RingMaster, inner = 159 * texel, outer = 177 * texel;
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var radius = Math.Sqrt(Math.Pow(x + 0.5 - size / 2.0, 2) + Math.Pow(y + 0.5 - size / 2.0, 2));
                var alpha = Math.Clamp(Math.Min(radius - inner, outer - radius) / 2 + 0.5, 0, 1);
                image.SetPixel(x, y, new Color(1, 1, 1, (float)alpha));
            }
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>ARC-UI-4401: every window with a lens ring and a round view, at every size of the pass, before the pass's other checks (a failure of theirs does not hide these numbers).</summary>
    private async Task CheckKitLensRingsAsync(AreaGameBarPanel panel, Window window, string root, Action<SteamwovenStep> ensure, Func<int, Task> frames, Action<bool, string> require)
    {
        if (KitLookCapture) { GD.Print("ARC-UI-4401 lens-ring not measured: a look capture draws real masters, the read needs the synthetic ring"); return; }
        _lensRingFailures.Clear();
        foreach (var size in SteamwovenSizes())
        {
            var step = SteamwovenHud.Plan(size.X, size.Y, SteamwovenLayoutOptions.ColumnFitted)!.Layout.Step;
            ensure(step);
            SteamwovenKitStore.UseRoot(root);
            window.ContentScaleSize = size;
            await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
            for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
            require((Vector2I)window.GetVisibleRect().Size == size, $"[lens {size.X}x{size.Y}] the viewport is {size}, got {window.GetVisibleRect().Size}");
            panel.Relayout();
            await WaitFramesResampledAsync(frames);
            await frames(3);
            var tag = $"{size.X}x{size.Y}";

            (string Name, Action Open, Func<bool> IsOpen, Action Close)[] windows =
            [
                ("inventory", () => OpenInventory(), () => InventoryOpen, EndInventory),
                ("sheet", OpenSheet, () => SheetOpen, EndSheet),
                ("logbook", OpenLogbook, () => LogbookOpen, CloseLogbookByPlayer),
                ("schematics", () => OpenSchematics(), () => SchematicsOpen, CloseSchematicsByPlayer),
                ("worldmap", OpenWorldMap, () => WorldMapOpen, CloseWorldMapByPlayer),
            ];
            foreach (var (name, open, isOpen, close) in windows)
            {
                if (isOpen()) close();
                await frames(3);
                open();
                await frames(6);
                require(isOpen(), $"[lens {tag}] the {name} window opens");
                await MeasureLensRingAsync(tag, name, null, frames, require);
                close();
                await frames(3);
            }

            var (pile, _, skip) = DropGoldPile();
            require(pile is not null, $"[lens {tag}] a junk pile for the loot window: {skip}");
            OpenInventory(pile);
            await frames(6);
            require(_inventoryPanel?.GridAreaForSelfTest is { LootLook: true }, $"[lens {tag}] the loot window opens");
            await MeasureLensRingAsync(tag, "loot", null, frames, require);
            EndInventory();
            await frames(3);
            ReturnGoldPile(pile);

            for (long until = 0; _barterData is null && SmokeWaiting(ref until);) { AdoptBarterData(); await frames(1); }
            var barter = SteamwovenBarter();
            require(barter is not null, $"[lens {tag}] the map has a trading NPC for the barter window");
            OpenBarterWindow(barter!);
            await frames(6);
            await WaitFramesResampledAsync(frames);
            require(BarterOpen, $"[lens {tag}] the barter window opens");
            require(AreaGameBarPanel.KitBackgroundWindow == SteamwovenKitWindow.Barter, $"[lens {tag}] the barter window stands over its plain kit background (got {AreaGameBarPanel.KitBackgroundWindow})");
            await MeasureLensRingAsync(tag, "barter", null, frames, require);
            // The follower's window has a background of its own with its own hole (backdrop.barter_follower): the open window drawn with the follower's art, so the host itself names that background.
            var shown = _barterPanel!.View!;
            var followerFrame = _barterPanel.GridAreaForSelfTest.BarterFrame! with { Background = AreaBarterArtLayout.FollowerArt };
            _barterPanel.Render(shown, null, (InventoryView(shown.Merchant.Container ?? shown.Merchant.Entity), followerFrame));
            await frames(6);
            await WaitFramesResampledAsync(frames);
            bool FollowerShown() => AreaGameBarPanel.KitBackgroundWindow == SteamwovenKitWindow.BarterFollower && panel.KitForSelfTest.Background is [{ PartId: "backdrop.barter_follower" }, _];
            require(FollowerShown(), $"[lens {tag}] the follower's barter window stands over backdrop.barter_follower (got {string.Join(",", panel.KitForSelfTest.Background.Select(piece => piece.PartId))})");
            await MeasureLensRingAsync(tag, "barter-follower", null, frames, require);
            require(FollowerShown(), $"[lens {tag}] the follower's background stayed through the read");
            CloseBarterByPlayer();
            await frames(3);
        }
        require(_lensRingFailures.Count == 0, $"the lens ring is off the view circle by more than {LensRingLimit} unit: {string.Join("; ", _lensRingFailures)}");
    }

    /// <summary>Reads the open window's ring against its view circle; with <paramref name="computedLens"/> (the creation editor, which has no round view and whose synthetic body has no hole to read: canvas centre and pixels per window unit of the lens, computed from the body piece's rectangle) the ring against that.</summary>
    private async Task MeasureLensRingAsync(string tag, string name, (Vector2 Centre, double Unit)? computedLens, Func<int, Task> frames, Action<bool, string> require)
    {
        for (long until = 0; computedLens is null && AreaRoundView.VisibleRects().Count != 1 && SmokeWaiting(ref until);) await frames(1);
        await frames(2);
        var rings = AreaKitLensRing.ViewsForSelfTest.Where(view => view.Part is not null && view.IsVisibleInTree()).ToList();
        require(rings.Count == 1, $"[lens {tag}] the {name} window shows one kit ring (got {rings.Count})");
        var ring = rings[0];
        var material = (ShaderMaterial)ring.Material;
        var lenses = AreaRoundView.VisibleRects();
        require(computedLens is not null || lenses.Count == 1, $"[lens {tag}] the {name} window shows one round view (got {lenses.Count})");
        var unit = computedLens?.Unit ?? lenses[0].Size.X / (double)AreaLensPlace.Side;
        var lensCentre = computedLens?.Centre ?? lenses[0].GetCenter();

        // The probe is a material of its own with the view's shader and placement: a redraw of the window sets the part again on the view's own material.
        var drawnSide = material.GetShaderParameter("side").AsSingle();
        using var probe = ProbeRing((int)Math.Round(drawnSide));
        var placed = material.GetShaderParameter("centre").AsVector2();
        var probeMaterial = new ShaderMaterial { Shader = material.Shader };
        probeMaterial.SetShaderParameter("ring", probe);
        probeMaterial.SetShaderParameter("centre", placed);
        probeMaterial.SetShaderParameter("side", drawnSide);
        ring.Material = probeMaterial;

        ShaderMaterial? view = null;
        Shader? viewShader = null;
        if (computedLens is null)
        {
            var layer = GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false).OfType<AreaRoundView>().Single(layer => layer.Visible);
            view = (ShaderMaterial)layer.GetChild<ColorRect>(0).Material;
            viewShader = view.Shader;
            const string copy = "texture(screen_texture, SCREEN_UV + delta / hole_side * span).rgb";
            var code = viewShader.Code.Replace(copy, "probe_colour").Replace("void fragment()", "uniform vec3 probe_colour = vec3(0.0);\nvoid fragment()");
            require(viewShader.Code.Contains(copy, StringComparison.Ordinal) && code.Contains("uniform vec3 probe_colour", StringComparison.Ordinal), $"[lens {tag}] the round view's shader takes the probe colour");
            view.Shader = new Shader { Code = code };
        }

        async Task<Image> ShotAsync(Color ringModulate, float viewGrey)
        {
            ring.SelfModulate = ringModulate;
            view?.SetShaderParameter("probe_colour", new Vector3(viewGrey, viewGrey, viewGrey));
            await frames(3);
            return GetViewport().GetTexture().GetImage();
        }

        // The pixels of the square round the lens that holds the ring, in image pixels per canvas unit of `ratio`.
        LensRead Read(Image with, Image without, float full)
        {
            var ratio = new Vector2(with.GetWidth(), with.GetHeight()) / GetViewport().GetVisibleRect().Size;
            var reach = (float)(52 * unit);
            var from = (lensCentre - new Vector2(reach, reach)) * ratio;
            var to = (lensCentre + new Vector2(reach, reach)) * ratio;
            double sum = 0, sumX = 0, sumY = 0;
            for (var y = Math.Max(0, (int)from.Y); y < Math.Min(with.GetHeight(), (int)to.Y + 1); y++)
                for (var x = Math.Max(0, (int)from.X); x < Math.Min(with.GetWidth(), (int)to.X + 1); x++)
                {
                    Color a = with.GetPixel(x, y), b = without.GetPixel(x, y);
                    var weight = (a.R - b.R + a.G - b.G + a.B - b.B) / full;
                    sum += weight; sumX += weight * (x + 0.5); sumY += weight * (y + 0.5);
                }
            require(sum > 1, $"[lens {tag}] the {name} window's layer is visible (weight {sum:F1})");
            return new LensRead(new Vector2((float)(sumX / sum), (float)(sumY / sum)) / ratio, sum / (ratio.X * ratio.Y) / (unit * unit));
        }

        var hidden = new Color(1, 1, 1, 0);
        LensRead? disc = null;
        if (view is not null)
        {
            using var white = await ShotAsync(hidden, 1);
            using var black = await ShotAsync(hidden, 0);
            disc = Read(white, black, 3);
        }
        using var dark = await ShotAsync(Colors.Black, 0);
        using var lit = await ShotAsync(Colors.White, 0);
        var ringRead = Read(lit, dark, 3);
        probeMaterial.SetShaderParameter("centre", placed + new Vector2((float)(LensPlantedShift * unit), (float)(-LensPlantedShift * unit)));
        using var darkMoved = await ShotAsync(Colors.Black, 0);
        using var litMoved = await ShotAsync(Colors.White, 0);
        var moved = Read(litMoved, darkMoved, 3);
        ring.Material = material;
        ring.SelfModulate = Colors.White;
        if (view is not null) view.Shader = viewShader;
        await frames(2);

        var reference = disc?.Centre ?? lensCentre;
        var offset = (ringRead.Centre - reference) / (float)unit;
        var planted = (moved.Centre - ringRead.Centre) / (float)unit;
        // The probe ring lies between 159 and 177 of the part's 378 px; a covered or cut layer has less area than its circle.
        var side = AreaKitLens.RingSide / AreaKitLens.RingMaster;
        var ringArea = ringRead.Area / (Math.PI * (177.0 * 177.0 - 159.0 * 159.0) * side * side);
        var discArea = disc is null ? (double?)null : disc.Area / (Math.PI * AreaLensPlace.Side * AreaLensPlace.Side / 4.0);
        static string Pair(Vector2 v) => FormattableString.Invariant($"x={v.X:+0.000;-0.000} y={v.Y:+0.000;-0.000}");
        GD.Print(FormattableString.Invariant($"ARC-UI-4401 lens-ring {tag} {name}: ring-minus-{(disc is null ? "computed-lens (no round view)" : "view-circle")} {Pair(offset)} units; ring-minus-lens-square {Pair((ringRead.Centre - lensCentre) / (float)unit)}; ") +
            FormattableString.Invariant($"ring area {ringArea:P1}{(discArea is { } shown ? FormattableString.Invariant($", view area {shown:P1}") : "")}; planted x=+{LensPlantedShift:F3} y=-{LensPlantedShift:F3} read {Pair(planted)}; unit={unit:F3} px"));
        require(Math.Abs(planted.X - LensPlantedShift) <= LensReadTolerance && Math.Abs(planted.Y + LensPlantedShift) <= LensReadTolerance, $"[lens {tag}] the {name} read resolves a planted {LensPlantedShift} unit (read {Pair(planted)})");
        require(Math.Abs(ringArea - 1) <= 0.02 && (discArea is not { } area || Math.Abs(area - 1) <= 0.02), $"[lens {tag}] the {name} ring and view circle are whole (ring {ringArea:P1}, view {discArea:P1})");
        if (Math.Abs(offset.X) > LensRingLimit || Math.Abs(offset.Y) > LensRingLimit) _lensRingFailures.Add($"{tag} {name} {Pair(offset)}");
    }
}
