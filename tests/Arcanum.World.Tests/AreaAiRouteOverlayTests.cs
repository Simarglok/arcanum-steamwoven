using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-4617: a route plan of the AI host keeps its occupancy overlay from one assessed step to the next while the session and the movers stay
/// as they are, and builds it again when either changes. Invented rows only: the NPC of <see cref="AreaAiRouteTests"/> at (10, 20) on a 64 × 64
/// map, Original rules (the walk plans past living critters, so a failed plan is not planned a second time).
/// </summary>
[TestClass]
public sealed class AreaAiRouteOverlayTests
{
    // A winding corridor: rows 20, 22, ..., 34 open from x = 2 to 48, joined at alternate ends; everything else is a wall but the target (40, 10),
    // a single open tile no row reaches. Its rows are far longer than the request's budget, so the search ends pruned (ROUTE_BUDGET_EXHAUSTED).
    internal static readonly CellCoord Unreachable = new(40, 10);

    internal static bool Winding(CellCoord cell)
    {
        if (cell == Unreachable) return true;
        if (cell.Y is >= 20 and <= 34 && cell.Y % 2 == 0) return cell.X is >= 2 and <= 48;
        if (cell.Y is >= 21 and <= 33) return cell.X == ((cell.Y - 21) / 2 % 2 == 0 ? 48 : 2);
        return false;
    }

    internal static AreaObjectKey Invented(int index) =>
        new(new string('b', 64), 1, AreaSourceKind.Mobile, 1, 1000 + index, (1000L + index) * 100, index.ToString("x64"), 100);

    /// <summary>A plan that fails at the request's whole budget, once and past the critters: a script's walk in Steamwoven (ledger R7005-1).</summary>
    internal static AiPathRequest WholeBudget => To(Unreachable) with { Scripted = true };

    internal static AiPathRequest To(CellCoord tile) => new(AiPathKind.ToTile, null, tile, 0, false, false);

    private static AreaAiRouteTests.Scene Corridor(int companions, int removed, RuleMode rules = RuleMode.Original)
    {
        // The companions stand on the walls below the rows: they hold cells and move records without closing the corridor.
        var others = Enumerable.Range(0, companions).Select(i => ("oid:other" + i, Invented(i), new CellCoord(2 + i % 40, 50 + i / 40))).ToList();
        var gone = Enumerable.Range(companions, removed).Select(Invented).ToHashSet();
        return AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), rules: rules, size: 64,
            wall: cell => !Winding(cell), removed: () => gone, others: () => others);
    }

    [TestMethod]
    public void A_plan_that_spends_its_budget_builds_its_overlay_once_though_the_route_source_asks_it_at_every_assessed_step()
    {
        var scene = Corridor(companions: 4, removed: 4);
        using var session = scene.Session;

        // The same search over a route source whose overlay is asked live: it ends pruned by the budget and asks at every assessed step.
        var asks = 0;
        var source = new AreaRouteSource(scene.Steps!, new AreaChart(0, 0, new(0, 0), "TEST"), () => { asks++; return AreaOccupancy.None; });
        var plan = RoutePlanner.Plan(source, AreaAiRouteTests.NpcCell, Unreachable);
        Assert.AreEqual(RouteOutcome.NoRoute, plan.Outcome);
        Assert.AreEqual("ROUTE_BUDGET_EXHAUSTED", plan.ReasonCode);
        Assert.IsTrue(asks > 200, $"asks {asks}");

        var before = scene.Host.OverlayBuilds;
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, To(Unreachable)));
        Assert.AreEqual(1, scene.Host.OverlayBuilds - before);
    }

    [TestMethod]
    public void A_step_question_builds_its_overlay_once()
    {
        var scene = Corridor(companions: 2, removed: 2);
        using var session = scene.Session;
        var before = scene.Host.OverlayBuilds;
        Assert.IsTrue(scene.Host.StepClear(scene.Npc, new(11, 20)));
        Assert.AreEqual(1, scene.Host.OverlayBuilds - before);
    }

    // A chest stands in the one gap of a wall across the way; the second portal lookup of the plan (a step test, after the first overlay was built)
    // destroys it, as a portal's unlock script may, and changes the session. The plan sees the chest gone from that step on, as a live overlay does.
    [TestMethod]
    public void An_object_removed_during_a_plan_no_longer_blocks_its_later_steps()
    {
        var chest = new AreaObjectKey("s", 1, AreaSourceKind.Static, 0, 0, 1, "chest", 1);
        var gap = new CellCoord(20, 20);
        var objects = new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>
        {
            [new(gap.X, gap.Y)] = [new(chest, new(gap.X, gap.Y), 2, CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "TEST")],
        };
        var gone = new HashSet<AreaObjectKey>();
        GameSessionOwner? owner = null;
        var lookups = 0;
        IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? Passages()
        {
            if (++lookups == 2 && gone.Add(chest)) owner!.SetQuestState(owner.Version, 1001, SessionQuestState.Accepted);
            return null;
        }
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), rules: RuleMode.Original, size: 64,
            wall: cell => cell.X == gap.X && cell != gap, removed: () => gone, objects: objects, passages: Passages);
        using var session = scene.Session;
        owner = scene.Session;
        var before = scene.Host.OverlayBuilds;
        var path = scene.Host.PlanPath(scene.Npc, To(new(30, 20)));
        Assert.IsNotNull(path);
        CollectionAssert.Contains(path.Steps.ToArray(), gap);
        Assert.AreEqual(2, scene.Host.OverlayBuilds - before);
    }

    // The hero steps into the way during a plan (the second portal lookup moves it, with no session write): the steps after it go around the
    // hero, as a live overlay has them (Steamwoven: an NPC's walk out of combat plans around living critters).
    [TestMethod]
    public void A_hero_that_steps_into_the_way_during_a_plan_is_gone_around()
    {
        var hero = new CellCoord(3, 3);
        var lookups = 0;
        IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? Passages()
        {
            if (++lookups == 2) hero = new CellCoord(20, 20);
            return null;
        }
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), hero: () => hero, size: 64, passages: Passages);
        using var session = scene.Session;
        var before = scene.Host.OverlayBuilds;
        var path = scene.Host.PlanPath(scene.Npc, To(new(30, 20)));
        Assert.IsNotNull(path);
        CollectionAssert.DoesNotContain(path.Steps.ToArray(), new CellCoord(20, 20));
        Assert.AreEqual(2, scene.Host.OverlayBuilds - before);
    }

    // AC3: what forty companions and a removed set of two thousand keys add to one failed plan over the winding corridor stays under 8 MiB, and
    // the whole plan under 32 MiB. Measured 2026-12-16 on this corridor (Debug, M4 Pro): 3.2 MB without movers and 3.7 MB with them; with the
    // overlay built at every assessed step, as before ARC-AI-4617, the same plan allocated 988 MB with them (4.4 MB without).
    [TestMethod]
    public void A_failed_plan_over_many_movers_allocates_a_bounded_amount()
    {
        var plain = FailedPlanAllocation(companions: 0, removed: 0);
        var crowded = FailedPlanAllocation(companions: 40, removed: 2000);
        Console.WriteLine($"ARC-AI-4617 failed plan allocated {plain} bytes without movers, {crowded} with them");
        Assert.IsTrue(crowded - plain < 8L << 20, $"movers added {crowded - plain} bytes");
        Assert.IsTrue(crowded < 32L << 20, $"allocated {crowded} bytes");
    }

    // ARC-AI-4625 AC2: a budget-exhausted plan over the winding corridor, with no movers, stays under 1 MiB, the step evidence and the planner's
    // own tables together, and so does the host's failed plan. Measured 2026-12-16 (Debug, M4 Pro): 642 KB over 1465 assessed steps (about
    // 440 bytes a step), the host's plan 643 KB; before ARC-AI-4625 the host's plan allocated 3.2 MB (a context digest, the evidence lists
    // and the edge queries at every step).
    [TestMethod]
    public void A_budget_exhausted_plan_allocates_little_per_assessed_step()
    {
        var scene = Corridor(companions: 0, removed: 0);
        using var session = scene.Session;
        var asks = 0;
        var source = new AreaRouteSource(scene.Steps!, new AreaChart(0, 0, new(0, 0), "TEST"), () => { asks++; return AreaOccupancy.None; });
        RoutePlan? plan = null;
        var bytes = AllocationProbe.BytesAllocatedBy(() => { asks = 0; plan = RoutePlanner.Plan(source, AreaAiRouteTests.NpcCell, Unreachable); });
        Assert.IsTrue(asks >= plan!.Assessments, $"asks {asks}");
        Assert.AreEqual("ROUTE_BUDGET_EXHAUSTED", plan!.ReasonCode);
        var host = FailedPlanAllocation(companions: 0, removed: 0);
        Console.WriteLine($"ARC-AI-4625 budget-exhausted plan: {bytes} bytes over {plan.Assessments} assessed steps ({asks} asks), host plan {host} bytes");
        Assert.IsTrue(plan.Assessments > 1000, $"assessed {plan.Assessments}");
        Assert.IsTrue(bytes < 1L << 20, $"plan allocated {bytes} bytes");
        Assert.IsTrue(host < 1L << 20, $"host plan allocated {host} bytes");
    }

    private static long FailedPlanAllocation(int companions, int removed)
    {
        var scene = Corridor(companions, removed, RuleMode.Steamwoven);
        using var session = scene.Session;
        // The first plan warms the host's lazy state; the second is measured.
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, WholeBudget));
        var start = GC.GetAllocatedBytesForCurrentThread();
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, WholeBudget));
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
}
