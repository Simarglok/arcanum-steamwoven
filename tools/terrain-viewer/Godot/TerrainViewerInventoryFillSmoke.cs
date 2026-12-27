using Arcanum.Presentation;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The dark red fills of the inventory window, read back from the screen: under the remembered item of the identify and repair windows and under a too heavy weapon every pixel is the window's own with (64, 0, 0) added, or
    /// the item's picture unchanged. The hero's first grid item stands for both. With a <paramref name="capture"/> prefix the two pictures are saved. (ARC-UI-6259)
    /// </summary>
    private async Task<string> CheckInventoryFillsAsync(AreaInventoryGridArea area, Func<int, Task> frames, Action<bool, string> require, string? capture = null, bool check = true)
    {
        var (view, service) = (area._view, area.ServiceFrame);
        require(view is { Grid.Count: > 0, HeroRatings: not null } && area.Look is not null, "the inventory window shows an item and the hero's ratings");
        var item = view!.Grid.OrderByDescending(entry => entry.Width * entry.Height).First();
        async Task<Image> Shown(AreaInventoryView shown, AreaServiceFrame? frame)
        {
            area.SetService(frame);
            area.Render(shown);
            await frames(3);
            await WaitFramesResampledAsync(frames);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        AreaInventoryView Weapon(bool heavy) => view with
        {
            Doll = [.. view.Doll.Where(slot => slot.Slot != EquipmentSlot.Weapon), new AreaDollSlot(EquipmentSlot.Weapon, item.Entity, item.Name)],
            HeroRatings = view.HeroRatings! with { WeaponTooHeavy = heavy },
        };
        var weaponRect = AreaInventoryDrag.SlotRects[EquipmentSlot.Weapon];
        var cells = AreaServiceArtLayout.SelectedRect(view, item.Entity)!.Value;
        var report = new List<string>();
        try
        {
            foreach (var (name, plain, filled, rect) in new[]
            {
                ("weapon", (Weapon(false), (AreaServiceFrame?)null), (Weapon(true), (AreaServiceFrame?)null), new Rect2(weaponRect.X, weaponRect.Y, weaponRect.Width, weaponRect.Height)),
                ("selected", (view, new AreaServiceFrame(null, "", null)), (view, new AreaServiceFrame(null, "", item.Entity)), new Rect2(cells.X, cells.Y, cells.Width, cells.Height)),
            })
            {
                using var before = await Shown(plain.Item1, plain.Item2);
                using var after = await Shown(filled.Item1, filled.Item2);
                if (capture is not null) require(after.SavePng($"{capture}-{name}.png") == Error.Ok, "the picture is saved");
                var scale = GetViewport().GetVisibleRect().Size.X > 0 ? before.GetWidth() / GetViewport().GetVisibleRect().Size.X : 1;
                var corner = area.GetGlobalTransformWithCanvas() * (rect.Position * area._scale) * scale;
                var end = area.GetGlobalTransformWithCanvas() * (rect.End * area._scale) * scale;
                var (added, kept, wrong) = (0, 0, 0);
                for (var y = (int)corner.Y + 2; y < (int)end.Y - 2; y++)
                    for (var x = (int)corner.X + 2; x < (int)end.X - 2; x++)
                    {
                        var (a, b) = (before.GetPixel(x, y), after.GetPixel(x, y));
                        bool Is(int red) => Math.Abs(b.R8 - Math.Min(255, a.R8 + red)) <= 1 && Math.Abs(b.G8 - a.G8) <= 1 && Math.Abs(b.B8 - a.B8) <= 1;
                        if (Is(64)) added++;
                        else if (Is(0)) kept++;
                        // The soft edge of an item lets a part of the fill through.
                        else if (b.R8 < a.R8 - 1 || b.R8 > a.R8 + 65 || Math.Abs(b.G8 - a.G8) > 1 || Math.Abs(b.B8 - a.B8) > 1) wrong++;
                    }
                report.Add($"{name} added={added} item={kept} wrong={wrong}");
                if (check) require(added > 100 && wrong == 0, $"the fill of the {name} place is added to the window's picture: {report[^1]}");
            }
        }
        finally { area.SetService(service); area.Render(view); await frames(2); }
        return string.Join(", ", report);
    }

    /// <summary>The open inventory window with a too heavy weapon and with a remembered item, saved beside ARC_AREA_BAR_CAPTURE with HD off and on. It checks nothing, so the same file takes the pictures of an older version. (ARC-UI-6259)</summary>
    private async Task CaptureInventoryFillsAsync(string tag, Func<int, Task> frames, Action<bool, string> require)
    {
        var hd = _gameSettings.HdInterface;
        try
        {
            foreach (var on in new[] { false, true })
            {
                _gameSettings = _gameSettings with { HdInterface = on };
                SyncInterfaceHd();
                await frames(6);
                var prefix = System.IO.Path.GetFullPath(System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE")!) + $"-fill-{tag}-{(on ? "hd" : "original")}";
                GD.Print("ARC-UI-6259 fills " + await CheckInventoryFillsAsync(_inventoryPanel!._area, frames, require, prefix, check: false));
            }
        }
        finally { _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await frames(4); }
    }
}
