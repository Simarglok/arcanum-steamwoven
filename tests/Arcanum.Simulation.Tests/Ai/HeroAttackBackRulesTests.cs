using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Ai;

/// <summary>ARC-COMBAT-3609: the gates of the PC victim's response (0x4A9AD0, ledger ATB3–ATB6).</summary>
[TestClass]
public sealed class HeroAttackBackRulesTests
{
    [TestMethod]
    public void A_hero_with_no_run_attacks_back_only_outside_a_round_with_the_option_on()
    {
        Assert.IsTrue(HeroAttackBackRules.AttacksBack(GoalRunTable.Empty, false, autoAttackOption: true, inRound: false), "no main run passes whatever the art does");
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(GoalRunTable.Empty, true, autoAttackOption: false, inRound: false));
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(GoalRunTable.Empty, true, autoAttackOption: true, inRound: true));
    }

    [TestMethod]
    public void With_a_main_run_the_hero_attacks_back_only_when_it_is_idle()
    {
        static GoalRunTable Run(GoalType goal) => GoalRunTable.Empty.Allocate(AiSchedulerRules.Pc, new GoalFrame(goal), GoalRunFlags.None).Table;
        Assert.IsTrue(HeroAttackBackRules.AttacksBack(Run(GoalType.Fidget), true, true, false));
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(Run(GoalType.Fidget), false, true, false), "the art is animating");
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(Run(GoalType.MoveToTile), true, true, false));
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(Run(GoalType.Attack), true, true, false));
    }

    [TestMethod]
    public void Only_an_own_followers_accidental_hit_is_let_pass_and_only_in_steamwoven()
    {
        Assert.IsTrue(HeroAttackBackRules.LetsHitPass(CombatAnomalyProfile.Steamwoven, AttackEventFlags.Accidental, true));
        Assert.IsFalse(HeroAttackBackRules.LetsHitPass(CombatAnomalyProfile.Original, AttackEventFlags.Accidental, true));
        Assert.IsFalse(HeroAttackBackRules.LetsHitPass(CombatAnomalyProfile.Steamwoven, AttackEventFlags.None, true), "a deliberate hit");
        Assert.IsFalse(HeroAttackBackRules.LetsHitPass(CombatAnomalyProfile.Steamwoven, AttackEventFlags.Accidental, false), "a stranger's stray shot");
    }
}
