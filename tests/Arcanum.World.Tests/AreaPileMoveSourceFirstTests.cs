using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4473 (ledger IAT32; exe 0x464830, 0x4658E0, 0x463E20, 0x447220): a gold or ammunition move to a destination without a pile or stack changes its source first (the insert-item run, then the reduce or destroy) and only then makes the
/// new destination object, so that object's get, insert check and insert-item see the reduced source; a refused new stack lies on the tile with its units while the source stays reduced, for the hero too; a refused restock line item runs its destroy script (2).
/// The order is read through the host's insert check (it runs after the get script and before the object is made) and through a script that reads the reduced source. On main the destination was made first.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    // The viewer attaches the holders' cells; the source-first order holds only where a refused destination can lie on the tile.
    private static (AreaItemScriptHost Items, string Npc) ItemHostOnTile(GameSessionOwner session, ScriptContent content, SessionItemKind kind, (int Point, int Script)[] scripts, bool arrows = false, int npcCoins = 0)
    {
        session.AttachHolderCells(_ => new Arcanum.Simulation.Movement.CellCoord(40, 40));
        return ItemHostWithHolders(session, content, kind, scripts, arrows, npcCoins);
    }

    private static readonly SessionInsertCheck RefusingNoRoom = _ => SessionInsertVerdict.NoRoom;

    [TestMethod]
    public void A_new_npc_pile_of_a_gold_gift_is_made_after_the_hero_s_coins_were_taken()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, npc) = ItemHostOnTile(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.InsertItem, 972)]);
            var seen = -1;
            var given = session.GiveGoldToNpc(session.Version, npc, 500, SessionHeroGrid.GoldKind, _ => { seen = session.QueryGold(); return SessionInsertVerdict.Accepted; }, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
            Assert.AreEqual(0, seen, "the insert check of the new pile saw the hero without its coins");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the new pile's insert-item read the hero without coins");
            Assert.AreEqual(500, session.QueryNpcGold(npc) ?? 0);
        });
    }

    [TestMethod]
    public void A_new_npc_pile_of_a_move_between_npcs_is_made_after_the_source_pile_was_destroyed()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, npc) = ItemHostOnTile(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, 961)], npcCoins: 100);
            var seen = -1;
            var moved = session.MoveGoldBetweenNpcs(session.Version, npc, "npc2", 100, SessionHeroGrid.GoldKind, _ => { seen = session.QueryNpcGold(npc) ?? 0; return SessionInsertVerdict.Accepted; }, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure));
            Assert.AreEqual(0, seen, "the insert check of the new pile saw the source pile gone");
            Assert.AreEqual(100, session.QueryNpcGold("npc2") ?? 0);
        });
    }

    [TestMethod]
    public void A_new_npc_pile_refused_by_the_check_lies_on_the_tile_after_the_source_was_taken()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, npc) = ItemHostOnTile(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, 961)], npcCoins: 100);
            var moved = session.MoveGoldBetweenNpcs(session.Version, npc, "npc2", 60, SessionHeroGrid.GoldKind, RefusingNoRoom, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure));
            Assert.AreEqual(40, session.QueryNpcGold(npc) ?? 0, "the source stays reduced");
            Assert.AreEqual(0, session.QueryNpcGold("npc2") ?? 0);
            Assert.AreEqual(1, session.QueryPlacedItems().Count, "the refused pile lies on the tile");
        });
    }

    [TestMethod]
    public void A_new_hero_stack_of_an_ammunition_take_is_made_after_the_npc_stack_was_reduced()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, _) = ItemHostOnTile(session, content, Bullets, [(SessionScriptPoint.Get, 961)], arrows: true);
            var seen = -1;
            var taken = session.TakeAmmoFromNpc(session.Version, "npc", "arrows", 30, Bullets, _ => { seen = session.QueryAmmo("arrows")!.Value.Units; return SessionInsertVerdict.Accepted; }, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
            Assert.AreEqual(10, seen, "the hero stack's insert check saw the reduced source");
            Assert.AreEqual(30, session.QueryAmmo(taken.Item!)!.Value.Units);
        });
    }

    [TestMethod]
    public void A_refused_new_hero_stack_lies_on_the_heros_tile_and_the_source_stays_reduced()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, _) = ItemHostOnTile(session, content, Bullets, [(SessionScriptPoint.Get, 961)], arrows: true);
            var taken = session.TakeAmmoFromNpc(session.Version, "npc", "arrows", 30, Bullets, RefusingNoRoom, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure), "the move stands");
            Assert.AreEqual(10, session.QueryAmmo("arrows")!.Value.Units, "the source stays reduced");
            var lying = session.QueryPlacedItems();
            Assert.AreEqual(1, lying.Count, "the refused stack lies on the tile");
            Assert.AreEqual(30, session.QueryAmmo(lying[0].Entity)!.Value.Units, "with its units");
        });
    }

    [TestMethod]
    public void A_new_npc_stack_of_an_ammunition_gift_is_made_after_the_hero_stack_was_emptied()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, _) = ItemHostOnTile(session, content, Bullets, [(SessionScriptPoint.Get, 961)], arrows: true);
            var stack = session.TakeAmmoFromNpc(session.Version, "npc", "arrows", 30, Bullets, AcceptInsert, items).Item!;
            var seen = true;
            var given = session.GiveAmmoToNpc(session.Version, "npc2", stack, 30, Bullets, _ => { seen = session.QueryAmmo(stack) is not null; return SessionInsertVerdict.Accepted; }, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
            Assert.IsFalse(seen, "the new stack's insert check saw the hero's stack gone");
        });
    }

    [TestMethod]
    public void A_barter_opening_makes_the_merchants_new_pile_after_the_containers_pile_was_destroyed()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            AreaUseScriptHost host = null!;
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
            host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
            session.AttachHolderCells(_ => new Arcanum.Simulation.Movement.CellCoord(40, 40));
            var facts = new SessionItemFacts(SessionHeroGrid.GoldKind, 1, 0, 0, 50, []);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], []), new SessionSeedHolder("chest", SessionHolderKind.Container, false, false, [], ["g1"])],
                [new SessionSeedItem("g1", facts, null)])).Disposition);
            session.AttachItemScripts(prototype => prototype == SessionHeroGrid.GoldKind.Prototype ? [new SessionPrototypeScript(SessionScriptPoint.Get, 961, 0, 0)] : null);
            var chestPilesSeen = -1;
            var opened = session.OpenBarter(session.Version, "npc", "chest", identify: false, SessionHeroGrid.GoldKind,
                _ => { chestPilesSeen = session.QueryHolderItems("chest")?.Count ?? 0; return SessionInsertVerdict.Accepted; }, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (opened.Disposition, opened.Failure));
            Assert.AreEqual(0, chestPilesSeen, "the merchant's new pile was made after the container's pile was destroyed");
            Assert.AreEqual(50, session.QueryNpcGold("npc") ?? 0);
        });
    }

    [TestMethod]
    public void A_barter_opening_over_a_scripted_container_pile_makes_the_merchants_pile_after_the_pile_was_destroyed()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            AreaUseScriptHost host = null!;
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
            host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
            session.AttachHolderCells(_ => new Arcanum.Simulation.Movement.CellCoord(40, 40));
            var facts = new SessionItemFacts(SessionHeroGrid.GoldKind, 1, 0, 0, 50, [SessionScriptPoint.InsertItem]);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], []), new SessionSeedHolder("chest", SessionHolderKind.Container, false, false, [], ["g1"])],
                [new SessionSeedItem("g1", facts, null)])).Disposition);
            session.AttachItemScripts(prototype => prototype == SessionHeroGrid.GoldKind.Prototype ? [new SessionPrototypeScript(SessionScriptPoint.InsertItem, 961, 0, 0)] : null);
            var seen = -1;
            var opened = session.OpenBarter(session.Version, "npc", "chest", identify: true, SessionHeroGrid.GoldKind,
                _ => { seen = session.QueryHolderItems("chest")?.Count ?? 0; return SessionInsertVerdict.Accepted; }, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (opened.Disposition, opened.Failure));
            Assert.AreEqual(0, seen, "the new pile's check saw the container's pile destroyed");
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the new pile's insert-item ran at its line (the seed pile's own script is the map data's, not this host's)");
            Assert.AreEqual(50, session.QueryNpcGold("npc") ?? 0);
        });
    }

    [TestMethod]
    public void A_move_whose_new_destination_has_no_place_on_the_tile_keeps_the_planned_order_and_a_refusal_changes_nothing()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, npc) = ItemHostWithHolders(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, 961)], npcCoins: 100);
            var moved = session.MoveGoldBetweenNpcs(session.Version, npc, "npc2", 60, SessionHeroGrid.GoldKind, RefusingNoRoom, items);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused), (moved.Disposition, moved.Failure));
            Assert.AreEqual(100, session.QueryNpcGold(npc) ?? 0, "without a tile for the object the source is not touched");
        });
    }

    [TestMethod]
    public void A_refused_hero_stack_of_a_gold_gift_lies_on_the_npcs_tile_with_the_hero_s_coins_gone()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, npc) = ItemHostOnTile(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, 961)]);
            var given = session.GiveGoldToNpc(session.Version, npc, 500, SessionHeroGrid.GoldKind, RefusingNoRoom, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
            Assert.AreEqual(0, session.QueryGold());
            Assert.AreEqual(1, session.QueryPlacedItems().Count);
        });
    }

    private sealed class RefusedLineWorld(ISessionItemScriptHost scripts, SessionItemKind kind) : ISessionRestockWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public RestockHolder? RestockFacts(SessionMapId map, string entity) => new(RestockHolderKind.Npc, 5, false, false, 0, false);
        public string? RestockMerchant(SessionMapId map, string container) => null;
        public bool Persistent(SessionMapId map, string item) => false;
        public SessionRestockSet RestockSet(int source) => new(SessionRestockSetStatus.Read, new(0, 0, [new RestockLine(100, kind.Prototype - 20)]));
        public SessionRestockItem? RestockItem(int basicPrototype) => new(kind);
        public SessionItemKind RestockPileKind => SessionHeroGrid.GoldKind;
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => _ => SessionInsertVerdict.NoRoom;
        public bool RestockReady => true;
        public ISessionItemScriptHost? ItemScripts(SessionMapId map) => scripts;
    }

    [TestMethod]
    public void A_restock_line_item_the_insert_refuses_runs_its_destroy_script_at_its_line_before_it_is_deleted()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, _) = ItemHostOnTile(session, content, RingA, [(SessionScriptPoint.Destroy, 961)]);
            var done = session.RegenerateInventory(session.Version, "npc", new RefusedLineWorld(items, RingA));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (done.Disposition, done.Failure));
            Assert.AreEqual(1, done.Regeneration!.Refused, "the line item was refused");
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "its destroy script adjusted at its line");
            Assert.AreEqual(0, done.Regeneration.Created.Count, "no item was made");
        });
    }
}
