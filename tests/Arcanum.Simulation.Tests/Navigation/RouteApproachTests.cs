using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Navigation;

/// <summary>ARC-WORLD-073: the attack's approach (ledger AP1–AP4): a route to the target's own tile with the request's flag 0x1, one
/// step short of it.</summary>
[TestClass]
public sealed class RouteApproachTests
{
    [TestMethod]
    public void The_approach_routes_into_the_targets_tile_and_ends_one_step_short()
    {
        // The target stands on a tile no step may enter ('#'): the flag skips the gate and takes the last step untested.
        var source = new GridSource("..........", "..........", "........#.", "..........");
        var plan = RoutePlanner.PlanApproach(source, new(0, 2), new(8, 2));
        Assert.AreEqual((RouteOutcome.Found, (RouteMethod?)RouteMethod.Direct, "ROUTE_APPROACH", new CellCoord(7, 2), 7),
            (plan.Outcome, plan.Method, plan.ReasonCode, plan.Target, plan.Steps.Count));
        Assert.AreEqual("ROUTE_NOT_FOUND", RoutePlanner.Plan(source, new(0, 2), new(8, 2)).ReasonCode, "the ground walk's gate refuses the tile");
        // Next to the target there is no route of a step (the original then ends the attack); beyond 32 tiles no route either.
        Assert.AreEqual((RouteOutcome.NoRoute, "ROUTE_APPROACH_ADJACENT"), (RoutePlanner.PlanApproach(source, new(7, 2), new(8, 2)) is var a ? (a.Outcome, a.ReasonCode) : default));
        Assert.AreEqual("ROUTE_TARGET_OUT_OF_RANGE", RoutePlanner.PlanApproach(GridSource.Open(40, 1), new(0, 0), new(33, 0)).ReasonCode);
        Assert.AreEqual("ROUTE_APPROACH_ON_TARGET", RoutePlanner.PlanApproach(source, new(8, 2), new(8, 2)).ReasonCode);
    }

    [TestMethod]
    public void The_way_to_a_blow_ends_on_the_nearest_free_cell_that_strikes_and_never_turns_back()
    {
        // The target '#' behind a wall that is open at the top; only the cells above it strike.
        var source = new GridSource("..........", ".....#....", ".....#....", ".....#....", "..........");
        var target = new CellCoord(5, 2);
        bool Strikes(CellCoord cell) => cell.X > 5;
        var from = new CellCoord(4, 2);
        var plan = RoutePlanner.PlanStrike(source, from, target, Strikes);
        Assert.AreEqual((RouteOutcome.Found, "ROUTE_STRIKE", true), (plan.Outcome, plan.ReasonCode, Strikes(plan.Target)));
        Assert.AreEqual(1, Math.Max(Math.Abs(plan.Target.X - target.X), Math.Abs(plan.Target.Y - target.Y)));
        Assert.IsTrue(plan.Steps.Count > 2, "it walks round the wall");
        // Planned again from each cell on the way, exactly the rest is left.
        var cell = from;
        for (var i = 0; i < plan.Steps.Count - 1; i++)
        {
            cell = RoutePlanner.Neighbor(cell, plan.Steps[i]);
            Assert.AreEqual(plan.Steps.Count - 1 - i, RoutePlanner.PlanStrike(source, cell, target, Strikes).Steps.Count, $"after step {i + 1}");
        }
        Assert.AreEqual("ROUTE_APPROACH_ADJACENT", RoutePlanner.PlanStrike(source, plan.Target, target, Strikes).ReasonCode, "it stands where it strikes");
        Assert.AreEqual("ROUTE_NOT_FOUND", RoutePlanner.PlanStrike(source, from, target, _ => false).ReasonCode);
    }

    [TestMethod]
    public void The_way_to_a_blow_enters_no_known_trap_and_is_at_most_sixteen_steps()
    {
        var source = GridSource.Open(9, 3);
        bool Strikes(CellCoord cell) => cell is { X: 5, Y: 1 };
        Assert.AreEqual(1, RoutePlanner.PlanStrike(source, new(5, 0), new(4, 1), Strikes).Steps.Count);
        source.Traps = [new(5, 1)];
        Assert.AreEqual(RouteOutcome.NoRoute, RoutePlanner.PlanStrike(source, new(5, 0), new(4, 1), Strikes).Outcome, "the only cell that strikes holds a trap");
        var row = GridSource.Open(40, 1);
        Assert.AreEqual(RoutePlanner.StrikeSteps, RoutePlanner.PlanStrike(row, new(0, 0), new(17, 0), _ => true).Steps.Count);
        Assert.AreEqual(RouteOutcome.Refused, RoutePlanner.PlanStrike(row, new(0, 0), new(18, 0), _ => true).Outcome);
    }

    [TestMethod]
    public void A_blocked_line_is_searched_and_the_untested_last_step_may_cross_a_wall()
    {
        // A wall between walker and target with a gap at the top: the search goes round; the cell it ends on is next to the target.
        var source = new GridSource(
            "..........",
            ".....#....",
            ".....#....",
            ".....#....",
            ".....#....");
        var around = RoutePlanner.PlanApproach(source, new(2, 3), new(8, 3));
        Assert.AreEqual((RouteOutcome.Found, (RouteMethod?)RouteMethod.LocalSearch), (around.Outcome, around.Method));
        Assert.AreEqual(1, Math.Max(Math.Abs(around.Target.X - 8), Math.Abs(around.Target.Y - 3)), "one step short of the target");
        var cell = around.From;
        foreach (var step in around.Steps) { Assert.AreEqual(RouteStepVerdict.Open, source.Assess(cell, step)); cell = RoutePlanner.Neighbor(cell, step); }
        // A wall edge between x 5 and x 6 refuses every step onto the target's column from the west: the route still ends at (5, 3),
        // the uncounted last step crossing the edge (ledger AP2); the walker then stands next to a target it cannot step to.
        var edge = GridSource.Open(10, 5);
        edge.Override = (from, direction) => from.X == 5 && RoutePlanner.Neighbor(from, direction).X == 6 ? RouteStepVerdict.Blocked : null;
        var behind = RoutePlanner.PlanApproach(edge, new(2, 3), new(6, 3));
        Assert.AreEqual((RouteOutcome.Found, (RouteMethod?)RouteMethod.Direct, new CellCoord(5, 3)), (behind.Outcome, behind.Method, behind.Target));
    }
}
