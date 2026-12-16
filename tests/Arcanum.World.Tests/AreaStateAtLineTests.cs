using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4359 (ledger IAT13, NSC1): the global and PC flag, variable, story state, quest, rumor, gold and slot writes of the heartbeat run apply at their line, in action order, through the paths the finish uses (invented content
/// stack and map, no original data): the next line reads the host's own state (no overlay), nothing of these groups is collected, and a kill after them is applied at its line too (the guard of IAT11 no longer stops at them).</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static (AreaUseScriptHost Host, AreaScriptedUse Run, GameSessionOwner Session) RunAt(ScriptContent content, int script, bool kit = false)
    {
        var session = kit ? AreaCombatReadingScriptTests.HeroWithKit() : ConversationSessionFixture.CreateWithHero();
        var npc = Row(2, NpcType, ScrPoint.Heartbeat, script);
        var host = Host(session, content, null, npc);
        var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
        return (host, run, session);
    }

    private static void AssertNothingCollected(AreaScriptedUse run)
    {
        var effects = Effects(run);
        Assert.AreEqual(0, effects.GlobalFlags.Count + effects.GlobalVariables.Count + effects.PcVariables.Count + effects.PcFlags.Count + effects.States.Count, "applied at their line, not collected");
        Assert.IsNull(effects.StoryState);
    }

    [TestMethod]
    public void A_global_flag_and_a_variable_apply_at_their_line_and_the_next_lines_read_them()
    {
        WithContent(content =>
        {
            var (host, run, session) = RunAt(content, 911);
            using var _ = session;
            AssertNothingCollected(run);
            Assert.IsTrue(host.GlobalFlag(2352), "the flag is the session's");
            Assert.AreEqual(7, session.QueryGlobalVariable(5), "the variable is the session's");
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the line after the variable write read 7");
        });
    }

    [TestMethod]
    public void A_flag_write_does_not_stop_the_kill_after_it_applying_at_its_line()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 910);
            AreaUseScriptHost? host = null;
            var flagAtKill = new List<bool>();
            var world = World() with { Kill = _ => { flagAtKill.Add(host!.GlobalFlag(2351)); return true; } };
            host = new(session, 1, [npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { true }, flagAtKill, "the flag was written before the kill's line ran");
            AssertNothingCollected(run);
            Assert.AreEqual(0, Effects(run).ObjectStates.Count, "the kill applied at its line, not collected behind the flag");
        });
    }

    [TestMethod]
    public void A_variable_write_does_not_stop_the_kill_after_it_applying_at_its_line()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 917);
            var atKill = new List<int>();
            var world = World() with { Kill = _ => { atKill.Add(session.QueryGlobalVariable(6)); return true; } };
            var run = new AreaUseScriptHost(session, 1, [npc], [], content, world).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { 3 }, atKill);
            AssertNothingCollected(run);
            Assert.AreEqual(0, Effects(run).ObjectStates.Count);
        });
    }

    [TestMethod]
    public void A_story_state_raise_applies_at_its_line_and_the_next_line_reads_it()
    {
        WithContent(content =>
        {
            var (host, run, session) = RunAt(content, 912);
            using var _ = session;
            AssertNothingCollected(run);
            Assert.AreEqual(5, session.QueryStoryState());
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the line after the raise read the new state");
        });
    }

    [TestMethod]
    public void A_pc_quest_state_applies_at_its_line_and_the_next_line_reads_it()
    {
        WithContent(content =>
        {
            var (host, run, session) = RunAt(content, 913);
            using var _ = session;
            AssertNothingCollected(run);
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the line after the quest write read the state");
        });
    }

    [TestMethod]
    public void A_rumor_applies_at_its_line_and_the_next_line_reads_it_known()
    {
        WithContent(content =>
        {
            var (host, run, session) = RunAt(content, 914);
            using var _ = session;
            AssertNothingCollected(run);
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the line after the rumor read it known");
        });
    }

    [TestMethod]
    public void A_gold_loss_applies_at_its_line_and_the_next_line_reads_the_gold_taken()
    {
        WithContent(content =>
        {
            var (host, run, session) = RunAt(content, 915, kit: true);
            const int goldBefore = 385;
            using var _ = session;
            AssertNothingCollected(run);
            Assert.AreEqual(goldBefore - 10, session.QueryGold());
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the line after the loss read the gold lower");
        });
    }

    [TestMethod]
    public void A_slot_write_of_another_object_applies_at_its_line_before_the_kill_after_it()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var door = Gate(0);
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 916);
            var doorRef = new ScrObjectRef(1, AreaUseScriptHost.EntityId(door));
            AreaUseScriptHost? host = null;
            var slotAtKill = new List<int?>();
            var world = World(Door(door)) with { Kill = _ => { slotAtKill.Add(host!.Slot(doorRef, ScrPoint.Use)?.Script); return true; } };
            host = new(session, 1, [door, npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new int?[] { 999 }, slotAtKill, "the door's slot was written before the kill's line ran");
            Assert.AreEqual(0, Effects(run).SlotWrites.Count, "written at its line, not collected");
            Assert.AreEqual(0, Effects(run).ObjectStates.Count);
        });
    }

    [TestMethod]
    public void A_pc_variable_and_a_pc_flag_apply_at_their_line_before_the_kill_after_them()
    {
        WithContent(content =>
        {
            foreach (var script in new[] { 919, 920 })
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var npc = Row(2, NpcType, ScrPoint.Heartbeat, script);
                var atKill = new List<bool>();
                var world = World() with { Kill = _ => { atKill.Add(script == 919 ? session.QueryPcVariable(3) == 9 : session.QueryPcFlag(4)); return true; } };
                var run = new AreaUseScriptHost(session, 1, [npc], [], content, world).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
                CollectionAssert.AreEqual(new[] { true }, atKill, $"script {script}: written before the kill's line ran");
                AssertNothingCollected(run);
            }
        });
    }

    // Review of #4359: a run refused after a write applied at its line keeps the write, so its own slot (the once-guard local flag) is stored too, or every later run would apply the write again.
    [TestMethod]
    public void A_refused_run_still_stores_its_own_slot_when_a_write_applied_at_its_line()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 918);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, run.Outcome, run.Detail);
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the flag applied at its line");
            Assert.AreEqual(1u, host.Slot(new ScrObjectRef(1, AreaUseScriptHost.EntityId(npc)), ScrPoint.Heartbeat)!.Value.LocalFlags & 1, "the local flag is stored");
        });
    }
}
