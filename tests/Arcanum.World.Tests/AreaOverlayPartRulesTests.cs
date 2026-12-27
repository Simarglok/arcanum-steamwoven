using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The rectangle of an object's overlays and underlays in the order of 0x443620 (ledger R5832-2, R6240-1): the percent, the shrunk half, the anchor, the wading drop.</summary>
[TestClass]
public sealed class AreaOverlayPartRulesTests
{
    private const uint Shrunk = 0x80, Wading = 0x20000, WalksOnWater = 0x40000;

    // 121 x 81 about the anchor (1000, 500), hotspot (61, 71).
    private static AreaDrawCommand Full() => new(default, default!, null, new TerrainRect(0, 0, 121, 81), new TerrainRect(1000 - 61, 500 - 71, 121, 81), false, false, 4, 0, 0, 0, 0, 255, false) { Hot = (61, 71) };

    [TestMethod]
    [DataRow(0u, 0), DataRow(Wading, 15), DataRow(WalksOnWater, 0), DataRow(Wading | WalksOnWater, 0), DataRow(Wading | 0x4030u, 15)]
    public void A_wading_object_has_its_parts_fifteen_pixels_lower_and_one_that_walks_on_water_has_not(uint flags, int lower)
    {
        foreach (var underlay in new[] { false, true })
        {
            var part = AreaOverlayPartRules.PlacePart(Full(), 100, flags, underlay, cropsUnderlay: true);
            Assert.AreEqual(new TerrainRect(1000 - 61, 500 - 71 + lower, 121, 81), part.Destination);
            Assert.AreEqual((new TerrainRect(0, 0, 121, 81), (61, 71)), (part.Source, part.Hot!.Value), "only the place changes");
        }
        Assert.AreEqual(lower, AreaOverlayPartRules.WadingDrop(AreaOverlayPartRules.Wades(flags)));
    }

    [TestMethod]
    public void The_drop_is_neither_scaled_nor_halved_and_comes_after_both()
    {
        Assert.AreEqual(new TerrainRect(1000 - 30, 500 - 35 + 15, 60, 40), AreaOverlayPartRules.PlacePart(Full(), 100, Shrunk | Wading, false, false).Destination, "half size");
        var cropped = AreaOverlayPartRules.PlacePart(Full(), 100, Shrunk | Wading, true, true);
        Assert.AreEqual((new TerrainRect(1000 - 30, 500 - 35 + 15, 60, 40), new TerrainRect(0, 0, 60, 40)), (cropped.Destination, cropped.Source), "the cut quarter");
        Assert.AreEqual(new TerrainRect(1000 - 122, 500 - 142 + 15, 242, 162), AreaOverlayPartRules.PlacePart(Full(), 200, Wading, false, false).Destination, "double size");
        // Half of 121 x 81 (hotspot 61, 71) is 60 x 40 (30, 35); the shrink halves that again.
        var both = AreaOverlayPartRules.PlacePart(Full(), 50, Shrunk | Wading, false, false);
        Assert.AreEqual((new TerrainRect(1000 - 15, 500 - 17 + 15, 30, 20), (15, 17)), (both.Destination, both.Hot!.Value), "the percent first, then the half");
    }

    [TestMethod]
    public void A_percent_of_nothing_is_refused() => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaOverlayPartRules.PlacePart(Full(), 0, 0, false, false));
}
