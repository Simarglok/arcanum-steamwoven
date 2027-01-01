using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Navigation;

/// <summary>The way of a walker that keeps to the dark (ledger LR9, the request's flag 0x200): no straight attempt, 40 more onto a tile more than 20 brighter, 6 less onto one more than 20 darker.</summary>
[TestClass]
public sealed class RouteLight6995Tests
{
    private static readonly CellCoord From = new(1, 3), To = new(7, 3), Lamp = new(4, 3);

    private static Func<CellCoord, int> Lit(int dark, int bright, params CellCoord[] cells) => cell => cells.Contains(cell) ? bright : dark;

    [TestMethod]
    public void A_lit_tile_on_the_straight_line_is_gone_round_by_a_walk_and_an_approach()
    {
        var source = GridSource.Open(12, 7);
        Assert.AreEqual(RouteMethod.Direct, RoutePlanner.Plan(source, From, To).Method, "the light does not matter to this walker");
        source.Light = Lit(30, 200, Lamp);
        foreach (var plan in new[] { RoutePlanner.Plan(source, From, To), RoutePlanner.PlanApproach(source, From, To) })
        {
            Assert.AreEqual((RouteOutcome.Found, RouteMethod.LocalSearch), (plan.Outcome, plan.Method!.Value));
            Assert.IsFalse(plan.Cells.Contains(Lamp));
        }
        Assert.AreEqual(6, RoutePlanner.Plan(source, From, To).Steps.Count);
    }

    [TestMethod]
    public void Even_light_keeps_the_length_of_the_way_but_leaves_out_the_straight_attempt()
    {
        var source = GridSource.Open(12, 7);
        source.Light = _ => 254;
        var plan = RoutePlanner.Plan(source, From, To);
        Assert.AreEqual((RouteMethod.LocalSearch, 6), (plan.Method!.Value, plan.Steps.Count));
    }

    [TestMethod]
    [DataRow(100, 120, 0)]
    [DataRow(100, 121, 40)]
    [DataRow(120, 100, 0)]
    [DataRow(121, 100, -6)]
    [DataRow(0, 254, 40)]
    [DataRow(254, 0, -6)]
    public void The_light_counts_from_a_difference_above_20(int from, int to, int cost) => Assert.AreEqual(cost, OriginalPathRequest.LightCost(from, to));

    [TestMethod]
    public void A_dark_lane_a_step_longer_is_taken_and_one_of_even_light_is_not()
    {
        // Two lanes of 9 and 10 steps; the shorter one is lit in its middle.
        var source = new GridSource("###########", "#.........#", "#.#######.#", "#.#######.#", "#.........#", "###########");
        CellCoord from = new(1, 2), to = new(9, 2), lamp = new(5, 1);
        Assert.IsTrue(RoutePlanner.Plan(source, from, to).Cells.Contains(lamp));
        source.Light = Lit(30, 50, lamp);
        Assert.IsTrue(RoutePlanner.Plan(source, from, to).Cells.Contains(lamp), "20 brighter is not more than 20");
        source.Light = Lit(30, 51, lamp);
        Assert.IsFalse(RoutePlanner.Plan(source, from, to).Cells.Contains(lamp));
    }

    [TestMethod]
    public void Each_cell_s_light_is_read_once_in_a_plan_and_never_for_a_walker_it_does_not_matter_to()
    {
        var source = GridSource.Open(40, 40);
        var reads = new Dictionary<CellCoord, int>();
        source.Light = cell => { reads[cell] = reads.GetValueOrDefault(cell) + 1; return (cell.X * 37 + cell.Y * 91) % 255; };
        Assert.AreEqual(RouteOutcome.Found, RoutePlanner.Plan(source, new(2, 2), new(30, 25)).Outcome);
        Assert.IsTrue(reads.Count > 50);
        Assert.IsTrue(reads.Values.All(count => count == 1));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_light_with_no_way_round_is_walked_through_while_the_budget_holds_and_then_the_rule_mode_decides(bool original)
    {
        // Every second tile lit: 40 more and 6 less in turn, 27 a step; the walk's budget of 4 times the distance plus 5 holds that. Every step 40 more does not fit it at a distance of 7.
        var corridor = new GridSource("############", "#..........#", "############") { Light = cell => cell.X % 2 == 0 ? 200 : 30 };
        CellCoord from = new(1, 1), to = new(8, 1);
        var budget = new RouteLimits().WithBudget(RouteLimits.WalkBudget(from, to));
        Assert.AreEqual(RouteOutcome.Found, RoutePlanner.Plan(corridor, from, to, budget).Outcome);
        corridor.Light = cell => cell.X * 25;
        Assert.AreEqual("ROUTE_BUDGET_EXHAUSTED", RoutePlanner.Plan(corridor, from, to, budget).ReasonCode);
        // Original: 0x200 leaves out the straight line of the retry and its own flags (0x78) the search, also in a walk that began straight.
        var hero = new RouteFollower(corridor, straightRetry: true) { NoStraightWhenHidden = () => original };
        Assert.AreEqual((!original, original ? RouteOutcome.NoRoute : RouteOutcome.Found), (hero.PlanWalk(from, to, straight: false).Straight, hero.PlanWalk(from, to, straight: false).Plan.Outcome));
        Assert.AreEqual(original ? RouteOutcome.NoRoute : RouteOutcome.Found, hero.PlanWalk(from, to, straight: true).Plan.Outcome);
        // The follower's own walk does the same; once he no longer hides he goes.
        var host = new RouteHost(corridor, from, StepDuration.Of(4));
        var t = 0;
        void Walk() { hero.SetTarget(to, host.State.Time); for (var end = t + 60; t < end;) hero.Drive(host.State, SimulationTime.At(++t), host.Advance); }
        Walk();
        Assert.AreEqual(original ? (from, RouteFollowStatus.Stopped) : (to, RouteFollowStatus.Arrived), (host.State.CommittedCell, hero.Status));
        corridor.Light = null;
        Walk();
        Assert.AreEqual(to, host.State.CommittedCell);
    }

    [TestMethod]
    public void A_corridor_keeps_to_the_dark_and_a_back_off_and_the_way_to_a_blow_do_not()
    {
        var source = GridSource.Open(60, 9);
        var row = Enumerable.Range(20, 3).Select(x => new CellCoord(x, 4)).ToArray();
        source.Light = Lit(30, 200, row);
        var corridor = RouteCorridor.Plan(source, new(2, 4), new(50, 4));
        Assert.AreEqual((RouteCorridorOutcome.Found, 48), (corridor.Outcome, corridor.Cells));
        Assert.IsFalse(corridor.Path.Any(row.Contains));
        source.Light = Lit(30, 200, new CellCoord(12, 4));
        Assert.AreEqual(new CellCoord(14, 4), RoutePlanner.AwayTile(source, new(10, 4), new(9, 4), 5));
        source.Light = cell => cell.X * 25 % 255;
        Assert.AreEqual(7, RoutePlanner.PlanStrike(source, new(0, 4), new(8, 4), _ => true).Steps.Count);
    }

    [TestMethod]
    public void A_follower_shut_off_by_the_light_follows_again_when_it_no_longer_hides()
    {
        var source = new GridSource("###########", "#.........#", "###########") { Light = cell => cell.X * 25 };
        var host = new RouteHost(source, new(1, 1), StepDuration.Of(4));
        var follow = new CompanionFollower(source);
        var t = 0;
        void Frames(int count)
        {
            for (var end = t + count; t < end;)
            {
                t++;
                follow.Update(host.State, new(8, 1), spreadOut: false, following: true, SimulationTime.At(t), new(NavigationRuleProfile.Steamwoven, Pass: false));
                follow.Drive(host.State, SimulationTime.At(t), host.Advance);
            }
        }
        Frames(40);
        Assert.AreEqual(new CellCoord(1, 1), host.State.CommittedCell);
        source.Light = null;
        Frames(60);
        Assert.IsTrue(host.State.CommittedCell.X > 2, $"{host.State.CommittedCell}");
    }

    [TestMethod]
    public void Only_a_concealed_critter_without_prowling_training_keeps_to_the_dark()
    {
        foreach (var training in Enum.GetValues<SkillTraining>())
        {
            Assert.AreEqual(training == SkillTraining.None, StealthRules.KeepsToDark(true, training), $"{training}");
            Assert.IsFalse(StealthRules.KeepsToDark(false, training), $"{training}");
        }
    }
}
