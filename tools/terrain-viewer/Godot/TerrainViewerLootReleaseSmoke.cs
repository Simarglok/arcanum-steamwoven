using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// A step of <c>loot-worn</c> (ledger R6489-1 to R6489-3): <paramref name="item"/>, which lies in the hero's grid, is dragged onto a free place of the body's grid that is not its first one and lies there; taken back, it is dragged onto the
    /// body's empty wear slot <paramref name="slot"/>, and the body wears it. The run ends with the item in the hero's grid. ARC_AREA_LOOT_RELEASE_CAPTURE saves the view after each release under the caller's ignored path (never committed).
    /// </summary>
    private async Task<string> LootReleaseStepAsync(AreaInventoryGridArea grid, AreaInventoryPanel panel, GameSessionOwner session, string body, SessionMapId mapId, string item, EquipmentSlot slot)
    {
        void Require(bool value, string why) { if (value) return; GD.Print("ARC-UI-6489 loot release FAIL: " + why); throw new InvalidOperationException("ARC-UI-6489 loot release"); }
        SessionInventoryItem? Lying() => session.QueryMapInventory(mapId)!.Holders.Single(h => h.Entity == body).Items.FirstOrDefault(held => held.Entity == item);
        // frames: an input event reaches the app within a few frames
        async Task Frames(Func<bool> done) { for (var frame = 0; frame < 8 && !done(); frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task DragAsync(Vector2 to)
        {
            var own = panel.ViewForSelfTest!.Grid.Single(entry => entry.Entity == item);
            grid.PressAt(AreaInventoryGridArea.CellCentre(own.Slot));
            Require(grid.Held is { Partner: false } held && held.Entity == item, $"a press lifts {item} from the hero's grid");
            grid.ReleaseAt(to);
            await Frames(() => Lying() is not null);
        }
        async Task BackAsync()
        {
            Require(AreaInventoryHost.Moved(_inventoryHost!.Loot(session, body, item)), $"{item} goes back to the hero");
            panel.Render(InventoryView(body), "taken back");
            await Frames(() => false);
        }
        grid.SetHeroDoll(false); grid.SetBodyDoll(false);
        await Frames(() => panel.ViewForSelfTest!.Grid.Any(entry => entry.Entity == item));
        if (panel.ViewForSelfTest!.Grid.FirstOrDefault(entry => entry.Entity == item) is not { } lifted) return $"not driven ({item} does not lie in the hero's grid)";
        var shown = panel.ViewForSelfTest!.LootGrid;
        bool Free(int place) => place % AreaLootArtLayout.Columns + lifted.Width <= AreaLootArtLayout.Columns && Enumerable.Range(0, lifted.Height).All(row =>
            Enumerable.Range(0, lifted.Width).All(column => AreaLootArtLayout.ItemAt(shown, place + row * AreaLootArtLayout.Columns + column) is null));
        var first = grid.LootScroll * AreaLootArtLayout.Columns;
        var places = Enumerable.Range(first, (AreaLootArtLayout.ShownRows - Math.Min(lifted.Height, AreaLootArtLayout.ShownRows) + 1) * AreaLootArtLayout.Columns).Where(Free).ToArray();
        if (places.Length < 2) return $"not driven (the body's shown rows have {places.Length} free places for {item})";
        var place = places[^1];
        await DragAsync(new(AreaLootArtLayout.GridX + (place % 10 + .5f) * AreaLootArtLayout.CellPixels, AreaLootArtLayout.GridY + (place / 10 - grid.LootScroll + .5f) * AreaLootArtLayout.CellPixels));
        if (Lying() is not { } laid) return $"not driven (the give of {item} was refused: {_inventoryStatus})";
        await SaveReleaseViewAsync("cell");
        Require(laid.Facts.InventoryLocation == place && panel.ViewForSelfTest!.LootGrid.Single(entry => entry.Entity == item).Location == place, $"{item} lies on the released cell {place}, not on {laid.Facts.InventoryLocation}");
        await BackAsync();
        grid.SetBodyDoll(true);
        if (panel.ViewForSelfTest!.BodyDoll.Any(entry => entry.Slot == slot && entry.Entity is not null)) return $"cell {place}; the slot {slot} is filled";
        var (x, y, width, height) = AreaLootArtLayout.BodySlotRects[slot];
        await DragAsync(new(x + width / 2f, y + height / 2f));
        await SaveReleaseViewAsync("doll");
        // The item came from this slot of this body, so the wear test takes it: only the weight or a script may refuse.
        Require(!_inventoryStatus.Contains("went back", StringComparison.Ordinal), $"the slot {slot} takes {item}: {_inventoryStatus}");
        if (Lying() is not { } worn) return $"cell {place}; the slot {slot} refused {item}: {_inventoryStatus}";
        Require(worn.Facts.Worn && worn.Facts.InventoryLocation == (int)slot && panel.ViewForSelfTest!.BodyDoll.Single(entry => entry.Slot == slot).Entity == item, $"the body wears {item} on {slot}");
        await BackAsync();
        grid.SetBodyDoll(false);
        return $"cell {place}, then worn by the body on {slot}, and taken back";
    }

    private async Task SaveReleaseViewAsync(string name)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_LOOT_RELEASE_CAPTURE") is not { Length: > 0 } folder) return;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        if (image.SavePng(System.IO.Path.Combine(folder, $"loot-release-{name}.png")) != Error.Ok) throw new InvalidOperationException("ARC_AREA_LOOT_RELEASE_CAPTURE");
    }
}
