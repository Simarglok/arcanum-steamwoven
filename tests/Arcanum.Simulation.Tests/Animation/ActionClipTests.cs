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
}
