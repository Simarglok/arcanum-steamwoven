using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4396 (ledger IAT22): the hero's give or sale into an NPC's list and the take back, with the shown map's use host answering: the item move is made first and each of its scripts (the recipient's transfer script, the
/// item's wield off, remove item and insert item) runs at its line, every effect group in action order (the original's order, 0x461CA0, 0x466640, 0x467860); a script never undoes the move and a gate script's effects stay when the move is
/// refused after it (IE1). On main the runs were planned: the earlier adjust was collected and a later read of it was refused, and a refused move dropped the gate's effects.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static (AreaItemScriptHost Items, string Npc) NpcWith(GameSessionOwner session, ScriptContent content, (int Point, int Script)[] item, int? gate)
    {
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        var row = gate is { } script ? Row(7, NpcType, SessionScriptPoint.Transfer, script) : null;
        host = new AreaUseScriptHost(session, 1, row is null ? [] : [row], [], content, World()) { ItemScripts = items };
        var npc = row is null ? "npc" : AreaUseScriptHost.EntityId(row);
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder(npc, SessionHolderKind.Npc, false, false, gate is null ? [] : [SessionScriptPoint.Transfer], [])], [])).Disposition);
        session.AttachItemScripts(prototype => prototype == RingA.Prototype || prototype == RingB.Prototype ? [.. item.Select(s => new SessionPrototypeScript(s.Point, s.Script, 0, 0))] : null);
        return (items, npc);
    }

    private static string HeroMade(GameSessionOwner session, SessionItemKind? kind = null)
    {
        var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
        Assert.IsNotNull(session.CreateMadeItem(new(entity, kind ?? RingA, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0))));
        return entity;
    }

    [TestMethod]
    public void A_give_runs_remove_item_then_insert_item_at_their_lines_after_the_item_reached_the_npc()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, npc) = NpcWith(session, content, [(SessionScriptPoint.RemoveItem, 961), (SessionScriptPoint.InsertItem, 962)], null);
            var item = HeroMade(session);
            var given = session.GiveItemToNpc(session.Version, npc, item, AcceptInsert, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment remove item had applied");
            Assert.IsTrue(session.QueryHolderItems(npc)!.Any(held => held.Entity == item), "the item is in the NPC's list");
            Assert.AreEqual(0, given.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_give_whose_insert_item_is_refused_after_an_applied_line_keeps_the_move_and_the_line_IAD4()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, npc) = NpcWith(session, content, [(SessionScriptPoint.InsertItem, 964)], null);
            var item = HeroMade(session);
            var given = session.GiveItemToNpc(session.Version, npc, item, AcceptInsert, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (given.Disposition, given.Failure), "the queued slide is not an item event's");
            Assert.IsTrue(session.QueryHolderItems(npc)!.Any(held => held.Entity == item), "a script never undoes the move");
            Assert.AreEqual(HeroAlignmentStart - 50, session.QueryHeroStoredStat(19), "the adjust before the refused line applied");
        });
    }

    [TestMethod]
    public void A_gate_script_applied_at_its_line_keeps_its_effect_when_the_insert_check_refuses_the_move_IE1()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, npc) = NpcWith(session, content, [], 968);
            var item = HeroMade(session);
            var given = session.GiveItemToNpc(session.Version, npc, item, RefuseInsert, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused), (given.Disposition, given.Failure));
            Assert.IsFalse(session.QueryHolderItems(npc)!.Any(held => held.Entity == item), "the move was refused");
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the gate's effect stays");
            Assert.AreEqual(session.Version, given.Version, "the result carries the version the gate's lines made");
        });
    }

    [TestMethod]
    public void A_take_from_an_npc_runs_remove_item_then_insert_item_at_their_lines_after_the_item_reached_the_hero()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, npc) = NpcWith(session, content, [(SessionScriptPoint.RemoveItem, 961), (SessionScriptPoint.InsertItem, 962)], null);
            var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
            Assert.IsNotNull(session.CreateMadeItem(new(entity, RingA, SessionCreatePlace.NpcList, new SessionItemWeight(1, 0, 0), Holder: npc)));
            var taken = session.TakeItemFromNpc(session.Version, npc, entity, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment remove item had applied");
            Assert.IsFalse(session.QueryHolderItems(npc)!.Any(held => held.Entity == entity), "the item left the NPC");
            Assert.AreEqual(0, taken.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_drop_runs_its_drop_script_then_remove_item_at_their_lines_after_the_item_lies_on_the_tile()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.Drop, 968), (SessionScriptPoint.RemoveItem, 962)], null);
            var item = HeroMade(session);
            var dropped = session.DropHeroItem(session.Version, item, new SessionGridMoveItem(RingA, false, [SessionScriptPoint.Drop, SessionScriptPoint.RemoveItem]), items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (dropped.Disposition, dropped.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read the alignment the drop script had applied");
            Assert.IsTrue(session.QueryPlacedItems().Any(placed => placed.Entity == item), "the item lies on the tile");
            Assert.AreEqual(0, dropped.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_drop_refused_by_its_no_drop_flag_after_the_drop_script_ran_keeps_the_script_s_effect_IE1()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.Drop, 968)], null);
            var item = HeroMade(session);
            var dropped = session.DropHeroItem(session.Version, item, new SessionGridMoveItem(RingA, true, [SessionScriptPoint.Drop]), items);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemNotDroppable), (dropped.Disposition, dropped.Failure));
            Assert.IsFalse(session.QueryPlacedItems().Any(placed => placed.Entity == item));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the drop script's effect stays");
            Assert.AreEqual(session.Version, dropped.Version);
        });
    }

    [TestMethod]
    public void A_pickup_runs_its_get_script_then_insert_item_at_their_lines_and_the_item_is_in_the_list_after_the_move()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.Get, 968), (SessionScriptPoint.InsertItem, 962)], null);
            var item = HeroMade(session);
            Assert.AreEqual(GameSessionDisposition.Changed, session.DropHeroItem(session.Version, item, new SessionGridMoveItem(RingA, false, []), items).Disposition);
            var picked = session.PickUpItem(session.Version, item, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment the get script had applied");
            Assert.IsFalse(session.QueryPlacedItems().Any(placed => placed.Entity == item), "the item left the ground");
            Assert.AreEqual(0, picked.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_get_script_applied_at_its_line_keeps_its_effect_when_the_insert_check_refuses_the_pickup_IE1()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.Get, 968)], null);
            var item = HeroMade(session);
            Assert.AreEqual(GameSessionDisposition.Changed, session.DropHeroItem(session.Version, item, new SessionGridMoveItem(RingA, false, []), items).Disposition);
            var picked = session.PickUpItem(session.Version, item, RefuseInsert, items);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused), (picked.Disposition, picked.Failure));
            Assert.IsTrue(session.QueryPlacedItems().Any(placed => placed.Entity == item), "the item stays on the ground");
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the get script's effect stays");
            Assert.AreEqual(session.Version, picked.Version);
        });
    }

    [TestMethod]
    public void A_grid_move_runs_remove_item_then_insert_item_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.RemoveItem, 961), (SessionScriptPoint.InsertItem, 962)], null);
            var item = HeroMade(session);
            var moved = session.MoveHeroItem(session.Version, item, 9, new SessionGridMoveItem(RingA, false, [SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem]), AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment remove item had applied");
            Assert.AreEqual(9, session.QueryHeroGrid().Items.Single(held => held.Entity == item).Slot);
        });
    }

    [TestMethod]
    public void An_npc_pickup_runs_its_get_script_then_insert_item_at_their_lines_after_the_item_reached_the_npc()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, npc) = NpcWith(session, content, [(SessionScriptPoint.Get, 968), (SessionScriptPoint.InsertItem, 962)], null);
            var item = HeroMade(session);
            Assert.AreEqual(GameSessionDisposition.Changed, session.DropHeroItem(session.Version, item, new SessionGridMoveItem(RingA, false, []), items).Disposition);
            var picked = session.PickUpItemByNpc(session.Version, npc, item, AcceptInsert, null, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment the get script had applied");
            Assert.IsTrue(session.QueryHolderItems(npc)!.Any(held => held.Entity == item), "the item is in the NPC's list");
            Assert.AreEqual(0, picked.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_drop_script_that_destroys_the_item_at_its_line_ends_the_drop_without_laying_it_down()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.Drop, 967)], null);
            var item = HeroMade(session, RingB);
            var dropped = session.DropHeroItem(session.Version, item, new SessionGridMoveItem(RingB, false, [SessionScriptPoint.Drop]), items);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemNotAvailable), (dropped.Disposition, dropped.Failure));
            Assert.IsTrue(session.IsItemDestroyed(item), "the script destroyed it at its line");
            Assert.IsFalse(session.QueryPlacedItems().Any(placed => placed.Entity == item));
        });
    }

    [TestMethod]
    public void A_transfer_gate_that_destroys_the_item_at_its_line_ends_the_give_without_adding_it_to_the_npc()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, npc) = NpcWith(session, content, [], 967);
            var item = HeroMade(session, RingB);
            var given = session.GiveItemToNpc(session.Version, npc, item, AcceptInsert, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemNotAvailable), (given.Disposition, given.Failure));
            Assert.IsTrue(session.IsItemDestroyed(item));
            Assert.IsFalse(session.QueryHolderItems(npc)!.Any(held => held.Entity == item));
        });
    }
}
