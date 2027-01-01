using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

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

    private static AreaAiRouteTests.Scene Corridor(bool things, RuleMode rules = RuleMode.Original) =>
        AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), rules: rules, size: 64,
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
        var scene = Corridor(things, RuleMode.Steamwoven);
        using var session = scene.Session;
        var source = new AreaRouteSource(scene.Steps!, new AreaChart(0, 0, new(0, 0), "TEST"));
        var plan = RoutePlanner.Plan(source, AreaAiRouteTests.NpcCell, AreaAiRouteOverlayTests.Unreachable);
        Assert.AreEqual("ROUTE_BUDGET_EXHAUSTED", plan.ReasonCode);
        assessed = plan.Assessments;
        return AllocationProbe.BytesAllocatedBy(() => Assert.IsNull(scene.Host.PlanPath(scene.Npc, AreaAiRouteOverlayTests.WholeBudget)));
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

    // Review of ARC-AI-4687: supplied code the source calls while it reads a step (the occupancy provider, the passage view's lookup, the dead
    // test) may ask the same source for another step; that step gets its own evidence and the interrupted read keeps its step's.
    [TestMethod]
    public void A_step_asked_of_the_same_source_inside_its_callbacks_leaves_the_read_it_interrupts_alone()
    {
        // Two NPCs on (12, 20), the first dead; a door on the east edge of (13, 20) whose passage is Open, with an NPC on (14, 20) beyond it.
        var objects = Things();
        AreaStepObjectEvaluation Npc(int n, int x) => new(Thing(99_000 + n), new(x, 20), AreaOccupancyRules.NpcType, CardinalTraversalCoverage.Supported,
            CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "TEST_NPC");
        objects[new(12, 20)] = [.. objects[new(12, 20)], Npc(0, 12), Npc(1, 12)];
        objects[new(14, 20)] = [Npc(2, 14)];
        var door = Thing(98_000);
        var walls = new Dictionary<AreaStepCell, AreaStepWallEdge[]> { [new(13, 20)] = [new(door, new(13, 20), 5, false, AreaStepEdgeRule.Block, "TEST_DOOR", RawRotation: 4)] };
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), rules: RuleMode.Original, size: 64,
            wall: cell => !AreaAiRouteOverlayTests.Winding(cell), objects: objects, walls: walls);
        using var session = scene.Session;
        var chart = new AreaChart(0, 0, new(0, 0), "TEST");
        var plain = new AreaRouteSource(scene.Steps!, chart);
        var directions = Enum.GetValues<NeighborDirection>();
        NeighborDirection Toward(CellCoord from, CellCoord to) => directions.Single(d => RoutePlanner.Neighbor(from, d) == to);
        var from = AreaAiRouteTests.NpcCell;
        var blocked = directions.First(d => plain.Assess(from, d) == RouteStepVerdict.Blocked);
        // An open step with no blocker and no portal: (30, 20) to (31, 20).
        CellCoord openFrom = new(30, 20), openTo = new(31, 20);
        var openNext = Toward(openFrom, openTo);
        Assert.AreEqual(RouteStepVerdict.Open, plain.Assess(openFrom, openNext));

        // A terrain-blocked step whose occupancy provider asks the extra cost of the open step.
        AreaRouteSource? source = null;
        var reentered = 0;
        source = new AreaRouteSource(scene.Steps!, chart, () =>
        {
            if (reentered++ == 0) Assert.AreEqual(0, source!.ExtraCost(openFrom, openNext));
            return null;
        });
        Assert.AreEqual(RouteStepVerdict.Blocked, source.Assess(from, blocked));
        Assert.IsTrue(reentered > 0, "the occupancy provider ran");
        Assert.AreEqual(RouteStepVerdict.Blocked, source.Assess(from, blocked), "the cached step is still the blocked one");
        Assert.AreEqual(RouteStepVerdict.Open, source.Assess(openFrom, openNext));

        // The step through the open door onto the NPC: the passage view's lookup asks the extra cost of the open step mid-assessment.
        CellCoord doorFrom = new(13, 20), doorTo = new(14, 20);
        var doorStep = Toward(doorFrom, doorTo);
        var open = new Dictionary<AreaObjectKey, AreaPortalPassage> { [door] = AreaPortalPassage.Open };
        Assert.AreEqual(RouteStepVerdict.Blocked, new AreaRouteSource(scene.Steps!, chart, portals: () => open).Assess(doorFrom, doorStep));
        AreaRouteSource? through = null;
        var lookups = 0;
        var view = new LookupView(open, () => { if (lookups++ == 0) Assert.AreEqual(0, through!.ExtraCost(openFrom, openNext)); });
        through = new AreaRouteSource(scene.Steps!, chart, portals: () => view);
        Assert.AreEqual(RouteStepVerdict.Blocked, through.Assess(doorFrom, doorStep), "the NPC beyond the door still blocks");
        Assert.IsTrue(lookups > 0, "the passage view was asked");
        Assert.IsTrue(through.StepRefusedByObject(doorFrom, doorStep));

        // The step onto the two NPCs: the dead test, asked of the first (dead), asks another step of the same source; the second still stands.
        CellCoord npcFrom = new(11, 20), npcTo = new(12, 20);
        var npcStep = Toward(npcFrom, npcTo);
        var first = Thing(99_000);
        Assert.IsTrue(new AreaRouteSource(scene.Steps!, chart, dead: key => key == first).StepEntersCritter(npcFrom, npcStep));
        AreaRouteSource? reading = null;
        var asked = 0;
        reading = new AreaRouteSource(scene.Steps!, chart, dead: key =>
        {
            asked++;
            if (key == first) Assert.AreEqual(RouteStepVerdict.Open, reading!.Assess(openFrom, openNext));
            return key == first;
        });
        Assert.IsTrue(reading.StepEntersCritter(npcFrom, npcStep), "the second NPC still stands on the cell");
        Assert.AreEqual(2, asked, "both NPCs were tested");
        Assert.IsTrue(reading.StepEntersCritter(npcFrom, npcStep));
    }

    // A passage view that runs a callback at every lookup (supplied code the assessment calls).
    private sealed class LookupView(IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage> inner, Action looked) : IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>
    {
        public bool TryGetValue(AreaObjectKey key, out AreaPortalPassage value) { looked(); return inner.TryGetValue(key, out value); }
        public AreaPortalPassage this[AreaObjectKey key] => inner[key];
        public IEnumerable<AreaObjectKey> Keys => inner.Keys;
        public IEnumerable<AreaPortalPassage> Values => inner.Values;
        public int Count => inner.Count;
        public bool ContainsKey(AreaObjectKey key) => inner.ContainsKey(key);
        public IEnumerator<KeyValuePair<AreaObjectKey, AreaPortalPassage>> GetEnumerator() => inner.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
