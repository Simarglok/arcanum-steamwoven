using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The ground a new character stands on while it is made, against the installed shop map.</summary>
[TestClass]
public sealed class AreaCreationGroundTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_installed_shop_maps_start_tile_is_the_creation_ground()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in creation ground check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root, "Arcanum");
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var tiles = TileSoundTable.Open(stack);
        Assert.IsNotNull(tiles.Table);
        var loaded = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", AreaCreationGround.Map]), default);
        Assert.IsNotNull(loaded.Area);
        var ground = new AreaHeroGround(() => loaded.Area.Snapshot, () => (new AreaChart(0, 0, new(0, 0), "WORLD"), AreaCreationGround.Cell), () => tiles.Table).Read();
        Assert.AreEqual(AreaCreationGround.Ground, ground);
    }
}
