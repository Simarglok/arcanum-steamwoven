using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-AI-4687: a route plan's assessed steps allocate no assessment, request or object evidence of their own (the route source assesses
/// them in its scratch) and the planner's table of asked steps is the thread's, so a failed plan of the AI host allocates little beyond what
/// it returns. Invented rows only: the winding corridor of <see cref="AreaAiRouteOverlayTests"/> on a 64 × 64 map, Original rules.
/// </summary>
[TestClass]
public sealed class AreaRoutePlanAllocationTests
{
    private static AreaObjectKey Thing(int index) =>
        new(new string('c', 64), AreaAiRouteTests.Map, AreaSourceKind.Static, null, 0, 9000 + index, index.ToString("x64"), 1);

    // Two flat objects on every corridor cell: they block nothing, so the plan is the same, and every step into the corridor or along its
    // shoulders carries object evidence.
    private static Dictionary<AreaStepCell, AreaStepObjectEvaluation[]> Things()
    {
        var objects = new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>();
        var n = 0;
        for (var x = 0; x < 64; x++)
            for (var y = 0; y < 64; y++)
            {
                var cell = new AreaStepCell(x, y);
                AreaStepObjectEvaluation Flat() => new(Thing(n++), cell, 3, CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.NotApplicable,
                    CardinalTraversalDisposition.Open, "TEST_FLAT");
                if (AreaAiRouteOverlayTests.Winding(new(x, y))) objects[cell] = [Flat(), Flat()];
            }
        return objects;
    }

    private static AreaAiRouteTests.Scene Corridor(bool things) =>
        AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), rules: RuleMode.Original, size: 64,
            wall: cell => !AreaAiRouteOverlayTests.Winding(cell), objects: things ? Things() : null);

    // AC2: one budget-exhausted plan of the host over the winding corridor, with and without object evidence on its steps. Measured
    // 2026-12-16 (Debug, M4 Pro) over 1465 assessed steps: before ARC-AI-4687 643 KB plain and 1102 KB with the objects (about 440 and 750
    // bytes a step); after it 27 KB either way (the route source and its scratch, the overlay, the search's own buffers: under 20 bytes a step).
    [TestMethod]
    public void A_budget_exhausted_host_plan_allocates_no_step_evidence_and_no_planner_table()
    {
        var plain = HostPlan(things: false, out var assessed);
        var withThings = HostPlan(things: true, out var assessedWithThings);
        Console.WriteLine($"ARC-AI-4687 budget-exhausted host plan: {plain} bytes plain over {assessed} assessed steps, {withThings} bytes with objects on every step over {assessedWithThings}");
        Assert.AreEqual(assessed, assessedWithThings, "the flat objects change no verdict");
        Assert.IsTrue(assessed > 1000, $"assessed {assessed}");
        Assert.IsTrue(plain < 128L << 10, $"plain plan allocated {plain} bytes");
        Assert.IsTrue(withThings < 128L << 10, $"plan with objects allocated {withThings} bytes");
        Assert.IsTrue(withThings < 64L * assessed + (64L << 10), $"plan with objects allocated {withThings} bytes over {assessed} steps");
    }

    private static long HostPlan(bool things, out int assessed)
    {
        var scene = Corridor(things);
        using var session = scene.Session;
        var source = new AreaRouteSource(scene.Steps!, new AreaChart(0, 0, new(0, 0), "TEST"));
        var plan = RoutePlanner.Plan(source, AreaAiRouteTests.NpcCell, AreaAiRouteOverlayTests.Unreachable);
        Assert.AreEqual("ROUTE_BUDGET_EXHAUSTED", plan.ReasonCode);
        assessed = plan.Assessments;
        return AllocationProbe.BytesAllocatedBy(() => Assert.IsNull(scene.Host.PlanPath(scene.Npc, AreaAiRouteOverlayTests.To(AreaAiRouteOverlayTests.Unreachable))));
    }

    // A route source that lives on (the viewer's hover keeps one per session) answers every step, in any order and by any of its questions, as a
    // source made for that one question does: its scratch's assessment never answers for another step.
    [TestMethod]
    public void A_kept_route_source_answers_every_step_as_a_fresh_source_does()
    {
        var scene = Corridor(things: true);
        using var session = scene.Session;
        var chart = new AreaChart(0, 0, new(0, 0), "TEST");
        var kept = new AreaRouteSource(scene.Steps!, chart, crittersPass: () => false);
        AreaRouteSource Fresh() => new(scene.Steps!, chart, crittersPass: () => false);
        var random = new Random(4687);
        var directions = Enum.GetValues<NeighborDirection>();
        var open = 0;
        for (var i = 0; i < 4000; i++)
        {
            var from = new CellCoord(random.Next(0, 64), random.Next(16, 40));
            var direction = directions[random.Next(8)];
            if (!kept.Contains(RoutePlanner.Neighbor(from, direction))) continue;
            var at = $"{from} {direction} ask {i}";
            switch (random.Next(4))
            {
                case 0:
                    var verdict = kept.Assess(from, direction);
                    Assert.AreEqual(Fresh().Assess(from, direction), verdict, at);
                    if (verdict == RouteStepVerdict.Open) open++;
                    break;
                case 1: Assert.AreEqual(Fresh().ExtraCost(from, direction), kept.ExtraCost(from, direction), at); break;
                case 2: Assert.AreEqual(Fresh().StepRefusedByObject(from, direction), kept.StepRefusedByObject(from, direction), at); break;
                default: Assert.AreEqual(Fresh().StepEntersCritter(from, direction), kept.StepEntersCritter(from, direction), at); break;
            }
        }
        Assert.IsTrue(open > 50, $"open steps {open}");
    }

    // Review of ARC-AI-4687: a callback the source runs while it reads a step (the occupancy, the dead test) may ask the same source for another
    // step; that step gets its own evidence and the interrupted read keeps its step's. A terrain-blocked step whose occupancy callback asks the
    // extra cost of an open step stays Blocked, and a step onto a living NPC whose dead test asks another step still enters a critter.
    [TestMethod]
    public void A_step_asked_of_the_same_source_inside_its_callbacks_leaves_the_read_it_interrupts_alone()
    {
        var npc = new AreaStepCell(12, 20);
        var objects = Things();
        objects[npc] = [.. objects[npc], new(Thing(99_000), npc, AreaOccupancyRules.NpcType, CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.Applicable,
            CardinalTraversalDisposition.Blocked, "TEST_NPC")];
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), rules: RuleMode.Original, size: 64,
            wall: cell => !AreaAiRouteOverlayTests.Winding(cell), objects: objects);
        using var session = scene.Session;
        var chart = new AreaChart(0, 0, new(0, 0), "TEST");
        var plain = new AreaRouteSource(scene.Steps!, chart);
        var directions = Enum.GetValues<NeighborDirection>();
        // A terrain-blocked step out of the corridor and an open step along it, as a fresh source answers them.
        var from = AreaAiRouteTests.NpcCell;
        var blocked = directions.First(d => plain.Assess(from, d) == RouteStepVerdict.Blocked);
        var open = directions.First(d => plain.Assess(from, d) == RouteStepVerdict.Open);
        var openFrom = RoutePlanner.Neighbor(from, open);
        var openNext = directions.First(d => plain.Assess(openFrom, d) == RouteStepVerdict.Open);

        AreaRouteSource? source = null;
        var reentered = 0;
        source = new AreaRouteSource(scene.Steps!, chart, () =>
        {
            if (reentered++ == 0) Assert.AreEqual(0, source!.ExtraCost(openFrom, openNext));
            return null;
        });
        Assert.AreEqual(RouteStepVerdict.Blocked, source.Assess(from, blocked));
        Assert.IsTrue(reentered > 0, "the occupancy callback ran");
        Assert.AreEqual(RouteStepVerdict.Blocked, source.Assess(from, blocked), "the cached step is still the blocked one");
        Assert.AreEqual(RouteStepVerdict.Open, source.Assess(openFrom, openNext));

        // The step onto the NPC: the dead test asks an open step of the same source while the NPC's evidence is being read.
        var toNpc = new CellCoord(11, 20);
        var direction = directions.Single(d => RoutePlanner.Neighbor(toNpc, d) == new CellCoord(12, 20));
        Assert.IsTrue(new AreaRouteSource(scene.Steps!, chart, dead: _ => false).StepEntersCritter(toNpc, direction));
        AreaRouteSource? reading = null;
        var asked = 0;
        reading = new AreaRouteSource(scene.Steps!, chart, dead: _ =>
        {
            asked++;
            Assert.AreEqual(RouteStepVerdict.Open, reading!.Assess(openFrom, openNext));
            return false;
        });
        Assert.IsTrue(reading.StepEntersCritter(toNpc, direction), "the NPC still stands on the cell");
        Assert.IsTrue(asked > 0, "the dead test ran");
        Assert.IsTrue(reading.StepEntersCritter(toNpc, direction));
    }
}
