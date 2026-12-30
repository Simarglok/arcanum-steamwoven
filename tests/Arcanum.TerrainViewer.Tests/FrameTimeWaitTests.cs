using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>Slow frames do not end a wait for a timer on frame time, a stopped timer does, and so does the wall clock in the end (ARC-DEV-6666).</summary>
[TestClass]
public sealed class FrameTimeWaitTests
{
    // A timer of `timerMs` waited for with frames that take `wallMs` and give the game `frameMs`; null: the timer stands still.
    private static (bool Came, FrameTimeWait Wait, double Wall) Run(double? timerMs, double limitMs, double wallMs, double frameMs)
    {
        var wait = new FrameTimeWait(limitMs); double wall = 0;
        while (timerMs is not { } timer || wait.FrameMs < timer)
        {
            if (!wait.MayGoOn(wall)) return (false, wait, wall);
            wall += wallMs; wait.Frame(frameMs);
        }
        return (true, wait, wall);
    }

    [TestMethod]
    [DataRow(2000.0, 4000.0)]
    [DataRow(5000.0, 8000.0)]
    public void Slow_frames_whose_time_the_engine_shortens_do_not_end_the_wait(double timer, double limit)
    {
        var (came, _, wall) = Run(timer, limit, 1500, 133.3);
        Assert.IsTrue(came);
        Assert.IsTrue(wall > limit, "the wall clock alone would have ended it");
    }

    [TestMethod]
    [DataRow(5.0, 5.0)]
    [DataRow(300.0, 133.3)]
    public void A_timer_that_stands_still_ends_the_wait_at_the_limit(double wallMs, double frameMs)
    {
        var (came, wait, _) = Run(null, 4000, wallMs, frameMs);
        Assert.IsFalse(came);
        Assert.IsTrue(wait.FrameMs >= 4000 && wait.FrameMs < 4000 + frameMs);
    }

    [TestMethod]
    public void Frames_that_bring_no_time_end_at_the_wall_clock()
    {
        var (came, wait, wall) = Run(2000, 4000, 1000, 0);
        Assert.IsFalse(came);
        Assert.AreEqual(FrameTimeWait.GiveUpMs, wall);
        Assert.AreEqual("120 frames, 0 ms of frame time, 120000 ms on the wall clock", wait.Passed(wall));
    }
}
