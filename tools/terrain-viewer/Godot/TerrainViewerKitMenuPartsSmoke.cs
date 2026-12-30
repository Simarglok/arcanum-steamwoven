using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The parts on the bodies of the save, pre-made character and new character screens (SteamwovenMenuParts): the synthetic pictures, the places as drawn on the body, and the fallback to the screen's own arts. (ARC-UI-5888)
    private static IEnumerable<(string Id, int Width, int Height, Color Colour)> SyntheticMenuParts() =>
        new[] { SteamwovenKitScreen.SaveLoad, SteamwovenKitScreen.PremadeBrowser, SteamwovenKitScreen.NewCharacter }.SelectMany(SteamwovenMenuParts.Required)
            .DistinctBy(part => part.Part).Where(part => part.Part != AreaKitLens.RingPart).Select(part => (part.Part, part.MasterWidth, part.MasterHeight, MenuPartColour(part.Part)));

    private static Color MenuPartColour(string id) =>
        id == SteamwovenMenuParts.ToggleUp ? KitFace : id == SteamwovenMenuParts.ToggleDown ? KitFacePressed : id.StartsWith("hardware.", StringComparison.Ordinal) ? KitHardware
        : id.EndsWith("_pressed", StringComparison.Ordinal) ? KitRingPressed : id.EndsWith("_hover", StringComparison.Ordinal) ? KitRingHover : KitRing;

    /// <summary>The canvas in units and the middle of the dome of the button part <paramref name="id"/>, or null for a part of another kind.</summary>
    private static (float Width, float Height, float Cx, float Cy)? MenuDome(string id)
    {
        foreach (var dome in SteamwovenMenuParts.Domes.Values)
        {
            var names = SteamwovenKitTable.SheetButtonLayers(dome.Name);
            if (id == names.Plate || id == names.Glyph || id == names.Hover || id == names.Pressed) return (dome.Width, dome.Height, (float)dome.Cx, (float)dome.Cy);
        }
        return id.StartsWith("plate.mpcycle", StringComparison.Ordinal) ? (23, 23, 11.5f, 11.5f) : null;
    }

    /// <summary>A socket ring is a band open in the middle and the preview's frame a border open in the middle, a button's layer a disc round its dome's middle; false for any other part.</summary>
    private static bool FillMenuPart(Image image, string id, Color colour)
    {
        var (width, height) = (image.GetWidth(), image.GetHeight());
        if (id == SteamwovenMenuParts.PreviewCover)
        {
            image.Fill(colour);
            var edge = height / 20;
            image.FillRect(new Rect2I(edge, edge, width - 2 * edge, height - 2 * edge), new Color(0, 0, 0, 0));
            return true;
        }
        if (id == SoftEdgePart)
        {
            image.Fill(colour);
            image.FillRect(new Rect2I(0, height * 3 / 4, width, height - height * 3 / 4), new Color(colour, SoftEdgeAlpha));
            return true;
        }
        if (MenuDome(id) is { } dome)
        {
            // A disc round the dome's middle that leaves the ring free, and on it the sign as a small one: the middle of each can be read in the picture.
            image.Fill(new Color(0, 0, 0, 0));
            var radius = id.StartsWith("glyph.", StringComparison.Ordinal) ? dome.Width * .1f : dome.Width * .36f;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    // A soft edge three pixels wide: a hard one moves by the sampling, not by the place.
                    var inside = (radius - new Vector2((x + .5f) * dome.Width / width - dome.Cx, (y + .5f) * dome.Height / height - dome.Cy).Length()) * width / dome.Width;
                    image.SetPixel(x, y, new Color(colour, Math.Clamp(.5f + inside / 3, 0, 1)));
                }
            return true;
        }
        if (id is not (SteamwovenMenuParts.DeleteRing or SteamwovenMenuParts.PortraitRing or SteamwovenMenuParts.BarRing)) return false;
        image.Fill(new Color(0, 0, 0, 0));
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (new Vector2(x + .5f - width / 2f, y + .5f - height / 2f).Length() / width is >= .4f and <= .48f) image.SetPixel(x, y, colour);
        return true;
    }

    // The synthetic iron end of the top strip has a half clear lower quarter, as the soft edge of a real part.
    private const string SoftEdgePart = "hardware.menu_plate_right";
    private const float SoftEdgeAlpha = 128 / 255f;

    /// <summary>A half clear pixel of a strip's hardware is colour x alpha + ground x (1 - alpha) on the screen, within 2 of 255, though the screen's canvas blends premultiplied (ARC-UI-5998).</summary>
    private void RequireSoftEdgeBlended(string tag, SteamwovenFullScreenPlan plan, Action<bool, string> require)
    {
        if (KitLookCapture) return;
        using var image = GetViewport().GetTexture().GetImage();
        var ratio = new Vector2(image.GetWidth(), image.GetHeight()) / GetViewport().GetVisibleRect().Size;
        var (x, y) = plan.ToDevice(760, 36);
        var seen = image.GetPixel((int)(x * ratio.X), (int)(y * ratio.Y));
        var want = KitSaveTop.Lerp(KitHardware, SoftEdgeAlpha);
        var off = Math.Max(Math.Abs(seen.R - want.R), Math.Max(Math.Abs(seen.G - want.G), Math.Abs(seen.B - want.B))) * 255;
        require(off <= 2, $"[{tag}] a half clear pixel of the strip's hardware blends as straight alpha (got {seen}, wanted {want})");
        GD.Print($"ARC-UI-5998 [{tag}] soft edge off by {off:F1} of 255");
    }

    /// <summary>Every socketed button drawn by <paramref name="faces"/> stands with its ring on the original's socket of the body as drawn, at most 0.05 units off; read from the items, in screen px by the view's own transform.</summary>
    private static void RequireSocketed(string tag, IReadOnlyList<SteamwovenKitDraw> draws, Control view, AreaKitFaceLayer faces, IReadOnlyList<(int Art, int X, int Y)> buttons, Action<bool, string> require)
    {
        var body = draws.Single(draw => draw.PartId.StartsWith("backdrop.", StringComparison.Ordinal)).Rect;
        var worst = 0f;
        require(faces.Position == Vector2.Zero, $"[{tag}] the parts' layer has the view's own origin, so both are drawn with one offset");
        foreach (var button in buttons)
        {
            var socket = SteamwovenMenuParts.Sockets[button];
            var middle = new Vector2((float)(body.X + socket.X / 800 * body.Width), (float)(body.Y + (socket.Y - 41) / 400 * body.Height));
            var ring = faces._items.Where(item => item.Art == button.Art && SteamwovenKitStore.PartOf(item.Texture) == socket.Ring).Select(item => view.Position + item.Rect.GetCenter() * view.Scale).OrderBy(at => at.DistanceTo(middle)).FirstOrDefault(Vector2.Inf);
            var (cx, cy) = SteamwovenMenuParts.Domes.TryGetValue(button.Art, out var dome) ? ((float)dome.Cx, (float)dome.Cy) : (AreaKitRoundParts.Of(button.Art)!.Value.Cx, AreaKitRoundParts.Of(button.Art)!.Value.Cy);
            var plates = faces._items.Where(item => item.Art == button.Art && SteamwovenKitStore.PartOf(item.Texture) != socket.Ring)
                .Select(item => view.Position + (item.Rect.Position + new Vector2(cx, cy) * item.Rect.Size.X / (SteamwovenMenuParts.Domes.ContainsKey(button.Art) ? dome.Width : AreaKitRoundParts.Of(button.Art)!.Value.Width)) * view.Scale)
                .Where(at => at.DistanceTo(middle) < 10 * view.Scale.X).ToList();
            require(plates.Count > 0 && ring.IsFinite(), $"[{tag}] art {button.Art} at {button.X}, {button.Y} is drawn from the kit in its ring");
            foreach (var at in plates.Append(ring)) worst = Math.Max(worst, Math.Max(Math.Abs(at.X - middle.X), Math.Abs(at.Y - middle.Y)) / view.Scale.X);
        }
        require(worst <= 0.05f, $"[{tag}] every ring and dome stands on its socket (worst {worst:F3} units)");
        GD.Print($"ARC-UI-5888 [{tag}] rings and domes={buttons.Count} worst offset={worst:F4} units");
    }

    private async Task CheckKitCharacterPartsAsync(string tag, SteamwovenFullScreenPlan plan, KitCharacterView screen, Control view, AreaKitFaceLayer faces, bool firstSize, string kitRoot, Func<int, Task> frames, Action<bool, string> require)
    {
        RequireSocketed(tag, screen.Kit()!, view, faces, [.. SteamwovenMenuParts.Sockets.Keys.Where(key => screen.RingArts.Contains(key.Art))], require);
        if (!firstSize) return;
        foreach (var part in SteamwovenMenuParts.Required(screen.Screen)) await WithoutMenuPartAsync(tag, plan, part.Part, screen.QueueRedraw, () => screen.Kit() is null && faces._items.Length == 0 && screen.OwnDrawn().Count > 0, kitRoot, frames, require);
        require(screen.Kit() is not null && faces._items.Length > 0, $"[{tag}] the kit is back with a whole set");
    }

    /// <summary>The save window's parts: Delete in its ring and in each look, the preview's frame and the info button in both states at the arts' rectangles, the lens ring on its place with black under it, and the own arts whole when one part is missing.</summary>
    private async Task CheckKitSavePartsAsync(string tag, SteamwovenFullScreenPlan plan, AreaSaveListArtView art, bool firstSize, string kitRoot, Func<int, Task> frames, Action<bool, string> require)
    {
        RequireSocketed(tag, art.KitScreenForSelfTest()!, art, art._faces, [.. SteamwovenMenuParts.Sockets.Keys.Where(key => key.Art == AreaSaveListArtLayout.DeleteArt)], require);
        Rect2 Of(string part) => art._faces._items.Single(item => SteamwovenKitStore.PartOf(item.Texture) == part).Rect;
        var body = art.KitScreenForSelfTest()!.Single(draw => draw.PartId.StartsWith("backdrop.", StringComparison.Ordinal)).Rect;
        bool At(Rect2 rect, SteamwovenMenuPart part)
        {
            var corner = new Vector2((float)(body.X + part.X / 800 * body.Width), (float)(body.Y + (part.Y - 41) / 400 * body.Height));
            var off = (art.Position + rect.Position * art.Scale - corner) / art.Scale;
            return Math.Abs(off.X) <= .05f && Math.Abs(off.Y) <= .05f && Math.Abs(rect.Size.X - part.Width) < 1 && Math.Abs(rect.Size.Y - part.Height) < 1;
        }
        require(At(Of(SteamwovenMenuParts.PreviewCover), SteamwovenMenuParts.Cover) && At(Of(AreaKitLens.RingPart), SteamwovenMenuParts.Lens), $"[{tag}] the preview's frame and the lens ring stand at their places");
        // Nothing of the preview's field or picture shows beside the frame: the first pixels outside its four edges are the body's.
        if (!KitLookCapture)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var frame = Of(SteamwovenMenuParts.PreviewCover);
            var (from, to) = (art.Position + frame.Position * art.Scale, art.Position + frame.End * art.Scale);
            var (left, top, right, bottom) = (Mathf.CeilToInt(from.X - .5f) - 1, Mathf.CeilToInt(from.Y - .5f) - 1, Mathf.CeilToInt(to.X - .5f), Mathf.CeilToInt(to.Y - .5f));
            foreach (var share in new[] { .05f, .3f, .7f, .95f })
            {
                var (x, y) = ((int)Mathf.Lerp(from.X, to.X, share), (int)Mathf.Lerp(from.Y, to.Y, share));
                foreach (var (atX, atY) in new[] { (x, top), (x, bottom), (left, y), (right, y) })
                    require(Near(image.GetPixel(atX, atY), KitSaveBody), $"[{tag}] beside the preview's frame the body shows at {atX}, {atY} (got {image.GetPixel(atX, atY)})");
            }
        }
        var down = art._toggleDown;
        foreach (var state in new[] { false, true })
        {
            art._toggleDown = state;
            art.QueueRedraw();
            await frames(3);
            var part = SteamwovenMenuParts.Toggle(state ? 1 : 0);
            require(At(Of(part.Part), part) && art._faces._items.Count(item => item.Art == AreaSaveListArtLayout.ToggleArt) == 1, $"[{tag}] the info button {(state ? "down" : "up")} is the kit's at the art's rectangle");
            require(art._faces._items[^1].Art == AreaSaveListArtLayout.ToggleArt, $"[{tag}] the info button lies over the preview's frame");
        }
        art._toggleDown = down;
        art.QueueRedraw();
        await frames(3);
        if (!firstSize) return;
        foreach (var part in SteamwovenMenuParts.Required(SteamwovenKitScreen.SaveLoad))
            await WithoutMenuPartAsync(tag, plan, part.Part, art.QueueRedraw, () => art.KitScreenForSelfTest() is null && art._faces._items.Length == 0 && art._ownBackdropDrawn.Count > 0, kitRoot, frames, require);
        require(art.KitScreenForSelfTest() is not null && art._faces._items.Length > 0, $"[{tag}] the kit is back with a whole set");
    }

    /// <summary>The socketed buttons of <paramref name="view"/> under the pointer and held down, a crop of 60 units round each: PATH-BUTTON-hover.png and PATH-BUTTON-down.png. The button is let go off its place, so nothing is activated.</summary>
    private async Task CaptureMenuPartStatesAsync<T>(string path, Control view, Func<T, (int Art, int X, int Y)> place, Func<int, Task> frames, Action<bool, string> require) where T : struct, Enum
    {
        var held = AreaHeldButton.DownForSelfTest;
        try
        {
            foreach (var button in Enum.GetValues<T>())
            {
                var spot = place(button);
                if (!SteamwovenMenuParts.Sockets.TryGetValue(spot, out var socket)) continue;
                var at = new Vector2((float)socket.X, (float)socket.Y);
                foreach (var state in new[] { "hover", "down" })
                {
                    AreaHeldButton.DownForSelfTest = state == "down";
                    view._GuiInput(state == "down" ? BigClick(at, true) : BigMotion(at));
                    await frames(3);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = GetViewport().GetTexture().GetImage();
                    var corner = view.Position + (at - new Vector2(30, 30)) * view.Scale;
                    using var crop = image.GetRegion(new Rect2I((Vector2I)corner.Round(), (Vector2I)(new Vector2(60, 60) * view.Scale).Round()));
                    require(crop.SavePng($"{path}-{button}-{state}.png") == Error.Ok, $"the {state} look of {button} saved");
                }
                view._GuiInput(BigMotion(new Vector2(20, 445)));
                view._GuiInput(BigClick(new Vector2(20, 445), false));
                await frames(2);
            }
        }
        finally { AreaHeldButton.DownForSelfTest = held; }
    }

    /// <summary>The whole screen with Back, then Next of the bottom strip held down: PATH-held-Back.png and PATH-held-Next.png. Each is let go off its place, so nothing is activated (ARC-UI-5998).</summary>
    private async Task CaptureHeldStripAsync(string path, AreaNewCharacterArtView view, Func<int, Task> frames, Action<bool, string> require)
    {
        var held = AreaHeldButton.DownForSelfTest;
        try
        {
            foreach (var (button, name) in new[] { (AreaNewCharacterArtButton.Cancel, "Back"), (AreaNewCharacterArtButton.Accept, "Next") })
            {
                var (_, x, y) = AreaNewCharacterArtLayout.Button(button);
                AreaHeldButton.DownForSelfTest = true;
                view._GuiInput(BigClick(new Vector2(x + 28, y + 28), true));
                await frames(3);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                require(view._pressed == button, $"{name} is held");
                using var image = GetViewport().GetTexture().GetImage();
                require(image.SavePng($"{path}-held-{name}.png") == Error.Ok, $"the strip with {name} held saved");
                view._GuiInput(BigMotion(new Vector2(20, 445)));
                view._GuiInput(BigClick(new Vector2(20, 445), false));
                await frames(2);
            }
        }
        finally { AreaHeldButton.DownForSelfTest = held; }
    }

    /// <summary>The save window with the info button down (the info hidden), PATH-info-hidden.png.</summary>
    private async Task CaptureSaveInfoHiddenAsync(string path, AreaSaveListArtView art, Func<int, Task> frames, Action<bool, string> require)
    {
        var (down, shown) = (art._toggleDown, art._infoShown);
        (art._toggleDown, art._infoShown) = (true, false);
        art.QueueRedraw();
        await frames(3);
        using (var image = GetViewport().GetTexture().GetImage()) require(image.SavePng($"{path}-info-hidden.png") == Error.Ok, "the save window with the info hidden saved");
        (art._toggleDown, art._infoShown) = (down, shown);
        art.QueueRedraw();
        await frames(3);
    }

    private async Task WithoutMenuPartAsync(string tag, SteamwovenFullScreenPlan plan, string part, Action redraw, Func<bool> ownArts, string kitRoot, Func<int, Task> frames, Action<bool, string> require)
    {
        // The whole set with one record less: only the manifest is written anew, the pictures are links to the smoke's set.
        var root = ViewerAutomatedStorage.TempFolder("arc-steamwoven-kit-without-");
        try
        {
            var name = SteamwovenKitSet.FolderName(plan.Layout.Step);
            var folder = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, name)).FullName;
            foreach (var file in System.IO.Directory.GetFiles(System.IO.Path.Combine(kitRoot, name), "*.png")) System.IO.File.CreateSymbolicLink(System.IO.Path.Combine(folder, System.IO.Path.GetFileName(file)), file);
            var manifest = System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(kitRoot, name, "manifest.json")))!.AsObject();
            var records = manifest["parts"]!.AsArray();
            // The smoke's set can list a part twice (two tables share it): all its records go.
            var without = records.Where(record => (string)record!["id"]! == part).ToArray();
            require(without.Length > 0, $"[{tag}] the smoke's set has {part}");
            foreach (var record in without) records.Remove(record);
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "manifest.json"), manifest.ToJsonString());
            SteamwovenKitStore.UseRoot(root);
            redraw();
            await frames(3);
            require(ownArts(), $"[{tag}] without {part} the screen draws its own arts whole");
        }
        finally
        {
            SteamwovenKitStore.UseRoot(kitRoot);
            System.IO.Directory.Delete(root, true);
            redraw();
            await frames(3);
        }
    }
}
