using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4459 (ledger IAT22, IAT32; exe 0x4617F0 → 0x461810 → 0x466640): the destination object a move makes for an NPC or a container (a new gold pile or ammunition stack, a script's created item, a restock's pile) with the shown map's use host
/// answering. The object exists when its get script (4) runs, the insert check follows, the object is listed with its quantity and only then its insert-item script (21) runs, each effect group applied at its line, so the later script reads what the earlier one did.
/// On main both runs were planned: the get script's adjust was collected, the insert-item's read of it was refused, and a get script that skipped the default dropped its effects with the refused move.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static (AreaItemScriptHost Items, string Npc) ItemHostWithHolders(GameSessionOwner session, ScriptContent content, SessionItemKind kind, (int Point, int Script)[] scripts, bool arrows = false, int npcCoins = 0)
    {
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], arrows ? ["arrows"] : []), new SessionSeedHolder("npc2", SessionHolderKind.Npc, false, false, [], []), new SessionSeedHolder("chest", SessionHolderKind.Container, false, false, [], [])],
            arrows ? [new SessionSeedItem("arrows", new SessionItemFacts(Bullets, 1, 0, 0, 40, []) { AmmoType = 3 }, null)] : [])).Disposition);
        if (npcCoins > 0) Assert.AreEqual(GameSessionDisposition.Changed, session.GiveGoldToNpcFromNothing(session.Version, "npc", npcCoins, SessionHeroGrid.GoldKind, AcceptInsert).Disposition);
        session.AttachItemScripts(prototype => prototype == kind.Prototype ? [.. scripts.Select(s => new SessionPrototypeScript(s.Point, s.Script, 0, 0))] : null);
        return (items, "npc");
    }

    [TestMethod]
    public void A_new_gold_pile_of_an_npc_runs_its_get_at_its_line_and_its_insert_item_after_the_coins_are_in_reading_what_get_applied()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, npc) = ItemHostWithHolders(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, 961), (SessionScriptPoint.InsertItem, 962)]);
            var given = session.GiveGoldToNpc(session.Version, npc, 500, SessionHeroGrid.GoldKind, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the get script adjusted at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the insert-item run read what the get run applied (200)");
            Assert.AreEqual(500, session.QueryNpcGold(npc) ?? 0, "the pile holds its coins");
            Assert.AreEqual(0, given.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_new_ammunition_stack_of_the_hero_runs_its_get_and_insert_item_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, _) = ItemHostWithHolders(session, content, Bullets, [(SessionScriptPoint.Get, 961), (SessionScriptPoint.InsertItem, 962)], arrows: true);
            var taken = session.TakeAmmoFromNpc(session.Version, "npc", "arrows", 30, Bullets, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the get script adjusted at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the insert-item run read what the get run applied");
            Assert.AreEqual(30, session.QueryAmmo(taken.Item!)!.Value.Units, "the new stack holds its units");
            Assert.AreEqual(0, taken.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_script_created_item_for_an_npc_runs_its_get_and_insert_item_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, npc) = ItemHostWithHolders(session, content, RingA, [(SessionScriptPoint.Get, 961), (SessionScriptPoint.InsertItem, 962)]);
            var added = session.AddItemToNpc(session.Version, npc, RingA, AcceptInsert, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (added.Disposition, added.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the insert-item run read what the get run applied");
            Assert.AreEqual(0, added.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_created_item_whose_get_script_skips_the_default_keeps_what_the_get_applied_at_its_line_and_is_refused()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, npc) = ItemHostWithHolders(session, content, RingA, [(SessionScriptPoint.Get, 969)]);
            var added = session.AddItemToNpc(session.Version, npc, RingA, AcceptInsert, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, SessionScriptPoint.Get), (added.Disposition, added.Failure, added.DeclinedBy));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the get script's adjust applied at its line and stays (IE1)");
        });
    }

    [TestMethod]
    public void A_created_item_whose_insert_item_run_is_refused_after_an_applied_line_keeps_the_item_and_the_line_IAD4()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, npc) = ItemHostWithHolders(session, content, RingA, [(SessionScriptPoint.InsertItem, 964)]);
            var added = session.AddItemToNpc(session.Version, npc, RingA, AcceptInsert, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (added.Disposition, added.Failure), "the queued slide is not an item event's");
            Assert.IsNotNull(added.Item, "the item stays in the list");
            Assert.AreEqual(HeroAlignmentStart - 50, session.QueryHeroStoredStat(19), "the adjust before the refused line applied");
        });
    }

    [TestMethod]
    public void A_gold_move_between_npcs_to_a_new_pile_runs_the_new_piles_get_and_insert_item_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, npc) = ItemHostWithHolders(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, 961), (SessionScriptPoint.InsertItem, 962)], npcCoins: 100);
            var moved = session.MoveGoldBetweenNpcs(session.Version, npc, "npc2", 100, SessionHeroGrid.GoldKind, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the new pile's get adjusted at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the new pile's insert-item read what its get applied");
            Assert.AreEqual((100, 0), (session.QueryNpcGold("npc2") ?? 0, session.QueryNpcGold(npc) ?? 0), "the pile holds the moved coins, the source is gone");
        });
    }

    [TestMethod]
    public void Ammunition_made_for_an_npc_that_holds_a_stack_raises_the_stack_before_its_insert_item_and_runs_both_scripts_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, npc) = ItemHostWithHolders(session, content, Bullets, [(SessionScriptPoint.Get, 961), (SessionScriptPoint.InsertItem, 962)], arrows: true);
            var added = session.AddItemToNpc(session.Version, npc, Bullets, AcceptInsert, (3, 10), items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (added.Disposition, added.Failure));
            Assert.AreEqual(50, session.QueryAmmo("arrows")!.Value.Units, "the units joined the stack");
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the insert-item run read what the get run applied");
        });
    }

    private sealed class RestockWorld(ISessionItemScriptHost scripts, RestockHolderKind kind) : ISessionRestockWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public RestockHolder? RestockFacts(SessionMapId map, string entity) => new(kind, 5, false, false, 0, false);
        public string? RestockMerchant(SessionMapId map, string container) => null;
        public bool Persistent(SessionMapId map, string item) => false;
        public SessionRestockSet RestockSet(int source) => new(SessionRestockSetStatus.Read, new(40, 40, []));
        public SessionRestockItem? RestockItem(int basicPrototype) => null;
        public SessionItemKind RestockPileKind => SessionHeroGrid.GoldKind;
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => _ => SessionInsertVerdict.Accepted;
        public bool RestockReady => true;
        public ISessionItemScriptHost? ItemScripts(SessionMapId map) => scripts;
    }

    [TestMethod]
    public void A_restock_pile_of_an_npc_and_of_a_container_runs_its_get_and_insert_item_at_their_lines()
    {
        foreach (var (holder, kind) in new[] { ("npc", RestockHolderKind.Npc), ("chest", RestockHolderKind.Container) })
            WithContent(content =>
            {
                using var session = HeroWithGold(0);
                var (items, _) = ItemHostWithHolders(session, content, SessionHeroGrid.GoldKind, [(SessionScriptPoint.Get, 961), (SessionScriptPoint.InsertItem, 962)]);
                var done = session.RegenerateInventory(session.Version, holder, new RestockWorld(items, kind));
                Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (done.Disposition, done.Failure), holder);
                Assert.AreEqual(40, done.Regeneration!.Coins, holder);
                Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), holder + ": the get script adjusted at its line");
                Assert.IsTrue(items.GlobalFlag(AtLineFlag), holder + ": the insert-item run read what the get run applied");
            });
    }
}
