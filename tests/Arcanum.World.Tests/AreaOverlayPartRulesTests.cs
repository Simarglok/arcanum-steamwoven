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
            var part = AreaOverlayPartRules.PlacePart(Full(), 100, 100, flags, underlay, cropsUnderlay: true);
            Assert.AreEqual(new TerrainRect(1000 - 61, 500 - 71 + lower, 121, 81), part.Destination);
            Assert.AreEqual((new TerrainRect(0, 0, 121, 81), (61, 71)), (part.Source, part.Hot!.Value), "only the place changes");
        }
        Assert.AreEqual(lower, AreaOverlayPartRules.WadingDrop(AreaOverlayPartRules.Wades(flags)));
    }

    [TestMethod]
    public void The_drop_is_neither_scaled_nor_halved_and_comes_after_both()
    {
        Assert.AreEqual(new TerrainRect(1000 - 30, 500 - 35 + 15, 60, 40), AreaOverlayPartRules.PlacePart(Full(), 100, 100, Shrunk | Wading, false, false).Destination, "half size");
        var cropped = AreaOverlayPartRules.PlacePart(Full(), 100, 100, Shrunk | Wading, true, true);
        Assert.AreEqual((new TerrainRect(1000 - 30, 500 - 35 + 15, 60, 40), new TerrainRect(0, 0, 60, 40)), (cropped.Destination, cropped.Source), "the cut quarter");
        Assert.AreEqual(new TerrainRect(1000 - 122, 500 - 142 + 15, 242, 162), AreaOverlayPartRules.PlacePart(Full(), 100, 200, Wading, false, false).Destination, "double size");
        // Half of 121 x 81 (hotspot 61, 71), rounded to the even number from the middle, is 60 x 40 (30, 36); the shrink halves that again.
        var both = AreaOverlayPartRules.PlacePart(Full(), 100, 50, Shrunk | Wading, false, false);
        Assert.AreEqual((new TerrainRect(1000 - 15, 500 - 18 + 15, 30, 20), (15, 18)), (both.Destination, both.Hot!.Value), "the percent first, then the half");
    }

    // Scales of installed critters. Cut off instead of rounded, 121 x 81 (61, 71) would be 90 x 60 (45, 53) at 75 %, 96 x 64 (48, 56) at 80 % and 151 x 101 (76, 88) at 125 %.
    [TestMethod]
    [DataRow(75, 100, 91, 61, 46, 53), DataRow(80, 100, 97, 65, 49, 57), DataRow(125, 100, 151, 101, 76, 89), DataRow(25, 100, 30, 20, 15, 18)]
    [DataRow(75, 200, 182, 122, 92, 106), DataRow(75, 63, 57, 38, 29, 33)]
    public void A_part_is_drawn_at_the_objects_scale_times_the_arts_rounded_to_the_nearest_pixel(int objectScale, int artPercent, int width, int height, int hotX, int hotY)
    {
        var part = AreaOverlayPartRules.PlacePart(Full(), objectScale, artPercent, 0, underlay: false, cropsUnderlay: false);
        Assert.AreEqual((new TerrainRect(1000 - hotX, 500 - hotY, width, height), (hotX, hotY)), (part.Destination, part.Hot!.Value));
        Assert.AreEqual(new TerrainRect(0, 0, 121, 81), part.Source, "the whole picture");
        var half = AreaOverlayPartRules.PlacePart(Full(), objectScale, artPercent, Shrunk | Wading, false, false).Destination;
        Assert.AreEqual(new TerrainRect(1000 - (hotX >> 1), 500 - (hotY >> 1) + 15, width >> 1, height >> 1), half, "the shrunk half comes after the percent");
    }

    [TestMethod]
    public void An_underlay_does_not_take_the_objects_scale() =>
        Assert.AreEqual(Full().Destination, AreaOverlayPartRules.PlacePart(Full(), 75, 100, 0, underlay: true, cropsUnderlay: true).Destination);

    [TestMethod]
    public void A_percent_of_nothing_is_refused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaOverlayPartRules.PlacePart(Full(), 100, 0, 0, false, false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaOverlayPartRules.PlacePart(Full(), 0, 100, 0, false, false));
    }
}
