using Arcanum.Presentation.Hud;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class HeldCursorReleaseTests
{
    [TestMethod]
    [DataRow(true, true, true, false, HeldCursorReleaseKind.PutBack, DisplayName = "coins, left, beside the slots")]
    [DataRow(true, true, true, true, HeldCursorReleaseKind.PutBack, DisplayName = "coins, left, on a slot: the type is tested first")]
    [DataRow(true, false, true, false, HeldCursorReleaseKind.PutBack, DisplayName = "coins, right, over the bar")]
    [DataRow(false, false, true, true, HeldCursorReleaseKind.PutBack, DisplayName = "an item, right, over the bar")]
    [DataRow(false, true, true, false, HeldCursorReleaseKind.Drag, DisplayName = "an item, left, beside the slots")]
    [DataRow(false, true, false, false, HeldCursorReleaseKind.Drag, DisplayName = "an item, left, over the world")]
    [DataRow(false, true, true, true, HeldCursorReleaseKind.None, DisplayName = "an item, left, on a slot: the slot's own")]
    [DataRow(true, true, false, false, HeldCursorReleaseKind.None, DisplayName = "coins, left, over the world: the press threw them")]
    [DataRow(false, false, false, false, HeldCursorReleaseKind.None, DisplayName = "right, over the world: the world's own put back")]
    public void ARelease(bool counted, bool left, bool overBar, bool overSlot, HeldCursorReleaseKind expected) =>
        Assert.AreEqual(expected, HeldCursorRelease.Decide(counted, left, overBar, overSlot, otherTurn: false));

    [TestMethod]
    public void OnAnotherCrittersTurnOnlyCoinsOnASlotGoBack()
    {
        Assert.AreEqual(HeldCursorReleaseKind.PutBack, HeldCursorRelease.Decide(true, true, true, true, otherTurn: true));
        Assert.AreEqual(HeldCursorReleaseKind.None, HeldCursorRelease.Decide(true, false, true, true, otherTurn: true), "the right button");
        Assert.AreEqual(HeldCursorReleaseKind.None, HeldCursorRelease.Decide(true, true, true, false, otherTurn: true));
        Assert.AreEqual(HeldCursorReleaseKind.None, HeldCursorRelease.Decide(false, false, true, false, otherTurn: true));
        Assert.AreEqual(HeldCursorReleaseKind.None, HeldCursorRelease.Decide(false, true, true, false, otherTurn: true));
    }
}
