using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.World.Tests;

/// <summary>ARC-UI-4173: a turn toward a world cell (the dialog's speaker, a float line's listener) is asked in the shown chart's cells, so the hero faces it on every side.</summary>
[TestClass]
public sealed class HeroFaceWorldCellTests
{
    private sealed class Hero(CellCoord cell) : IHeroActions
    {
        public int? Turned { get; private set; }
        public HeroFacts Facts() => new(cell, -1, true, 0, false, false, false);
        public HeroInputOptions Options() => default!;
        public bool SetWalkTarget(CellCoord tile, bool run, bool held, bool slows) => throw new AssertFailedException("no walk");
        public void InterruptOrdinary(string why) => throw new AssertFailedException("no interrupt");
        public void StartTurn(int rotation) => Turned = rotation;
        public bool EndHeldWalk() => false;
    }

    [TestMethod]
    [DataRow(NeighborDirection.XMinusYMinus)]
    [DataRow(NeighborDirection.XMinus)]
    [DataRow(NeighborDirection.XMinusYPlus)]
    [DataRow(NeighborDirection.YPlus)]
    [DataRow(NeighborDirection.XPlusYPlus)]
    [DataRow(NeighborDirection.XPlus)]
    [DataRow(NeighborDirection.XPlusYMinus)]
    [DataRow(NeighborDirection.YMinus)]
    public void TheHeroFacesASpeakerGivenAsAWorldCellOnEverySide(NeighborDirection side)
    {
        var (dx, dy) = side switch
        {
            NeighborDirection.XMinusYMinus => (-1, -1), NeighborDirection.XMinus => (-1, 0), NeighborDirection.XMinusYPlus => (-1, 1),
            NeighborDirection.YPlus => (0, 1), NeighborDirection.XPlusYPlus => (1, 1), NeighborDirection.XPlus => (1, 0),
            NeighborDirection.XPlusYMinus => (1, -1), _ => (0, -1),
        };
        var chart = AreaChart.Exterior;
        var heroCell = new CellCoord(-30, 40);
        var hero = chart.ToWorld(heroCell);
        // Two tiles away, as the report's speaker stood.
        var speaker = (X: hero.X + 2 * dx, Y: hero.Y + 2 * dy);
        var actions = new Hero(heroCell);

        var result = new HeroRequestHost(actions).Apply(FaceRequest.TowardWorld(chart, speaker.X, speaker.Y));

        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(GridActorMath.Octant(side), result.Rotation);
        Assert.AreEqual(GridActorMath.Octant(side), actions.Turned);
        // The speaker's turn toward the hero, taken over the world cells, is the opposite side.
        var back = LineOfFireRules.Rotation(new(checked((int)speaker.X), checked((int)speaker.Y)), new(checked((int)hero.X), checked((int)hero.Y)));
        Assert.AreEqual((GridActorMath.Octant(side) + 4) % 8, back);
    }
}
