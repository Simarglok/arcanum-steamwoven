using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4445 scenario (<c>DAT_ROOT</c>, the game folder): the game-state half of the windowed smoke stage <c>walk</c> (ARC-WORLD-042), headless. From the new-game start on the main map the hero
/// walks the stage's sample route (701 cells, about ten window moves) to its goal over the route's windows, steered by <see cref="AreaWindowRouteSteer"/> and moved by the viewer's own
/// <see cref="AreaMapStreamPolicy"/>: the follower never stops short, the actor's cell changes by no more than a second's walk a frame, the session holds the actor's cell at the end of every
/// frame, every window move stands the actor on the cell it stood on inside the new core, a window never repeats its centre, the one session is carried, and no move is given up. What the
/// window shows (the drawn window, the camera, the load running in the background) stays in the windowed stub of the stage. Ids and counts only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioWindowWalkRealDataTests
{
    internal const string Map = "Arcanum1-024-fixed";
    internal static readonly AreaStepCell Start = new(92958, 82592);
    // The stage's sample goal: route cell 700 of the full walk, about 10 window moves from the start.
    internal static readonly AreaStepCell SampleGoal = new(92613, 82756);
    // The windowed stub's goal (TerrainViewerAreaMapWalkSmoke.WalkSampleGoal): route cell 71 of the full walk.
    internal static readonly AreaStepCell StubGoal = new(92960, 82663);
    // ARC-DEV-4490: the stage's full goal, the middle of the Shrouded Hills town sector (1409, 1314): 88 sectors, 71 window moves (the windowed stage no longer walks it).
    internal static readonly AreaStepCell FullGoal = new(1409 * 64 + 32, 1314 * 64 + 32);
    private const int FrameLimit = 20000, StallFrames = 300;

    [TestMethod, TestCategory("RealData")]
    public void The_hero_walks_the_sample_route_through_every_window_move() => WalkRoute(SampleGoal, 8, "sample");

    [TestMethod, TestCategory("RealData")]
    public void The_hero_walks_the_full_route_to_the_town_through_every_window_move() => WalkRoute(FullGoal, 60, "full");

    /// <summary>ARC-DEV-4446, the game-state half of the smoke stage <c>stream</c>: the AI host of the main map is built once and rebound once per window move (<see cref="AreaAiHostSlot"/>, the viewer's), the one session
    /// is carried, each move opens the window centred on the hero's sector, and the host goes on running.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_window_move_keeps_the_maps_ai_host_and_the_session()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, new(checked((int)Start.X), checked((int)Start.Y)));
        world.StartAi();
        var session = world.Session; var host = world.Ai;
        var centre = world.WindowCentre ?? throw new AssertFailedException("the main map is shown as a window");
        Assert.AreEqual(new AreaSectorCoordinate(Start.X >> 6, Start.Y >> 6), centre, "the start is inside the window centre");
        Assert.AreEqual((1, 0), world.AiHostCounts);
        // Out one sector west and back: two moves, both sectors' middles walkable.
        AreaSectorCoordinate[] moves = [new(centre.X - 1, centre.Y), centre];
        for (var move = 1; move <= moves.Length; move++)
        {
            var sector = moves[move - 1];
            var next = world.StreamWindow(Map, sector);
            Assert.AreEqual(sector, next.WindowCentre, "the window opened around the hero's sector");
            Assert.AreEqual(sector, new AreaSectorCoordinate(next.HeroCell.X >> 6, next.HeroCell.Y >> 6), "the hero is inside the window centre");
            Assert.AreSame(session, next.Session, "the session is carried");
            Assert.AreSame(host, next.Ai, "the map's host is kept");
            Assert.AreEqual((1, move), next.AiHostCounts, "built once, rebound once per move");
            Assert.AreSame(session, next.Ai.Session);
            Assert.AreEqual(next.Chart, next.Ai.Scene.Chart, "the host was given the new window's scene");
            Assert.AreNotEqual(world.Chart, next.Ai.Scene.Chart);
            next.Frames(20);
            Assert.AreEqual(0, next.GoalStepsUnhandled, "the rebound host takes the new world's goal steps");
            world = next;
        }
        // The NPCs' requests for a change of place that still wait are kept over a window move.
        var npc = host.Scene.Npcs[0].Entity;
        host.Scene.Homecomings.Add((npc, world.MapNumber, world.HeroCell));
        host.Scene.ScriptTeleports.Add((npc, world.MapNumber, world.HeroCell, Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceFlags.None, 0));
        var moved = world.StreamWindow(Map, moves[0]);
        Assert.AreSame(host, moved.Ai);
        CollectionAssert.AreEqual(new[] { npc }, moved.Ai.PendingHomecomings.ToArray(), "the homecoming still waits");
        CollectionAssert.AreEqual(new[] { npc }, moved.Ai.PendingScriptTeleports.ToArray(), "the script's teleport still waits");
    }

    private static void WalkRoute(AreaStepCell goal, int minMoves, string label)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var walk = QuestWindowWalk.Open(root, Map, Start);
        Assert.AreEqual(Start, walk.Cell, "the actor stands on the start");
        var session = walk.Session;
        var route = walk.PlanRoute(goal);
        Assert.AreEqual(AreaWindowRouteStatus.Found, route.Status, "NO_ROUTE " + route.Detail);
        var planSeconds = clock.Elapsed.TotalSeconds;
        if (label == "full")
        {
            // ARC-DEV-4490: the windowed stub's goal (route cell 71) and this sample's goal (cell 700) are cells of this route; the viewer comment says this test plans it.
            Assert.AreEqual(71, route.Cells.ToList().IndexOf(StubGoal), "STUB_GOAL_NOT_ROUTE_CELL_71");
            Assert.AreEqual(700, route.Cells.ToList().IndexOf(SampleGoal), "SAMPLE_GOAL_NOT_ROUTE_CELL_700");
        }
        var steer = new AreaWindowRouteSteer(route.Cells, goal);

        void Steer()
        {
            var grid = walk.Grid; var follower = walk.FollowerFor(grid);
            var here = walk.Cell;
            steer.Observe(here, follower.Status == RouteFollowStatus.Arrived && follower.Target is { } arrived ? grid.Chart.ToWorld(arrived) : null, walk.Frames);
            Assert.AreNotEqual(RouteFollowStatus.Stopped, follower.Status, $"FOLLOWER_STOPPED {follower.StopReason} at={here} target={follower.Target} reached={steer.Reached}");
            if (steer.NextTarget(grid.Chart, here, grid, follower.Status == RouteFollowStatus.Following) is { } target) follower.SetTarget(target, SimulationTime.At(walk.Frames));
        }

        Steer();
        Assert.AreEqual(RouteFollowStatus.Following, walk.FollowerFor(walk.Grid).Status, "ROUTE_NOT_SET");
        var previous = walk.Cell; var moves = 0; var maxSteps = 0L;
        while (walk.Frames < FrameLimit)
        {
            walk.Frame(); Steer();
            var cell = walk.Cell;
            Assert.IsTrue(walk.SessionHoldsActor(), $"HERO_LOCATION frame={walk.Frames} grid={cell}");
            var steps = Math.Max(Math.Abs(cell.X - previous.X), Math.Abs(cell.Y - previous.Y));
            Assert.IsTrue(steps <= QuestWindowWalk.StepsPerFrame, $"SEAM frame={walk.Frames} from={previous} to={cell}");
            previous = cell; maxSteps = Math.Max(maxSteps, steps);
            if (walk.Moves.Count > moves)
            {
                // A window moved: it stood the actor on the cell it stood on and holds it in its core.
                var move = walk.Moves[^1]; moves = walk.Moves.Count;
                Assert.AreEqual(move.Actor, cell, $"SEAM_AT_MOVE {move.Actor} {cell}");
                Assert.IsTrue(Math.Abs(move.To.X - (cell.X >> 6)) <= 1 && Math.Abs(move.To.Y - (cell.Y >> 6)) <= 1, $"ACTOR_OUTSIDE_CORE {move.To} {cell}");
            }
            if (walk.Grid.State.Phase == MovementPhase.Settled && cell == goal) break;
            Assert.IsTrue(walk.Frames - steer.LastProgress < StallFrames, $"STALLED frame={walk.Frames} at={cell} reached={steer.Reached}/{steer.Count - 1}");
        }
        Assert.AreEqual(goal, walk.Cell, $"GOAL_NOT_REACHED frames={walk.Frames} reached={steer.Reached}/{steer.Count - 1}");
        foreach (var move in walk.Moves) Assert.AreNotEqual(move.From, move.To, "CENTRE");
        Assert.IsTrue(walk.Moves.Count >= minMoves, $"MOVES {walk.Moves.Count}");
        Assert.AreEqual(0, walk.GivenUp, "MOVE_GIVEN_UP");
        Assert.AreSame(session, walk.Session, "SESSION_NOT_CARRIED");
        Console.WriteLine($"ARC-DEV-4445 walk {label} routeCells={route.Cells.Count} windows={route.WindowLoads} planSeconds={planSeconds:F0} frames={walk.Frames} moves={walk.Moves.Count} maxSteps={maxSteps} retargets={steer.Retargets} seconds={clock.Elapsed.TotalSeconds:F0}");
    }
}
