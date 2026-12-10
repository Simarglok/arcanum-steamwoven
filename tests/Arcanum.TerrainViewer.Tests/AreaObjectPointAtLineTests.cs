using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4370 (ledger IAT17): the plain object points of the use host (use, trap use, examine, catching thief, caught thief, will KOS, leader sleeping, danger, combat pass, leader killing, unlock, raise) run as immediate runs: adjust stat,
/// story write and kill apply at their line in action order (the adjust stat of 950 is read by the next line, the kill of 951 sees the adjusted alignment and the story state), nothing is collected (invented content, no original data). On main
/// these runs collect the adjust stat and the story write, so the get stat stops the run and the kill sees neither.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static readonly ScrObjectRef Someone = new(1, "someone");

    private static IEnumerable<(string Name, int Point, Func<AreaUseScriptHost, AreaObjectRecord, ScrRuleProfile, AreaScriptedUse> Run)> ObjectPoints()
    {
        string E(AreaObjectRecord row) => AreaUseScriptHost.EntityId(row);
        yield return ("use", ScrPoint.Use, (h, r, p) => h.RunUseScript(E(r), null, null, p));
        yield return ("trap use", ScrPoint.Use, (h, r, p) => h.RunTrapScript(r, null, p));
        yield return ("examine", ScrPoint.Examine, (h, r, p) => h.RunExamine(r, p));
        yield return ("catching thief", AreaUseScriptHost.CatchingThiefPoint, (h, r, p) => h.RunCatchingThief(r, p));
        yield return ("caught thief", ScrPoint.CaughtThief, (h, r, p) => h.RunCaughtThief(E(r), Someone, p));
        yield return ("will KOS", ScrPoint.WillKos, (h, r, p) => h.RunWillKos(r, Someone, p));
        yield return ("leader sleeping", ScrPoint.LeaderSleeping, (h, r, p) => h.RunLeaderSleeping(E(r), p));
        yield return ("enter combat", ScrPoint.EnterCombat, (h, r, p) => h.RunDangerPoint(ScrPoint.EnterCombat, E(r), null, p));
        yield return ("start combat", ScrPoint.StartCombat, (h, r, p) => h.RunCombatPassPoint(ScrPoint.StartCombat, E(r), null, p));
        yield return ("leader killing", ScrPoint.LeaderKilling, (h, r, p) => h.RunLeaderKilling(E(r), "victim", Someone, p));
        yield return ("unlock", ScrPoint.Unlock, (h, r, p) => h.RunUnlock(E(r), Someone, p));
        yield return ("raise", ScrPoint.Raise, (h, r, p) => h.RunRaise(E(r), null, p));
    }

    [TestMethod]
    public void The_plain_object_points_apply_an_adjusted_stat_at_its_line_so_the_next_line_reads_it()
    {
        WithContent(content =>
        {
            foreach (var (name, point, run) in ObjectPoints())
            {
                using var session = HeroAt(HeroAlignmentStart);
                var npc = Row(2, NpcType, point, 950);
                var host = Host(session, content, null, npc);
                var ran = run(host, npc, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, $"{name}: {ran.Detail}");
                Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19), name);
                Assert.IsTrue(host.GlobalFlag(AtLineFlag), $"{name}: the get stat after the adjust read the adjusted alignment");
                AssertNothingCollected(ran);
            }
        });
    }

    [TestMethod]
    public void The_plain_object_points_apply_an_adjusted_stat_and_a_story_write_before_the_kill_after_them()
    {
        WithContent(content =>
        {
            foreach (var (name, point, run) in ObjectPoints())
            {
                using var session = HeroAt(HeroAlignmentStart);
                var npc = Row(2, NpcType, point, 951);
                var seen = new List<(int? Alignment, int Story)>();
                var world = World() with { Kill = _ => { seen.Add((session.QueryHeroStoredStat(19), session.QueryStoryState())); return true; } };
                var host = new AreaUseScriptHost(session, 1, [npc], [], content, world);
                var ran = run(host, npc, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, $"{name}: {ran.Detail}");
                CollectionAssert.AreEqual(new[] { ((int?)(HeroAlignmentStart - 200), 5) }, seen, $"{name}: at the kill's line the alignment was adjusted and the story state raised");
                AssertNothingCollected(ran);
                Assert.AreEqual(0, Effects(ran).ObjectStates.Count, $"{name}: the kill applied at its line, not collected");
            }
        });
    }

    [TestMethod]
    public void A_use_run_refused_after_an_adjust_keeps_the_adjust_it_applied_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var npc = Row(2, NpcType, ScrPoint.Use, 954);
            var host = Host(session, content, null, npc);
            var ran = host.RunUseScript(AreaUseScriptHost.EntityId(npc), null, null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            Assert.AreEqual(HeroAlignmentStart - 200 - 50, session.QueryHeroStoredStat(19), "both adjusts, either side of the queued slide, applied at their lines");
        });
    }
}

/// <summary>ARC-SCRIPT-4372 (ledger IAT19): the item-use run of the use host (<see cref="AreaUseScriptHost.RunItemUse"/>) is an immediate run too, so scripts 950, 954 and 955 read and order their effects at their lines when the use script
/// belongs to an item (a generic item row of a loaded map). On main the run collected the adjust stat and the story write.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    [TestMethod]
    public void An_item_use_run_applies_an_adjusted_stat_at_its_line_so_the_next_line_reads_it()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var item = Row(6, GenericType, ScrPoint.Use, 950);
            var host = Host(session, content, null, item);
            var ran = host.RunItemUse(1, AreaUseScriptHost.EntityId(item), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19));
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the get stat after the adjust read the adjusted alignment");
            AssertNothingCollected(ran);
        });
    }

    [TestMethod]
    public void An_item_use_run_applies_an_adjusted_stat_and_a_story_write_before_the_kill_after_them()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var item = Row(6, GenericType, ScrPoint.Use, 955);
            var npc = Row(2, NpcType, ScrPoint.Use, 0);
            var seen = new List<(int? Alignment, int Story)>();
            var world = World() with { Kill = _ => { seen.Add((session.QueryHeroStoredStat(19), session.QueryStoryState())); return true; } };
            var host = new AreaUseScriptHost(session, 1, [item, npc], [], content, world);
            var ran = host.RunItemUse(1, AreaUseScriptHost.EntityId(item), session.Rules.Scripts, AreaUseScriptHost.EntityId(npc));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { ((int?)(HeroAlignmentStart - 200), 5) }, seen, "at the kill's line the alignment was adjusted and the story state raised");
            AssertNothingCollected(ran);
            Assert.AreEqual(0, Effects(ran).ObjectStates.Count, "the kill applied at its line, not collected");
        });
    }

    [TestMethod]
    public void An_item_use_run_refused_after_an_adjust_keeps_the_adjust_it_applied_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var item = Row(6, GenericType, ScrPoint.Use, 954);
            var host = Host(session, content, null, item);
            var ran = host.RunItemUse(1, AreaUseScriptHost.EntityId(item), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            Assert.AreEqual(HeroAlignmentStart - 200 - 50, session.QueryHeroStoredStat(19), "both adjusts, either side of the queued slide, applied at their lines");
        });
    }

    // Review of #4372 (F1): a run refused after lines applied goes on to the default use of an NPC only as its own answer says (its heal or destroy is done already); a run that applied nothing keeps the old "as without a script".
    [TestMethod]
    public void An_NPC_item_use_that_was_refused_after_lines_applied_goes_on_only_with_run_default()
    {
        var refusedApplied = new AreaScriptedUse(AreaScriptedUseOutcome.EffectsRejected, null, [], null, "x") { AppliedAtLine = true };
        var refusedNothing = refusedApplied with { AppliedAtLine = false };
        Assert.IsFalse(AreaUseScriptHost.NpcItemUseGoesOn(refusedApplied), "an applied, refused run with no run default stops the use");
        Assert.IsTrue(AreaUseScriptHost.NpcItemUseGoesOn(refusedNothing), "a refused run that applied nothing goes on as without a script");
    }
}
