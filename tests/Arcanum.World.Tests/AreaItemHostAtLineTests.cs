using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4380 (ledger IAT22): the examine run of a made item (<see cref="GameSessionOwner.RunItemExamine"/>, the session-level item host with the shown map's use host answering) applies its effect groups at their line in action order
/// and consults no overlay set. On main the run planned them: an adjust stat was collected with the overlay that stops a later get stat, and a refused move applied nothing.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static (string Entity, AreaItemScriptHost Items) MadeItemWithExamine(GameSessionOwner session, ScriptContent content, int script)
    {
        var host = Host(session, content, null);
        session.AttachItemScripts(prototype => prototype == Herb.Prototype ? [new(SessionScriptPoint.Examine, script, 0, 0)] : null);
        var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
        session.CreateMadeItem(new(entity, Herb, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
        return (entity, new AreaItemScriptHost(session, [], content, shownScripts: () => host));
    }

    [TestMethod]
    public void An_item_examine_run_applies_an_adjusted_stat_at_its_line_so_the_next_line_reads_it()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (entity, items) = MadeItemWithExamine(session, content, 950);
            var ran = session.RunItemExamine(session.Version, entity, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (ran.Disposition, ran.Failure));
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19));
            Assert.AreEqual(1, ran.Scripts.Count);
            Assert.AreEqual(0, ran.Scripts[0].Run.Effects.States.Count, "the adjust stat applied at its line, not collected");
            Assert.IsFalse(ran.Scripts[0].Run.Unanswered(), "the get stat after the adjust read the adjusted alignment");
        });
    }

    [TestMethod]
    public void An_item_examine_run_refused_after_an_adjust_keeps_what_applied_at_its_lines()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (entity, items) = MadeItemWithExamine(session, content, 954);
            var ran = session.RunItemExamine(session.Version, entity, items);
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, ran.Failure, "the queued slide is not an item event's");
            Assert.AreEqual(HeroAlignmentStart - 200 - 50, session.QueryHeroStoredStat(19), "both adjusts applied at their lines, either side of the slide (IAD4)");
        });
    }

    // Review F1: a run refused after an applied adjust keeps its own slot (its local flag), so the next examine does not repeat the adjust.
    [TestMethod]
    public void An_item_examine_run_refused_after_lines_applied_keeps_its_own_slot_so_a_guard_flag_holds()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (entity, items) = MadeItemWithExamine(session, content, 956);
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, session.RunItemExamine(session.Version, entity, items).Failure);
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19));
            Assert.AreEqual(1u << 1, session.QueryItemScriptSlot(entity, SessionScriptPoint.Examine)!.LocalFlags & (1u << 1), "the local flag the run set is kept");
            session.RunItemExamine(session.Version, entity, items);
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19), "the guard stopped the second run before its adjust");
        });
    }

    // ARC-SCRIPT-4377 (review): a run a call ended (a call-ex of a point that does not exist) is no failure, but its adjust stands and so does its own slot, so the guard flag holds on the next examine.
    [TestMethod]
    public void An_item_examine_run_a_call_ended_keeps_its_own_slot_so_a_guard_flag_holds()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (entity, items) = MadeItemWithExamine(session, content, 957);
            var first = session.RunItemExamine(session.Version, entity, items);
            Assert.AreEqual(GameSessionFailure.None, first.Failure);
            Assert.AreEqual(ScrStop.CallExPoint, first.Scripts.Single().Run.Stop);
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19));
            Assert.AreEqual(1u << 1, session.QueryItemScriptSlot(entity, SessionScriptPoint.Examine)!.LocalFlags & (1u << 1), "the local flag the run set is kept");
            session.RunItemExamine(session.Version, entity, items);
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19), "the guard stopped the second run before its adjust");
        });
    }
}
