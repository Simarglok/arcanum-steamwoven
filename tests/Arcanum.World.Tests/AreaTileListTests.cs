using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The insert of an object into its tile's list (0x4F20A0, ledger SO2): each rule by itself. Invented objects.</summary>
[TestClass]
public sealed class AreaTileListTests
{
    private static AreaTileList.Place Upright(int type, int first, int second) => new(type, false, false, first, second);
    private static readonly AreaTileList.Place Flat = new(5, true, false, 0, 0), Front = new(3, true, true, 0, 0);

    private static string Order(params (char Name, AreaTileList.Place Place)[] arrivals) => string.Concat(AreaTileList.Ordered(arrivals, a => a.Place).Select(a => a.Name));

    [TestMethod]
    public void Flat_objects_come_first_in_the_order_of_their_coming_and_a_front_scenery_before_them()
    {
        Assert.AreEqual("bcad", Order(('a', Upright(16, -90, -90)), ('b', Flat), ('c', Flat), ('d', Upright(16, 0, 0))));
        Assert.AreEqual("dcab", Order(('a', Flat), ('b', Upright(2, 0, 0)), ('c', Front), ('d', Front)));
    }

    [TestMethod]
    public void Upright_objects_go_by_the_second_rank_then_the_first_and_equal_ones_by_their_coming()
    {
        Assert.AreEqual("cbad", Order(('a', Upright(2, 0, 5)), ('b', Upright(2, 9, 4)), ('c', Upright(2, 8, 4)), ('d', Upright(2, 0, 5))));
    }

    [TestMethod]
    public void A_wall_goes_before_a_portal_and_a_portal_right_after_a_wall_whatever_their_ranks()
    {
        Assert.AreEqual("wp", Order(('p', Upright(1, 0, -40)), ('w', Upright(0, 0, 0))));
        Assert.AreEqual("wqp", Order(('w', Upright(0, 0, 0)), ('p', Upright(1, 0, -40)), ('q', Upright(1, 0, 90))));
    }
}
