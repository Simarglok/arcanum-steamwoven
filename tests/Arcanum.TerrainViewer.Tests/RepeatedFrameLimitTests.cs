using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>One slow frame passes, a drawing that is slow each time does not, and the log names every time measured (ARC-DEV-6300).</summary>
[TestClass]
public sealed class RepeatedFrameLimitTests
{
    private static async Task<(RepeatedFrameLimit.Result Result, int Repeats)> Measure(double first, double again)
    {
        var repeats = 0;
        var result = await RepeatedFrameLimit.MeasureAsync(() => Task.FromResult(first), () => { repeats++; return Task.FromResult(again); }, 750);
        return (result, repeats);
    }

    [TestMethod]
    public async Task One_slow_frame_is_measured_again_and_passes()
    {
        var (result, repeats) = await Measure(1011, 8.2);
        Assert.IsTrue(result.Within);
        Assert.AreEqual(1, repeats);
        Assert.AreEqual("first=1011.0 ms again=8.2 ms limit=750 ms", result.Times);
    }

    [TestMethod]
    [DataRow(900.0, 810.0)]
    [DataRow(750.0, 750.0)]
    [DataRow(900.0, double.NaN)]
    public async Task A_drawing_that_is_slow_again_fails(double first, double again)
    {
        var (result, repeats) = await Measure(first, again);
        Assert.IsFalse(result.Within);
        Assert.AreEqual(1, repeats);
        StringAssert.Contains(result.Times, " again=");
    }

    [TestMethod]
    public async Task A_frame_within_the_limit_is_not_repeated()
    {
        var (result, repeats) = await Measure(8.2, 5000);
        Assert.IsTrue(result.Within);
        Assert.AreEqual(0, repeats);
        Assert.AreEqual("first=8.2 ms limit=750 ms", result.Times);
    }
}
