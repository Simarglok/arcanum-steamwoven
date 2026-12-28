using Arcanum.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-RENDER-3002, ARC-UI-148: the pixel size and the area filter of a pack frame at a device scale, on synthetic frames (no game art).</summary>
[TestClass]
public sealed class InterfaceResampleTests
{
    private static (int R, int G, int B, int A) Pixel(byte[] rgba, int width, int x, int y)
    {
        var i = (y * width + x) * 4;
        return (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
    }

    [TestMethod]
    public void A_whole_scale_gives_exactly_the_size_times_the_scale_and_a_fractional_one_rounds_each_edge()
    {
        Assert.AreEqual((96, 40), InterfaceResample.PixelSize(48, 20, 2));
        Assert.AreEqual((72, 30), InterfaceResample.PixelSize(48, 20, 1.5));
        Assert.AreEqual((173, 72), InterfaceResample.PixelSize(48, 20, 3.6));
    }

    [TestMethod]
    public void A_straight_resample_averages_alpha_and_weights_colour_by_it()
    {
        var source = new byte[2 * 1 * 4];
        (source[0], source[1], source[2], source[3]) = (255, 0, 0, 0);
        (source[4], source[5], source[6], source[7]) = (0, 0, 255, 255);
        var one = InterfaceResample.ResampleStraight(source, 2, 1, 1, 1);
        Assert.AreEqual((0, 0, 255, 128), Pixel(one, 1, 0, 0), "half the area is transparent: alpha is the mean, the colour is the opaque texel's");
        CollectionAssert.AreEqual(source, InterfaceResample.ResampleStraight(source, 2, 1, 2, 1), "the same size is returned as it is, alpha included");
        var hole = InterfaceResample.ResampleStraight(new byte[4 * 4 * 4], 4, 4, 3, 3);
        Assert.AreEqual((0, 0, 0, 0), Pixel(hole, 3, 1, 1), "a fully transparent area stays transparent");
        var opaque = new byte[4 * 4 * 4];
        for (var i = 0; i < opaque.Length; i += 4) (opaque[i], opaque[i + 1], opaque[i + 2], opaque[i + 3]) = (10, 20, 30, 255);
        foreach (var (w, h) in new[] { (3, 3), (2, 2), (1, 1), (3, 2) })
        {
            var flat = InterfaceResample.ResampleStraight(opaque, 4, 4, w, h);
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) Assert.AreEqual((10, 20, 30, 255), Pixel(flat, w, x, y), $"a flat opaque frame stays flat at {w}x{h}");
        }
    }

    [TestMethod]
    public void A_wrong_sized_source_or_target_is_refused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => InterfaceResample.ResampleStraight(new byte[10], 2, 2, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => InterfaceResample.ResampleStraight(new byte[16], 2, 2, 0, 1));
    }

    [TestMethod]
    public void A_copy_lies_on_whole_device_pixels_and_a_clipped_part_keeps_its_place()
    {
        // 29 units at 1.8 are a copy of 52 pixels: the start is rounded, every pixel of the copy has one of the device.
        Assert.AreEqual((101, 0, 52), InterfaceResample.WholePixels(100.6, 52.2, 0, 29, 29, 52));
        // The lower part of the same picture, cut by a scrolled list: the same start as the whole picture.
        Assert.AreEqual((101 + 18, 18, 34), InterfaceResample.WholePixels(100.6 + 18, 34.2, 10, 19, 29, 52));
        Assert.IsNull(InterfaceResample.WholePixels(100, 29, 0, 29, 29, 52), "drawn at another size than the copy");
        Assert.IsNull(InterfaceResample.WholePixels(100, .1, 0, .05, 29, 52), "nothing of it is left");
    }

    [TestMethod]
    public void A_part_of_a_frame_is_taken_from_the_copy_by_each_axis()
    {
        // The left pane of the inventory: 442 x 400, its copy rounded across only.
        foreach (var scale in new[] { 1.28, 1.8, 2.4 })
        {
            var (width, height) = InterfaceResample.PixelSize(442, 400, scale);
            Assert.AreNotEqual((double)width, 442 * scale);
            var (across, whole) = InterfaceResample.CopyPart(0, 442, 442, width);
            Assert.AreEqual((0, width), (across, whole));
            // The row of the original at the pane's bottom is the copy's own row there; by the width's ratio it was up to 0.19 units off.
            var (row, one) = InterfaceResample.CopyPart(372, 1, 400, height);
            Assert.AreEqual(372 * scale, row, 1e-6, $"scale {scale}");
            Assert.AreEqual(scale, one, 1e-6);
        }
    }
}
