using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The quantity question of the opening shop in the stage menu: a stack of ammunition the merchant sells is asked about by a right release on it, as the player does. The original's pane shows in the
// menu's bottom strip, no diagnostic row does, and no pixel of the screen but the pane and the asked item's cells changes, from the first frame on and back to the picture before after the Cancel.
// ARC_SHOP_QUANTITY_CAPTURE: a folder for the pictures (never in git).
public partial class ViewerToolsApp
{
    private const int ShopQuantityFrames = 3;

    private async Task ShopQuantitySmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-6394 shop quantity FAIL: " + why);
            throw new InvalidOperationException("AREA_SHOP_QUANTITY_FAILED");
        }
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task<Image> Shot()
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        static void Save(Image image, string name)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_SHOP_QUANTITY_CAPTURE") is { Length: > 0 } folder)
                Require(image.SavePng(System.IO.Path.Combine(folder, name + ".png")) == Error.Ok, "the capture was saved");
        }
        var panel = _barterPanel!;
        var area = panel._area;
        Require(_barterInShop && panel is { IsOpen: true, ArtMode: true }, "the shop shows the original look");
        var view = _barter!.View();
        var stacks = view.Wares.Where(line => line.Stack && line.Kind.Type == SessionItemType.Ammo && line.Count > 1).ToArray();
        GD.Print($"ARC-UI-6394 shop stacks {string.Join(", ", stacks.Select(line => $"{line.Text} price {line.Quote.Price} {line.Quote.Refusal}"))} gold {view.HeroGold}");
        var asked = stacks.Select(line => (Line: line, Item: panel.ArtView!.LootGrid.FirstOrDefault(item => item.Entity == line.Entity)))
            .FirstOrDefault(pair => pair.Item is not null && _barter.CanTrade(view, pair.Line, false) && AreaBarterArtLayout.ItemRect(pair.Item, area.LootScroll) is not null);
        Require(asked.Item is not null, "the merchant shows a stack of ammunition she can buy");
        var rect = AreaBarterArtLayout.ItemRect(asked.Item!, area.LootScroll)!.Value;
        // The shop's wares have rows on no shown map: a right release before any lift sounds too, then asks how many.
        _itemSounds.Clear();
        area.RightReleaseAt(new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f));
        // frames: a release reaches the app by a deferred call, within a few frames
        for (var frame = 0; frame < 8 && !panel.Asking; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(panel.Asking, "the right release asks how many");
        RequireHeardItemSounds("a right release in the opening shop", $"lift {asked.Item!.Entity}", $"drop {asked.Item.Entity}");
        panel.CancelQuantity();
        // With a kit (ARC_STEAMWOVEN_KIT) its look is asked too, at the size whose step the kit holds; any other size is the run's own.
        var window = GetWindow();
        var (scaleMode, scaleAspect, scaleSize, scaleFactor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT") is { Length: > 0 })
        {
            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor) = (Window.ContentScaleModeEnum.Viewport, Window.ContentScaleAspectEnum.Ignore, new Vector2I(2560, 1440), 1);
            await Frames(4);
        }
        foreach (var hd in new[] { true, false })
        {
            var (settings, suspended) = (_gameSettings, SteamwovenHud.Suspended);
            _gameSettings = _gameSettings with { HdInterface = hd };
            SteamwovenHud.Suspended = !hd;
            SyncInterfaceHd();
            try
            {
                var tag = hd ? "hd" : "legacy";
                await Frames(3);
                await WaitFramesResampledAsync(Frames);
                var at = area.ScreenPointForSelfTest(new(rect.X + 16, rect.Y + 16));
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
                await WaitFramesResampledAsync(Frames);
                await Frames(8);
                using var before = await Shot();
                Save(before, tag + "-before");
                foreach (var pressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Right : 0 }, true);
                var trace = new List<string>();
                var worst = 0;
                async Task Watch(string when)
                {
                    for (var frame = 1; frame <= ShopQuantityFrames; frame++)
                    {
                        using var now = await Shot();
                        var (moved, bounds) = ShopQuantityDifference(before, now, rect, area);
                        worst = Math.Max(worst, moved);
                        trace.Add($"{when}{frame} pixels {moved} {bounds}");
                        Save(now, $"{tag}-{when}{frame}");
                    }
                }
                await Watch("open");
                GD.Print($"ARC-UI-6394 shop quantity {tag}: {string.Join(" | ", trace)}");
                Require(panel.Asking && _quantityMove is { BarterSell: false }, "the right release on the stack asks how many");
                Require(QuantityPaneForSelfTest is { } pane && pane.IsVisibleInTree() && pane._background.IsVisibleInTree(), $"[{tag}] the original's pane asks the question");
                Require(panel._quantity.GetGlobalRect() is var row && !area.GetGlobalRect().Intersects(row) && !panel._panel.IsAncestorOf(panel._quantity), $"[{tag}] the diagnostic row is outside the barter window");
                var cancel = QuantityPaneForSelfTest!._buttons[QuantityPaneRules.Buttons.ToList().FindIndex(button => button.Action == QuantityPaneAction.Cancel)].GetGlobalRect().GetCenter();
                foreach (var pressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = cancel, GlobalPosition = cancel, ButtonMask = pressed ? MouseButtonMask.Left : 0 }, true);
                Require(!panel.Asking, $"[{tag}] a click on the pane's Cancel ends the question");
                await Watch("close");
                Require(!panel.Asking && worst == 0, $"[{tag}] the screen outside the pane stands still: {string.Join(" | ", trace)}");
            }
            finally
            {
                if (panel.Asking) panel.CancelQuantity();
                (_gameSettings, SteamwovenHud.Suspended) = (settings, suspended);
                SyncInterfaceHd();
            }
        }
        (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor) = (scaleMode, scaleAspect, scaleSize, scaleFactor);
        await Frames(4);
        GD.Print($"ARC-UI-6394 native-smoke shop quantity PASS stack={asked.Line!.Text}");
    }

    // The pixels outside the pane and the asked item's cells that differ, and their bounds.
    private (int Pixels, Rect2I Bounds) ShopQuantityDifference(Image before, Image now, (float X, float Y, float Width, float Height) item, AreaInventoryGridArea area)
    {
        var scale = new Vector2(before.GetWidth(), before.GetHeight()) / GetViewport().GetVisibleRect().Size;
        List<Rect2> left = [new Rect2(area.ScreenPointForSelfTest(new(item.X, item.Y)), new Vector2(item.Width, item.Height) * area.FrameScale).Grow(2)];
        if (QuantityPaneForSelfTest is { } pane) _shopPaneRect = pane._background.GetGlobalRect().Grow(1);
        if (_shopPaneRect is { } shown) left.Add(shown);
        var (pixels, bounds, width) = (0, new Rect2I(), before.GetWidth());
        using var first = (Image)before.Duplicate();
        using var second = (Image)now.Duplicate();
        first.Convert(Image.Format.Rgba8); second.Convert(Image.Format.Rgba8);
        var a = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(first.GetData());
        var b = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(second.GetData());
        for (var y = 0; y < before.GetHeight(); y++)
        {
            if (a.Slice(y * width, width).SequenceEqual(b.Slice(y * width, width))) continue;
            for (var x = 0; x < width; x++)
            {
                if (a[y * width + x] == b[y * width + x] || left.Any(rect => rect.HasPoint(new Vector2(x + .5f, y + .5f) / scale))) continue;
                bounds = pixels++ == 0 ? new(x, y, 1, 1) : bounds.Merge(new(x, y, 1, 1));
            }
        }
        return (pixels, bounds);
    }

    private Rect2? _shopPaneRect;
}
