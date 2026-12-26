using Arcanum.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests;

[TestClass]
public sealed class RealDataPinsTests
{
    [TestMethod]
    public void Equal_lines_differ_nowhere_and_comments_are_ignored() =>
        Assert.AreEqual(0, RealDataPins.Differences(["# source", "a|1", "b|2"], ["a|1", "b|2"]).Count);

    [TestMethod]
    public void Every_changed_new_and_lost_key_is_reported() =>
        CollectionAssert.AreEqual(new[] { "pinned:   a|1\nmeasured: a|3", "not pinned: c|4", "not measured: b|2" },
            RealDataPins.Differences(["a|1", "b|2"], ["a|3", "c|4"]).ToArray());

    [TestMethod]
    public void A_file_with_the_markers_of_a_merge_conflict_is_named_as_one()
    {
        Assert.IsTrue(RealDataPins.HoldsConflict(["# source", "<<<<<<< ours", "a|1", "=======", "a|2", ">>>>>>> theirs"]));
        Assert.IsFalse(RealDataPins.HoldsConflict(["# source", "a|1"]));
    }
}
