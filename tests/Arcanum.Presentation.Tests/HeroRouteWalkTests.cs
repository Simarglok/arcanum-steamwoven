using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>A route of the town map whose first waypoint is beyond the reach of one plan (32 cells), so that the route follower walks to it: the waypoints behind it are walked too (GT213).</summary>
public sealed partial class PadTurnTests
{
    private static CellCoord Aside(int away, int aside) => new(Start.X + away, Start.Y + aside);

    [TestMethod]
    [DataRow(1, 0, false)]
    [DataRow(1, 40, false)] // the goals look again before the last step ends
    [DataRow(1, 40, true)]
    [DataRow(4, 0, false)]
    [DataRow(4, 0, true)]
    [DataRow(12, 0, false)]
    public void A_route_goes_on_after_a_far_first_waypoint(int length, int late, bool run)
    {
        foreach (var second in new[] { Aside(34, 0), Aside(33, 6), Aside(28, 0), Aside(0, 0) }) // on, aside, back, and far again
        {
            using var fight = new Fight(run: run) { Length = length, Late = late }.Peace();
            var passed = new List<CellCoord>();
            fight.RouteVia(passed, Aside(33, 0), second, Aside(30, 3));
            Assert.AreEqual(Aside(30, 3), fight.At, $"the last waypoint behind {second}");
            CollectionAssert.IsSubsetOf(new[] { Aside(33, 0), second }, passed, $"every waypoint is walked: {string.Join(" ", passed)}");
            Assert.IsNull(fight.Main);
        }
    }

    [TestMethod]
    public void The_far_walk_keeps_the_feet_until_its_last_step_ends()
    {
        using var fight = new Fight() { Late = 40 }.Peace();
        fight.Order(new WalkRequest(Aside(33, 0), Ctrl: false));
        fight.UntilStepFrom(Aside(33, 0));
        fight.UntilStillOr(() => fight.Main is null);
        Assert.AreEqual((Aside(33, 0), MovementPhase.Settled), (fight.At, fight.Grid.State.Phase), "the walk is over when he stands there");
    }

    [TestMethod]
    public void A_new_click_on_the_last_step_of_a_far_walk_takes_the_place_of_the_last_waypoint()
    {
        using var fight = new Fight() { Late = 40 }.Peace();
        fight.Begin(Aside(33, 0), Aside(34, 0));
        fight.UntilStepFrom(Aside(33, 0));
        Assert.AreEqual(HeroRequestOutcome.Done, fight.Order(new WalkRequest(Aside(30, 4), Ctrl: false)));
        fight.Finish();
        Assert.AreEqual(Aside(30, 4), fight.At);
    }

    [TestMethod]
    [DataRow(33)]
    [DataRow(4)] // a near walk stops in the same way
    public void A_stop_on_the_last_step_of_the_first_walk_ends_the_route(int away)
    {
        using var fight = new Fight() { Late = 40 }.Peace();
        fight.Begin(Aside(away, 0), Aside(away + 3, 0));
        fight.UntilStepFrom(Aside(away, 0));
        fight.StopRoute("a fight");
        fight.Finish();
        Assert.AreEqual((Aside(away, 0), (GoalType?)null), (fight.At, fight.Main));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(40)]
    public void A_window_that_moves_during_the_last_step_of_a_far_walk_keeps_the_route(int late)
    {
        using var fight = new Fight() { Late = late }.Peace();
        fight.Begin(Aside(33, 0), Aside(36, 0));
        fight.UntilStepFrom(Aside(33, 0));
        fight.WindowMoves(Aside(33, 0));
        fight.Finish();
        Assert.AreEqual((Aside(36, 0), (GoalType?)null), (fight.At, fight.Main));
    }

    [TestMethod]
    public void Original_walks_to_no_far_waypoint_and_ends_the_route()
    {
        using var fight = new Fight(RuleMode.Original).Peace();
        fight.Route(Aside(33, 0), Aside(4, 0));
        Assert.AreEqual((Start, (GoalType?)null), (fight.At, fight.Main), "a failure ends the whole run (GT213)");
    }
}
