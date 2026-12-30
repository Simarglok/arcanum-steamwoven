using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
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
        Assert.IsTrue(HeroAttackBackRules.AttacksBack(CombatAnomalyProfile.Steamwoven, GoalRunTable.Empty, false, autoAttackOption: true, inRound: false), "no main run passes whatever the art does");
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(CombatAnomalyProfile.Steamwoven, GoalRunTable.Empty, true, autoAttackOption: false, inRound: false));
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(CombatAnomalyProfile.Steamwoven, GoalRunTable.Empty, true, autoAttackOption: true, inRound: true));
    }

    [TestMethod]
    public void With_a_main_run_the_hero_attacks_back_only_when_it_is_idle()
    {
        static GoalRunTable Run(GoalType goal) => GoalRunTable.Empty.Allocate(AiSchedulerRules.Pc, new GoalFrame(goal), GoalRunFlags.None).Table;
        Assert.IsTrue(HeroAttackBackRules.AttacksBack(CombatAnomalyProfile.Steamwoven, Run(GoalType.Fidget), true, true, false));
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(CombatAnomalyProfile.Steamwoven, Run(GoalType.Fidget), false, true, false), "the art is animating");
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(CombatAnomalyProfile.Steamwoven, Run(GoalType.MoveToTile), true, true, false));
        Assert.IsFalse(HeroAttackBackRules.AttacksBack(CombatAnomalyProfile.Steamwoven, Run(GoalType.Attack), true, true, false));
    }

    [TestMethod]
    public void The_default_throw_branch_is_taken_by_a_default_throws_weapon_the_remove_check_lets_go()
    {
        var weapon = new EquipmentItem { Kind = EquipmentItemKind.Weapon };
        Assert.IsTrue(HeroAttackBackRules.TakesDefaultThrow(true, weapon), "the starter ends on the throw branch");
        Assert.IsFalse(HeroAttackBackRules.TakesDefaultThrow(true, weapon with { NoDrop = true }), "a refused remove check goes on to the attack");
        Assert.IsFalse(HeroAttackBackRules.TakesDefaultThrow(false, weapon));
        Assert.IsFalse(HeroAttackBackRules.TakesDefaultThrow(true, null));
    }

    [TestMethod]
    public void An_own_follower_is_let_pass_only_in_steamwoven()
    {
        Assert.IsTrue(HeroAttackBackRules.LetsFollowerPass(CombatAnomalyProfile.Steamwoven, true));
        Assert.IsFalse(HeroAttackBackRules.LetsFollowerPass(CombatAnomalyProfile.Original, true));
        Assert.IsFalse(HeroAttackBackRules.LetsFollowerPass(CombatAnomalyProfile.Steamwoven, false), "anyone else is answered");
    }
}
