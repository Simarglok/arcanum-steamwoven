using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4450 (ledger IAT28): the hero's throw with the shown map's use host answering: the lift is made first (the item leaves its list and its worn place, a split makes its new object, a whole stack or pile its source's remove item first) and the wield-off,
/// remove-item and throw scripts run at their lines, every effect group in action order (the original's order, 0x573740 → 0x5788C0 → 0x578EA0, 0x467860, 0x4B3C00 → 0x441980); a throw script that declines gives the item back through the pickup's path (get, insert check, insert-item 21 after the
/// insertion). On main the runs were planned before anything moved: the earlier adjust was collected and the later read of it refused, and a throw script read the hero's gold before the lift.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static SessionHeroThrow ThrowOf(GameSessionOwner session, AreaItemScriptHost items, string entity, SessionItemKind kind, params int[] points) =>
        new(entity, new SessionGridMoveItem(kind, false, points), new CellCoord(session.QueryActor().Cell.X + 3, session.QueryActor().Cell.Y)) { Scripts = items };

    private static (AreaItemScriptHost Items, string Ring) RingThrowWith(GameSessionOwner session, ScriptContent content, (int Point, int Script)[] scripts)
    {
        var (items, a, _) = RingsWith(session, content, scripts, []);
        return (items, a.Entity);
    }

    private static bool Listed(GameSessionOwner session, string entity) => session.QueryHeroGrid() is var grid && (grid.Items.Any(held => held.Entity == entity) || grid.Unplaced.Contains(entity));

    [TestMethod]
    public void A_pack_item_s_remove_item_and_throw_script_run_at_their_lines_after_the_item_left_the_list()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, ring) = RingThrowWith(session, content, [(SessionScriptPoint.RemoveItem, 961), (SessionScriptPoint.Throw, 962)]);
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, ring, RingA, SessionScriptPoint.RemoveItem, SessionScriptPoint.Throw));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, false), (thrown.Disposition, thrown.Failure, thrown.ScriptDeclined), thrown.Failure.ToString());
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the throw script read the alignment the remove-item run had applied");
            Assert.IsFalse(Listed(session, ring), "the item left the hero's list");
            Assert.AreEqual(0, thrown.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_worn_item_s_wield_off_then_remove_item_then_throw_script_apply_in_order_each_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.RemoveItem, 962), (SessionScriptPoint.Throw, 966)], []);
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            Assert.IsFalse(items.GlobalFlag(AtLineFlag), "equipping ran remove item at the full alignment");
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, a.Entity, RingA, SessionScriptPoint.Throw));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (thrown.Disposition, thrown.Failure), thrown.Failure.ToString());
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read 200: the wield off had applied at its line");
            Assert.AreEqual(HeroAlignmentStart - 100 + 10, session.QueryHeroStoredStat(19), "the throw script's adjust applied after both");
            Assert.AreEqual(0, session.QueryEquipment().Worn.Count, "the ring left its place");
            Assert.IsFalse(Listed(session, a.Entity));
        });
    }

    [TestMethod]
    public void A_worn_item_thrown_with_the_hero_s_worn_items_named_still_flies_after_the_lift()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 961)], []);
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            var worn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Ring1] = new(a.Entity, new(10, 0, 0, false)) };
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, a.Entity, RingA) with { HeroWorn = worn });
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (thrown.Disposition, thrown.Failure), thrown.Failure.ToString());
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(thrown.AtLocation, "the item flew to the tile");
        });
    }

    [TestMethod]
    public void A_declined_throw_applies_its_lines_gives_the_item_back_and_runs_insert_item_after_the_insertion()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, ring) = RingThrowWith(session, content, [(SessionScriptPoint.Throw, 969), (SessionScriptPoint.InsertItem, 962)]);
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, ring, RingA, SessionScriptPoint.Throw, SessionScriptPoint.InsertItem));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, true), (thrown.Disposition, thrown.Failure, thrown.ScriptDeclined), thrown.Failure.ToString());
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the throw script's adjust applied at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment the throw script had applied");
            Assert.IsTrue(Listed(session, ring), "the item is back in the hero's list");
            Assert.AreEqual(0, thrown.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_declined_throw_whose_give_back_get_script_refuses_leaves_the_item_on_the_hero_s_tile()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, ring) = RingThrowWith(session, content, [(SessionScriptPoint.Throw, 969), (SessionScriptPoint.Get, 969), (SessionScriptPoint.InsertItem, 962)]);
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, ring, RingA, SessionScriptPoint.Throw, SessionScriptPoint.Get, SessionScriptPoint.InsertItem));
            Assert.IsTrue(thrown.ScriptDeclined);
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19), "the throw script and the get script each adjusted at their lines");
            Assert.IsFalse(Listed(session, ring), "the get script refused: the item stays on the tile");
            Assert.IsFalse(items.GlobalFlag(AtLineFlag), "no insert item ran");
        });
    }

    [TestMethod]
    public void A_whole_gold_pile_s_throw_script_reads_the_hero_without_the_coins_and_a_declined_throw_gives_them_back()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, _) = GoldNpcWith(session, content, 0, [(SessionScriptPoint.RemoveItem, 961), (SessionScriptPoint.Throw, 962)]);
            var request = ThrowOf(session, items, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, SessionScriptPoint.RemoveItem, SessionScriptPoint.Throw) with { Count = 500, SplitKind = SessionHeroGrid.GoldKind };
            var thrown = session.ThrowHeroItem(session.Version, request);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, false), (thrown.Disposition, thrown.Failure, thrown.ScriptDeclined), thrown.Failure.ToString());
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the throw script read the alignment the source's remove item had applied");
            Assert.AreEqual(0, session.QueryGold(), "the coins left the hero");
        });
    }

    [TestMethod]
    public void A_part_of_a_gold_pile_lifts_before_the_throw_script_reads_the_hero_s_gold()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(1000);
            var (items, _) = GoldNpcWith(session, content, 0, [(SessionScriptPoint.Throw, 971)]);
            var request = ThrowOf(session, items, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, SessionScriptPoint.Throw) with { Count = 600, SplitKind = SessionHeroGrid.GoldKind };
            var thrown = session.ThrowHeroItem(session.Version, request);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (thrown.Disposition, thrown.Failure), thrown.Failure.ToString());
            Assert.AreEqual(400, session.QueryGold());
            Assert.IsFalse(items.GlobalFlag(AtLineFlag), "the script found 400 coins, not the 1000 before the lift");
        });
    }

    [TestMethod]
    public void A_declined_throw_of_a_part_of_a_gold_pile_merges_the_coins_back_after_its_insert_item_ran()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(1000);
            var (items, _) = GoldNpcWith(session, content, 0, [(SessionScriptPoint.Throw, 969), (SessionScriptPoint.InsertItem, 962)]);
            var request = ThrowOf(session, items, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, SessionScriptPoint.Throw, SessionScriptPoint.InsertItem) with { Count = 600, SplitKind = SessionHeroGrid.GoldKind };
            var thrown = session.ThrowHeroItem(session.Version, request);
            Assert.IsTrue(thrown.ScriptDeclined, thrown.Failure.ToString());
            Assert.AreEqual(1000, session.QueryGold(), "the coins merged back");
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the lifted pile's insert item read the alignment the throw script had applied");
        });
    }

    // The hero holds a stack of 30 bullets; the bullets' prototype carries the given scripts.
    private static (AreaItemScriptHost Items, string Stack) HeroBullets(GameSessionOwner session, ScriptContent content, (int Point, int Script)[] scripts)
    {
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        var facts = new SessionItemFacts(Bullets, 1, 0, 0, 40, []) { AmmoType = 3 };
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], ["arrows"])], [new SessionSeedItem("arrows", facts, null)])).Disposition);
        var stack = session.TakeAmmoFromNpc(session.Version, "npc", "arrows", 30, Bullets, AcceptInsert).Item!;
        session.AttachItemScripts(prototype => prototype == Bullets.Prototype ? [.. scripts.Select(s => new SessionPrototypeScript(s.Point, s.Script, 0, 0))] : null);
        return (items, stack);
    }

    [TestMethod]
    public void A_whole_ammunition_stack_runs_its_remove_item_at_its_line_before_the_new_object_s_throw_script_which_reads_it()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, stack) = HeroBullets(session, content, [(SessionScriptPoint.RemoveItem, 961), (SessionScriptPoint.Throw, 962)]);
            var request = ThrowOf(session, items, stack, Bullets, SessionScriptPoint.RemoveItem, SessionScriptPoint.Throw) with { Count = 30, SplitKind = Bullets };
            var thrown = session.ThrowHeroItem(session.Version, request);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, false), (thrown.Disposition, thrown.Failure, thrown.ScriptDeclined), thrown.Failure.ToString());
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the throw script read the alignment the source's remove item had applied");
            Assert.IsNull(session.QueryAmmo(stack), "the source was destroyed by the lift");
        });
    }

    [TestMethod]
    public void A_part_of_an_ammunition_stack_runs_no_remove_item_and_the_throw_script_reads_the_lowered_stack()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, stack) = HeroBullets(session, content, [(SessionScriptPoint.RemoveItem, 961), (SessionScriptPoint.Throw, 966)]);
            var request = ThrowOf(session, items, stack, Bullets, SessionScriptPoint.RemoveItem, SessionScriptPoint.Throw) with { Count = 10, SplitKind = Bullets };
            var thrown = session.ThrowHeroItem(session.Version, request);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (thrown.Disposition, thrown.Failure), thrown.Failure.ToString());
            Assert.AreEqual(HeroAlignmentStart + 10, session.QueryHeroStoredStat(19), "only the throw script ran: the part's lift runs no remove item");
            Assert.AreEqual(20, session.QueryAmmo(stack)!.Value.Units);
        });
    }

    [TestMethod]
    public void A_declined_throw_of_a_whole_ammunition_stack_keeps_the_new_object_in_the_list_after_its_insert_item_ran()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, stack) = HeroBullets(session, content, [(SessionScriptPoint.Throw, 969), (SessionScriptPoint.InsertItem, 962)]);
            var request = ThrowOf(session, items, stack, Bullets, SessionScriptPoint.Throw, SessionScriptPoint.InsertItem) with { Count = 30, SplitKind = Bullets };
            var thrown = session.ThrowHeroItem(session.Version, request);
            Assert.IsTrue(thrown.ScriptDeclined, thrown.Failure.ToString());
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment the throw script had applied");
            Assert.AreEqual(30, session.QueryHeroAmmo().Sum(held => held.Units), "the units are back in the hero's list");
        });
    }
}
