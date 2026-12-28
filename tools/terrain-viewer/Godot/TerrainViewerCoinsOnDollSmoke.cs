using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The refused slot step of the stage loot-worn: coins of the looted body released on the hero's doll, by the window's own press and release.
public partial class ViewerToolsApp
{
    /// <summary>
    /// The body gets some of the hero's coins; released on a slot of the hero's doll they stay with the body and line 103 of <c>mes\item.mes</c> is posted once (ledger R6490-3). The coins are taken back at the end.
    /// ARC_COINS_ON_DOLL_CAPTURE=PATH.png saves the view after the release.
    /// </summary>
    private async Task<string> CoinsOnHeroDollStepAsync(AreaInventoryGridArea grid, AreaInventoryPanel panel, GameSessionOwner session, string body)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-6514 coins on the hero's doll smoke: " + why); }
        if (session.QueryGold() < 5) Require(session.GiveGoldToHero(session.Version, 5).Disposition == GameSessionDisposition.Changed, "the hero got coins to give");
        Require(AreaInventoryHost.Moved(AreaLootMoves.GiveStack(session, _inventoryHost!, body, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, 5)), "the body got coins");
        panel.Render(InventoryView(body), "");
        // frames: a release reaches the app by a deferred call, and the line is posted at the next frame
        async Task Frames(int count) { for (var frame = 0; frame < count; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        await Frames(2);
        var coins = panel.ViewForSelfTest!.LootGrid.Single(entry => entry.Kind.Type == SessionItemType.Gold);
        int? Lying() => session.QueryHolderItems(body)!.Single(item => item.Entity == coins.Entity).Facts.Quantity;
        void TakeBack()
        {
            Require(AreaInventoryHost.Moved(AreaLootMoves.TakeStack(session, _inventoryHost!, body, coins.Entity, coins.Kind, 5)), "the coins come back");
            panel.Render(InventoryView(body), "");
        }
        if (AreaLootArtLayout.ItemRect(coins, grid.LootScroll) is not { } rect) { TakeBack(); return "not driven (the coins lie below the shown rows)"; }
        ClearLevelMessages();
        var (gold, units, posted) = (session.QueryGold(), Lying(), _itemRefusalMessagesPosted);
        grid.SetHeroDoll(true);
        grid.PressAt(CentreOf(rect));
        Require(grid.Held is { Partner: true } held && held.Entity == coins.Entity, "a press lifts the body's coins");
        grid.ReleaseAt(CentreOf(AreaHeroDollToggle.SlotRects[EquipmentSlot.Helmet]));
        await Frames(8);
        if (System.Environment.GetEnvironmentVariable("ARC_COINS_ON_DOLL_CAPTURE") is { Length: > 0 } capture)
        {
            // The stage hides the interface bars; the message window is in them.
            var bars = _gameBarForSelfTest;
            _gameBarForSelfTest = true;
            await Frames(4);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var shot = GetViewport().GetTexture().GetImage();
            Require(shot.SavePng(capture) == Error.Ok, "the capture is saved");
            _gameBarForSelfTest = bars;
        }
        Require((session.QueryGold(), Lying()) == (gold, units) && grid.Held is null, "the coins stay with the body");
        Require(_itemRefusalMessagesPosted == posted + 1, $"the line is posted once, not {_itemRefusalMessagesPosted - posted} times: {_inventoryStatus}");
        var line = LevelTexts(TimeSpan.FromSeconds(30))?.Text(AreaLevelTexts.ItemPath, 103);
        Require(line is not null && _messageLog.Shown == AreaMessageEntry.Text(AreaMessageKind.Message, line), "the message window shows line 103");
        grid.SetHeroDoll(false);
        TakeBack();
        ClearLevelMessages();
        return "PASS line 103 once";
    }
}
