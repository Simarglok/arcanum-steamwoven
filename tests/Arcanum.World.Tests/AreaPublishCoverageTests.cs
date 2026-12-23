using Arcanum.Data.Area;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

[TestClass]
public sealed class AreaPublishCoverageTests
{
    private static readonly string Digest = new('a', 64);
    private static AreaVisualKey TerrainKey(long sector, int index) => new(AreaSourceKind.Terrain, new(Digest, 5051, sector), index, "");
    private static AreaVisualRecord DrawVisual(AreaVisualKey key)
        => new(key, 0u, 0, new(new(AreaSourceRole.Resource2), 1, 0, 100, 100, 0, Digest), Digest, 100, 0, 0, 0, 0, 0, 0,
            false, 0, 0, 0, 0, 777, -999, 0, 0, 100, 1, 80 * 40 * 4, Digest, "synthetic");
    private static AreaTerrainRecord Tile(AreaVisualKey key, AreaScope scope = AreaScope.Core) => new(key, 0, 0, 92928, 82560, 0, 0, scope, key);

    // ARC-RENDER-5116: the verdict the load worker makes is the one the publication used to make on the main thread.
    [TestMethod]
    public void A_plan_that_draws_every_core_tile_and_every_object_once_holds()
    {
        var plan = AreaCompositionFixture.Create(AreaCompositionFixture.Cases[0]).Plan;
        var coverage = AreaPublishCoverage.Build([Tile(TerrainKey(100, 0), AreaScope.Context)], 2, plan, 7);
        Assert.IsNull(coverage.Failure);
        Assert.AreEqual(0, coverage.DrawnTerrain);
        Assert.AreEqual(plan.Coverage.Count(row => row.Disposition == AreaDisposition.Suppressed), coverage.Suppressed);
    }

    [TestMethod]
    public void A_core_tile_the_plan_does_not_draw_fails_with_the_counts_that_say_which_side_differs()
    {
        var plan = AreaCompositionFixture.Create(AreaCompositionFixture.Cases[0]).Plan;
        var coverage = AreaPublishCoverage.Build([Tile(TerrainKey(100, 0))], 2, plan, 7);
        Assert.AreEqual($"AREA_TERRAIN_COVERAGE drawn=0 distinct=0 core=1 terrain=1 commands={plan.Commands.Count} drawnNotCore=0 coreNotDrawn=1 generation=7", coverage.Failure);
    }

    [TestMethod]
    public void An_object_count_that_differs_from_the_coverage_rows_fails()
    {
        var plan = AreaCompositionFixture.Create(AreaCompositionFixture.Cases[0]).Plan;
        Assert.AreEqual("AREA_OBJECT_COVERAGE", AreaPublishCoverage.Build([], 3, plan, 7).Failure);
    }

    // The hand-over: what the worker prepared is what the publication reads, also for the plan a window move re-spawns; a plan with other lists is checked again.
    [TestMethod]
    public void The_prepared_verdict_is_the_one_the_publication_reads_also_after_a_respawn()
    {
        var plan = AreaCompositionFixture.Create(AreaCompositionFixture.Cases[0]).Plan;
        var key = new object();
        AreaPublishCoverage.Prepare(key, [], 2, plan, 7);
        var prepared = AreaPublishCoverage.For(key, [], 2, plan, 7);
        Assert.AreSame(prepared, AreaPublishCoverage.For(key, [], 2, plan, 7));
        var moved = plan.WithSpawn(new Arcanum.Simulation.Movement.CellCoord(3, 5));
        Assert.AreSame(prepared, AreaPublishCoverage.For(key, [], 2, moved, 7));
        var other = AreaCompositionFixture.Create(AreaCompositionFixture.Cases[0]).Plan;
        Assert.AreNotSame(prepared, AreaPublishCoverage.For(key, [], 2, other, 7));
    }

    // A tile drawn without being core is reported by name, and a drawn core tile counts.
    [TestMethod]
    public void The_drawn_terrain_count_and_the_drawn_not_core_side_are_reported()
    {
        var plan = AreaCompositionFixture.Create(AreaCompositionFixture.Cases[0]).Plan;
        Assert.IsNull(AreaPublishCoverage.Build([], 2, plan, 1).Failure);
        var tile = TerrainKey(100, 0);
        var drawing = AreaScenePlan.Create([Tile(tile)], [], [DrawVisual(tile)]);
        var ok = AreaPublishCoverage.Build([Tile(tile)], 0, drawing, 1);
        Assert.IsNull(ok.Failure);
        Assert.AreEqual(1, ok.DrawnTerrain);
        var notCore = AreaPublishCoverage.Build([Tile(tile, AreaScope.Context)], 0, drawing, 1);
        Assert.AreEqual("AREA_TERRAIN_COVERAGE drawn=1 distinct=1 core=0 terrain=1 commands=1 drawnNotCore=1 coreNotDrawn=0 generation=1", notCore.Failure);
    }

    // The verdict must not keep a plan's lists alive (the resources smoke stage's RETIRED_GENERATION_ALIVE): once the plan is gone, so are its lists.
    [TestMethod]
    public void The_prepared_verdict_does_not_keep_the_plans_lists_alive()
    {
        var key = new object();
        var lists = PrepareAndDrop(key);
        for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.IsFalse(lists.Commands.IsAlive, "commands");
        Assert.IsFalse(lists.Coverage.IsAlive, "coverage");
        GC.KeepAlive(key);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (WeakReference Commands, WeakReference Coverage) PrepareAndDrop(object key)
    {
        var plan = AreaCompositionFixture.Create(AreaCompositionFixture.Cases[0]).Plan;
        AreaPublishCoverage.Prepare(key, [], 2, plan, 7);
        return (new WeakReference(plan.Commands), new WeakReference(plan.Coverage));
    }
}
