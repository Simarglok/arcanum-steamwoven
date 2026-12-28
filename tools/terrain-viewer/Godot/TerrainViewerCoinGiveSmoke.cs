using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The coins step of the stages container, junk and loot-worn (a container, a junk pile, a body): the hero's coins go into the open loot window's holder by the window's own releases.
public partial class ViewerToolsApp
{
    /// <summary>
    /// A right release on the hero's coins, then their drag onto the holder's grid (ledger R5773-1, R5773-4): each opens the quantity question; Cancel moves nothing, Accept moves the count shown, and the
    /// coins are taken back. A drag onto the holder's picture puts them back without a question. A hero with fewer than five coins is given five first.
    /// </summary>
    private async Task<string> GiveCoinsThroughWindowAsync(Action<bool, string> require)
    {
        const int Count = 2;
        var session = _areaSession!;
        var panel = _inventoryPanel!;
        var grid = panel._area;
        require(InventoryOpen && panel.ArtMode && grid.LootLook, "the coins step needs the loot window in the game's art");
        if (session.QueryGold() < 5)
        {
            require(session.GiveGoldToHero(session.Version, 5).Disposition == GameSessionDisposition.Changed, "the hero got coins to give");
            SyncAreaInventory();
        }
        var gold = session.QueryGold();
        int Lying() => panel.ViewForSelfTest!.Loot.Where(line => line.StackKind is { Type: SessionItemType.Gold }).Sum(line => line.Units);
        var before = Lying();
        // frames: a release reaches the app by a deferred call, within a few frames
        async Task Frames(Func<bool> done) { for (var frame = 0; frame < 8 && !done(); frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        Vector2 Coins()
        {
            var cell = panel.ViewForSelfTest!.Grid.FirstOrDefault(item => item.Entity == SessionHeroGrid.GoldEntity);
            require(cell is not null, "the hero's coins lie on its grid");
            return AreaInventoryGridArea.CellCentre(cell!.Slot);
        }
        void Drag(Vector2 to)
        {
            grid.PressAt(Coins());
            require(grid.Held is { Partner: false, Entity: SessionHeroGrid.GoldEntity }, "a press on the hero's coins holds them");
            grid.ReleaseAt(to);
        }
        var cellOfHolder = new Vector2(AreaLootArtLayout.GridX + AreaLootArtLayout.CellPixels / 2f, AreaLootArtLayout.GridY + AreaLootArtLayout.CellPixels / 2f);
        (string Name, Action Release)[] ways = [("right release", () => grid.RightReleaseAt(Coins())), ("drag", () => Drag(cellOfHolder))];
        foreach (var (name, release) in ways)
        {
            foreach (var accept in new[] { false, true })
            {
                // frames: a release of the step before reaches the app by a deferred call
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _itemSounds.Clear();
                release();
                await Frames(() => panel.Asking);
                await CoinGiveCaptureAsync($"{panel.Holder}-{name}", require);
                require(panel.Asking && _quantityMove is { GiveTo: { } to, Item: SessionHeroGrid.GoldEntity } asked && to == panel.Holder && asked.Units == gold,
                    $"a {name} of {gold} coins asks how many: {_inventoryStatus}");
                RequireHeardItemSounds($"a {name} of coins, before the count", $"lift {SessionHeroGrid.GoldEntity}", $"drop {SessionHeroGrid.GoldEntity}");
                panel.PressQuantity(QuantityAction.Digit, Count);
                if (accept) panel.AcceptQuantity(); else panel.CancelQuantity();
                await Frames(() => _quantityMove is null);
                RequireHeardItemSounds("the answer to the count");
                var moved = accept ? Count : 0;
                require(!panel.Asking && session.QueryGold() == gold - moved && Lying() == before + moved,
                    $"{name}, {(accept ? "Accept" : "Cancel")}: {moved} coins in the holder ({before} -> {Lying()}, the hero {gold} -> {session.QueryGold()}): {_inventoryStatus}");
            }
            // The coins given join a stack that lay there; the same count comes back out of it.
            TakeFromBody(panel.ViewForSelfTest!.Loot.First(line => line.StackKind is { Type: SessionItemType.Gold }).Entity);
            if (panel.Asking) { panel.PressQuantity(QuantityAction.Digit, Count); panel.AcceptQuantity(); }
            require(session.QueryGold() == gold && Lying() == before, $"{name}: the coins came back: {_inventoryStatus}");
        }
        var picture = new Vector2(AreaLootArtLayout.Image.X + AreaLootArtLayout.CellPixels, AreaLootArtLayout.Image.Y + AreaLootArtLayout.CellPixels);
        require(AreaLootArtLayout.HitTest(picture.X, picture.Y, 0, (0, 0)) == AreaLootHit.None, "the picture is no place of either grid");
        Drag(picture);
        await Frames(() => panel.Asking);
        require(!panel.Asking && grid.Held is null && session.QueryGold() == gold && Lying() == before, $"a drag onto the picture puts the coins back: {_inventoryStatus}");
        return $"{Count} by a right release and by a drag, Cancel nothing, the picture nothing";
    }

    // ARC_COIN_GIVE_CAPTURE: a folder for the pictures after each release (never in git).
    private async Task CoinGiveCaptureAsync(string name, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_COIN_GIVE_CAPTURE") is not { Length: > 0 } folder) return;
        for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var shot = GetViewport().GetTexture().GetImage();
        require(shot.SavePng(System.IO.Path.Combine(folder, name.Replace(':', '_').Replace(' ', '-') + ".png")) == Error.Ok, "the capture was saved");
    }
}
