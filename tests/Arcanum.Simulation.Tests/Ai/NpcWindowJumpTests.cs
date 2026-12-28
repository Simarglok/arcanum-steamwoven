using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Ai;

/// <summary>What an NPC's jump through a window costs, meets and ends, in both rule modes (ledger R6352-1 to R6352-3, goal 14).</summary>
[TestClass]
public sealed class NpcWindowJumpTests
{
    private const string Npc = "npc:1", Foe = "pc";

    private static ExecutorRulesTests.World World(int window, int points = 40, bool round = true)
    {
        var world = new ExecutorRulesTests.World { Round = round, Actor = Npc, Window = new(window, 10) };
        world.At[Npc] = new(10, 10); world.At[Foe] = new(60, 10);
        world.Points[Npc] = points;
        return world;
    }

    private static CombatAnomalyProfile Rules(bool original) => original ? CombatAnomalyProfile.Original : CombatAnomalyProfile.Steamwoven;

    private static AiGoalStepResult Walk(ExecutorRulesTests.World world, CombatAnomalyProfile rules, int to, GoalRunFlags flags = GoalRunFlags.None) =>
        ExecutorRulesTests.Drive(new GoalRun(Npc, default, new GoalFrame(GoalType.MoveNearTile, tile: new(to, 10)), flags), world, rules)[^1];

    private static string Calls(ExecutorRulesTests.World world) => string.Join(",", world.Calls.Where(c => c.StartsWith("ap", StringComparison.Ordinal) || c.StartsWith("step", StringComparison.Ordinal)));

    [TestMethod]
    [DataRow(true, "ap -2,step 11,10,step 12,10,ap -2,step 13,10")]
    [DataRow(false, "ap -2,step 11,10,ap -2,step 12,10,ap -2,step 13,10")]
    public void The_jump_is_free_in_a_round_under_Original(bool original, string calls)
    {
        var world = World(12);
        Walk(world, Rules(original), 13);
        Assert.AreEqual(calls, Calls(world));
    }

    // The points of the next step are asked for at a walked tile's centre, whatever comes next; a jump that begins the path asks nothing.
    [TestMethod]
    [DataRow(12, 3, 11)]
    [DataRow(12, 4, 13)]
    [DataRow(11, 1, 11)]
    public void Original_asks_for_the_points_of_a_step_before_a_jump_that_follows_a_walked_tile(int window, int points, int end)
    {
        var world = World(window, points);
        Walk(world, Rules(true), 13);
        Assert.AreEqual(new CellCoord(end, 10), world.At[Npc]);
    }

    [TestMethod]
    [DataRow(true, 2)]
    [DataRow(false, 3)]
    public void The_jump_does_not_tire_a_runner_under_Original(bool original, int counted)
    {
        var world = World(12, round: false);
        world.RunPeriod = 5;
        Walk(world, Rules(original), 13, GoalRunFlags.Running);
        Assert.AreEqual(counted, world.RunCounts.Count);
    }

    [TestMethod]
    [DataRow(true, 13)]
    [DataRow(false, 12)]
    public void The_landing_meets_no_trap_under_Original(bool original, int end)
    {
        var world = World(12, round: false);
        world.TrapAt.Add(new(12, 10));
        world.At[Npc] = new(10, 10);
        // One stored path: the trap ends it on its tile, and the walk home would plan again from there.
        var run = new GoalRun(Npc, default, new GoalFrame(GoalType.MoveNearTile, tile: new(13, 10)));
        var met = false;
        for (var i = 0; i < 40 && !met && run is not null && world.At[Npc].X < end; i++)
        {
            run = AiExecutorRules.Step(run, world, new Rolls(), Rules(original)).Run!;
            met = world.Calls.Any(c => c.StartsWith("trap", StringComparison.Ordinal));
        }
        Assert.AreEqual((new CellCoord(end, 10), !original), (world.At[Npc], met));
    }

    private sealed class Rolls : IAiRollSource { public int Roll(AiRollPurpose purpose, int min, int max) => min; }

    [TestMethod]
    [DataRow(true, 18, 18)]
    [DataRow(true, 17, 24)]
    [DataRow(true, 19, 24)]
    [DataRow(false, 18, 24)]
    public void A_window_that_ends_the_stored_path_ends_the_whole_run_under_Original(bool original, int window, int end)
    {
        var world = World(window, round: false);
        var last = Walk(world, Rules(original), 24);
        Assert.AreEqual(new CellCoord(end, 10), world.At[Npc]);
        Assert.AreEqual(end == 18, last.Reason == AiExecutorReason.WindowEndsRun);
    }

    [TestMethod]
    public void The_end_behind_the_window_charges_the_last_asked_step_once_more_under_Original()
    {
        // The end step's pending cost (0x423560): the jump itself is free.
        var world = World(12);
        Walk(world, Rules(true), 12);
        Assert.AreEqual("ap -2,step 11,10,step 12,10,ap -2", Calls(world));
        var first = World(11);
        Walk(first, Rules(true), 11);
        Assert.AreEqual("step 11,10", Calls(first), "nothing was asked for");
    }
}
