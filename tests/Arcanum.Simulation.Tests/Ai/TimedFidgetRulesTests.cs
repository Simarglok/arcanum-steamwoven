using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Ai;

/// <summary>ARC-COMBAT-3861: the timed random fidget (0x4300D0, ledger ATB20–ATB24).</summary>
[TestClass]
public sealed class TimedFidgetRulesTests
{
    private static readonly TimedFidgetFacts Idle = new(HasMainRun: false, InCombatMode: false, CanAct: true, IsPc: false, TalkingToPc: false, ArtAnimation: 0);

    [TestMethod]
    public void An_idle_critter_that_can_act_is_a_candidate()
    {
        Assert.IsTrue(TimedFidgetRules.IsCandidate(Idle));
        Assert.IsFalse(TimedFidgetRules.IsCandidate(Idle with { HasMainRun = true }));
        Assert.IsFalse(TimedFidgetRules.IsCandidate(Idle with { InCombatMode = true }));
        Assert.IsFalse(TimedFidgetRules.IsCandidate(Idle with { CanAct = false }));
        Assert.IsFalse(TimedFidgetRules.IsCandidate(Idle with { ArtAnimation = AiExecutorRules.StunAnimation }));
    }

    [TestMethod]
    public void Only_an_npc_is_put_to_the_talk_test()
    {
        Assert.IsFalse(TimedFidgetRules.IsCandidate(Idle with { TalkingToPc = true }));
        Assert.IsTrue(TimedFidgetRules.IsCandidate(Idle with { IsPc = true, TalkingToPc = true }));
    }

    [TestMethod]
    public void No_candidate_or_one_takes_no_draw()
    {
        Assert.IsNull(TimedFidgetRules.Pick([], "npc:a", NoDraw));
        Assert.AreEqual("npc:a", TimedFidgetRules.Pick(["npc:a"], "npc:a", NoDraw), "the only one is picked again");
        Assert.AreEqual("npc:b", TimedFidgetRules.Pick(["npc:a", "npc:b"], "npc:a", NoDraw), "one left behind the last pick");
    }

    [TestMethod]
    public void The_draw_is_over_the_list_without_the_last_pick()
    {
        string[] three = ["npc:a", "npc:b", "npc:c"];
        Assert.AreEqual("npc:c", TimedFidgetRules.Pick(three, "npc:b", Draw(0, 1, 1)));
        Assert.AreEqual("npc:c", TimedFidgetRules.Pick(three, null, Draw(0, 2, 2)));
        Assert.AreEqual("npc:b", TimedFidgetRules.Pick(three, "npc:gone", Draw(0, 2, 1)), "a last pick that is not listed takes nothing out");
        Assert.AreEqual("npc:b", TimedFidgetRules.Pick(["npc:a", "npc:b"], null, Draw(0, 1, 1)));
    }

    [TestMethod]
    public void Only_a_started_fidget_under_wine_leaves_the_stun_animation()
    {
        Assert.AreEqual(AiExecutorRules.StunAnimation, TimedFidgetRules.ArtAnimation(underWine: true, started: true));
        Assert.AreEqual(0, TimedFidgetRules.ArtAnimation(underWine: true, started: false));
        Assert.AreEqual(0, TimedFidgetRules.ArtAnimation(underWine: false, started: true));
    }

    [TestMethod]
    public void A_hero_in_a_wine_fidget_attacks_back_only_in_steamwoven()
    {
        var fidget = Run(GoalType.Fidget);
        bool Answers(CombatAnomalyProfile profile) => HeroAttackBackRules.AttacksBack(profile, fidget,
            HeroAttackBackRules.ArtCountsAsIdle(profile, fidget, AiSchedulerRules.Pc, TimedFidgetRules.ArtAnimation(underWine: true, started: true)), autoAttackOption: true, inRound: false);
        Assert.IsTrue(Answers(CombatAnomalyProfile.Steamwoven));
        Assert.IsFalse(Answers(CombatAnomalyProfile.Original));
    }

    [TestMethod]
    public void The_glow_of_a_kept_spell_hides_the_wine_fidget_in_neither_step_of_steamwoven()
    {
        var glowing = GoalRunTable.Empty.Allocate(AiSchedulerRules.Pc, new GoalFrame(GoalType.EyeCandy), GoalRunFlags.None).Table
            .Allocate(AiSchedulerRules.Pc, new GoalFrame(GoalType.Fidget), GoalRunFlags.None).Table;
        bool Answers(CombatAnomalyProfile profile) => HeroAttackBackRules.AttacksBack(profile, glowing,
            HeroAttackBackRules.ArtCountsAsIdle(profile, glowing, AiSchedulerRules.Pc, AiExecutorRules.StunAnimation), autoAttackOption: true, inRound: false);
        Assert.IsTrue(Answers(CombatAnomalyProfile.Steamwoven));
        Assert.IsFalse(Answers(CombatAnomalyProfile.Steamwoven with { Name = "test", OverlayHidesRun = true }));
    }

    [TestMethod]
    public void No_other_animation_or_run_counts_as_idle()
    {
        foreach (var profile in CombatAnomalyProfile.All)
        {
            Assert.IsTrue(HeroAttackBackRules.ArtCountsAsIdle(profile, GoalRunTable.Empty, AiSchedulerRules.Pc, 0));
            Assert.IsFalse(HeroAttackBackRules.ArtCountsAsIdle(profile, GoalRunTable.Empty, AiSchedulerRules.Pc, AiExecutorRules.StunAnimation), "no run");
            Assert.IsFalse(HeroAttackBackRules.ArtCountsAsIdle(profile, Run(GoalType.AnimateStunned), AiSchedulerRules.Pc, AiExecutorRules.StunAnimation), "a real stun");
            Assert.IsFalse(HeroAttackBackRules.ArtCountsAsIdle(profile, Run(GoalType.Fidget), AiSchedulerRules.Pc, AiExecutorRules.GetUpAnimation));
        }
    }

    private static GoalRunTable Run(GoalType goal) => GoalRunTable.Empty.Allocate(AiSchedulerRules.Pc, new GoalFrame(goal), GoalRunFlags.None).Table;

    private static int NoDraw(int low, int high) => throw new AssertFailedException("no draw");

    private static Func<int, int, int> Draw(int low, int high, int answer) => (l, h) =>
    {
        Assert.AreEqual((low, high), (l, h));
        return answer;
    };
}
