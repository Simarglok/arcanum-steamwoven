using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4067 (ledger MSC9–MSC11, MSC13): what the use-script host answers to has gold (2), adjust gold (35), has max followers (23) and waiting for leader (52), and the session's loss of gold. Synthetic rows only.
/// </summary>
[TestClass]
public sealed class AreaGoldFollowerScriptTests
{
    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + new string((char)('a' + index), 64);
    private static ScrObjectRef Ref(int index) => new(1, Entity(index));

    private static AreaObjectRecord Row(int index, int type, params AreaFieldValue[] fields) => new(Key(index), 0, type, 15199, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);

    private static PartyConsentFacts Facts() => new(false, PersuasionTraining.None, 8, 0, 1, null, 80, new FollowThresholds(-1000, 2001, 2001, 30), 0, 1, 7);

    [TestMethod]
    public void The_gold_asked_and_taken_is_the_heros_and_only_a_loss_is_applied()
    {
        using var session = AreaCombatReadingScriptTests.HeroWithKit();
        var npc = Row(0, 16);
        var host = new AreaUseScriptHost(session, 1, [npc], [], null, null);
        Assert.AreEqual(385, host.GoldHeld(host.Pc));
        Assert.IsNull(host.GoldHeld(Ref(0)), "MSC13: no installed run asks another object: not modelled");
        Assert.IsTrue(host.CanAdjustGold(host.Pc, -1));
        Assert.IsFalse(host.CanAdjustGold(host.Pc, 1), "MSC13: a gain is not modelled");
        Assert.IsFalse(host.CanAdjustGold(Ref(0), -1));
        using var empty = ConversationSessionFixture.Create();
        var none = new AreaUseScriptHost(empty, 1, [], [], null, null);
        Assert.IsNull(none.GoldHeld(none.Pc));
        Assert.IsFalse(none.CanAdjustGold(none.Pc, -1));
    }

    [TestMethod]
    public void Taking_the_heros_gold_refuses_more_than_it_holds_and_empties_the_pile_at_the_exact_amount()
    {
        using var session = AreaCombatReadingScriptTests.HeroWithKit();
        Assert.AreEqual(GameSessionFailure.GoldShort, session.TakeHeroGold(session.Version, 386).Failure);
        Assert.AreEqual(GameSessionFailure.InvalidItem, session.TakeHeroGold(session.Version, -1).Failure);
        Assert.AreEqual(GameSessionDisposition.NoChange, session.TakeHeroGold(session.Version, 0).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.TakeHeroGold(session.Version, 85).Disposition);
        Assert.AreEqual(300, session.QueryGold());
        Assert.AreEqual(GameSessionDisposition.Changed, session.TakeHeroGold(session.Version, 300).Disposition);
        Assert.AreEqual(0, session.QueryGold());
        Assert.AreEqual(0, session.QueryPlacedItems().Count, "the coins go to nobody and nothing is laid down");
    }

    [TestMethod]
    public void The_hero_has_max_followers_when_the_unforced_followers_reach_the_stat_and_every_other_object_has_them()
    {
        using var session = AreaCombatReadingScriptTests.HeroWithKit();
        var host = new AreaUseScriptHost(session, 1, [Row(0, 16)], [], null, null);
        var most = session.QueryHeroPartySide()!.MaxFollowers;
        Assert.IsTrue(most is >= 1 and <= 7);
        Assert.AreEqual(true, host.HasMaxFollowers(Ref(0)), "MSC10: an object that is no PC");
        // A forced follower does not count.
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Entity(7)).Disposition);
        for (var i = 0; i < most; i++)
        {
            Assert.AreEqual(false, host.HasMaxFollowers(host.Pc), $"{i} of {most}");
            Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, Entity(i), Facts(), false).Disposition);
        }
        Assert.AreEqual(true, host.HasMaxFollowers(host.Pc));
    }

    [TestMethod]
    public void Waiting_for_leader_is_the_wait_flag_of_an_npc()
    {
        using var session = AreaCombatReadingScriptTests.HeroWithKit();
        AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
        var host = new AreaUseScriptHost(session, 1, [Row(0, 16, Field(69, 0)), Row(1, 2, Field(0, 0)), Row(2, 16, Field(69, 0x8)), Row(3, 16)], [], null, null);
        Assert.AreEqual(false, host.IsWaitingForLeader(host.Pc));
        Assert.AreEqual(false, host.IsWaitingForLeader(Ref(1)), "a container");
        Assert.AreEqual(true, host.IsWaitingForLeader(Ref(2)), "the map data's wait flag");
        Assert.IsNull(host.IsWaitingForLeader(Ref(3)), "an NPC whose flags are not read");
        Assert.IsNull(host.IsWaitingForLeader(Ref(5)), "an object the host does not know");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Entity(0)).Disposition);
        Assert.AreEqual(false, host.IsWaitingForLeader(Ref(0)), "a following NPC");
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, Entity(0)).Disposition);
        Assert.AreEqual(true, host.IsWaitingForLeader(Ref(0)), "MSC11: the session's wait bit");
    }

    [TestMethod]
    public void The_dialog_and_use_hosts_admit_the_commands_and_an_item_event_does_not_admit_adjust_gold()
    {
        foreach (var condition in ScrAdmissionSet.GoldFollowerConditions)
        {
            Assert.IsTrue(AreaUseScriptHost.Admission.Conditions.Contains(condition) && AreaScriptHost.SkillTalkAdmission.Conditions.Contains(condition));
            Assert.IsTrue(SessionItemScripts.Admission.Conditions.Contains(condition));
        }
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(35) && AreaScriptHost.TalkAdmission.Actions.Contains(35));
        Assert.IsFalse(SessionItemScripts.Admission.Actions.Contains(35));
    }
}
