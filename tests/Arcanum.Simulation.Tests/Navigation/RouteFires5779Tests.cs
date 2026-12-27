using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Navigation;

/// <summary>A burning tile in a route (ledger R5779-4 to R5779-11, 0x41F840 and 0x41F9F0): it ends the straight attempt and costs 80 more in the search, and never refuses a step.</summary>
[TestClass]
public sealed class RouteFires5779Tests
{
    private static readonly CellCoord From = new(1, 3), To = new(7, 3), Fire = new(4, 3);

    [TestMethod]
    public void A_fire_is_gone_round_by_a_walk_and_an_approach_and_a_diagonal_may_pass_beside_it()
    {
        var source = GridSource.Open(12, 7);
        Assert.AreEqual(RouteMethod.Direct, RoutePlanner.Plan(source, From, To).Method);
        source.Fires = new HashSet<CellCoord> { Fire };
        foreach (var plan in new[] { RoutePlanner.Plan(source, From, To), RoutePlanner.PlanApproach(source, From, To) })
        {
            Assert.AreEqual((RouteOutcome.Found, RouteMethod.LocalSearch), (plan.Outcome, plan.Method!.Value));
            Assert.IsFalse(plan.Cells.Contains(Fire));
        }
        Assert.AreEqual(6, RoutePlanner.Plan(source, From, To).Steps.Count, "the side tiles of a diagonal step are not asked");
    }

    [TestMethod]
    [DataRow(1, 1, true)]
    [DataRow(2, 3, false)]
    [DataRow(2, 4, true)]
    [DataRow(3, 6, false)]
    [DataRow(3, 7, true)]
    public void A_row_of_fire_with_no_way_round_is_walked_through_while_the_walk_s_budget_holds(int fires, int distance, bool through)
    {
        var corridor = new GridSource("############", "#..........#", "############") { Fires = Enumerable.Range(2, fires).Select(x => new CellCoord(x, 1)).ToHashSet() };
        CellCoord from = new(1, 1), to = new(1 + distance, 1);
        var plan = RoutePlanner.Plan(corridor, from, to, new RouteLimits().WithBudget(RouteLimits.WalkBudget(from, to)));
        Assert.AreEqual(through ? RouteOutcome.Found : RouteOutcome.NoRoute, plan.Outcome, plan.ReasonCode);
        // The hero then goes straight through (0x426040, flags 0x78): nothing is tested on that line.
        var hero = new RouteFollower(corridor, straightRetry: true).PlanWalk(from, to, straight: false);
        Assert.AreEqual((!through, RouteOutcome.Found), (hero.Straight, hero.Plan.Outcome));
    }

    [TestMethod]
    public void A_trap_and_a_fire_on_one_tile_add_up()
    {
        // The way over the tile with both costs 170, over the one with either 90: a detour of 12 more steps pays only for both.
        const int depth = 7;
        var rows = Enumerable.Repeat("", depth).Select((_, y) => y == depth - 1 ? "#...........#" : "#.#########.#").ToArray();
        RoutePlan Plan(bool trap, bool fire)
        {
            var source = new GridSource([.. new[] { "#############", "#...........#" }, .. rows, "#############"]);
            if (trap) source.Traps.Add(new(6, 1));
            if (fire) source.Fires = new HashSet<CellCoord> { new(6, 1) };
            return RoutePlanner.Plan(source, new(1, 1), new(11, 1));
        }
        Assert.IsTrue(Plan(true, false).Cells.Contains(new(6, 1)));
        Assert.IsTrue(Plan(false, true).Cells.Contains(new(6, 1)));
        Assert.IsFalse(Plan(true, true).Cells.Contains(new(6, 1)));
    }

    [TestMethod]
    public void A_burning_target_and_a_burning_start_do_not_refuse_a_walk()
    {
        var source = GridSource.Open(12, 7);
        source.Fires = new HashSet<CellCoord> { To };
        Assert.AreEqual((RouteMethod.LocalSearch, To), (RoutePlanner.Plan(source, From, To).Method!.Value, RoutePlanner.Plan(source, From, To).Cells[^1]));
        Assert.AreEqual(RouteMethod.Direct, RoutePlanner.PlanApproach(source, From, To).Method, "flag 0x1: the straight attempt leaves the target's tile untested");
        source.Fires = new HashSet<CellCoord> { From };
        Assert.AreEqual(RouteMethod.Direct, RoutePlanner.Plan(source, From, To).Method, "leaving a burning tile costs nothing");
    }

    [TestMethod]
    public void The_way_to_a_blow_goes_round_a_fire_and_through_it_when_nothing_else_strikes()
    {
        // The walker stands beside its target and strikes only from (5, 1) or from the far side.
        var source = GridSource.Open(9, 4);
        CellCoord from = new(5, 0), target = new(4, 1), near = new(5, 1), far = new(3, 1);
        RoutePlan Plan(params CellCoord[] strikes) => RoutePlanner.PlanStrike(source, from, target, strikes.Contains);
        Assert.AreEqual(near, Plan(near, far).Target);
        source.Fires = new HashSet<CellCoord> { near };
        Assert.AreEqual(far, Plan(near, far).Target, "round the fire");
        Assert.AreEqual(near, Plan(near).Target, "the only cell that strikes burns");
        source.Fires = new HashSet<CellCoord> { target };
        Assert.AreEqual(near, Plan(near, far).Target, "the target's own tile is not entered");
        // A way that costs more than sixteen steps with its fires is walked all the same.
        var row = GridSource.Open(12, 1);
        row.Fires = new HashSet<CellCoord> { new(2, 0), new(3, 0), new(4, 0) };
        Assert.AreEqual((RouteOutcome.Found, 8), (RoutePlanner.PlanStrike(row, new(0, 0), new(9, 0), _ => true) is var walk ? walk.Outcome : default, walk.Steps.Count));
        row.Traps.Add(new(5, 0));
        Assert.AreEqual(RouteOutcome.NoRoute, RoutePlanner.PlanStrike(row, new(0, 0), new(9, 0), _ => true).Outcome, "never over a known trap");
    }

    [TestMethod]
    public void A_back_off_line_crosses_a_fire()
    {
        var source = GridSource.Open(20, 20);
        source.Fires = new HashSet<CellCoord> { new(12, 10) };
        Assert.AreEqual(new CellCoord(14, 10), RoutePlanner.AwayTile(source, new(10, 10), new(9, 10), 5));
    }

    [TestMethod]
    public void A_tile_that_begins_to_burn_is_walked_over_by_the_segment_planned_before_and_gone_round_by_the_next()
    {
        HashSet<CellCoord> Walk(CellCoord fire)
        {
            var source = GridSource.Open(24, 7);
            var host = new RouteHost(source, From, StepDuration.Of(4));
            var route = new RouteFollower(source);
            route.SetTarget(new(18, 3), host.State.Time);
            var seen = new HashSet<CellCoord>();
            for (var t = 1; t <= 100; t++)
            {
                route.Drive(host.State, SimulationTime.At(t), host.Advance);
                if (route.PlannedSegments == 1) source.Fires = new HashSet<CellCoord> { fire };
                seen.Add(host.State.CommittedCell);
            }
            Assert.AreEqual(new CellCoord(18, 3), host.State.CommittedCell);
            return seen;
        }
        Assert.IsTrue(Walk(new(5, 3)).Contains(new(5, 3)));
        Assert.IsFalse(Walk(new(14, 3)).Contains(new(14, 3)));
    }

    [TestMethod]
    public void A_follower_shut_off_by_the_budget_follows_again_when_the_fire_is_out()
    {
        var source = new GridSource("##########", "#........#", "##########") { Fires = new HashSet<CellCoord> { new(2, 1), new(3, 1), new(4, 1) } };
        var host = new RouteHost(source, new(1, 1), StepDuration.Of(4));
        var follow = new CompanionFollower(source);
        var t = 0;
        void Frames(int count)
        {
            for (var end = t + count; t < end;)
            {
                t++;
                follow.Update(host.State, new(6, 1), spreadOut: false, following: true, SimulationTime.At(t), new(NavigationRuleProfile.Steamwoven, Pass: false));
                follow.Drive(host.State, SimulationTime.At(t), host.Advance);
            }
        }
        Frames(40);
        Assert.AreEqual(new CellCoord(1, 1), host.State.CommittedCell);
        source.Fires = null;
        Frames(60);
        Assert.IsTrue(host.State.CommittedCell.X > 2, $"{host.State.CommittedCell}");
    }

    [TestMethod]
    public void Fire_resistance_45_and_above_walks_through()
    {
        Assert.IsTrue(FireDamageRules.RouteAvoidsFire(-10));
        Assert.IsTrue(FireDamageRules.RouteAvoidsFire(44));
        Assert.IsFalse(FireDamageRules.RouteAvoidsFire(45));
        Assert.IsFalse(FireDamageRules.RouteAvoidsFire(95));
    }
}
