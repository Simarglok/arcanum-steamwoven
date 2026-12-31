using Arcanum.Data.Area;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>When the whole ring of the pad's target lies over the bodies. Invented pictures and keys, no original data.</summary>
[TestClass]
public sealed class PadRingCoverTests
{
    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, index.ToString("x64"), 100);

    [TestMethod]
    public void The_ring_goes_up_at_once_and_comes_down_after_the_target_stayed_in_view()
    {
        var (cover, hidden, asked) = (new PadRingCover(), false, 0);
        bool At(double now, int key = 1) => cover.Over(Key(key), now, _ => { asked++; return hidden; });
        Assert.IsFalse(At(10));
        hidden = true;
        Assert.IsFalse(At(10.05), "the answer is kept for a moment");
        Assert.AreEqual(1, asked);
        Assert.IsTrue(At(10.125));
        // The hero's walk uncovers him with every second answer.
        for (var step = 0; step < 40; step++) { hidden = step % 2 == 1; Assert.IsTrue(At(10.25 + step * .125), "step " + step); }
        hidden = false;
        Assert.IsTrue(At(15.5), "just after he came into view");
        Assert.IsFalse(At(15.75 + PadRingCover.Hold), "he stayed in view");
        hidden = true;
        Assert.IsTrue(At(17));
        hidden = false;
        Assert.IsFalse(At(17.01, 2), "another target begins anew, without a hold");
        hidden = true;
        Assert.IsFalse(cover.Over(null, 17.02, _ => true), "no target");
        Assert.IsTrue(At(17.03, 2), "asked at once after there was none");
        Assert.IsTrue(At(3, 2), "a clock that went back");
    }

    [TestMethod]
    public void A_picture_is_hidden_when_every_tried_point_of_it_is_covered()
    {
        var box = new PadScreenBox(100, 200, 140, 260);
        bool Hidden(Func<int, int, bool> opaque, Func<int, int, bool> covered, Func<int, int, bool>? roofed = null) => PadRingCover.Hidden(box, opaque, covered, roofed ?? ((_, _) => false));
        Assert.IsTrue(Hidden((_, _) => true, (_, _) => true));
        Assert.IsFalse(Hidden((_, _) => true, (_, _) => false));
        Assert.IsFalse(Hidden((_, _) => false, (_, _) => true), "a picture without a pixel");
        Assert.IsFalse(Hidden((_, _) => true, (x, _) => x < 135), "a strip at the right is seen, which only the close net finds");
        Assert.IsTrue(Hidden((x, _) => x < 135, (x, _) => x < 135), "the uncovered part is empty");
        Assert.IsTrue(Hidden((_, _) => true, (x, _) => x < 120 || x >= 120), "two bodies cover it together");
        Assert.IsFalse(PadRingCover.Hidden(new(5, 5, 5, 9), (_, _) => true, (_, _) => true, (_, _) => false), "nothing of it in the view");
        Assert.IsTrue(PadRingCover.Hidden(new(5, 5, 6, 6), (x, y) => (x, y) == (5, 5), (_, _) => true, (_, _) => false), "one pixel");
        Assert.IsTrue(Hidden((_, _) => true, (_, y) => y >= 230, (_, y) => y < 230), "a roof over the upper half, a wall before the lower one");
        Assert.IsFalse(Hidden((_, _) => true, (_, y) => y >= 240, (_, y) => y < 230), "a strip between them is seen");
        Assert.IsFalse(Hidden((_, _) => true, (_, _) => false, (_, _) => true), "a roof alone");
        Assert.IsFalse(Hidden((_, _) => true, (_, y) => y < 230, (_, _) => true), "a roof over all of him, and over what stands before him");
    }
}
