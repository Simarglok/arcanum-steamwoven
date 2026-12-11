using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4505 (ledger IAT32; exe 0x464830, 0x4658E0, 0x461810, 0x466640, 0x4D3380, 0x572640): after a pile or stack move changed its source, no refusal of the destination loses the units: the original's object already lies on the tile and
/// nothing can abort the move after the source changed (a map change a script asks for is only requested). A get script whose run fails or sends the hero to another map, or a tile that is gone after the insert check, leave the new pile or stack on the tile
/// noted before the get script ran; a refused merchant pile of the barter opening does not end it (0x572640 ignores the answer and looks for the next pile).</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    // Script 860 (the hero teleported to another map) and 964 (an adjust and a queued slide: the run is refused after its first line applied) as the new pile's get script.
    private const int HeroAwayScript = 860, FailingRunScript = 964;

    private static void AssertPileOnTile(GameSessionOwner session)
    {
        var lying = session.QueryPlacedItems();
        Assert.AreEqual(1, lying.Count, "the new pile lies on the tile");
        Assert.AreEqual(SessionHeroGrid.GoldKind.Prototype, lying[0].Kind.Prototype, "a gold pile");
    }

    [TestMethod]
    public void A_new_pile_whose_get_run_fails_after_the_source_changed_lies_on_the_tile_with_its_coins()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, npc) = ItemHostOnTile(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, FailingRunScript)], npcCoins: 100);
            var moved = session.MoveGoldBetweenNpcs(session.Version, npc, "npc2", 60, SessionHeroGrid.GoldKind, AcceptInsert, items);
            Assert.AreEqual(GameSessionDisposition.Changed, moved.Disposition);
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, moved.Failure, "the failure is named");
            Assert.AreEqual(40, session.QueryNpcGold(npc) ?? 0);
            Assert.AreEqual(0, session.QueryNpcGold("npc2") ?? 0);
            AssertPileOnTile(session);
        });
    }

    [TestMethod]
    public void A_new_pile_whose_get_script_sends_the_hero_to_another_map_lies_on_the_tile_it_was_made_on()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, npc) = ItemHostOnTile(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, HeroAwayScript)]);
            var map = new SessionMapId(1);
            var given = session.GiveGoldToNpc(session.Version, npc, 500, SessionHeroGrid.GoldKind, AcceptInsert, items);
            Assert.AreEqual(GameSessionDisposition.Changed, given.Disposition);
            Assert.AreEqual(0, session.QueryGold(), "the coins left the hero");
            var lying = session.QueryPlacedItems();
            Assert.AreEqual(1, lying.Count, "and lie on the tile of the old map");
            Assert.AreEqual(map, lying[0].Map);
        });
    }

    [TestMethod]
    public void A_tile_that_is_gone_after_the_insert_check_still_holds_the_refused_pile()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var tile = true;
            var (items, npc) = ItemHostOnTile(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, 961)], npcCoins: 100);
            session.AttachHolderCells(_ => tile ? new CellCoord(40, 40) : null);
            var moved = session.MoveGoldBetweenNpcs(session.Version, npc, "npc2", 60, SessionHeroGrid.GoldKind, _ => { tile = false; return SessionInsertVerdict.NoRoom; }, items);
            Assert.AreEqual(GameSessionDisposition.Changed, moved.Disposition);
            Assert.AreEqual(40, session.QueryNpcGold(npc) ?? 0);
            AssertPileOnTile(session);
        });
    }

    [TestMethod]
    public void A_hero_stack_whose_get_run_fails_after_the_npc_stack_was_reduced_lies_on_the_heros_tile()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, _) = ItemHostOnTile(session, content, Bullets, [(SessionScriptPoint.Get, FailingRunScript)], arrows: true);
            var taken = session.TakeAmmoFromNpc(session.Version, "npc", "arrows", 30, Bullets, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (taken.Disposition, taken.Failure));
            Assert.AreEqual(10, session.QueryAmmo("arrows")!.Value.Units);
            var lying = session.QueryPlacedItems();
            Assert.AreEqual(1, lying.Count);
            Assert.AreEqual(30, session.QueryAmmo(lying[0].Entity)!.Value.Units, "the units are on the tile");
        });
    }

    [TestMethod]
    public void A_refused_merchant_pile_of_the_barter_opening_does_not_end_it_and_every_pile_is_moved()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            AreaUseScriptHost host = null!;
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
            host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
            session.AttachHolderCells(_ => new CellCoord(40, 40));
            var facts = new SessionItemFacts(SessionHeroGrid.GoldKind, 1, 0, 0, 50, [SessionScriptPoint.InsertItem]);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], []), new SessionSeedHolder("chest", SessionHolderKind.Container, false, false, [], ["g1", "g2"])],
                [new SessionSeedItem("g1", facts, null), new SessionSeedItem("g2", facts, null)])).Disposition);
            session.AttachItemScripts(prototype => prototype == SessionHeroGrid.GoldKind.Prototype ? [new SessionPrototypeScript(SessionScriptPoint.Get, 961, 0, 0)] : null);
            var opened = session.OpenBarter(session.Version, "npc", "chest", identify: false, SessionHeroGrid.GoldKind, _ => SessionInsertVerdict.NoRoom, items);
            Assert.AreEqual(GameSessionDisposition.Changed, opened.Disposition);
            Assert.AreEqual(2, opened.Piles, "both piles moved");
            Assert.AreEqual(100, opened.Coins);
            Assert.AreEqual(0, session.QueryHolderItems("chest")?.Count ?? 0, "the container is empty");
            Assert.AreEqual(2, session.QueryPlacedItems().Count, "each refused merchant pile lies on the tile: the next pile makes a new one");
        });
    }

    [TestMethod]
    public void A_barter_opening_without_a_tile_source_keeps_the_planned_order_and_credits_each_pile_once()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            AreaUseScriptHost host = null!;
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
            host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
            var facts = new SessionItemFacts(SessionHeroGrid.GoldKind, 1, 0, 0, 50, [SessionScriptPoint.InsertItem]);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], []), new SessionSeedHolder("chest", SessionHolderKind.Container, false, false, [], ["g1", "g2"])],
                [new SessionSeedItem("g1", facts, null), new SessionSeedItem("g2", facts, null)])).Disposition);
            session.AttachItemScripts(prototype => prototype == SessionHeroGrid.GoldKind.Prototype ? [new SessionPrototypeScript(SessionScriptPoint.Get, 961, 0, 0)] : null);
            var opened = session.OpenBarter(session.Version, "npc", "chest", identify: false, SessionHeroGrid.GoldKind, _ => SessionInsertVerdict.Accepted, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 100), (opened.Disposition, opened.Failure, opened.Coins));
            Assert.AreEqual(100, session.QueryNpcGold("npc") ?? 0, "the first pile is not counted twice");
        });
    }
}
