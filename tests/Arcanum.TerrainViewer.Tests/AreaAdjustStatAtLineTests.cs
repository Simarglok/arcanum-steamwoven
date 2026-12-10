using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4364 (ledger IAT15, NSC1, CP12): adjust stat (89) of the heartbeat run applies at its line, in action order, through the path the finish uses (<c>ScrEffectApplier.ApplyState</c> with the host's adjust of an NPC's stat)
/// (invented content stack and map, no original data): a later stat read is the session's own (no overlay: the stat is not in the interpreter's adjusted set), a later story write or kill sees it, nothing of it is collected.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private const int HeroAlignmentStart = 300;

    private static GameSessionOwner HeroAt(int alignment)
    {
        var session = ConversationSessionFixture.CreateWithHero();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ChangeHeroAlignment(session.Version, alignment).Disposition);
        return session;
    }

    [TestMethod]
    public void The_hero_s_adjusted_alignment_applies_at_its_line_and_the_next_line_reads_it()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 950);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19));
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the get stat after the adjust read the adjusted alignment (an overlay would have stopped the run at the read)");
            AssertNothingCollected(run);
        });
    }

    [TestMethod]
    public void An_adjusted_alignment_then_a_story_write_and_a_kill_apply_at_their_lines_in_action_order()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 951);
            var seen = new List<(int? Alignment, int Story)>();
            var world = World() with { Kill = _ => { seen.Add((session.QueryHeroStoredStat(19), session.QueryStoryState())); return true; } };
            var run = new AreaUseScriptHost(session, 1, [npc], [], content, world).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { ((int?)(HeroAlignmentStart - 200), 5) }, seen, "at the kill's line the alignment was adjusted and the story state raised");
            AssertNothingCollected(run);
            Assert.AreEqual(0, Effects(run).ObjectStates.Count, "the kill applied at its line, not collected behind the adjust");
        });
    }

    [TestMethod]
    public void A_flag_before_and_after_an_adjusted_alignment_are_both_written_when_the_kill_after_them_runs()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            AreaUseScriptHost? host = null;
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 953);
            var seen = new List<(bool, bool, int?)>();
            var world = World() with { Kill = _ => { seen.Add((host!.GlobalFlag(2354), host.GlobalFlag(2355), session.QueryHeroStoredStat(19))); return true; } };
            host = new(session, 1, [npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { (true, true, (int?)(HeroAlignmentStart - 200)) }, seen);
            AssertNothingCollected(run);
        });
    }

    [TestMethod]
    public void An_NPC_s_adjusted_alignment_applies_at_its_line_twice_in_order_and_the_kill_after_it_sees_the_sum()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var critter = AreaCombatPointScriptTests.CritterRow(2, 0);
            var scripted = Row(2, NpcType, ScrPoint.Heartbeat, 952).EffectiveFields.Single(f => f.Slot == 31);
            var npc = critter with { EffectiveFields = [.. critter.EffectiveFields.Where(f => f.Slot != 31), scripted] };
            var hero = session.QueryHeroStoredStat(19);
            var seen = new List<int>();
            var world = World() with { Kill = _ => { seen.Add(AreaWrittenCritterFields.Read(session, npc)!.Critter!.BaseStats[19]); return true; } };
            var run = new AreaUseScriptHost(session, 1, [npc], [], content, world).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { 350 }, seen, "both adjustments applied before the kill's line");
            Assert.AreEqual(hero, session.QueryHeroStoredStat(19), "the hero's alignment is untouched");
            AssertNothingCollected(run);
        });
    }

    [TestMethod]
    public void An_adjusted_alignment_before_a_refused_effect_stays_applied_as_the_writes_before_it_do()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 954);
            var run = Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, run.Outcome, run.Detail);
            Assert.AreEqual(HeroAlignmentStart - 250, session.QueryHeroStoredStat(19), "both adjustments applied at their lines, the queue slide the host refuses was the one collected");
        });
    }
}
