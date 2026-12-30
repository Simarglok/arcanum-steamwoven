using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>What the way to a target costs in a round: by the gait of the order, not of the hero's last walk (0x42EDC0 and 0x430FC0 read the run flag of the order's own run).</summary>
public sealed partial class PadTurnTests
{
    // The thing stands four cells off; the hero acts from the cell beside it.
    [TestMethod]
    [DataRow("theft", true, 1)]
    [DataRow("theft", false, 2)]
    [DataRow("lock", true, 1)]
    [DataRow("lock", false, 2)]
    [DataRow("healing", true, 1)]
    [DataRow("healing", false, 2)]
    [DataRow("item", true, 1)]
    [DataRow("item", false, 1)]
    [DataRow("body", true, 1)]
    [DataRow("body", false, 1)]
    public void TheWayToATargetIsPaidByTheGaitOfTheOrder(string order, bool alwaysRun, int cell)
    {
        // Ctrl turns the setting round for one walk, so the last walk went the other way.
        using var fight = new Fight { AlwaysRun = alwaysRun };
        fight.Order(new WalkRequest(new(21, 20), Ctrl: true));
        fight.Finish();
        Assert.AreEqual(new CellCoord(21, 20), fight.At);
        fight.Charges.Clear();
        // The plate of the pad tells the gait he will go at, not the one he went at.
        var told = order switch
        {
            "theft" or "lock" => fight.Plan.UseSkill("thing"), "body" => fight.Plan.Use("thing", HeroClickGoal.UseContainer), _ => fight.Plan.UseItem(new(new(24, 20), 0) { Skill = order == "healing" }),
        };
        Assert.AreEqual((2 * cell, 2), (told!.WayCost, told.Walked));
        if (order == "body") fight.SearchThing();
        else Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(order switch
        {
            "theft" => new PickPocketRequest("thing", "kit:7", Plant: false),
            "lock" => new LockpickRequest("thing", "kit:7"),
            _ => new UseItemRequest("kit:7", "thing", Ctrl: false, Shift: false, Skill: order == "healing"),
        }));
        fight.Finish();
        Assert.AreEqual(new CellCoord(23, 20), fight.At);
        var steps = fight.Charges.Take(2).Select(c => c.Cost).ToArray();
        CollectionAssert.AreEqual(new[] { cell, cell }, steps, string.Join(", ", fight.Charges));
    }

    // The glow of a kept spell stands in a lower slot than the walk the order gives up: the step under way stays paid as a walk, the way to the thing is a run's.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void AnItemUseOverAWalkUnderAGlowPaysEachStepOnce(RuleMode rules)
    {
        using var fight = new Fight(rules) { AlwaysRun = false };
        fight.Glow = KeptSpellGlowTests.Glow(fight.Session, SessionSpellCaster.Hero);
        Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(new WalkRequest(new(24, 20), Ctrl: false)));
        fight.UntilStepFrom(new(20, 20));
        Assert.AreEqual(GoalType.EyeCandy, fight.Session.QueryGoals().FirstRunOf(SessionSpellCaster.Hero)!.Bottom.Goal, "setup: the glow stands in the lower slot");

        Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(new UseItemRequest("kit:7", "thing", Ctrl: false, Shift: false)));
        Assert.AreEqual(GoalType.UseItem, fight.Main, "the walk is given up");
        fight.Finish();

        Assert.AreEqual(new CellCoord(23, 20), fight.At);
        CollectionAssert.AreEqual(new[] { 2, 1, 1 }, fight.Charges.Take(3).Select(c => c.Cost).ToArray(), string.Join(", ", fight.Charges));
        Assert.AreEqual(GoalType.EyeCandy, fight.Session.QueryGoals().FirstRunOf(SessionSpellCaster.Hero)!.Bottom.Goal, "the glow goes on");
    }
}
