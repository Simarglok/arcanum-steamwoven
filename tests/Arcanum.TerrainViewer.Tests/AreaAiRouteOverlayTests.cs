using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-AI-4617: a route plan of the AI host builds its occupancy overlay once, not at every step the planner assesses. Invented rows only: the
/// NPC of <see cref="AreaAiRouteTests"/> at (10, 20) on a 64 × 64 map and a target tile (14, 23) walled in on every side, so the plan searches its
/// whole budget and finds nothing; the overlay carries companions and a removed set of invented keys to make it costly to build.
/// </summary>
[TestClass]
public sealed class AreaAiRouteOverlayTests
{
    private static readonly CellCoord Target = new(14, 23);

    private static bool Wall(CellCoord cell) => cell != Target && Math.Abs(cell.X - Target.X) <= 1 && Math.Abs(cell.Y - Target.Y) <= 1;

    private static AreaObjectKey Invented(int index) =>
        new(new string('b', 64), 1, AreaSourceKind.Mobile, 1, 1000 + index, (1000L + index) * 100, index.ToString("x64"), 100);

    private static AiPathRequest Wander => new(AiPathKind.ToTile, null, Target, 0, false, false);

    private static AreaAiRouteTests.Scene Walled(int companions, int removed)
    {
        var others = Enumerable.Range(0, companions).Select(i => ("oid:other" + i, Invented(i), new CellCoord(2 + i % 8, 2 + i / 8))).ToList();
        var gone = Enumerable.Range(companions, removed).Select(Invented).ToHashSet();
        // Original rules: the walk plans past living critters (the request's flag 0x10), so a failed plan is not planned a second time.
        return AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), rules: Arcanum.Session.RuleMode.Original, size: 64,
            wall: Wall, removed: () => gone, others: () => others);
    }

    [TestMethod]
    public void A_failed_plan_builds_its_overlay_once_though_the_planner_asks_it_at_every_assessed_step()
    {
        var scene = Walled(companions: 4, removed: 4);
        using var session = scene.Session;
        var before = scene.Host.OverlayBuilds;
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, Wander));
        Assert.AreEqual(1, scene.Host.OverlayBuilds - before);

        // The same plan over a route source whose overlay is asked live: the planner spends its budget and asks at every assessed step.
        var asks = 0;
        var source = new AreaRouteSource(scene.Steps!, new AreaChart(0, 0, new(0, 0), "TEST"), () => { asks++; return AreaOccupancy.None; });
        var plan = RoutePlanner.Plan(source, AreaAiRouteTests.NpcCell, Target);
        Assert.AreNotEqual(RouteOutcome.Found, plan.Outcome);
        Assert.IsTrue(asks > 100, $"asks {asks}");
    }

    [TestMethod]
    public void A_step_question_builds_its_overlay_once()
    {
        var scene = Walled(companions: 2, removed: 2);
        using var session = scene.Session;
        var before = scene.Host.OverlayBuilds;
        Assert.IsTrue(scene.Host.StepClear(scene.Npc, new(11, 20)));
        Assert.AreEqual(1, scene.Host.OverlayBuilds - before);
    }

    // AC3: what forty companions and a removed set of two thousand keys add to one failed plan stays under 8 MiB, and the whole plan under 128 MiB.
    // Measured 2026-12-16 (Debug, M4 Pro): about 0.5 MiB added and 42 MiB in all (the step evidence of about 1,600 assessed steps, the same without
    // movers); before ARC-AI-4617 every assessed step rebuilt the overlay and the same plan allocated 9.9 GB.
    [TestMethod]
    public void A_failed_plan_over_many_movers_allocates_a_bounded_amount()
    {
        var plain = FailedPlanAllocation(companions: 0, removed: 0);
        var crowded = FailedPlanAllocation(companions: 40, removed: 2000);
        Console.WriteLine($"ARC-AI-4617 failed plan allocated {plain} bytes without movers, {crowded} with them");
        Assert.IsTrue(crowded - plain < 8L << 20, $"movers added {crowded - plain} bytes");
        Assert.IsTrue(crowded < 128L << 20, $"allocated {crowded} bytes");
    }

    private static long FailedPlanAllocation(int companions, int removed)
    {
        var scene = Walled(companions, removed);
        using var session = scene.Session;
        // The first plan warms the host's lazy state; the second is measured.
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, Wander));
        var start = GC.GetAllocatedBytesForCurrentThread();
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, Wander));
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
}
