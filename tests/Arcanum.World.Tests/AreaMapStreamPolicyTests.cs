using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-4445: the window-move decisions (<see cref="AreaMapStreamPolicy"/>) and the route steering (<see cref="AreaWindowRouteSteer"/>) on synthetic cells.</summary>
[TestClass]
public sealed class AreaMapStreamPolicyTests
{
    private static readonly AreaSectorCoordinate Centre = new(10, 20);

    [TestMethod]
    public void Beyond_counts_the_cells_outside_the_sector_square_on_the_larger_axis()
    {
        Assert.AreEqual(0, AreaMapStreamPolicy.Beyond(Centre, new(Centre.OriginX + 63, Centre.OriginY)));
        Assert.AreEqual(1, AreaMapStreamPolicy.Beyond(Centre, new(Centre.OriginX + 64, Centre.OriginY)));
        Assert.AreEqual(5, AreaMapStreamPolicy.Beyond(Centre, new(Centre.OriginX - 5, Centre.OriginY - 2)));
        Assert.AreEqual(9, AreaMapStreamPolicy.Beyond(Centre, new(Centre.OriginX + 70, Centre.OriginY + 63 + 9)));
    }

    [TestMethod]
    public void The_window_moves_only_once_the_actor_stands_the_margin_beyond_the_centre_sector()
    {
        var inside = new AreaStepCell(Centre.OriginX + 10, Centre.OriginY + 10);
        Assert.AreEqual(new AreaStreamDecision(null, true), AreaMapStreamPolicy.Decide(Centre, null, inside), "the centre sector clears a failed one");
        var near = new AreaStepCell(Centre.OriginX + 63 + AreaMapStreamPolicy.StreamMargin - 1, Centre.OriginY);
        Assert.AreEqual(default, AreaMapStreamPolicy.Decide(Centre, null, near), "15 cells beyond: not yet");
        var past = new AreaStepCell(Centre.OriginX + 63 + AreaMapStreamPolicy.StreamMargin, Centre.OriginY);
        Assert.AreEqual(new AreaSectorCoordinate(past.X >> 6, past.Y >> 6), AreaMapStreamPolicy.Decide(Centre, null, past).Begin);
    }

    [TestMethod]
    public void A_sector_whose_window_failed_is_not_tried_again_until_the_actor_stood_in_the_centre_sector()
    {
        var past = new AreaStepCell(Centre.OriginX + 63 + AreaMapStreamPolicy.StreamMargin, Centre.OriginY);
        var failed = new AreaSectorCoordinate(past.X >> 6, past.Y >> 6);
        Assert.IsNull(AreaMapStreamPolicy.Decide(Centre, failed, past).Begin);
        Assert.IsNotNull(AreaMapStreamPolicy.Decide(Centre, new AreaSectorCoordinate(0, 0), past).Begin, "another sector is tried at once");
    }

    [TestMethod]
    public void The_window_state_keeps_the_centre_the_failed_sector_and_the_moves_until_a_whole_map_is_shown()
    {
        var past = new AreaStepCell(Centre.OriginX + 63 + AreaMapStreamPolicy.StreamMargin, Centre.OriginY);
        var next = new AreaSectorCoordinate(past.X >> 6, past.Y >> 6);
        var window = new AreaMapWindow();
        Assert.IsNull(window.Due(past), "a whole map has no window to move");
        window.Show(Centre, 1);
        Assert.AreEqual(next, window.Due(past));
        window.Failed(next);
        Assert.IsNull(window.Due(past), "the failed sector waits");
        Assert.IsNull(window.Due(new(Centre.OriginX, Centre.OriginY)));
        Assert.IsNull(window.FailedAt, "standing in the centre forgets it");
        window.Failed(next); window.FarGoal = (past, past);
        window.Published();
        Assert.AreEqual(1, window.Moves); Assert.IsNull(window.FailedAt);
        window.Show(next, 1);
        Assert.AreEqual(1, window.Moves, "another window of the streamed map keeps the state"); Assert.IsNotNull(window.FarGoal);
        window.Show(next, 68);
        Assert.AreEqual((0, true), (window.Moves, window.FarGoal is null), "a window of another map starts anew");
        window.Published(); window.Show(null, 5);
        Assert.AreEqual(0, window.Moves); Assert.IsNull(window.FarGoal); Assert.IsNull(window.Centre);
    }

    [TestMethod]
    public void The_goal_a_move_hands_on_is_the_far_goal_while_the_walk_heads_for_its_nearest_cell()
    {
        AreaStepCell goal = new(100, 100), toward = new(10, 10), other = new(11, 11);
        Assert.AreEqual(goal, AreaMapStreamPolicy.HandOnGoal((goal, toward), toward, following: false), "arrived at the nearest cell: the far goal goes on");
        Assert.AreEqual(other, AreaMapStreamPolicy.HandOnGoal((goal, toward), other, following: true), "another goal while following goes on as it is");
        Assert.IsNull(AreaMapStreamPolicy.HandOnGoal((goal, toward), other, following: false), "another arrived walk ends");
        Assert.AreEqual(other, AreaMapStreamPolicy.HandOnGoal(null, other, following: true));
    }

    [TestMethod]
    public void The_steer_counts_progress_along_the_route_and_a_later_cell_near_the_actor_counts_too()
    {
        var path = Enumerable.Range(0, 50).Select(i => new AreaStepCell(i, 0)).ToArray();
        var steer = new AreaWindowRouteSteer(path, path[^1]);
        steer.Observe(new(5, 0), null, 3);
        Assert.AreEqual(8, steer.Reached, "the route cell it stands on and a later one within 3 cells"); Assert.AreEqual(3, steer.LastProgress);
        steer.Observe(new(6, 2), null, 4); // off the route: route cell 9 is the last within 3 cells
        Assert.AreEqual(9, steer.Reached);
        steer.Observe(new(0, 0), path[20], 5); // an arrival counts
        Assert.AreEqual(20, steer.Reached);
        Assert.AreEqual(-1, steer.IndexOf(new(5, 5)));
    }
}
