using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-UI-3370 (ledger IW48): the frame a window button shows in each state.
[TestClass]
public sealed class AreaArtButtonFramesTests
{
    [TestMethod]
    // held, over, anyHeld -> three-frame art, two-frame art, one-frame art
    [DataRow(false, false, false, 0, 0, 0)] // at rest
    [DataRow(false, true, false, 2, 0, 0)]  // under the pointer (two frames wrap to the first)
    [DataRow(true, true, true, 1, 1, 0)]    // held with the pointer on it
    [DataRow(true, false, true, 0, 0, 0)]   // held, the pointer moved off
    [DataRow(false, true, true, 0, 0, 0)]   // another button is held: no hover
    public void PushButtonFrameByState(bool held, bool over, bool anyHeld, int three, int two, int one)
    {
        Assert.AreEqual(three, AreaArtButtonFrames.Push(3, held, over, anyHeld));
        Assert.AreEqual(two, AreaArtButtonFrames.Push(2, held, over, anyHeld));
        Assert.AreEqual(one, AreaArtButtonFrames.Push(1, held, over, anyHeld));
    }

    [TestMethod]
    public void RadioButtonShowsItsSecondFrameWhileChosen()
    {
        Assert.AreEqual(1, AreaArtButtonFrames.Radio(2, chosen: true));
        Assert.AreEqual(0, AreaArtButtonFrames.Radio(2, chosen: false));
        Assert.AreEqual(0, AreaArtButtonFrames.Radio(1, chosen: true));
        Assert.AreEqual(0, AreaArtButtonFrames.Radio(0, chosen: true));
    }

    [TestMethod]
    public void TheWindowsButtonArtsAreListed() =>
        CollectionAssert.AreEquivalent(new[] { 340, 338, 339, 757, 758, 808, 676, 677 }, AreaArtButtonFrames.ButtonArts.ToArray());
}
