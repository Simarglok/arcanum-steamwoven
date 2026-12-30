using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC-DEV-339, bug B54; ARC_AREA_MAP_SMOKE_ONLY=inv-arrange, map mode with --hero): the own inventory window in the
    // game's art draws the arrange button (art 340, 763, 197); with one of the hero's items first moved to the grid's last free cell, a press and
    // release on the button (nothing held) plays 3000 and 3001 and lays the grid out row by row (the tallest, widest item at cell 0, every item
    // inside the grid, no shared cell, the same items, one revision); the next press lays it out column by column; the third press gives the
    // first layout again (the layout depends on the list order and the sizes only, and the flag alternates). NONE without a hero, with fewer than
    // two grid items, or without the window's art.
    private async Task RunAreaInvArrangeSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _inventoryHost?.Map(CurrentAreaMap) is null)
        { GD.Print($"ARC-DEV-339 native-smoke inv-arrange NONE map={_readyMapName} (no hero or inventory)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-339 inv-arrange smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_INV_ARRANGE_SMOKE_FAILED");
        }
        if (InventoryOpen) EndInventory();
        // A hero's kit may be one item: copies of its first kit item are laid on the ground next to the hero and picked up until the grid holds four.
        var kitItem = session.QueryHeroKit().FirstOrDefault();
        for (var made = 0; kitItem.Entity is not null && session.QueryHeroGrid().Items.Count < 4 && made < 4; made++)
        {
            var drop = AreaDropMapNow();
            if (drop is null) break;
            var created = session.CreateGroundItem(session.Version, kitItem.Kind, new SessionMapId(AreaRuntimes()[CurrentAreaMap].RuntimeMap), session.QueryActor().Cell, drop, DropOwner.PcSide);
            if (created.Disposition != GameSessionDisposition.Changed || created.Item is not { } entity || !AreaInventoryHost.Moved(_inventoryHost.PickUp(session, entity))) break;
        }
        var before = session.QueryHeroGrid().Items.ToArray();
        if (session.QueryHeroGrid().Unplaced.Count > 0) { GD.Print($"ARC-DEV-339 native-smoke inv-arrange NONE map={_readyMapName} (an item waits outside the grid)"); return; }
        if (before.Length < 2) { GD.Print($"ARC-DEV-339 native-smoke inv-arrange NONE map={_readyMapName} (the hero's grid holds {before.Length} item(s))"); return; }
        // One item of the grid goes to the last free cell that takes it, so the window is not already arranged.
        var scattered = false;
        foreach (var item in before)
        {
            if (_inventoryHost.GridMoveItem(session, item.Entity, _areaKitGridMove) is not { } facts) continue;
            for (var slot = SessionHeroGrid.Slots - 1; slot >= 0 && !scattered; slot--)
                scattered = session.MoveHeroItem(session.Version, item.Entity, slot, facts, _inventoryHost.InsertCheck, _inventoryHost.ItemScripts(session)).Disposition
                    == GameSessionDisposition.Changed;
            if (scattered) break;
        }
        Require(scattered, "an item of the grid moves to a far cell");
        OpenInventory();
        if (!InventoryOpen || _inventoryPanel is not { ArtMode: true } panel || panel._area is not { LootLook: false, Look: not null } grid)
        { GD.Print($"ARC-DEV-339 native-smoke inv-arrange NONE map={_readyMapName} (the window's art did not read)"); if (InventoryOpen) EndInventory(); return; }
        Require(grid.ArrangeShown, "the arrange button's art (340) is drawn");
        var art = grid.Look!.Art[AreaInventoryArtLayout.ArrangeArt];
        Require((art.GetWidth(), art.GetHeight()) == (28, 27), $"the arrange art is 28 x 27, was {art.GetWidth()} x {art.GetHeight()}");
        var centre = new Vector2(AreaInventoryArtLayout.ArrangeButton.X + art.GetWidth() / 2f, AreaInventoryArtLayout.ArrangeButton.Y + art.GetHeight() / 2f);
        Require(grid.ArrangeAt(centre) && !grid.ArrangeAt(new Vector2(AreaInventoryArtLayout.ArrangeButton.X - 1, centre.Y)) && !grid.ArrangeAt(Vector2.Zero), "the button's rectangle is the art's");
        // ARC-UI-3370: the game's own arts have these frames (340 two, 676 and 677 three), and each button shows the frame of its state; a stat button released on itself shows the hover.
        var frames = await ButtonFrameStatesAsync(grid, AreaWindowButton.Arrange, AreaWindowButton.StatWeapon, AreaWindowButton.StatArmour);
        Require(frames == "PASS arts=340:2,676:3,677:3", "the frame counts of the window's buttons: " + frames);
        var statCentre = grid.ButtonCentreForSelfTest(AreaWindowButton.StatWeapon);
        grid.PressAt(statCentre); grid.ReleaseAt(statCentre);
        Require(grid.ButtonFrame(AreaWindowButton.StatWeapon) == 2, "released on itself the button shows the hover frame");
        GD.Print($"ARC-UI-3370 native-smoke button-frames inventory {frames}");
        var sounds = new List<int>();
        panel.SoundRequested += sounds.Add;
        async Task<(IReadOnlyList<SessionHeroGridItem> Items, long Revision)> Press()
        {
            var flag = _arrangeLayout; var revision = session.Version.Revision; sounds.Clear();
            grid.PressAt(centre); grid.ReleaseAt(centre);
            // frames: an input event reaches the app within a few frames
            for (var frame = 0; frame < 6 && _arrangeLayout == flag; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(_arrangeLayout != flag, "the release reaches the app (the layout flag flips)");
            Require(sounds.SequenceEqual([AreaGameBarLayout.PressSound, AreaGameBarLayout.ReleaseSound]), $"the press plays 3000 and the release 3001, was [{string.Join(',', sounds)}]");
            return (session.QueryHeroGrid().Items.ToArray(), session.Version.Revision - revision);
        }
        void Check(IReadOnlyList<SessionHeroGridItem> items, string layout)
        {
            Require(items.Select(item => item.Entity).Order().SequenceEqual(before.Select(item => item.Entity).Order()), $"{layout}: the same items are in the grid");
            _ = InventoryGridRules.Occupied(items.Select(item => new InventoryGridItem(item.Slot, item.Width, item.Height)), SessionHeroGrid.Rows); // throws outside the grid
            var cells = items.Sum(item => item.Width * item.Height);
            var marked = InventoryGridRules.Occupied(items.Select(item => new InventoryGridItem(item.Slot, item.Width, item.Height)), SessionHeroGrid.Rows).Count(cell => cell);
            Require(marked == cells, $"{layout}: no two items share a cell ({marked} marked of {cells})");
            var first = items.OrderBy(item => item.Slot).First();
            var largest = items.OrderByDescending(item => item.Height).ThenByDescending(item => item.Width).First();
            Require(first.Slot == 0 && (first.Height, first.Width) == (largest.Height, largest.Width), $"{layout}: the tallest, widest item lies at cell 0");
        }
        var scatterSlot = session.QueryHeroGrid().Items.ToDictionary(item => item.Entity, item => item.Slot);
        var (rows, rowRevision) = await Press();
        Check(rows, "rows"); Require(rowRevision == 1, $"the first press is one revision, was {rowRevision}");
        Require(rows.Any(item => scatterSlot[item.Entity] != item.Slot), "the first press moved something");
        var (columns, _) = await Press();
        Check(columns, "columns");
        var (rowsAgain, _) = await Press();
        Check(rowsAgain, "rows again");
        Require(rowsAgain.OrderBy(item => item.Entity, StringComparer.Ordinal).SequenceEqual(rows.OrderBy(item => item.Entity, StringComparer.Ordinal)), "the third press gives the first layout again");
        panel.SoundRequested -= sounds.Add;
        GD.Print($"ARC-UI-5763 inv-arrange {await BrokenItemStepAsync(grid, session, "own", panel.ViewForSelfTest!.Grid[0].Entity)}");
        GD.Print($"ARC-UI-5763 inv-arrange {await BrokenItemHdStepAsync(grid, session, panel.ViewForSelfTest!.Grid[0].Entity)}");
        GD.Print($"ARC-UI-6543 inv-arrange {await SlotlessOnHeroDollStepAsync(grid, session, "own", () => (panel.ViewForSelfTest!.Grid, []), () => panel.Render(InventoryView(null), ""))}");
        EndInventory();
        GD.Print($"ARC-DEV-339 native-smoke inv-arrange PASS map={_readyMapName} items={rows.Count} rows=[{string.Join(' ', rows.OrderBy(i => i.Slot).Select(i => $"{i.Slot}:{i.Width}x{i.Height}"))}] " +
            $"columns=[{string.Join(' ', columns.OrderBy(i => i.Slot).Select(i => $"{i.Slot}:{i.Width}x{i.Height}"))}]");
    }

    /// <summary>
    /// ARC-UI-3370 (IW48): the frame each of <paramref name="buttons"/> shows and draws in each state: at rest, under the pointer (frame 2 where the art has three, else 0), held (1), held with the pointer moved
    /// off (0, and the other button takes no hover), back on it (1) and released away (0, no action). No button is released on itself, so nothing acts. Returns a line for the log.
    /// </summary>
    private async Task<string> ButtonFrameStatesAsync(AreaInventoryGridArea area, params AreaWindowButton[] buttons)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-3370 button frames: " + why); }
        var away = new Vector2(-40, -40);
        var counts = new List<string>();
        async Task Shows(AreaWindowButton button, int frame, string state)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(area.ButtonFrame(button) == frame && area.ButtonsDrawnForSelfTest().TryGetValue(button, out var drawn) && drawn == frame,
                $"{button} {state}: frame {area.ButtonFrame(button)}, drawn {(area.ButtonsDrawnForSelfTest().TryGetValue(button, out var got) ? got : -1)}, expected {frame}");
        }
        foreach (var button in buttons)
        {
            var count = area.Look!.ButtonFrames.GetValueOrDefault(AreaInventoryGridArea.ArtOf(button))?.Count ?? 1;
            var (hover, down) = (count > 2 ? 2 : 0, count > 1 ? 1 : 0);
            counts.Add($"{AreaInventoryGridArea.ArtOf(button)}:{count}");
            var centre = area.ButtonCentreForSelfTest(button);
            Require(area.PushButtonAt(centre) == button, $"{button} is under its art's centre");
            area.MoveAt(away); await Shows(button, 0, "at rest");
            area.MoveAt(centre); await Shows(button, hover, "under the pointer");
            area.PressAt(centre); await Shows(button, down, "held");
            area.MoveAt(away); await Shows(button, 0, "held, pointer away");
            if (buttons.Where(other => other != button).Cast<AreaWindowButton?>().FirstOrDefault() is { } next) { area.MoveAt(area.ButtonCentreForSelfTest(next)); await Shows(next, 0, $"while {button} is held"); await Shows(button, 0, "held, pointer on another"); }
            area.MoveAt(centre); await Shows(button, down, "held, pointer back");
            area.ReleaseAt(away); await Shows(button, 0, "released away");
        }
        return "PASS arts=" + string.Join(',', counts);
    }
}
