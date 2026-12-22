using Arcanum.Data.Area;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

[TestClass]
public sealed class AreaPublishCoverageTests
{
    private static readonly string Digest = new('a', 64);
    private static AreaVisualKey TerrainKey(long sector, int index) => new(AreaSourceKind.Terrain, new(Digest, 5051, sector), index, "");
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
}
