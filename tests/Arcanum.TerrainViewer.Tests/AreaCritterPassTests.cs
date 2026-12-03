using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-WORLD-074: outside combat mode the PC steps through living NPCs and companions (the owner's decision 2026-10-21); in
/// combat mode they block it; the Original segment-end stop (ledger LR5). Invented sector (0,0), open terrain, an NPC on (12,10) and
/// (18,30), a chest on (12,14), a companion's live cell (12,20).</summary>
[TestClass]
public sealed class AreaCritterPassTests
{
    private static readonly StepDuration Step = StepDuration.Of(1);
    internal static readonly AreaObjectKey Npc = new("s", 1, AreaSourceKind.Mobile, 0, 0, 1, "npc", 1), FarNpc = new("s", 1, AreaSourceKind.Mobile, 0, 0, 3, "far", 1);
    private static readonly AreaObjectKey Chest = new("s", 1, AreaSourceKind.Static, 0, 0, 2, "chest", 1);
    private static readonly CellCoord Companion = new(12, 20);
    internal static readonly AreaChart Chart = new(0, 0, default, "TEST") { MinimumCell = 0, MaximumCell = 63 };

    internal static AreaStepSnapshot Steps()
    {
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 64; x++) for (var y = 0; y < 64; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        AreaStepObjectEvaluation[] One(AreaObjectKey key, AreaStepCell cell, int type) =>
            [new(key, cell, type, CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "TEST")];
        var objects = new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>
        {
            [new(12, 10)] = One(Npc, new(12, 10), 16), [new(18, 30)] = One(FarNpc, new(18, 30), 16), [new(12, 14)] = One(Chest, new(12, 14), 2),
        };
        return new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain, objects,
            new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
    }

    // The PC walks a click route over the same steps and overlay its session admits.
    private static (RouteFollower Route, AreaGridSession Session) Walk(AreaStepSnapshot steps, CellCoord from, CellCoord to, bool pass, bool segmentEndStop = false,
        bool planPass = true)
    {
        var occupancy = new AreaOccupancy([], [Companion]);
        var session = new AreaGridSession(steps, SimulationTime.At(0), Step, chart: Chart, start: from) { Occupancy = () => occupancy, CrittersPass = () => pass };
        var route = new RouteFollower(new AreaRouteSource(steps, Chart, () => occupancy, crittersPass: () => planPass), segmentEndCritterEndsWalk: () => segmentEndStop);
        route.SetTarget(to, session.State.Time);
        for (var t = 1; t <= 120 && route.Status == RouteFollowStatus.Following; t++)
            route.Drive(session.State, SimulationTime.At(t), (until, batches) => session.Advance(until, batches.ToArray()).Movement);
        return (route, session);
    }

    [TestMethod]
    public void Outside_combat_the_PC_steps_through_an_NPC_and_a_companion()
    {
        var steps = Steps();
        var (throughNpc, at) = Walk(steps, new(10, 10), new(14, 10), pass: true);
        Assert.AreEqual((RouteFollowStatus.Arrived, new CellCoord(14, 10), 4), (throughNpc.Status, at.State.CommittedCell, throughNpc.LastPlan!.Steps.Count),
            "a straight line through the NPC's tile");
        var (throughCompanion, atCompanion) = Walk(steps, new(10, 20), new(14, 20), pass: true);
        Assert.AreEqual((RouteFollowStatus.Arrived, new CellCoord(14, 20)), (throughCompanion.Status, atCompanion.State.CommittedCell));
        // Objects other than critters still block, and so does the goal holding an NPC (DC2).
        var onto = steps.Assess(steps.Request(new(11, 14), new(12, 14), CardinalTraversalDirection.XPlus));
        Assert.AreEqual(CardinalTraversalDisposition.Blocked, AreaOccupancyRules.ApplyPassingCritters(onto, new(11, 14), NeighborDirection.XPlus, null).Disposition);
        var (toNpc, _) = Walk(steps, new(10, 10), new(12, 10), pass: true);
        Assert.AreEqual((RouteFollowStatus.Stopped, "ROUTE_NOT_FOUND"), (toNpc.Status, toNpc.StopReason));
    }

    [TestMethod]
    public void The_passing_overlay_keeps_moved_records_and_passes_a_critter_on_a_shoulder()
    {
        var steps = Steps();
        // A removed chest stays moved (it no longer blocks), and the overlay's own moved records are kept.
        var chest = steps.Assess(steps.Request(new(11, 14), new(12, 14), CardinalTraversalDirection.XPlus));
        var removed = AreaOccupancy.None.WithRemoved(new HashSet<AreaObjectKey> { Chest });
        Assert.AreEqual(CardinalTraversalDisposition.Open, AreaOccupancyRules.ApplyPassingCritters(chest, new(11, 14), NeighborDirection.XPlus, removed).Disposition);
        var passing = AreaOccupancyRules.PassingCritters(chest, new AreaOccupancy([Chest], [Companion]));
        Assert.IsTrue(passing.Moved.Contains(Chest) && passing.Occupied.Count == 0);
        // A diagonal step whose shoulder holds the NPC: blocked for an ordinary mover, open for one passing critters.
        var diagonal = steps.Assess(steps.Request(new(11, 10), new(12, 11), GridReplay.MapDirection(NeighborDirection.XPlusYPlus)));
        Assert.AreEqual(CardinalTraversalDisposition.Blocked, AreaOccupancyRules.Apply(diagonal, new(11, 10), NeighborDirection.XPlusYPlus, AreaOccupancy.None).Disposition ?? diagonal.Disposition);
        Assert.AreEqual(CardinalTraversalDisposition.Open, AreaOccupancyRules.ApplyPassingCritters(diagonal, new(11, 10), NeighborDirection.XPlusYPlus, null).Disposition);
    }

    [TestMethod]
    public void The_passing_verdict_is_the_ordinary_verdict_under_the_passing_overlay()
    {
        var steps = Steps();
        var held = new AreaOccupancy([], [Companion]);
        AreaOccupancy?[] overlays = [null, AreaOccupancy.None, held, held.WithRemoved(new HashSet<AreaObjectKey> { Chest }), new AreaOccupancy([Npc], [new(12, 11)])];
        var open = 0; var blocked = 0;
        for (var x = 8; x <= 20; x++) for (var y = 8; y <= 32; y++)
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var from = new CellCoord(x, y); var to = RoutePlanner.Neighbor(from, direction);
                var step = steps.Assess(steps.Request(new(x, y), new(to.X, to.Y), GridReplay.MapDirection(direction)));
                foreach (var overlay in overlays)
                {
                    var verdict = AreaOccupancyRules.ApplyPassingCritters(step, from, direction, overlay);
                    Assert.AreEqual(AreaOccupancyRules.Apply(step, from, direction, AreaOccupancyRules.PassingCritters(step, overlay)), verdict, $"({x},{y}) {direction}");
                    _ = verdict.Disposition == CardinalTraversalDisposition.Blocked ? blocked++ : open++;
                }
            }
        Assert.IsTrue(open > 0 && blocked > 0);
    }

    [TestMethod]
    public void In_combat_the_PC_is_blocked()
    {
        // The admission refuses the step onto the NPC and the companion's cell; a plan that passes them ends with a typed reason.
        var steps = Steps();
        var (npc, at) = Walk(steps, new(10, 10), new(14, 10), pass: false);
        Assert.AreEqual((RouteFollowStatus.Stopped, "ROUTE_STEP_DENIED", new CellCoord(11, 10)), (npc.Status, npc.StopReason, at.State.CommittedCell));
        var (companion, atCompanion) = Walk(steps, new(10, 20), new(14, 20), pass: false);
        Assert.AreEqual((RouteFollowStatus.Stopped, new CellCoord(11, 20)), (companion.Status, atCompanion.State.CommittedCell));
        // The click route in combat mode plans with critters blocking and walks around.
        var (around, atAround) = Walk(steps, new(10, 10), new(14, 10), pass: false, planPass: false);
        Assert.AreEqual((RouteFollowStatus.Arrived, new CellCoord(14, 10)), (around.Status, atAround.State.CommittedCell));
    }

    [TestMethod]
    public void The_segment_end_stop_ends_an_Original_walk_before_an_NPC_and_Steamwoven_walks_through()
    {
        // The NPC on (18,30) is the eighth cell east of (10,30), the first segment's last step.
        var steps = Steps();
        var (original, atOriginal) = Walk(steps, new(10, 30), new(25, 30), pass: true, segmentEndStop: true);
        Assert.AreEqual((RouteFollowStatus.Stopped, "ROUTE_SEGMENT_END_CRITTER", new CellCoord(17, 30)), (original.Status, original.StopReason, atOriginal.State.CommittedCell));
        var (steamwoven, atSteamwoven) = Walk(steps, new(10, 30), new(25, 30), pass: true, segmentEndStop: false);
        Assert.AreEqual((RouteFollowStatus.Arrived, new CellCoord(25, 30)), (steamwoven.Status, atSteamwoven.State.CommittedCell));
    }

    [TestMethod]
    public void In_combat_a_given_step_that_passes_critters_may_leave_the_PC_on_a_critters_tile()
    {
        // ARC-WORLD-3897 (ledger LR12): combat mode (pass: false); the companion's live cell (12,20) and the NPC record (12,10).
        foreach (var (from, onto) in new[] { (new CellCoord(11, 20), Companion), (new CellCoord(11, 10), new CellCoord(12, 10)) })
        {
            foreach (var passes in new[] { false, true })
            {
                var steps = Steps();
                var occupancy = new AreaOccupancy([], [Companion]);
                var session = new AreaGridSession(steps, SimulationTime.At(0), Step, chart: Chart, start: from) { Occupancy = () => occupancy, CrittersPass = () => false };
                var route = new RouteFollower(new AreaRouteSource(steps, Chart, () => occupancy));
                session.StepPassesCritters = route.GivenStepPassesCritters;
                var time = 0;
                void Give(CellCoord next, bool? pass = null)
                {
                    Assert.IsTrue(route.GiveStep(session.State.CommittedCell, next, session.State.Time, pass ?? passes));
                    for (var i = 0; i < 4 && route.Status == RouteFollowStatus.Following; i++)
                        route.Drive(session.State, SimulationTime.At(++time), (until, batches) => session.Advance(until, batches.ToArray()).Movement);
                }
                Give(onto);
                // The walk stops here (the one step given): with the pass the PC shares the critter's tile.
                Assert.AreEqual(passes ? (RouteFollowStatus.Arrived, onto) : (RouteFollowStatus.Stopped, from), (route.Status, session.State.CommittedCell), $"{onto}, passes {passes}");
                if (!passes) continue;
                Give(new(onto.X + 1, onto.Y), pass: false);
                Assert.AreEqual((RouteFollowStatus.Arrived, new CellCoord(onto.X + 1, onto.Y)), (route.Status, session.State.CommittedCell), "and walks off it again with an ordinary step");
            }
        }
    }

    [TestMethod]
    public void The_pass_of_a_given_step_opens_no_object_and_ends_with_the_step()
    {
        var steps = Steps();
        var route = new RouteFollower(new AreaRouteSource(steps, Chart));
        var session = new AreaGridSession(steps, SimulationTime.At(0), Step, chart: Chart, start: new(11, 14)) { StepPassesCritters = route.GivenStepPassesCritters };
        Assert.IsTrue(route.GiveStep(new(11, 14), new(12, 14), session.State.Time, passesCritters: true));
        Assert.IsTrue(route.GivenStepPassesCritters(new(11, 14), new(12, 14)));
        Assert.IsFalse(route.GivenStepPassesCritters(new(11, 10), new(12, 10)), "only the step given");
        for (var t = 1; t <= 4 && route.Status == RouteFollowStatus.Following; t++)
            route.Drive(session.State, SimulationTime.At(t), (until, batches) => session.Advance(until, batches.ToArray()).Movement);
        Assert.AreEqual((RouteFollowStatus.Stopped, new CellCoord(11, 14)), (route.Status, session.State.CommittedCell), "a chest still blocks");
        Assert.IsFalse(route.GivenStepPassesCritters(new(11, 14), new(12, 14)));
        route.SetTarget(new(14, 10), session.State.Time);
        Assert.IsFalse(route.GivenStepPassesCritters(new(11, 14), new(12, 14)), "a goal of the follower's own passes nothing");
    }
}
