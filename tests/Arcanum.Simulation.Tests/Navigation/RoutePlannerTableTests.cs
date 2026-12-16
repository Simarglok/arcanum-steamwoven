using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Navigation;

/// <summary>
/// ARC-AI-4687: the planner's table of asked steps is lent by the thread to one plan at a time and comes back empty, so nothing one plan asked
/// answers for the next (a plan after another, after one that threw, or inside another's step asks every step itself and plans as a plan on a
/// fresh thread does), and a plan's result holds only its counts.
/// </summary>
[TestClass]
public sealed class RoutePlannerTableTests
{
    // A winding corridor with an unknown cell on its way.
    private static GridSource Maze() => new(
        "..............................",
        "#############################.",
        "..............................",
        ".#############################",
        "..............................",
        "#############################.",
        "..............................",
        "?############################.",
        "..............................");

    private static GridSource Open() => GridSource.Open(30, 9);

    private static readonly CellCoord From = new(0, 0), Far = new(20, 8);

    private static (RouteOutcome, string, string, int, int, int, int) Shape(RoutePlan plan) =>
        (plan.Outcome, plan.ReasonCode, string.Join(",", plan.Steps), plan.Assessments, plan.BlockedSteps, plan.UnknownSteps, plan.UnsupportedSteps);

    private static RoutePlan OnFreshThread(Func<GridSource> source, CellCoord from, CellCoord to)
    {
        RoutePlan? plan = null;
        var thread = new Thread(() => plan = RoutePlanner.Plan(source(), from, to));
        thread.Start();
        thread.Join();
        return plan!;
    }

    private static void AskedOnce(GridSource source, RoutePlan plan)
    {
        Assert.AreEqual(plan.Assessments, source.Asked.Count, "every step the plan counts was asked of its own source");
        Assert.IsTrue(source.Asked.Values.All(n => n == 1), "no step asked twice");
    }

    [TestMethod]
    public void A_plan_after_another_asks_every_step_of_its_own_source_and_plans_as_on_a_fresh_thread()
    {
        var maze = OnFreshThread(Maze, From, Far);
        var open = OnFreshThread(Open, From, Far);
        Console.WriteLine($"ARC-AI-4687 maze plan {maze.ReasonCode} over {maze.Assessments} steps; open plan {open.ReasonCode}");
        Assert.AreEqual(RouteOutcome.Found, open.Outcome);
        for (var round = 0; round < 3; round++)
        {
            var first = Maze();
            var a = RoutePlanner.Plan(first, From, Far);
            Assert.AreEqual(Shape(maze), Shape(a));
            AskedOnce(first, a);
            // The open map shares the maze's cells: a step the maze's plan asked must not answer for it.
            var second = Open();
            var b = RoutePlanner.Plan(second, From, Far);
            Assert.AreEqual(Shape(open), Shape(b));
            AskedOnce(second, b);
            var away = Maze();
            Assert.AreEqual(RoutePlanner.AwayTile(Maze(), new(5, 2), new(7, 2), 4), RoutePlanner.AwayTile(away, new(5, 2), new(7, 2), 4));
        }
        Assert.IsTrue(maze.Assessments > 100, $"assessed {maze.Assessments}");
    }

    [TestMethod]
    public void A_plan_after_one_whose_source_threw_starts_from_an_empty_table()
    {
        var expected = OnFreshThread(Open, From, Far);
        var throwing = Open();
        throwing.Override = (_, _) => throwing.Asked.Count > 40 ? throw new InvalidOperationException("TEST_SOURCE_FAILED") : null;
        Assert.ThrowsExactly<InvalidOperationException>(() => RoutePlanner.Plan(throwing, From, Far));
        var next = Open();
        var plan = RoutePlanner.Plan(next, From, Far);
        Assert.AreEqual(Shape(expected), Shape(plan));
        AskedOnce(next, plan);
    }

    [TestMethod]
    public void A_plan_inside_another_plans_step_has_a_table_of_its_own()
    {
        var expectedOuter = OnFreshThread(Maze, From, Far);
        var expectedInner = OnFreshThread(Open, From, Far);
        var outer = Maze();
        RoutePlan? inner = null;
        GridSource? innerSource = null;
        outer.Override = (_, _) =>
        {
            if (inner is null)
            {
                innerSource = Open();
                inner = RoutePlanner.Plan(innerSource, From, Far);
            }
            return null;
        };
        var plan = RoutePlanner.Plan(outer, From, Far);
        Assert.AreEqual(Shape(expectedOuter), Shape(plan));
        AskedOnce(outer, plan);
        Assert.AreEqual(Shape(expectedInner), Shape(inner!));
        AskedOnce(innerSource!, inner!);
        // And the thread's table is whole again afterwards.
        var after = Maze();
        Assert.AreEqual(Shape(expectedOuter), Shape(RoutePlanner.Plan(after, From, Far)));
        Assert.AreEqual(expectedOuter.Assessments, after.Asked.Count);
    }
}
