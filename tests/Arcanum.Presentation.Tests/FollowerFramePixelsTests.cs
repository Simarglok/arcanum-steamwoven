using Arcanum.Presentation.Hud;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class FollowerFramePixelsTests
{
    /// <summary>The numbers <c>screen_layout</c> of <c>tools/steamwoven_ui/strips/follower_frame.py</c> prints at the scales of 2560 x 1440, 1920 x 1080 and 1024 x 768. (ARC-UI-5940)</summary>
    [TestMethod]
    [DataRow(2.4, "0,0,96,118 10,10,86,86 8,8,88,88 8,91,88,98 8,103,88,110 8,93,88,100 8,105,88,112")]
    [DataRow(1.8, "0,0,72,88 7,7,65,65 5,5,67,67 5,69,67,74 5,78,67,83 5,71,67,76 5,80,67,85")]
    [DataRow(1.28, "0,0,51,63 5,5,46,46 4,4,47,47 4,49,47,53 4,55,47,59 4,50,47,54 4,56,47,60")]
    public void The_layout_is_the_tool_s(double scale, string expected)
    {
        var layout = FollowerFramePixels.At(scale);
        FollowerFrameBox[] boxes = [layout.Frame, layout.Portrait, layout.Ring, layout.HealthSlot, layout.FatigueSlot, layout.HealthBar, layout.FatigueBar];
        Assert.AreEqual(expected, string.Join(" ", boxes.Select(box => $"{box.Left},{box.Top},{box.Right},{box.Bottom}")));
        // The black line is as wide on all four sides, and as much black stands over both bars.
        int[] sides = [layout.Portrait.Left - layout.Ring.Left, layout.Portrait.Top - layout.Ring.Top, layout.Ring.Right - layout.Portrait.Right, layout.Ring.Bottom - layout.Portrait.Bottom];
        Assert.IsTrue(sides.All(side => side == layout.Line));
        Assert.AreEqual(layout.HealthBar.Top - layout.HealthSlot.Top, layout.FatigueBar.Top - layout.FatigueSlot.Top);
    }

    /// <summary>At every scale the metal, the ring, the opening and the slots cover the frame once, with no gap and no overlap, and no piece shows a texel a black edge crosses.</summary>
    [TestMethod]
    public void The_pieces_cover_the_frame_once()
    {
        foreach (var scale in new[] { 1.0, 1.28, 1.52, 1.8, 2.0, 2.4, 3.6 })
            foreach (var (width, height) in new[] { (48, 58), (72, 87), (96, 116), (144, 174) })
            {
                var layout = FollowerFramePixels.At(scale);
                var metal = layout.Metal(width, height);
                var covered = new int[layout.Frame.Right, layout.Frame.Bottom];
                foreach (var box in metal.Select(piece => piece.Place).Concat(layout.RingStrips).Append(layout.Portrait).Append(layout.HealthSlot).Append(layout.FatigueSlot))
                    for (var x = box.Left; x < box.Right; x++) for (var y = box.Top; y < box.Bottom; y++) covered[x, y]++;
                Assert.IsTrue(covered.Cast<int>().All(count => count == 1), $"scale {scale}");
                foreach (var piece in metal)
                {
                    Assert.IsTrue(piece.Left >= 0 && piece.Top >= 0 && piece.Right <= width && piece.Bottom <= height && piece.Right - piece.Left >= 1 && piece.Bottom - piece.Top >= 1, $"scale {scale}: {piece}");
                    if (piece.Place.Right == layout.Ring.Left) Assert.IsTrue(piece.Right <= 3 * width / 40.0 && piece.Right == Math.Floor(piece.Right));
                    if (piece.Place.Left == layout.Ring.Right) Assert.IsTrue(piece.Left >= 37 * width / 40.0 && piece.Left == Math.Floor(piece.Left));
                }
            }
    }

    [TestMethod]
    public void A_bar_has_three_rows_and_fills_by_its_units()
    {
        var bar = FollowerFramePixels.At(2.4).HealthBar;
        CollectionAssert.AreEqual(new[] { (93, 95), (95, 98), (98, 100) }, Enumerable.Range(0, 3).Select(row => FollowerFramePixels.BarRow(bar, row, 34)).Select(row => (row.Top, row.Bottom)).ToArray());
        Assert.AreEqual(80, FollowerFramePixels.BarRow(bar, 0, 34).Width);
        Assert.AreEqual(40, FollowerFramePixels.BarRow(bar, 0, 17).Width);
        Assert.AreEqual(0, FollowerFramePixels.BarRow(bar, 0, 0).Width);
        Assert.AreEqual(80, FollowerFramePixels.BarRow(bar, 0, 99).Width);
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(double.NaN)]
    public void A_scale_that_is_no_size_is_refused(double scale) => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FollowerFramePixels.At(scale));
}
