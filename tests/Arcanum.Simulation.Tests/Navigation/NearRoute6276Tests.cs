using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Navigation;

/// <summary>Where a whole walk near a standing object ends, segment after segment, by the range its goal asks for (ledgers R5879-1 and R6276-3).</summary>
[TestClass]
public sealed class NearRoute6276Tests
{
    private static (int Distance, int Segments) Walk(int distance, int range, bool endsBeside, bool wholeSegments)
    {
        var source = GridSource.Open(40, 9);
        CellCoord at = new(2, 4), target = new(2 + distance, 4);
        var segments = 0;
        for (; target.X - at.X > range; segments++)
            at = (NearRoute.Plan(source, at, target, new(range, StepsAside: true, endsBeside), wholeSegments) ?? throw new AssertFailedException($"no way from {target.X - at.X}"))
                .Take(OriginalPathRequest.ResultCap).Last();
        return (target.X - at.X, segments);
    }

    [TestMethod]
    [DataRow(2, 1, 2)]
    [DataRow(5, 1, 5)]
    public void A_follower_ends_beside_its_leader_in_Original_and_at_its_range_in_Steamwoven(int range, int least, int most)
    {
        foreach (var distance in Enumerable.Range(range + 3, 28 - range))
        {
            var original = Walk(distance, range, endsBeside: false, wholeSegments: true);
            Assert.AreEqual(((distance - range + 6) / 7, Math.Max(1, distance - 7 * original.Segments)), (original.Segments, original.Distance), $"distance {distance}");
            Assert.IsTrue(original.Distance >= least && original.Distance <= most);
            Assert.AreEqual(range, Walk(distance, range, endsBeside: false, wholeSegments: false).Distance, $"distance {distance}");
        }
    }

    // The use of an item (goal 39), of an item with a skill (40) and of a skill (33): range 1 and the run's flag 0x4000.
    [TestMethod]
    public void A_use_ends_next_to_its_target_in_both_modes()
    {
        foreach (var distance in Enumerable.Range(2, 28))
            foreach (var wholeSegments in new[] { true, false })
                Assert.AreEqual(1, Walk(distance, 1, endsBeside: true, wholeSegments).Distance, $"distance {distance}, {wholeSegments}");
    }
}
