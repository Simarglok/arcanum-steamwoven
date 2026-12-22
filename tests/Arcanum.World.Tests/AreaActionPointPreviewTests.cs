using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-UI-1114: the cost the hover previews (ledger CH4, 0x557370) per action kind; values worked by hand from the original's
/// costs (a step 2, 1 for an always-running PC; use 2; pickup 1; cast 4; an attack plus the approach for a reach-1 weapon).</summary>
[TestClass]
public sealed class AreaActionPointPreviewTests
{
    [TestMethod]
    public void A_walk_costs_two_a_step_or_one_for_an_always_running_pc()
    {
        Assert.AreEqual(8, AreaActionPointPreview.Cost(AreaHoverAction.Walk, 4, 3, 1, false));
        Assert.AreEqual(4, AreaActionPointPreview.Cost(AreaHoverAction.Walk, 4, 3, 1, true));
        Assert.AreEqual(0, AreaActionPointPreview.Cost(AreaHoverAction.Walk, 0, 3, 1, false), "the hero's own cell costs nothing");
    }

    [TestMethod]
    public void Using_an_object_costs_two_plus_the_walk_to_a_cell_next_to_it()
    {
        Assert.AreEqual(2, AreaActionPointPreview.Cost(AreaHoverAction.Use, 0, 3, 1, false), "on its cell");
        Assert.AreEqual(2, AreaActionPointPreview.Cost(AreaHoverAction.Use, 1, 3, 1, false), "already adjacent");
        Assert.AreEqual(6, AreaActionPointPreview.Cost(AreaHoverAction.WalkToUse, 3, 3, 1, false), "2 steps to an adjacent cell");
        Assert.AreEqual(4, AreaActionPointPreview.Cost(AreaHoverAction.WalkToLoot, 3, 3, 1, true), "the run halves the steps' cost");
        Assert.AreEqual(2, AreaActionPointPreview.Cost(AreaHoverAction.Loot, 1, 3, 1, false));
    }

    [TestMethod]
    public void Picking_an_item_up_costs_one_plus_the_walk_to_its_cell()
    {
        Assert.AreEqual(1, AreaActionPointPreview.Cost(AreaHoverAction.PickUp, 0, 3, 1, false));
        Assert.AreEqual(5, AreaActionPointPreview.Cost(AreaHoverAction.WalkToPickUp, 2, 3, 1, false), "1 plus 2 steps of 2");
    }

    [TestMethod]
    public void An_attack_adds_the_approach_only_for_a_weapon_that_reaches_one_cell()
    {
        Assert.AreEqual(7, AreaActionPointPreview.Cost(AreaHoverAction.WalkToAttack, 3, 3, 1, false), "attack 3 plus 2 steps of 2 to an adjacent cell");
        Assert.AreEqual(3, AreaActionPointPreview.Cost(AreaHoverAction.Attack, 1, 3, 1, false), "adjacent: the attack alone");
        Assert.AreEqual(3, AreaActionPointPreview.Cost(AreaHoverAction.Attack, 5, 3, 8, false), "a ranged weapon does not walk first");
        Assert.AreEqual(5, AreaActionPointPreview.Cost(AreaHoverAction.WalkToAttack, 3, 3, 0, true), "unarmed (reach 0) walks: attack 3 plus 2 steps of 1");
    }

    [TestMethod]
    public void A_cast_costs_four_even_without_a_valid_target_and_an_action_that_runs_no_check_previews_nothing()
    {
        Assert.AreEqual(4, AreaActionPointPreview.Cost(AreaHoverAction.Cast, 0, 3, 1, false));
        Assert.AreEqual(4, AreaActionPointPreview.Cost(AreaHoverAction.CastNoTarget, 0, 3, 1, false), "the spell cursor's check runs for any object under it");
        foreach (var none in new[] { AreaHoverAction.None, AreaHoverAction.NoRoute, AreaHoverAction.Talk, AreaHoverAction.WalkToTalk })
            Assert.IsNull(AreaActionPointPreview.Cost(none, 2, 3, 1, false), none.ToString());
    }

    [TestMethod]
    public void A_far_target_counts_as_the_paths_bound_and_a_negative_input_is_refused()
    {
        Assert.AreEqual(16, AreaActionPointPreview.Cost(AreaHoverAction.Walk, int.MaxValue, 3, 1, false), "the path request's 8 steps of 2");
        Assert.AreEqual(8, AreaActionPointPreview.Cost(AreaHoverAction.Walk, 30, 3, 1, true), "8 steps running");
        Assert.AreEqual(16, AreaActionPointPreview.Cost(AreaHoverAction.Walk, 8, 3, 1, false), "8 steps exactly");
        Assert.AreEqual(2 + 16, AreaActionPointPreview.Cost(AreaHoverAction.WalkToUse, 30, 3, 1, false), "the path request drops the last step, then returns at most 8");
        Assert.AreEqual(2 + 14, AreaActionPointPreview.Cost(AreaHoverAction.WalkToUse, 8, 3, 1, false), "7 steps next to a target 8 away");
        Assert.AreEqual(1 + 16, AreaActionPointPreview.Cost(AreaHoverAction.WalkToPickUp, 30, 3, 1, false), "pick up: 8 steps to the tile");
        Assert.AreEqual(3 + 16, AreaActionPointPreview.Cost(AreaHoverAction.WalkToAttack, 30, 3, 1, false), "attack 3 plus 8 steps");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaActionPointPreview.Cost(AreaHoverAction.Walk, -1, 3, 1, false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaActionPointPreview.Cost(AreaHoverAction.Attack, 1, -1, 1, false));
    }

    /// <summary>An open strip of cells 0..39 by 0..4; walls are cells no step enters.</summary>
    private sealed class Strip(params CellCoord[] walls) : IRouteStepSource
    {
        private readonly HashSet<CellCoord> _walls = [.. walls];
        public bool Contains(CellCoord cell) => cell.X is >= 0 and < 40 && cell.Y is >= 0 and < 5;
        public RouteStepVerdict Assess(CellCoord from, NeighborDirection direction)
        {
            var to = RoutePlanner.Neighbor(from, direction);
            return Contains(to) && !_walls.Contains(to) ? RouteStepVerdict.Open : RouteStepVerdict.Blocked;
        }
    }

    [TestMethod]
    public void The_path_request_counts_real_steps_capped_at_eight_and_option_one_stops_short()
    {
        var open = new Strip();
        Assert.AreEqual(3, AreaActionPointPreview.PathSteps(open, new(0, 2), new(3, 2), approach: false));
        Assert.AreEqual(8, AreaActionPointPreview.PathSteps(open, new(0, 2), new(20, 2), approach: false), "a far tile: the request returns 8");
        Assert.AreEqual(2, AreaActionPointPreview.PathSteps(open, new(0, 2), new(3, 2), approach: true), "one step short of the target");
        Assert.AreEqual(8, AreaActionPointPreview.PathSteps(open, new(0, 2), new(20, 2), approach: true));
        Assert.AreEqual(0, AreaActionPointPreview.PathSteps(open, new(0, 2), new(1, 2), approach: true), "next to the target: no step");
    }

    [TestMethod]
    public void A_failed_path_adds_nothing_and_a_blocked_goal_fails_only_without_the_approach_flag()
    {
        var wall = new Strip([.. Enumerable.Range(0, 5).Select(y => new CellCoord(10, y))]);
        Assert.AreEqual(0, AreaActionPointPreview.PathSteps(wall, new(0, 2), new(15, 2), approach: false), "a wall across the strip");
        var blockedGoal = new Strip(new CellCoord(5, 2));
        Assert.AreEqual(0, AreaActionPointPreview.PathSteps(blockedGoal, new(0, 2), new(5, 2), approach: false), "a blocked destination");
        Assert.IsTrue(AreaActionPointPreview.PathSteps(blockedGoal, new(0, 2), new(5, 2), approach: true) > 0, "option 1 skips the destination's test");
    }

    [TestMethod]
    public void The_asked_steps_replace_the_straight_line_ones_and_zero_shows_the_base_only()
    {
        Assert.AreEqual(2 + 6, AreaActionPointPreview.Cost(AreaHoverAction.WalkToUse, 20, 3, 1, false, pathSteps: 3));
        Assert.AreEqual(2, AreaActionPointPreview.Cost(AreaHoverAction.WalkToUse, 20, 3, 1, false, pathSteps: 0), "an unreachable object: the base");
        Assert.AreEqual(0, AreaActionPointPreview.Cost(AreaHoverAction.Walk, 20, 3, 1, false, pathSteps: 0), "an unreachable tile");
        Assert.AreEqual(1, AreaActionPointPreview.Cost(AreaHoverAction.WalkToPickUp, 20, 3, 1, false, pathSteps: 0));
        Assert.AreEqual(3, AreaActionPointPreview.Cost(AreaHoverAction.WalkToAttack, 20, 3, 1, false, pathSteps: 0));
        Assert.AreEqual(16, AreaActionPointPreview.Cost(AreaHoverAction.Walk, 20, 3, 1, false, pathSteps: 99), "capped at 8 steps");
        Assert.AreEqual(2, AreaActionPointPreview.Cost(AreaHoverAction.Use, 0, 3, 1, false, pathSteps: 5), "on the object's own cell");
    }

    [TestMethod]
    public void A_polymorphed_hero_previews_no_cost_where_the_click_refuses()
    {
        // ARC-RES-2599 (0x557370 tests spell flag 0x20000 per target type): container, item and plain use; an Alt attack on a non-container stays.
        Assert.IsNull(AreaActionPointPreview.Cost(AreaHoverAction.Use, 1, 3, 1, false, null, true, 1), "portal use");
        Assert.IsNull(AreaActionPointPreview.Cost(AreaHoverAction.WalkToUse, 3, 3, 1, false, null, true, 2), "container use");
        Assert.IsNull(AreaActionPointPreview.Cost(AreaHoverAction.Attack, 1, 3, 1, false, null, true, 2), "container with Alt");
        Assert.IsNull(AreaActionPointPreview.Cost(AreaHoverAction.PickUp, 0, 3, 1, false, null, true, 5), "item");
        Assert.IsNull(AreaActionPointPreview.Cost(AreaHoverAction.Loot, 1, 3, 1, false, null, true, 2), "a container opens as Loot");
        Assert.IsNull(AreaActionPointPreview.Cost(AreaHoverAction.WalkToLoot, 3, 3, 1, false, null, true, 2), "a container walked to as Loot");
        Assert.AreEqual(3, AreaActionPointPreview.Cost(AreaHoverAction.Attack, 1, 3, 1, false, null, true, 1), "Alt attack on a portal");
        Assert.AreEqual(2, AreaActionPointPreview.Cost(AreaHoverAction.Loot, 1, 3, 1, false, null, true, 16), "a dead body is not tested");
        Assert.AreEqual(8, AreaActionPointPreview.Cost(AreaHoverAction.Walk, 4, 3, 1, false, null, true), "a walk");
        Assert.AreEqual(2, AreaActionPointPreview.Cost(AreaHoverAction.Use, 1, 3, 1, false, null, false, 2), "not polymorphed");
    }

    [TestMethod]
    public void A_held_hero_previews_nothing()
    {
        Assert.IsNull(AreaActionPointPreview.Cost(AreaHoverAction.Walk, 4, 3, 1, false, null, false, -1, true));
        Assert.IsNull(AreaActionPointPreview.Cost(AreaHoverAction.CastNoTarget, 0, 3, 1, false, null, false, -1, true));
    }
}
