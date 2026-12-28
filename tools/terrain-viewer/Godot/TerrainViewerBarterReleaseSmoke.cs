using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The released cell step of the stage barter: an item released on the other side's grid of the barter window, by the window's own releases.
public partial class ViewerToolsApp
{
    /// <summary>
    /// In a companion's window (no prices; the speaker follows the hero by now) one of the hero's items is given by a right release and lies on the first free place, then, taken back, dragged onto the last free place
    /// of the shown rows and lies there (0x575360, ledger R6522-1). The run ends with the item back at the hero. ARC_BARTER_COINS_CAPTURE saves the view after each release.
    /// </summary>
    private async Task<string> BarterReleaseStepAsync(GameSessionOwner session, AreaConversationHost talk, string entity, int index)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-6522 barter release smoke: " + why); }
        if (!session.QueryCompanion(entity).LedByPc) return "not driven (the speaker does not follow the hero)";
        QueueDialogBarter(talk, (entity, index));
        TakeDialogBarter();
        if (!BarterOpen || _barterPanel is not { ArtMode: true } panel || panel._area is not { BarterLook: true } grid) { if (BarterOpen) CloseBarterByPlayer(); return "not driven (the window did not open with the art)"; }
        // frames: a release reaches the app by a deferred call, within a few frames
        async Task Frames(Func<bool> done) { for (var frame = 0; frame < 8 && !done(); frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        await Frames(() => false);
        try
        {
            AreaLootGridItem? Lying(string item) => panel.ArtView!.LootGrid.FirstOrDefault(entry => entry.Entity == item);
            var single = session.QueryHeroHeld().Where(held => held.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo or SessionItemType.Key)).Select(held => held.Entity).ToHashSet();
            foreach (var own in panel.ArtView!.Grid.Where(entry => single.Contains(entry.Entity)).ToArray())
            {
                grid.RightReleaseAt(AreaInventoryGridArea.CellCentre(own.Slot));
                await Frames(() => Lying(own.Entity) is not null);
                if (Lying(own.Entity) is not { } first) continue; // no strength or room for it, or a no-drop item
                await BarterCoinsCaptureAsync("release-first-free");
                var others = panel.ArtView!.LootGrid.Where(entry => entry.Entity != own.Entity).ToArray();
                Require(_barter!.Buy(own.Entity).Moved, $"{own.Entity} comes back to the hero");
                SyncAreaBarter(force: true);
                await Frames(() => Lying(own.Entity) is null);
                bool Free(int place) => place % AreaBarterArtLayout.Columns + own.Width <= AreaBarterArtLayout.Columns && Enumerable.Range(0, own.Height).All(row =>
                    Enumerable.Range(0, own.Width).All(column => AreaLootArtLayout.ItemAt(others, place + row * AreaBarterArtLayout.Columns + column) is null));
                var top = grid.LootScroll * AreaBarterArtLayout.Columns;
                var place = Enumerable.Range(top, Math.Max(0, AreaBarterArtLayout.ShownRows - own.Height + 1) * AreaBarterArtLayout.Columns).Where(Free).DefaultIfEmpty(first.Location).Last();
                if (place == first.Location) return $"not driven (no second free place for {own.Entity} in the shown rows)";
                grid.PressAt(AreaInventoryGridArea.CellCentre(panel.ArtView!.Grid.Single(entry => entry.Entity == own.Entity).Slot));
                Require(grid.Held is { Partner: false } held && held.Entity == own.Entity, $"a press lifts {own.Entity} from the hero's grid");
                grid.ReleaseAt(new(AreaBarterArtLayout.GridX + (place % AreaBarterArtLayout.Columns + .5f) * AreaBarterArtLayout.CellPixels, AreaBarterArtLayout.GridY + (place / AreaBarterArtLayout.Columns - grid.LootScroll + .5f) * AreaBarterArtLayout.CellPixels));
                await Frames(() => Lying(own.Entity) is not null);
                await BarterCoinsCaptureAsync("release-cell");
                Require(Lying(own.Entity)?.Location == place, $"{own.Entity} lies on the released cell {place}, not on {Lying(own.Entity)?.Location.ToString() ?? "none"}: {_barterText.Message}");
                Require(_barter!.Buy(own.Entity).Moved, $"{own.Entity} comes back to the hero at the end");
                return $"PASS {own.Entity}: a right release to {first.Location}, a drag to the released cell {place}";
            }
            return "not driven (the companion takes none of the hero's items)";
        }
        finally { if (BarterOpen) CloseBarterByPlayer(); }
    }
}
