using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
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
    public void TheWayToATargetIsPaidByTheGaitOfTheOrder(string order, bool alwaysRun, int cell)
    {
        // Ctrl turns the setting round for one walk, so the last walk went the other way.
        using var fight = new Fight { AlwaysRun = alwaysRun };
        fight.Order(new WalkRequest(new(21, 20), Ctrl: true));
        fight.Finish();
        Assert.AreEqual(new CellCoord(21, 20), fight.At);
        fight.Charges.Clear();
        Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(order switch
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
}
