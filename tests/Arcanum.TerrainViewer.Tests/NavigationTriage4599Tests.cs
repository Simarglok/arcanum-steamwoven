using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-WORLD-4599 (evidence, docs/research/nav-triage-4599.md): the two movement reports compared on invented maps, no original data.
/// These tests pinned what the code did, so a fix of either cause changes the assertion that names it:
/// <list type="bullet">
/// <item>#4594 (fixed by ARC-WORLD-4594): in combat mode the hero's click route and its step admission treated a dead NPC like a living one.
/// The original's tile test 0x43FE00 skips a critter that 0x45D8D0 calls dead, so its plan goes straight across the body; now
/// <see cref="AreaOccupancyRules"/> reads the mover's dead test and <see cref="AreaAiMovers.Held"/> leaves out the dead, in both rule modes.</item>
/// <item>#4161 (fixed by ARC-WORLD-4161): every walk of goal 7, a script's or not, takes the second request (0x427730) to the tile before a held
/// destination. Middle steps are tested the same way in both.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class NavigationTriage4599Tests
{
    private static readonly StepDuration Step = StepDuration.Of(1);
    private static readonly CellCoord From = new(10, 10), Beyond = new(14, 10), Body = new(12, 10);

    // The hero's click route over the fixture of AreaCritterPassTests (an NPC record on (12,10)), planned and walked as the viewer does it:
    // the route source with the overlay, the combat-mode answer and the dead test; the grid session admits each step with the same overlay.
    private static (RouteFollower Route, AreaGridSession Session, int Executed) Click(AreaOccupancy occupancy, bool combatMode, bool dead,
        Func<CellCoord, CellCoord, bool>? middleStepPasses = null, bool planPasses = false)
    {
        var steps = AreaCritterPassTests.Steps();
        var session = new AreaGridSession(steps, SimulationTime.At(0), Step, chart: AreaCritterPassTests.Chart, start: From)
        {
            Occupancy = () => occupancy, CrittersPass = () => !combatMode, StepPassesCritters = middleStepPasses,
            Dead = key => dead && key == AreaCritterPassTests.Npc,
        };
        var source = new AreaRouteSource(steps, AreaCritterPassTests.Chart, () => occupancy, crittersPass: () => planPasses || !combatMode,
            dead: key => dead && key == AreaCritterPassTests.Npc);
        var route = new RouteFollower(source);
        route.SetTarget(Beyond, session.State.Time);
        var executed = 0;
        var last = session.State.CommittedCell;
        for (var t = 1; t <= 200 && route.Status == RouteFollowStatus.Following; t++)
        {
            route.Drive(session.State, SimulationTime.At(t), (until, batches) => session.Advance(until, batches.ToArray()).Movement);
            if (session.State.CommittedCell != last) { executed++; last = session.State.CommittedCell; }
        }
        return (route, session, executed);
    }

    // AC1: the empty tile (the NPC's record removed), the living NPC and the same NPC dead in place, in combat mode. The plan reads no round
    // state (the source takes only the overlay, the combat-mode answer and the dead test), so real time and a turn-based round plan the same.
    [TestMethod]
    public void In_combat_a_dead_npc_in_place_is_crossed_on_the_straight_line()
    {
        var empty = Click(AreaOccupancy.None.WithRemoved(new HashSet<AreaObjectKey> { AreaCritterPassTests.Npc }), combatMode: true, dead: false);
        var living = Click(AreaOccupancy.None, combatMode: true, dead: false);
        var dead = Click(AreaOccupancy.None, combatMode: true, dead: true);
        Assert.AreEqual((RouteFollowStatus.Arrived, Beyond, 4, 4), (empty.Route.Status, empty.Session.State.CommittedCell, empty.Route.LastPlan!.Steps.Count, empty.Executed));
        CollectionAssert.Contains(empty.Route.LastPlan.Cells.ToArray(), Body, "the empty tile is on the straight line");
        Assert.AreEqual((RouteFollowStatus.Arrived, Beyond), (living.Route.Status, living.Session.State.CommittedCell));
        CollectionAssert.DoesNotContain(living.Route.LastPlan!.Cells.ToArray(), Body, "a living NPC is planned around (LR12, in the original too)");
        // #4594: the original skips the dead critter (0x43FE00 → 0x45D8D0): the body's tile is planned and walked as the empty one is.
        CollectionAssert.AreEqual(empty.Route.LastPlan.Cells.ToArray(), dead.Route.LastPlan!.Cells.ToArray(), "the dead NPC is crossed on the straight line");
        Assert.AreEqual((RouteFollowStatus.Arrived, Beyond, 4), (dead.Route.Status, dead.Session.State.CommittedCell, dead.Executed));
        CollectionAssert.AreNotEqual(living.Route.LastPlan.Cells.ToArray(), dead.Route.LastPlan.Cells.ToArray());
    }

    // AC1: an NPC that moved in combat and died on (12,10): its T0 record is moved and its live cell was held by the AI movers. The overlay is
    // composed as AreaPcOverlay.WithAiMovers composes it, with the dead movers left out of the held cells.
    [TestMethod]
    public void In_combat_the_cell_a_moved_npc_died_on_is_not_held()
    {
        var movers = new AreaAiMovers();
        movers.Restore("oid:far", AreaCritterPassTests.FarNpc, new(18, 30), Body, NeighborDirection.XPlus);
        CollectionAssert.Contains(movers.Held().ToArray(), Body, "a living mover holds its cell");
        var overlay = new AreaOccupancy(movers.Moved, movers.Held(entity => entity == "oid:far").Select(cell => AreaCritterPassTests.Chart.ToChart(new(cell.X, cell.Y))));
        CollectionAssert.DoesNotContain(overlay.Occupied.ToArray(), Body, "a dead mover holds no cell");
        var removed = overlay.WithRemoved(new HashSet<AreaObjectKey> { AreaCritterPassTests.Npc });
        var dead = Click(removed, combatMode: true, dead: true);
        Assert.AreEqual((RouteFollowStatus.Arrived, Beyond, 4), (dead.Route.Status, dead.Session.State.CommittedCell, dead.Executed));
        CollectionAssert.Contains(dead.Route.LastPlan!.Cells.ToArray(), Body, "the dead mover's cell is crossed");
    }

    // AC1: the executed side. A plan that crosses the body (as the original's would) is admitted at the step onto it in combat mode, with
    // LR12's middle-step pass (the Original rule mode's MiddleStepPassesCritters) and without it (Steamwoven); a living NPC is still refused.
    [TestMethod]
    public void In_combat_the_step_onto_a_dead_npc_is_admitted_and_onto_a_living_one_refused()
    {
        var admitted = Click(AreaOccupancy.None, combatMode: true, dead: true, planPasses: true);
        CollectionAssert.Contains(admitted.Route.LastPlan!.Cells.ToArray(), Body);
        Assert.AreEqual((RouteFollowStatus.Arrived, Beyond, 4), (admitted.Route.Status, admitted.Session.State.CommittedCell, admitted.Executed));
        var middle = Click(AreaOccupancy.None, combatMode: true, dead: true, planPasses: true, middleStepPasses: (from, to) => to == Body);
        Assert.AreEqual((RouteFollowStatus.Arrived, Beyond, 4), (middle.Route.Status, middle.Session.State.CommittedCell, middle.Executed));
        var living = Click(AreaOccupancy.None, combatMode: true, dead: false, planPasses: true);
        Assert.AreEqual((RouteFollowStatus.Stopped, "ROUTE_STEP_DENIED", new CellCoord(11, 10)),
            (living.Route.Status, living.Route.StopReason, living.Session.State.CommittedCell), "the living-critter rule stays");
    }

    // AC3: the route source's dead test reaches StepEntersCritter (LR5) and, since ARC-WORLD-4594, the planned step's verdict.
    [TestMethod]
    public void The_dead_test_reaches_the_segment_end_check_and_the_step_verdict()
    {
        var steps = AreaCritterPassTests.Steps();
        var alive = new AreaRouteSource(steps, AreaCritterPassTests.Chart, () => AreaOccupancy.None, crittersPass: () => false, dead: _ => false);
        var dead = new AreaRouteSource(steps, AreaCritterPassTests.Chart, () => AreaOccupancy.None, crittersPass: () => false, dead: _ => true);
        Assert.IsTrue(alive.StepEntersCritter(new(11, 10), NeighborDirection.XPlus));
        Assert.IsFalse(dead.StepEntersCritter(new(11, 10), NeighborDirection.XPlus), "LR5 skips the dead");
        Assert.AreEqual(RouteStepVerdict.Blocked, alive.Assess(new(11, 10), NeighborDirection.XPlus));
        Assert.AreEqual(RouteStepVerdict.Open, dead.Assess(new(11, 10), NeighborDirection.XPlus), "#4594: a dead NPC blocks no planned step");
    }

    // ---- #4161 (AC2): the routine's walk of goal 7 against a script's walk, to a held and a free tile ----

    private static AreaAiRouteTests.Scene Scene(CellCoord? hero, Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>? objects = null, RuleMode rules = RuleMode.Original) =>
        AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), hero: () => hero, rules: rules, objects: objects);

    private static void Run(AreaAiRouteTests.Scene scene, Func<bool> done)
    {
        var frames = new FrameStep(scene.Session, AreaAiTestSteps.NoAi).WithAi(scene.Host);
        for (var n = 0; n < 2000 && !done(); n++) frames.AdvanceHost(50);
    }

    private static Dictionary<AreaStepCell, AreaStepObjectEvaluation[]> Bed(CellCoord cell) => new()
    {
        [new(cell.X, cell.Y)] = [new(new AreaObjectKey("s", 1, AreaSourceKind.Static, 0, 0, 9, "bed", 1), new(cell.X, cell.Y), 3,
            CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "TEST")],
    };

    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void The_routine_walk_and_the_script_walk_to_a_held_tile_stop_one_short(RuleMode rules, bool bed)
    {
        var npc = AreaAiRouteTests.NpcCell;
        CellCoord held = new(npc.X + 5, npc.Y);
        AreaAiRouteTests.Scene Make() => bed ? Scene(null, Bed(held), rules) : Scene(held, rules: rules);

        var routine = Make();
        Assert.AreEqual("started", routine.Host.OrderWalk(routine.Npc, held));
        Run(routine, () => routine.Host.RunOf(routine.Npc) is null);
        Assert.AreEqual(held with { X = held.X - 1 }, routine.Host.Tile(routine.Npc), "SW3: the second request ends one step short: " + routine.Host.TraceOf(routine.Npc)?.Step);
        Assert.IsNull(routine.Host.RunOf(routine.Npc), "the run ends beside the held tile, no loop");

        var script = Make();
        Assert.AreEqual("started", script.Host.ScriptWalk(script.Npc, held, run: false));
        Run(script, () => script.Host.RunOf(script.Npc) is null);
        Assert.AreEqual(held with { X = held.X - 1 }, script.Host.Tile(script.Npc), "SW3: the second request ends one step short");
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_routine_walk_to_a_free_tile_past_a_blocked_middle_tile_arrives(RuleMode rules)
    {
        // Intermediate step eligibility is not the #4161 cause: a blocker on the straight line is walked around and the free goal is reached.
        var npc = AreaAiRouteTests.NpcCell;
        CellCoord goal = new(npc.X + 5, npc.Y), middle = new(npc.X + 2, npc.Y);
        var scene = Scene(null, Bed(middle), rules);
        Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, goal));
        Run(scene, () => scene.Host.RunOf(scene.Npc) is null && scene.Host.Tile(scene.Npc) != npc);
        Assert.AreEqual(goal, scene.Host.Tile(scene.Npc), scene.Host.TraceOf(scene.Npc)?.Step);
    }
}
