using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>What gives up the hero's walk in a round, over the hero's own goals, the grid and the round host: the item uses (0x435450, 0x4355F0) and the throw at a tile (0x434F80), not the throw at an object (0x54ED30).</summary>
public sealed partial class PadTurnTests
{
    private static readonly HeroRequest[] GivesUpTheWalk =
        [new UseItemRequest("kit:7", "thing", false, false), new UseItemOnTileRequest("kit:7", new(22, 20)), new ThrowRequest("kit:7", new(22, 20), null)];

    [TestMethod]
    [DataRow(0, GoalType.UseItem, false)]
    [DataRow(1, GoalType.UseItemOnTile, false)]
    [DataRow(2, GoalType.ThrowItem, false)]
    [DataRow(0, GoalType.UseItem, true)]
    [DataRow(1, GoalType.UseItemOnTile, true)]
    [DataRow(2, GoalType.ThrowItem, true)]
    public void AnItemUseAndAThrowAtATileGiveUpTheWalkOfTheRound(int order, GoalType goal, bool run)
    {
        using var fight = new Fight(run: run);
        Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(new WalkRequest(new(24, 20), Ctrl: run)));
        fight.UntilStepFrom(new(21, 20));
        var (points, paid) = (fight.Points, fight.Charges.Count);
        Assert.AreEqual((run ? GoalType.RunToTile : GoalType.MoveToTile, true), (fight.Main!.Value, points < 8));
        Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(GivesUpTheWalk[order]));
        Assert.AreEqual(goal, fight.Main, "the walk is given up");
        Assert.AreEqual((points, paid), (fight.Points, fight.Charges.Count), "the order itself neither pays a step again nor gives one back");
        if (goal == GoalType.ThrowItem)
        {
            fight.Finish();
            Assert.AreEqual((new CellCoord(21, 20), points), (fight.At, fight.Points), "the body ends the step it has paid, and pays no other");
        }
    }

    [TestMethod]
    public void AThrowAtAnObjectLeavesTheWalkOfTheRound()
    {
        using var fight = new Fight();
        fight.Order(new WalkRequest(new(24, 20), Ctrl: false));
        fight.UntilStepFrom(new(21, 20));
        Assert.AreEqual(HeroRequestOutcome.Ignored, fight.Order(new ThrowRequest("kit:7", new(22, 20), fight.FoeKey)));
        Assert.AreEqual(GoalType.MoveToTile, fight.Main);
        fight.Finish();
        Assert.AreEqual(new CellCoord(24, 20), fight.At);
    }

    // 0x44E710 compares the target, not the tile: a throw pressed on an object is no equal of one at a tile.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AQueuedThrowGivesWayToOnePressedOnSomethingElse(bool objectFirst)
    {
        using var fight = new Fight();
        var (tile, foe) = (new ThrowRequest("kit:7", new(22, 20), null), new ThrowRequest("kit:7", new(23, 20), fight.FoeKey));
        Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(objectFirst ? foe : tile));
        if (objectFirst)
        {
            Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(tile), "the press on the ground replaces the one on the foe");
            Assert.AreEqual(new CellCoord(22, 20), fight.MainTile);
        }
        Assert.AreEqual(HeroRequestOutcome.Ignored, fight.Order(tile with { Tile = new(24, 20) }), "the same item at another tile is an equal throw");
        Assert.AreEqual(new CellCoord(22, 20), fight.MainTile);
    }
}
