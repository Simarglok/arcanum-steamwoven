using Arcanum.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class FrameIntervalStatsTests
{
    [TestMethod]
    public void PercentilesAndInvalidValues()
    {
        var s = new FrameIntervalStats();
        Assert.IsTrue(double.IsNaN(s.Percentile(.5)));
        for (var i = 1; i <= 100; i++) s.Add(i);
        s.Add(double.NaN); s.Add(-1); s.Add(0);
        Assert.AreEqual(100, s.Count); Assert.AreEqual(3, s.Dropped);
        Assert.AreEqual(50, s.Percentile(.5)); Assert.AreEqual(95, s.Percentile(.95)); Assert.AreEqual(100, s.Max);
        Assert.AreEqual(1, s.Percentile(0));
    }

    [TestMethod]
    public void VblankGridSeparatesLimiterMixFromClockJitter()
    {
        var onGrid = new FrameIntervalStats();
        foreach (var ms in new[] { 16.67, 16.66, 22.22, 16.67, 11.11 }) onGrid.Add(ms);
        var h = onGrid.VblankHistogram(180);
        Assert.AreEqual(3, h[3]); Assert.AreEqual(1, h[4]); Assert.AreEqual(1, h[2]);
        Assert.IsTrue(onGrid.MaxGridError(180) < .05);
        var off = new FrameIntervalStats(); off.Add(14.0);
        Assert.IsTrue(off.MaxGridError(180) > 1);
        Assert.AreEqual(0, off.VblankHistogram(double.NaN).Count);
        var tiny = new FrameIntervalStats(); tiny.Add(1.0);
        Assert.AreEqual(1, tiny.VblankHistogram(180)[0]); Assert.IsTrue(tiny.MaxGridError(180) <= 1000.0 / 180 / 2 + 1e-9);
    }
}
