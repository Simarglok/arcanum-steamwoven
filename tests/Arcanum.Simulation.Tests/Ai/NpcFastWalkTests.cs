using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Ai;

/// <summary>ARC-COMBAT-5628 (0x42E9B0 with 0x4B8040, GT230): the row of tiles an NPC or a follower covers at once in its own turn: each stop, what is paid and the order of a failed payment, in both rule modes.</summary>
[TestClass]
public sealed class NpcFastWalkTests
{
    private const string Npc = "npc:1", Foe = "pc";

    private sealed class Rolls : IAiRollSource { public int Roll(AiRollPurpose purpose, int min, int max) => min; }

    private static ExecutorRulesTests.World World(bool original, int points)
    {
        var world = new ExecutorRulesTests.World { Round = true, Actor = Npc, Fast = true, OneJump = original, TurnPasses = true };
        world.At[Npc] = new(10, 10); world.At[Foe] = new(40, 10);
        world.Points[Npc] = points;
        return world;
    }

    private static CombatAnomalyProfile Rules(bool original) => original ? CombatAnomalyProfile.Original : CombatAnomalyProfile.Steamwoven;

    // One runner call of a walk home (goal 7) to a tile that many steps east.
    private static AiGoalStepResult Walk(ExecutorRulesTests.World world, bool original, int tiles, GoalRunFlags flags = GoalRunFlags.None) =>
        AiExecutorRules.Step(new GoalRun(Npc, default, new GoalFrame(GoalType.MoveNearTile, tile: new(10 + tiles, 10)), flags), world, new Rolls(), Rules(original));

    private static string[] Of(ExecutorRulesTests.World world, params string[] kinds) => world.Calls.Where(c => kinds.Any(k => c.StartsWith(k, StringComparison.Ordinal))).ToArray();

    [TestMethod]
    public void Original_jumps_once_and_the_ended_run_pays_two_and_the_last_step_again()
    {
        var world = World(true, 20);
        var step = Walk(world, true, 3);
        Assert.IsNull(step.Run, "the whole run ends");
        CollectionAssert.AreEqual(new[] { "ap -2", "ap -2", "ap -2", "jump 12>13", "ap -2", "ap -2" }, Of(world, "ap", "jump", "step"), "three tiles, one relocation, then node 10 and the end step");
        Assert.AreEqual(20 - 6 - 4, world.Points[Npc]);
    }

    // The window test comes before the row: a window on its first tile is jumped as on any walk, a later one is not asked in Original.
    [TestMethod]
    [DataRow(true, 11, "ap -2,step 11,10")]
    [DataRow(true, 12, "ap -2,ap -2,ap -2,jump 12>13,ap -2,ap -2")]
    [DataRow(false, 11, "ap -2,step 11,10")]
    [DataRow(false, 12, "ap -2,jump 10>11,ap -2,step 12,10")]
    public void A_window_on_the_next_tile_is_jumped_in_its_own_time(bool original, int window, string calls)
    {
        var world = World(original, 20);
        world.Window = new(window, 10);
        Walk(world, original, 3);
        Assert.AreEqual(calls, string.Join(",", Of(world, "ap", "jump", "step")));
    }

    [TestMethod]
    public void Original_charges_a_runner_three_after_its_jump()
    {
        var world = World(true, 20);
        Walk(world, true, 3, GoalRunFlags.Running);
        Assert.AreEqual(20 - 3 - 3, world.Points[Npc]);
    }

    [TestMethod]
    public void Steamwoven_takes_ordinary_steps_at_once_and_charges_nothing_more()
    {
        var world = World(false, 20);
        var step = Walk(world, false, 3);
        CollectionAssert.AreEqual(new[] { "ap -2", "jump 10>11", "ap -2", "jump 11>12", "ap -2", "jump 12>13" }, Of(world, "ap", "jump", "step"));
        Assert.AreEqual((new CellCoord(13, 10), 1), (world.At[Npc], step.DelayMs));
    }

    [TestMethod]
    [DataRow(true, 18)]
    [DataRow(false, 18)]
    public void A_jump_covers_eight_tiles_and_Steamwoven_plans_on(bool original, int end)
    {
        var world = World(original, 60);
        ExecutorRulesTests.Drive(new GoalRun(Npc, default, new GoalFrame(GoalType.MoveNearTile, tile: new(21, 10))), world, Rules(original));
        Assert.AreEqual(new CellCoord(original ? end : 21, 10), world.At[Npc]);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void The_points_end_the_row(bool original)
    {
        var world = World(original, 4);
        var step = Walk(world, original, 5);
        Assert.IsNull(step.Run);
        Assert.AreEqual((new CellCoord(12, 10), 0), (world.At[Npc], world.Points[Npc]));
        // Node 10's two points are more than are left: the turn passes there, after the relocation, and the end step charges nobody.
        Assert.AreEqual(original ? 3 : 2, Of(world, "ap").Length);
        Assert.AreEqual(original ? Foe : Npc, world.Actor);
    }

    [TestMethod]
    public void A_failed_payment_lets_the_next_participant_decide_first_in_Original_and_costs_no_more()
    {
        var world = World(true, 5);
        var step = Walk(world, true, 5);
        Assert.AreEqual(AiRunEnd.Killed, step.End);
        CollectionAssert.AreEqual(new[] { "ap -2", "ap -2", "ap -2", "next decides, mover at 10", "jump 11>12" }, Of(world, "ap", "jump", "next"));
    }

    [TestMethod]
    public void Steamwoven_stands_on_the_covered_tiles_before_the_payment_fails()
    {
        var world = World(false, 5);
        var step = Walk(world, false, 5);
        Assert.AreEqual((AiRunEnd.Killed, new CellCoord(12, 10), 1), (step.End, world.At[Npc], world.Points[Npc]));
        Assert.AreEqual(0, Of(world, "next").Length);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_trap_spotted_ahead_ends_the_row_before_its_tile_paid_in_Original_alone(bool original)
    {
        var world = World(original, 20);
        if (original) world.Traps.Add(new(12, 10)); else world.Stuck.Add(new(12, 10));
        ExecutorRulesTests.Drive(new GoalRun(Npc, default, new GoalFrame(GoalType.MoveNearTile, tile: new(14, 10))), world, Rules(original));
        Assert.AreEqual(new CellCoord(11, 10), world.At[Npc]);
        if (original) Assert.AreEqual(20 - 4 - 4, world.Points[Npc], "two tiles paid, one entered, and the end's four");
    }

    [TestMethod]
    public void Steamwoven_meets_the_trap_and_the_script_of_every_tile()
    {
        var world = World(false, 20);
        world.TrapAt.Add(new(12, 10));
        Walk(world, false, 4);
        Assert.AreEqual(new CellCoord(12, 10), world.At[Npc], "the trap's tile ends the segment");

        world = World(false, 20);
        world.Scripts.Add(new(11, 10));
        var step = Walk(world, false, 4);
        Assert.AreEqual((new CellCoord(11, 10), 1), (world.At[Npc], step.DelayMs), "the walk waits for the script");
        Assert.IsNotNull(step.Run);
    }

    [TestMethod]
    public void A_living_critter_stops_the_jump_on_the_paths_last_tile_alone()
    {
        var world = World(true, 20);
        world.Living.Add(new(12, 10)); world.Living.Add(new(14, 10));
        Walk(world, true, 4);
        Assert.AreEqual(new CellCoord(13, 10), world.At[Npc]);
    }

    [TestMethod]
    [DataRow(GoalRunFlags.Flight, 11)]
    [DataRow(GoalRunFlags.None, 14)]
    public void A_flight_tests_every_tile_and_an_ordinary_jump_the_first(GoalRunFlags flags, int end)
    {
        var world = World(true, 20);
        world.Closed.Add(new(12, 10));
        Walk(world, true, 4, flags);
        Assert.AreEqual(new CellCoord(end, 10), world.At[Npc]);
    }

    [TestMethod]
    public void A_row_of_no_tile_moves_and_turns_nobody()
    {
        var world = World(true, 20);
        world.Traps.Add(new(11, 10));
        Assert.IsNull(Walk(world, true, 4).Run);
        Assert.AreEqual(0, Of(world, "jump", "face").Length);
    }

    [TestMethod]
    public void A_runner_the_row_knocks_out_stays_where_it_falls_and_pays_no_end()
    {
        var world = World(true, 20);
        world.RunPeriod = 3;
        world.Movers[Npc] = new(Fatigue: 1, MaxFatigue: 20);
        var step = Walk(world, true, 6, GoalRunFlags.Running);
        Assert.AreEqual((AiRunEnd.Killed, new CellCoord(12, 10), 17), (step.End, world.At[Npc], world.Points[Npc]));
    }

    [TestMethod]
    public void A_walk_near_plans_and_jumps_again_and_a_run_near_ends()
    {
        var world = World(true, 60);
        var near = AiExecutorRules.Step(new GoalRun(Npc, default, new GoalFrame(GoalType.MoveNear, Foe, range: 2)), world, new Rolls(), Rules(true));
        Assert.AreEqual((GoalType.MoveNear, 1, 60 - 16 - 2), (near.Run!.Top.Goal, near.DelayMs, world.Points[Npc]), "goal 61 pays node 10 alone");
        world = World(true, 60);
        var run = AiExecutorRules.Step(new GoalRun(Npc, default, new GoalFrame(GoalType.RunNear, Foe, range: 2)), world, new Rolls(), Rules(true));
        Assert.IsNull(run.Run, "the original's run near walks with goal 5");
        Assert.AreEqual(60 - 8 - 3, world.Points[Npc]);
    }

    [TestMethod]
    public void Without_the_fast_turn_a_step_takes_its_time()
    {
        var world = World(true, 20);
        world.Fast = false;
        Assert.AreEqual(100, Walk(world, true, 3).DelayMs);
        Assert.AreEqual(0, Of(world, "jump").Length);
    }
}
