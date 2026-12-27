using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Navigation;

/// <summary>ARC-WORLD-5470 (ledger DC3, DC4, DC8, 0x41F840 and 0x41F9F0): a trap the walker knows ends the straight attempt and costs 90 instead of 10 in the search, and never refuses a step.</summary>
[TestClass]
public sealed class KnownTraps5470Tests
{
    private static readonly CellCoord From = new(1, 3), To = new(7, 3), Trap = new(4, 3);

    [TestMethod]
    public void A_known_trap_is_gone_round_and_an_unknown_one_is_not()
    {
        var source = GridSource.Open(12, 7);
        Assert.AreEqual(RouteMethod.Direct, RoutePlanner.Plan(source, From, To).Method);
        source.Traps.Add(Trap);
        var plan = RoutePlanner.Plan(source, From, To);
        Assert.AreEqual((RouteOutcome.Found, RouteMethod.LocalSearch, 6), (plan.Outcome, plan.Method!.Value, plan.Steps.Count));
        Assert.IsFalse(plan.Cells.Contains(Trap));
    }

    [TestMethod]
    public void The_only_way_and_a_dearer_detour_lead_over_the_trap()
    {
        var corridor = new GridSource("############", "#..........#", "############");
        corridor.Traps.Add(new(4, 1));
        var plan = RoutePlanner.Plan(corridor, new(1, 1), new(7, 1));
        Assert.AreEqual(RouteOutcome.Found, plan.Outcome);
        Assert.IsTrue(plan.Cells.Contains(new(4, 1)), "never forbidden");
        // A detour through a gap: eight steps or fewer more than the straight way cost less than the trap's extra 80; a longer one does not.
        foreach (var (depth, over) in new[] { (3, false), (9, true) })
        {
            var rows = Enumerable.Repeat("######.######", depth).ToArray();
            for (var y = 0; y < depth; y++) rows[y] = y == depth - 1 ? "#...........#" : "#.#########.#";
            var source = new GridSource([.. new[] { "#############", "#...........#" }, .. rows, "#############"]);
            source.Traps.Add(new(6, 1));
            var route = RoutePlanner.Plan(source, new(1, 1), new(11, 1));
            Assert.AreEqual(over, route.Cells.Contains(new(6, 1)), $"depth {depth}: {string.Join(" ", route.Cells)}");
        }
    }

    [TestMethod]
    public void The_target_s_own_trap_ends_the_straight_attempt_but_not_that_of_an_approach()
    {
        var source = GridSource.Open(12, 7);
        source.Traps.Add(To);
        var plan = RoutePlanner.Plan(source, From, To);
        Assert.AreEqual((RouteOutcome.Found, RouteMethod.LocalSearch, To), (plan.Outcome, plan.Method!.Value, plan.Cells[^1]));
        Assert.AreEqual(RouteMethod.Direct, RoutePlanner.PlanApproach(source, From, To).Method, "flag 0x1: the target tile is untested");
        Assert.AreEqual(1, RoutePlanner.Plan(source, new(6, 3), To).Steps.Count, "one trap always fits the smallest budget (91 / 10 = 9)");
    }

    [TestMethod]
    public void The_walk_s_budget_drops_a_way_over_two_traps_and_the_hero_then_goes_straight_over_them()
    {
        var corridor = new GridSource("#######", "#.....#", "#######");
        corridor.Traps.UnionWith([new(2, 1), new(3, 1)]);
        var budget = new RouteLimits().WithBudget(RouteLimits.WalkBudget(new(1, 1), new(3, 1)));
        Assert.AreEqual((RouteOutcome.NoRoute, "ROUTE_BUDGET_EXHAUSTED"), (RoutePlanner.Plan(corridor, new(1, 1), new(3, 1), budget) is var none ? none.Outcome : default, none.ReasonCode));
        var walk = new RouteFollower(corridor, straightRetry: true).PlanWalk(new(1, 1), new(3, 1), straight: false);
        Assert.IsTrue(walk is { Straight: true, Plan.Outcome: RouteOutcome.Found }, "flags 0x78 test no trap");
        Assert.AreEqual(2, walk.Plan.Steps.Count);
    }

    [TestMethod]
    public void A_back_off_line_does_not_cross_a_known_trap()
    {
        var source = GridSource.Open(20, 20);
        var away = RoutePlanner.AwayTile(source, new(10, 10), new(9, 10), 5);
        Assert.AreEqual(new CellCoord(14, 10), away);
        source.Traps.Add(new(12, 10));
        Assert.AreNotEqual(away, RoutePlanner.AwayTile(source, new(10, 10), new(9, 10), 5));
    }

    [TestMethod]
    public void A_segment_planned_before_the_trap_was_known_is_walked_over_it_and_the_next_plan_goes_round()
    {
        // 0x427110 skips a known trap on a stored step; nothing drops the stored path (at most 8 steps).
        HashSet<CellCoord> Walk(CellCoord trap)
        {
            var source = GridSource.Open(24, 7);
            var host = new RouteHost(source, From, StepDuration.Of(4));
            var route = new RouteFollower(source);
            route.SetTarget(new(18, 3), host.State.Time);
            var seen = new HashSet<CellCoord>();
            for (var t = 1; t <= 100; t++)
            {
                route.Drive(host.State, SimulationTime.At(t), host.Advance);
                if (route.PlannedSegments == 1) source.Traps.Add(trap);
                seen.Add(host.State.CommittedCell);
            }
            Assert.AreEqual(new CellCoord(18, 3), host.State.CommittedCell);
            return seen;
        }
        Assert.IsTrue(Walk(new(5, 3)).Contains(new(5, 3)));
        Assert.IsFalse(Walk(new(14, 3)).Contains(new(14, 3)));
    }

    [TestMethod]
    public void A_follower_that_spotted_a_trap_plans_again_and_goes_round_it()
    {
        foreach (var told in new[] { true, false })
        {
            var source = GridSource.Open(24, 7);
            var host = new RouteHost(source, From, StepDuration.Of(4));
            var follow = new CompanionFollower(source);
            var trap = new CellCoord(4, 3);
            var seen = new HashSet<CellCoord>();
            source.Override = (from, direction) =>
            {
                if (RoutePlanner.Neighbor(from, direction) != trap || from != new CellCoord(3, 3) || source.Traps.Contains(trap) || host.State.CommittedCell != from) return null;
                source.Traps.Add(trap);
                if (told) follow.TrapSpotted();
                return RouteStepVerdict.Blocked;
            };
            for (var t = 1; t <= 120; t++)
            {
                follow.Update(host.State, new(18, 3), spreadOut: false, following: true, SimulationTime.At(t), new(NavigationRuleProfile.Steamwoven, Pass: false));
                follow.Drive(host.State, SimulationTime.At(t), host.Advance);
                seen.Add(host.State.CommittedCell);
            }
            Assert.IsTrue(source.Traps.Contains(trap));
            Assert.IsFalse(seen.Contains(trap));
            Assert.AreEqual(told ? 16 : 3, host.State.CommittedCell.X, "without the word the leader reads as unreachable");
        }
    }

    [TestMethod]
    public void A_follower_shut_off_by_the_budget_follows_again_when_a_trap_is_gone()
    {
        var source = new GridSource("##########", "#........#", "##########") { Traps = [new(2, 1), new(3, 1), new(4, 1)] };
        var host = new RouteHost(source, new(1, 1), StepDuration.Of(4));
        var follow = new CompanionFollower(source);
        var t = 0;
        void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                follow.Update(host.State, new(6, 1), spreadOut: false, following: true, SimulationTime.At(++t), new(NavigationRuleProfile.Steamwoven, Pass: false));
                follow.Drive(host.State, SimulationTime.At(t), host.Advance);
            }
        }
        Frames(20);
        Assert.AreEqual(new CellCoord(1, 1), host.State.CommittedCell);
        Assert.IsNotNull(follow.Unreachable, "held: no new plan each frame");
        source.Traps = [new(2, 1), new(3, 1)];
        Frames(40);
        Assert.AreEqual(new CellCoord(4, 1), host.State.CommittedCell);
    }

    [TestMethod]
    public void A_far_walk_chooses_its_waypoints_again_when_a_trap_on_one_becomes_known()
    {
        var source = GridSource.Open(120, 9);
        var host = new RouteHost(source, new(2, 4), StepDuration.Of(2));
        var route = new RouteFollower(source, corridorLimits: new RouteCorridorLimits());
        route.SetTarget(new(110, 4), host.State.Time);
        CellCoord? trap = null;
        var seen = new HashSet<CellCoord>();
        for (var t = 1; t <= 400 && route.Status != RouteFollowStatus.Arrived; t++)
        {
            route.Drive(host.State, SimulationTime.At(t), host.Advance);
            if (trap is null && route.Corridor is { } corridor) { trap = corridor.Waypoints[1]; source.Traps = [trap.Value]; }
            seen.Add(host.State.CommittedCell);
        }
        Assert.IsNotNull(trap);
        Assert.AreEqual(new CellCoord(110, 4), host.State.CommittedCell);
        Assert.IsFalse(seen.Contains(trap.Value));
    }
}
