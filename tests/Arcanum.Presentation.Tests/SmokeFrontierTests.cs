using Arcanum.TerrainViewer.Core;

namespace Arcanum.TerrainViewer.Tests;

[TestClass]
public sealed class SmokeFrontierTests
{
    [TestMethod]
    [DataRow("AREA_TRIGGER_NOT_VISIBLE", "AREA_TRIGGER_NOT_VISIBLE")]
    [DataRow("AREA_WALL_FADE_NOT_OBSERVED visible=6 changed=9 outside=0 unstable=7200", "AREA_WALL_FADE_NOT_OBSERVED")]
    [DataRow("AREA_USE_NOT_ACCEPTED transfer: refused", "AREA_USE_NOT_ACCEPTED")]
    [DataRow("AREA_FOO: detail", "AREA_FOO")]
    [DataRow("AREA_FOO/some/path", "InvalidOperationException")]
    [DataRow("Sequence contains no elements", "InvalidOperationException")]
    [DataRow("GRID_OBSERVATION_NONMONOTONIC", "InvalidOperationException")]
    [DataRow("", "InvalidOperationException")]
    public void TheFrontierIsTheLeadingAreaCodeAndNothingElse(string message, string expected) =>
        Assert.AreEqual(expected, SmokeFrontier.Of(message, "InvalidOperationException"));

    [TestMethod]
    public void AnOverlongCodeIsNotPrinted() =>
        Assert.AreEqual("X", SmokeFrontier.Of("AREA_" + new string('A', 200), "X"));
}
