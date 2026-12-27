using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC-UI-5763, ledger R5763-1), a step of the stages inv-arrange (the own window) and loot-worn (both grids of the loot window, whose draw the barter window shares): the item is
    // broken in the session, and the pixels its picture covers keep their red and lose green and blue; a master's repair gives the first picture back. The item stays repaired.
    // ARC_AREA_BROKEN_ITEM_CAPTURE=PREFIX saves the screen as PREFIX-NAME-whole|broken|repaired.png.
    private async Task<string> BrokenItemStepAsync(AreaInventoryGridArea grid, GameSessionOwner session, string name, string entity)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-5763 broken item: " + why); }
        var view = _inventoryPanel!.CurrentView!;
        var place = view.Grid.FirstOrDefault(item => item.Entity == entity) is { } own
            ? (X: AreaInventoryDrag.GridX + own.Slot % 10 * AreaInventoryDrag.CellPixels, Y: AreaInventoryDrag.GridY + own.Slot / 10 * AreaInventoryDrag.CellPixels,
                Width: (float)own.Width * AreaInventoryDrag.CellPixels, Height: (float)own.Height * AreaInventoryDrag.CellPixels)
            : AreaLootArtLayout.FullRect(view.LootGrid.Single(item => item.Entity == entity), 0);
        if (InventoryItemArt(entity) is not { } texture || InterfaceHd.LegacyImage(texture) is not { } art) return $"{name} not driven (no picture of {entity})";
        var (x, y, w, h) = AreaInventoryArtLayout.Place(place, art.GetWidth(), art.GetHeight());
        Require(w == art.GetWidth() && h == art.GetHeight(), "the picture is drawn at its own size");
        var row = _inventoryHost!.KnownRow(entity);
        var baseline = (row is null ? null : CombatFieldReader.Read(row).Fields is { } fields ? SessionItemConditions.FromCombatFields(fields) : null) ?? new ItemCondition(20, 0, 0, false);
        async Task<Image> ShotAsync(string state)
        {
            _inventoryPanel!.Render(InventoryView(_inventoryPanel.Holder), _inventoryStatus);
            for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var shot = GetViewport().GetTexture().GetImage();
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_BROKEN_ITEM_CAPTURE") is { Length: > 0 } prefix)
                Require(shot.SavePng($"{prefix}-{name}-{state}.png") == Error.Ok, "the capture was saved");
            return shot;
        }
        // The texels with no transparent neighbour, each at the screen point of its centre.
        bool Solid(int px, int py) => px >= 0 && py >= 0 && px < art.GetWidth() && py < art.GetHeight() && art.GetPixel(px, py).A > .99f;
        var points = (from py in Enumerable.Range(0, art.GetHeight()) from px in Enumerable.Range(0, art.GetWidth())
            where Enumerable.Range(-1, 3).All(dy => Enumerable.Range(-1, 3).All(dx => Solid(px + dx, py + dy)))
            select (Vector2I)grid.FrameToScreenForSelfTest(new Vector2(x + px + .5f, y + py + .5f)).Floor()).ToArray();
        Require(points.Length > 0, "the picture has solid pixels");
        static bool Near(float a, float b) => Math.Abs(a - b) <= 2.5f / 255f;
        using var whole = await ShotAsync("whole");
        Require(points.Any(at => whole.GetPixelv(at) is var c && (c.G > .1f || c.B > .1f)), "the whole picture is not red alone");
        Require(session.DamageItem(session.Version, entity, baseline, ItemDurabilityLimits.MaxDamageStep).Break == ItemBreakStep.Broken, "the item broke");
        using var broken = await ShotAsync("broken");
        var wrong = points.Count(at => (whole.GetPixelv(at), broken.GetPixelv(at)) is var (w0, b0) && !(Near(b0.R, w0.R) && Near(b0.G, 0) && Near(b0.B, 0)));
        Require(wrong == 0, $"{wrong} of {points.Length} pixels of the broken item are not the red part of its picture");
        Require(session.RepairItem(session.Version, entity, baseline, 1, 0, RepairTraining.Master).Repair == ItemRepairStatus.Repaired, "a master repaired the item");
        using var repaired = await ShotAsync("repaired");
        wrong = points.Count(at => (whole.GetPixelv(at), repaired.GetPixelv(at)) is var (w1, r1) && !(Near(r1.R, w1.R) && Near(r1.G, w1.G) && Near(r1.B, w1.B)));
        Require(wrong == 0, $"{wrong} of {points.Length} pixels of the repaired item differ from the whole one");
        return $"{name} PASS item={entity} pixels={points.Length} hd={texture is HdInterfaceTexture { IsHd: true }}";
    }

    // The same with the HD look on, when the run was given a pack (ARC_HD_PACK); the look is put back after.
    private async Task<string> BrokenItemHdStepAsync(AreaInventoryGridArea grid, GameSessionOwner session, string entity)
    {
        if (_canvas?.HdSource?.Pack is null) return "own-hd not driven (no HD pack)";
        var before = _gameSettings.HdInterface;
        _gameSettings = _gameSettings with { HdInterface = true };
        SyncInterfaceHd();
        try
        {
            // frames: the pack's picture is decoded off the main thread
            for (var frame = 0; frame < 300 && InventoryItemArt(entity) is not HdInterfaceTexture { IsHd: true }; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            for (var frame = 0; frame < 30; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return await BrokenItemStepAsync(grid, session, "own-hd", entity);
        }
        finally
        {
            _gameSettings = _gameSettings with { HdInterface = before };
            SyncInterfaceHd();
        }
    }
}
