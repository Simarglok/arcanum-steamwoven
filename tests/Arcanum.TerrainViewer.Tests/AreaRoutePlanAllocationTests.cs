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

    // Two flat objects on every corridor cell (they block nothing, so the corridor stays the same) and a blocking one on every wall cell next
    // to it: every step the plan assesses carries object evidence.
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
                else if (y is >= 19 and <= 35)
                    objects[cell] = [new(Thing(n++), cell, 3, CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.Applicable,
                        CardinalTraversalDisposition.Blocked, "TEST_SCENERY")];
            }
        return objects;
    }

    private static AreaAiRouteTests.Scene Corridor(bool things) =>
        AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), rules: RuleMode.Original, size: 64,
            wall: cell => !AreaAiRouteOverlayTests.Winding(cell), objects: things ? Things() : null);

    // AC2: one budget-exhausted plan of the host over the winding corridor, with and without object evidence on every step. Measured
    // 2026-12-16 (Debug, M4 Pro) over 1465 assessed steps: before ARC-AI-4687 643 KB plain and 1236 KB with the objects (about 440 and 845
    // bytes a step); after it 34 KB and 36 KB (the route returned, the overlay, the search's own buffers, about 24 bytes a step).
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
}
