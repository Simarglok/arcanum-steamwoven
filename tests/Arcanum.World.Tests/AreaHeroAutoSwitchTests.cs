using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

[TestClass]
public sealed class AreaHeroAutoSwitchTests
{
    [TestMethod]
    public void The_setting_and_the_cause_both_decide_the_rewield()
    {
        Assert.IsTrue(AreaHeroAutoSwitch.OutOfAmmunition(true, AttackRefusal.OutOfAmmunition));
        Assert.IsFalse(AreaHeroAutoSwitch.OutOfAmmunition(false, AttackRefusal.OutOfAmmunition));
        Assert.IsFalse(AreaHeroAutoSwitch.OutOfAmmunition(true, null));
        Assert.IsFalse(AreaHeroAutoSwitch.WornOut(true, null));
    }

    [TestMethod]
    public void The_choice_takes_the_Chebyshev_distance_to_the_struck_object_and_no_target_without_one_or_without_a_hero_cell()
    {
        Assert.AreEqual(new SessionWieldTarget(4, true), AreaHeroAutoSwitch.Target((10, 10), (13, 6), true));
        Assert.IsNull(AreaHeroAutoSwitch.Target(null, (13, 6), true));
        Assert.IsNull(AreaHeroAutoSwitch.Target((10, 10), null, true));
    }
}
