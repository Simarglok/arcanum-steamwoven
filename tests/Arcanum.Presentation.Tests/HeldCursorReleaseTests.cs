using Arcanum.Presentation.Hud;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class HeldCursorReleaseTests
{
    [TestMethod]
    [DataRow(true, false, true, true, false, HeldCursorReleaseKind.PutBack, DisplayName = "coins, left, beside the slots")]
    [DataRow(true, false, true, true, true, HeldCursorReleaseKind.PutBack, DisplayName = "coins, left, on a slot: the type is tested first")]
    [DataRow(true, false, false, true, false, HeldCursorReleaseKind.PutBack, DisplayName = "coins, right, over the bar")]
    [DataRow(true, false, true, false, false, HeldCursorReleaseKind.PutBack, DisplayName = "coins, left, over the world after a press that threw nothing")]
    [DataRow(false, true, true, true, true, HeldCursorReleaseKind.PutBack, DisplayName = "a second of its kind, left, on a slot")]
    [DataRow(false, true, false, true, true, HeldCursorReleaseKind.PutBack, DisplayName = "a second of its kind, right, on a slot")]
    [DataRow(false, true, true, true, false, HeldCursorReleaseKind.PutBack, DisplayName = "a second of its kind, left, beside the slots")]
    [DataRow(false, true, true, false, false, HeldCursorReleaseKind.PutBack, DisplayName = "a second of its kind, left, over the world")]
    [DataRow(false, true, false, false, false, HeldCursorReleaseKind.PutBack, DisplayName = "a second of its kind, right, over the world")]
    [DataRow(false, false, true, true, true, HeldCursorReleaseKind.Put, DisplayName = "an item, left, on a slot")]
    [DataRow(false, false, false, true, true, HeldCursorReleaseKind.Put, DisplayName = "an item, right, on a slot")]
    [DataRow(false, false, false, true, false, HeldCursorReleaseKind.PutBack, DisplayName = "an item, right, beside the slots")]
    [DataRow(false, false, true, true, false, HeldCursorReleaseKind.Drag, DisplayName = "an item, left, beside the slots")]
    [DataRow(false, false, true, false, false, HeldCursorReleaseKind.Drag, DisplayName = "an item, left, over the world")]
    [DataRow(false, false, false, false, false, HeldCursorReleaseKind.None, DisplayName = "right, over the world: the world's own put back")]
    public void ARelease(bool counted, bool twin, bool left, bool overBar, bool overSlot, HeldCursorReleaseKind expected) =>
        Assert.AreEqual(expected, HeldCursorRelease.Decide(counted, twin, left, overBar, overSlot, clicked: false, otherTurn: false));

    [TestMethod]
    public void OnAnotherCrittersTurnOnlyAClickOnASlotCounts()
    {
        static HeldCursorReleaseKind Then(bool counted, bool twin, bool left, bool overSlot, bool clicked) => HeldCursorRelease.Decide(counted, twin, left, true, overSlot, clicked, otherTurn: true);
        Assert.AreEqual(HeldCursorReleaseKind.PutBack, Then(true, false, true, true, true), "coins");
        Assert.AreEqual(HeldCursorReleaseKind.PutBack, Then(false, true, true, true, true), "a second of its kind");
        Assert.AreEqual(HeldCursorReleaseKind.Put, Then(false, false, true, true, true), "0x57DC60 comes before the turn test");
        Assert.AreEqual(HeldCursorReleaseKind.None, Then(true, false, true, true, false), "pressed elsewhere");
        Assert.AreEqual(HeldCursorReleaseKind.None, Then(true, false, false, true, false), "the right button");
        Assert.AreEqual(HeldCursorReleaseKind.None, Then(false, false, true, false, false));
        Assert.AreEqual(HeldCursorReleaseKind.None, Then(false, false, false, false, false));
    }
}
