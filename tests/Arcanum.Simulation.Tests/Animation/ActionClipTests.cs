using Arcanum.Simulation.Animation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Animation;

/// <summary>The clip of an action goal (0x42CB10, 0x42CC80; ledger R5753-8).</summary>
[TestClass]
public sealed class ActionClipTests
{
    [TestMethod]
    public void TheInstalledSkillArtActsAt994AndStandsAt1278()
    {
        var clip = ActionClip.Of(9, 8, 7);
        Assert.AreEqual((142, 994, 1278), (clip.PauseMs, clip.ActionMs, clip.WholeMs));
        Assert.AreEqual(8, clip.FrameAt(clip.ActionMs), "the action frame is shown when it acts");
        Assert.AreEqual(7, clip.FrameAt(clip.ActionMs - 1));
    }

    [TestMethod]
    public void TheFirstStepComesAtOnceAndTheLastFrameStays()
    {
        var clip = ActionClip.Of(9, 8, 7);
        CollectionAssert.AreEqual(new[] { 1, 1, 2, 8, 8, 8 }, new[] { 0L, 141, 142, 1136, 1278, 100_000 }.Select(clip.FrameAt).ToArray());
        Assert.AreEqual(1, clip.FrameAt(-5), "a clock that ran back shows the first frame");
    }

    [TestMethod]
    public void AHeaderWithoutARateAndAnArtOfOneFrameStillEnd()
    {
        Assert.AreEqual((100, 900), (ActionClip.Of(9, 8, 0).PauseMs, ActionClip.Of(9, 8, 0).WholeMs));
        Assert.AreEqual(1, ActionClip.Of(9, 8, 5000).PauseMs, "never 0: the goal would not wait");
        var one = ActionClip.Of(1, 0, 10);
        Assert.AreEqual((0, 100, 0), (one.FrameAt(50), one.WholeMs, one.ActionMs));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ActionClip.Of(0, 0, 10));
    }

    [TestMethod]
    public void ACastWithoutAMissileGoesOnFromItsActionFrameAtOnce()
    {
        // The usual ART of animation 14: 11 frames, action frame 4, 12 a second (ledger R6284-3).
        var clip = ActionClip.Of(11, 4, 12) with { GoesOnAtOnce = true };
        Assert.AreEqual((249, 830), (clip.ActionMs, clip.WholeMs));
        CollectionAssert.AreEqual(new[] { 3, 5, 5, 6, 10, 10 }, new[] { 248L, 249, 331, 332, 664, 829 }.Select(clip.FrameAt).ToArray());
        Assert.AreEqual(913, (clip with { GoesOnAtOnce = false }).WholeMs);
        foreach (var action in new[] { 0, 11 })
        {
            var never = ActionClip.Of(11, action, 12) with { GoesOnAtOnce = true };
            Assert.IsFalse(never.ReachesActionFrame);
            Assert.AreEqual((1, 913), (never.FrameAt(0), never.WholeMs));
        }
    }
}
