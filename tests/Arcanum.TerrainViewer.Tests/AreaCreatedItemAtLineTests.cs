using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4397 (ledger IAT25): the hero's new item (a disarmed trap's device, a script's create item) with the shown map's use host answering: the get script (4) applies at its lines first, the item is made, and the insert-item script (21) then runs at its
/// lines over the made item, each effect group in action order (the original's order, 0x4617F0 → 0x461810 → 0x466640). On main the runs were planned: the get script's adjust was collected and the insert script's read of it was refused.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    [TestMethod]
    public void A_created_item_runs_its_get_script_then_its_insert_item_script_at_their_lines_after_the_item_is_made()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.Get, 961), (SessionScriptPoint.InsertItem, 962)], null);
            var created = session.CreateItemForHero(session.Version, RingA, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (created.Disposition, created.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment the get script had applied");
            Assert.IsTrue(session.QueryHeroGrid().Items.Any(held => held.Entity == created.Item), "the item is in the hero's list");
            Assert.AreEqual(0, created.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_created_item_the_insert_check_refuses_lies_on_the_tile_with_the_get_script_s_effect_and_no_insert_item_run()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.Get, 961), (SessionScriptPoint.InsertItem, 962)], null);
            var created = session.CreateItemForHero(session.Version, RingA, RefuseInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (created.Disposition, created.Failure));
            Assert.AreEqual(SessionInsertVerdict.NoRoom, created.Verdict);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the get script's effect stays");
            Assert.IsFalse(items.GlobalFlag(AtLineFlag), "an item left on the ground runs no insert item");
            Assert.IsTrue(session.QueryPlacedItems().Any(placed => placed.Entity == created.Item), "the item lies on the tile");
        });
    }

    [TestMethod]
    public void A_created_item_whose_insert_item_is_refused_after_an_applied_line_keeps_the_item_and_the_line_IAD4()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.InsertItem, 964)], null);
            var created = session.CreateItemForHero(session.Version, RingA, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (created.Disposition, created.Failure), "the queued slide is not an item event's");
            Assert.IsTrue(session.QueryHeroGrid().Items.Any(held => held.Entity == created.Item), "a script never undoes the creation");
            Assert.AreEqual(HeroAlignmentStart - 50, session.QueryHeroStoredStat(19), "the adjust before the refused line applied");
        });
    }

    [TestMethod]
    public void A_created_item_whose_get_script_skips_the_default_lies_on_the_tile_with_the_get_effect_and_no_insert_item_run()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.Get, 969), (SessionScriptPoint.InsertItem, 962)], null);
            var created = session.CreateItemForHero(session.Version, RingA, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, SessionScriptPoint.Get), (created.Disposition, created.Failure, created.DeclinedBy));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the get script's effect applied at its line");
            Assert.IsFalse(items.GlobalFlag(AtLineFlag), "a declined item runs no insert item");
            Assert.IsTrue(session.QueryPlacedItems().Any(placed => placed.Entity == created.Item), "the item lies on the tile");
        });
    }

    [TestMethod]
    public void A_get_script_that_creates_another_item_for_the_hero_leaves_two_distinct_items()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, _) = NpcWith(session, content, [(SessionScriptPoint.Get, 970)], null);
            var created = session.CreateItemForHero(session.Version, RingA, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (created.Disposition, created.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            var held = session.QueryHeroGrid().Items.Select(item => item.Entity).ToArray();
            Assert.IsTrue(held.Contains(created.Item!), "the item is in the hero's list");
            Assert.AreEqual(held.Length, held.Distinct().Count(), "every entity is held once");
            Assert.AreEqual(2, held.Count(entity => entity.StartsWith("made:", StringComparison.Ordinal)), "the script's item and the created one");
        });
    }
}
