using Arcanum.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-5598 (0x580B10, ledger ALP16): the press records of a held button on a scroll bar's track, on the schemes page's bar (209, 60), 17 × 255.</summary>
[TestClass]
public sealed class AreaScrollTrackHoldTests
{
    private const int X = 215;

    private static AreaSheetScrollBar Bar(int maximum, int value = 0) => new(209, 60, 17, 255, 0, maximum, 1, value, new(11, 15, 11, 14), (23, 66, 177, 240));

    private static List<int> Hold(AreaSheetScrollBar bar, int y, int records, bool turnsBack)
    {
        var hold = new AreaScrollTrackHold();
        var values = new List<int>();
        for (var k = 0; k < records; k++) { Assert.IsTrue(hold.Record(bar, X, y, first: k == 0, turnsBack)); values.Add(bar.Value); }
        return values;
    }

    /// <summary>A pointer place the pages jump over: between the thumbs of 5 and 10 of 44.</summary>
    private static int Between(int maximum, int low, int high)
    {
        var y = (Bar(maximum, low).ThumbBottom + Bar(maximum, high).ThumbTop) / 2;
        Assert.IsTrue(y > Bar(maximum, low).ThumbBottom && y < Bar(maximum, high).ThumbTop);
        return y;
    }

    [TestMethod]
    public void APagePassingThePointerTurnsBackInOriginalAndStopsInSteamwoven()
    {
        var y = Between(44, 5, 10);
        CollectionAssert.AreEqual(new[] { 5, 10, 5, 10, 5 }, Hold(Bar(44), y, 5, turnsBack: true));
        CollectionAssert.AreEqual(new[] { 5, 10, 10, 10, 10 }, Hold(Bar(44), y, 5, turnsBack: false));
        // Upwards from the end alike.
        CollectionAssert.AreEqual(new[] { 10, 5, 10, 5 }, Hold(Bar(44, 15), y, 4, turnsBack: true));
        CollectionAssert.AreEqual(new[] { 10, 5, 5, 5 }, Hold(Bar(44, 15), y, 4, turnsBack: false));
    }

    [TestMethod]
    public void AStoppedTrackStaysStoppedUntilTheReleaseButItsThumbIsGrabbed()
    {
        var bar = Bar(44);
        var hold = new AreaScrollTrackHold();
        var y = Between(44, 5, 10);
        for (var k = 0; k < 3; k++) hold.Record(bar, X, y, first: k == 0, turnsBack: false);
        Assert.IsTrue(hold.Record(bar, X, 280, first: false, turnsBack: false));
        Assert.AreEqual(10, bar.Value, "below the thumb again: still stopped");
        Assert.IsTrue(hold.Record(bar, X, bar.ThumbTop + 3, first: false, turnsBack: false));
        Assert.IsTrue(bar.Dragging);
    }

    [TestMethod]
    public void AThumbThatReachesThePointerIsGrabbedInBothModes()
    {
        foreach (var turnsBack in new[] { false, true })
        {
            var bar = Bar(44);
            var y = Bar(44, 10).ThumbTop + 3;
            CollectionAssert.AreEqual(new[] { 5, 10 }, Hold(bar, y, 2, turnsBack));
            Assert.IsFalse(bar.Dragging);
            var hold = new AreaScrollTrackHold();
            Assert.IsTrue(hold.Record(bar, X, y, first: false, turnsBack));
            Assert.IsTrue(bar.Dragging, "the next repeat grabs the thumb");
            Assert.IsTrue(hold.Record(bar, X, 300, first: false, turnsBack));
            Assert.AreEqual(10, bar.Value, "a repeat during the drag does nothing");
        }
    }

    [TestMethod]
    public void ALongListAlwaysLandsUnderThePointer()
    {
        // A container's range of 88: a page is shorter than the thumb's twelve pixels and its edges, so no place is passed.
        foreach (var turnsBack in new[] { false, true })
            for (var y = 76; y <= 300; y++)
            {
                var bar = Bar(88);
                var hold = new AreaScrollTrackHold();
                for (var k = 0; k < 30 && !bar.Dragging; k++) if (!hold.Record(bar, X, y, first: k == 0, turnsBack)) break;
                Assert.IsTrue(bar.Dragging, $"y={y} turnsBack={turnsBack}");
            }
    }

    [TestMethod]
    public void ANewPressPagesEitherWayAndAPointOffTheTrackIsNotTaken()
    {
        var y = Between(44, 5, 10);
        var bar = Bar(44);
        var hold = new AreaScrollTrackHold();
        foreach (var expected in new[] { 5, 10, 5, 10 })
        {
            hold.Record(bar, X, y, first: true, turnsBack: false);
            Assert.AreEqual(expected, bar.Value, "each press is answered as in the original");
        }
        Assert.IsFalse(hold.Record(bar, 100, y, first: false, turnsBack: false));
        Assert.IsFalse(hold.Record(bar, X, 62, first: false, turnsBack: false), "the arrow is a button, not the track");
    }
}
