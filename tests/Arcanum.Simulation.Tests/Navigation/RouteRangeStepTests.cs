using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Navigation;

/// <summary>The run near a leader asks the source's own range step (0x425130, ledger R6276-4), not whether the whole step could be walked.</summary>
[TestClass]
public sealed class RouteRangeStepTests
{
    // Nobody can step onto the barrel's cell; the range step tells it from a wall.
    private sealed class Barrel(IRouteStepSource grid, bool wall) : IRouteStepSource
    {
        public bool Contains(CellCoord cell) => grid.Contains(cell);
        public RouteStepVerdict Assess(CellCoord from, NeighborDirection direction) => grid.Assess(from, direction);
        public bool RangeStepClear(CellCoord from, CellCoord target, bool passesDoors) { Assert.IsTrue(passesDoors, "the run beside a leader is the original's"); return !wall; }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_follower_two_tiles_from_its_leader_stands_behind_a_barrel_and_walks_round_a_wall(bool wall)
    {
        var source = new Barrel(new GridSource(".....", "..#..", "....."), wall);
        var host = new RouteHost(source, new(1, 1), StepDuration.Of(1));
        var follower = new RouteFollower(source);
        Assert.IsTrue(follower.SetTarget(new(3, 1), host.State.Time, 2, beside: true));
        var drive = follower.Drive(host.State, SimulationTime.At(1), host.Advance);
        Assert.IsTrue(drive.Completed, drive.FailureCode);
        Assert.AreEqual(wall ? RouteFollowStatus.Following : RouteFollowStatus.Arrived, follower.Status);
        Assert.AreEqual(wall, host.State.CommittedCell != new CellCoord(1, 1));
    }
}
