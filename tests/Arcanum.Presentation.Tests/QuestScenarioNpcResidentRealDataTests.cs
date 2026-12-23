using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4733 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S4): the retired windowed smoke stage <c>npc-resident</c> (ARC-DEV-170, B06, smoke plan SM05), headless over the kit's world on the town
/// sector with its sector cache. The NPCs that keep a waypoint list or a standpoint are leaderless route NPCs; the AI host's pass starts their walks (the unforced waypoint and standpoint steps, goal 7), so at least one of
/// them within the AI's reach of the hero stands three or more cells from its first one after ninety seconds of game time. A quick save and a quick load then bring every recorded NPC back on the cell it was saved on.
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcResidentRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    [TestMethod, TestCategory("RealData")]
    public void Route_npcs_of_the_town_start_walks_and_keep_their_cells_over_a_load()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.UseResidency();
        world.StartAi();

        var walkStarted = new HashSet<string>(StringComparer.Ordinal);
        string[] watched = [];
        void Run(long gameSeconds, int cap)
        {
            var until = world.Session.QueryClockSnapshot().GameTimestampMs + gameSeconds * 1000;
            for (var frame = 0; frame < cap && world.Session.QueryClockSnapshot().GameTimestampMs < until; frame++)
            {
                world.Frames(1);
                foreach (var e in watched) if (world.Ai.TraceOf(e)?.Route?.Contains("StartWalk to", StringComparison.Ordinal) == true) walkStarted.Add(e);
            }
        }
        // The first ticks of the sectors the map opened fold (the forced steps put route NPCs on their waypoints); the observation starts after them.
        Run(30, 4000);
        var hero = world.HeroCell;
        var routed = world.Ai.Scene.Npcs.Where(n => world.Ai.RouteIndexOf(n.Entity) is not null && AreaLife.Of(world.Session, world.Combat, world.MapNumber, n.Entity) is not null && world.Ai.Tile(n.Entity) is { } at
                && AiExecutorRules.Distance(at, hero) <= 24).Select(n => n.Entity).Take(12).ToArray();
        Assert.IsTrue(routed.Length > 0, "a route NPC within 24 cells of the hero");
        var first = routed.ToDictionary(e => e, e => world.Ai.Tile(e)!.Value);
        watched = routed;
        Run(90, 6000);
        watched = [];
        var moved = routed.Where(e => AiExecutorRules.Distance(first[e], world.Ai.Tile(e)!.Value) >= 3).ToArray();
        Console.WriteLine($"npc-resident routed={routed.Length} moved={moved.Length} started={walkStarted.Count}");
        Assert.IsTrue(moved.Any(walkStarted.Contains), $"at least one of {routed.Length} route NPCs started a walk and moved three cells in ninety seconds of game time (moved {moved.Length}, walks started {walkStarted.Count})");

        var directory = Directory.CreateTempSubdirectory("arc-dev-4733-").FullName;
        try
        {
            var slot = world.QuickSave(directory);
            var saved = routed.ToDictionary(e => e, e => world.Ai.Tile(e)!.Value);
            // The walks under way at the save: the goal's tile and, between two plans of the walk empty, the cell being stepped to and the next one of its path.
            var walks = routed.Where(e => world.Ai.RunOf(e) is { } run && run.Bottom.Goal is GoalType.MoveToTile or GoalType.RunToTile or GoalType.MoveNearTile or GoalType.RunNearTile).ToDictionary(e => e, e => (Run: world.Ai.RunOf(e)!.Bottom,
                Ahead: world.Ai.RunOf(e)!.Top is { Goal: GoalType.AttemptMove } step ? step.Path.Skip(Math.Max(step.PathIndex - 1, 0)).Take(2).ToArray() : []));
            Run(20, 2000);
            world.Load(slot);
            world.UseResidency();
            world.StartAi();
            var wrong = routed.Where(e => world.Ai.Tile(e) != saved[e]).ToArray();
            Assert.AreEqual(0, wrong.Length, "after the load every recorded NPC stands on its saved cell; off: " + string.Join(" ", wrong.Select(e => $"{world.Ai.Tile(e)} not {saved[e]}")));
            // ARC-WORLD-5416: the first ticks after the load relocate nobody; a saved walk goes on (ARC-DEV-288), so a walker may stand on the cell its saved path steps to, or, saved between two plans, on the first cell of the path
            // the same walk planned after the load. Every other NPC stands still.
            world.Frames(5);
            bool WalkedOn(string e, CellCoord at) => walks.TryGetValue(e, out var walk) && (walk.Ahead.Length > 0 ? walk.Ahead.Contains(at)
                : world.Ai.RunOf(e) is { Top: { Goal: GoalType.AttemptMove, Path.Length: > 0 } step } now && now.Bottom.Goal == walk.Run.Goal && now.Bottom.Tile == walk.Run.Tile && step.Path[0] == at);
            var strayed = routed.Where(e => world.Ai.Tile(e)!.Value is var at && at != saved[e] && !WalkedOn(e, at)).ToArray();
            Assert.AreEqual(0, strayed.Length, "after five frames an NPC stands on its saved cell or on the next of its saved walk; off: " + string.Join(" ", strayed.Select(e => $"{world.Ai.Tile(e)} not {saved[e]}")));
        }
        finally { Directory.Delete(directory, true); }
    }
}
