using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4519 (ledger IAT41; exe 0x4658E0, 0x578EA0, 0x463540): the remove-item run (28) of an ammunition stack a spend empties or the hero drops whole, and of the one item a dissolving junk pile releases, with the shown
/// map's use host answering. Script 950 adjusts the hero's alignment by -200 and then reads it, setting the flag when it reads 100: the adjust applies at its line (once, nothing collected), the later read sees it, and the stack is deleted
/// (the new stack made, the item dropped) only after the run. The order of the session's own state at the line is in the session tests (AmmoJunkAtLineOrderTests).</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static readonly SessionItemKind AtLineBullets = new(SessionItemType.Ammo, 7059, 3301, 33301);

    // The hero holds a stack of 30 made from an NPC's list, with the prototype's remove-item script 950, and the shown map's use host over a session on map 1.
    private static (GameSessionOwner Session, AreaItemScriptHost Items, string Stack) HeroAmmo(ScriptContent content)
    {
        var session = HeroAt(HeroAlignmentStart);
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], [])], [])).Disposition);
        var npcStack = session.AddItemToNpc(session.Version, "npc", AtLineBullets, AcceptInsert, (1, 30)).Item!;
        var stack = session.TakeAmmoFromNpc(session.Version, "npc", npcStack, 30, AtLineBullets, AcceptInsert).Item!;
        session.AttachItemScripts(prototype => prototype == AtLineBullets.Prototype ? [new SessionPrototypeScript(SessionScriptPoint.RemoveItem, 950, 0, 0)] : null);
        return (session, items, stack);
    }

    [TestMethod]
    public void A_spend_that_empties_the_heros_stack_runs_remove_item_at_its_lines_before_the_stack_is_deleted()
    {
        WithContent(content =>
        {
            var (session, items, stack) = HeroAmmo(content);
            using var _ = session;
            var part = session.SpendAmmo(session.Version, SessionAmmoHolder.Hero, 1, 10, items);
            Assert.AreEqual((GameSessionDisposition.Changed, false), (part.Disposition, part.Removed));
            Assert.AreEqual(HeroAlignmentStart, session.QueryHeroStoredStat(19), "a part empties nothing: no 28");
            var spent = session.SpendAmmo(session.Version, SessionAmmoHolder.Hero, 1, 20, items);
            AssertEmptiedAtLine(session, items, 1, spent.Disposition, spent.Failure, spent.Scripts.Sum(run => run.Run.Effects.States.Count));
            Assert.IsTrue(spent.Removed && session.IsItemDestroyed(stack), "deleted after the run");
        });
    }

    [TestMethod]
    public void A_whole_stack_the_hero_drops_runs_remove_item_at_its_lines_before_the_new_stack_is_made()
    {
        WithContent(content =>
        {
            var (session, items, stack) = HeroAmmo(content);
            using var _ = session;
            var dropped = session.DropHeroAmmo(session.Version, stack, 30, AtLineBullets, items);
            AssertEmptiedAtLine(session, items, 1, dropped.Disposition, dropped.Failure, dropped.Scripts.Sum(run => run.Run.Effects.States.Count));
            Assert.IsTrue(session.IsItemDestroyed(stack), "the source is deleted after the run");
            Assert.AreEqual(30, session.QueryAmmo(dropped.Item!)!.Value.Units, "the new stack holds the dropped count");
            Assert.AreEqual(1, session.QueryPlacedItems().Count(placed => placed.Kind == AtLineBullets), "it lies on the tile");
        });
    }

    // A pile of two on one cell of map 1 (two items the hero made and dropped, an apple with the prototype's remove-item script 950, and a cup); the cup is looted out, so the close releases the apple.
    private static (GameSessionOwner Session, AreaItemScriptHost Items, string Cup, string Apple) PileOfTwo(ScriptContent content)
    {
        var session = HeroAt(HeroAlignmentStart);
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        var cell = new CellCoord(120, 210);
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([], [])).Disposition);
        var cup = session.CreateItemForHero(session.Version, new SessionItemKind(SessionItemType.Generic, 6650, 5650, 35650), AcceptInsert).Item!;
        var apple = session.CreateItemForHero(session.Version, new SessionItemKind(SessionItemType.Food, 4600, 3600, 33600), AcceptInsert).Item!;
        session.PlaceHeroItem(cup, cell);
        session.PlaceHeroItem(apple, cell);
        Assert.AreEqual(2, session.QueryJunkPiles().Single().Items.Count);
        session.AttachItemScripts(prototype => prototype == 4600 ? [new SessionPrototypeScript(SessionScriptPoint.RemoveItem, 950, 0, 0)] : null);
        session.StandingItemScripts = () => items;
        return (session, items, cup, apple);
    }

    [TestMethod]
    public void A_junk_pile_closed_with_one_item_left_runs_its_remove_item_at_its_lines_before_the_pile_is_destroyed_and_the_item_dropped()
    {
        WithContent(content =>
        {
            var (session, items, cup, apple) = PileOfTwo(content);
            using var _ = session;
            Assert.AreEqual(GameSessionDisposition.Changed, session.LootItem(session.Version, "junk:1", cup, AcceptInsert).Disposition);
            var closed = session.CloseJunkPile(session.Version, "junk:1");
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (closed.Disposition, closed.Failure));
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19), "the adjust applied at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the read after the adjust saw the adjusted alignment");
            Assert.AreEqual(0, session.QueryJunkPiles().Count, "the pile went after the run");
            Assert.AreEqual(apple, session.QueryMapInventory(new(1))!.Ground.Single().Item.Entity, "the item is dropped after it");
        });
    }
}
