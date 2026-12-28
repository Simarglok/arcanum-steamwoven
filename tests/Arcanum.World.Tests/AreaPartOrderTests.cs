using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The eye candy parts among the bodies in the ranges of the object draw 0x43B390 (ledger R6433-1 to R6433-4). The order has no rule mode: both use it.</summary>
[TestClass]
public sealed class AreaPartOrderTests
{
    private static AreaObjectKey Key(string name) => new(name, 1, AreaSourceKind.Mobile, null, 0, 0, name, 0);
    private static AreaDrawCommand Command(string? name, int phase, int mapY, int mapX = 0, int first = 0, int second = 0) =>
        new(default, default!, name is null ? null : Key(name), default, default, false, false, phase, mapX, mapY, first, second, 255, false);
    private static AreaDrawCommand Part(string name, AreaPartPlace place, AreaDrawCommand owner) => owner with { Identity = Key(name), Phase = 4, Place = place, PartOwner = owner.Identity };
    private static string Names(IEnumerable<AreaDrawCommand> commands) => string.Join(' ', commands.Select(c => c.Identity?.SourceSha256 ?? "ground"));

    private static string Order(AreaDrawCommand[] bodies, params AreaDrawCommand[] parts)
    {
        var order = new AreaPartOrder([.. parts, .. bodies]);
        CollectionAssert.AreEqual(bodies, order.Bodies.ToArray());
        return Names(order.Arrange(bodies.Where(b => b.Phase < 4).OrderBy(b => b, Comparer<AreaDrawCommand>.Create(AreaScenePlan.ComparePlan)),
            [.. bodies.Where(b => b.Phase == 4).Order(Comparer<AreaDrawCommand>.Create(AreaScenePlan.CompareUpright))]));
    }

    [TestMethod]
    public void An_underlay_is_under_and_a_foreground_over_all_bodies_and_a_background_right_before_its_owner()
    {
        var owner = Command("owner", 4, 10);
        AreaDrawCommand[] bodies = [Command(null, 0, 0), Command(null, 1, 90), Command("thing", 3, 5), Command("low", 2, 80), Command("behind", 4, 9), owner, Command("ahead", 4, 11)];
        Assert.AreEqual("ground ground under low thing behind back owner ahead fore",
            Order(bodies, Part("fore", AreaPartPlace.OverAll, owner), Part("back", AreaPartPlace.BeforeOwner, owner), Part("under", AreaPartPlace.UnderAll, owner)));
    }

    [TestMethod]
    public void Bodies_of_one_tile_and_rank_keep_each_its_own_background()
    {
        var a = Command("a", 4, 10); var b = Command("b", 4, 10); var under = Command("lower", 4, 10, first: -1);
        Assert.AreEqual("lower backA1 backA2 a backB b", Order([under, a, b], Part("backB", AreaPartPlace.BeforeOwner, b), Part("backA1", AreaPartPlace.BeforeOwner, a), Part("backA2", AreaPartPlace.BeforeOwner, a)));
    }

    [TestMethod]
    public void The_background_of_a_flat_owner_is_over_all_flat_bodies_and_before_the_upright_ones_of_its_tile()
    {
        var corpse = AreaFlatBodies.LieFlat(Command("corpse", 4, 10, mapX: 5, first: 9, second: 9));
        AreaDrawCommand[] bodies = [corpse, Command("thing", 3, 20), Command("west", 4, 10, mapX: 4), Command("same", 4, 10, mapX: 5, first: -9, second: -9), Command("ahead", 4, 11)];
        Assert.AreEqual("under corpse thing west back same ahead fore",
            Order(bodies, Part("fore", AreaPartPlace.OverAll, corpse), Part("back", AreaPartPlace.BeforeOwner, corpse), Part("under", AreaPartPlace.UnderAll, corpse)));
    }

    [TestMethod]
    public void Parts_of_several_owners_follow_the_scan_of_the_view_and_an_owner_outside_the_view_leaves_its_background_at_its_ranks()
    {
        var far = Command("far", 4, 30); var near = Command("near", 4, 10); var gone = Command("gone", 4, 20);
        Assert.AreEqual("underNear underFar near backGone far foreNear foreFar", Order([far, near],
            Part("foreFar", AreaPartPlace.OverAll, far), Part("foreNear", AreaPartPlace.OverAll, near), Part("backGone", AreaPartPlace.BeforeOwner, gone),
            Part("underFar", AreaPartPlace.UnderAll, far), Part("underNear", AreaPartPlace.UnderAll, near)));
    }

    // Ledger R6439-1: the underlays are queued from place 0 up, the other two kinds from the highest place down, whatever order the parts are given in; the parts of one owner stay together.
    [TestMethod]
    public void Of_several_parts_of_one_owner_the_one_in_place_0_lies_on_top_and_its_underlay_lowest()
    {
        var owner = Command("owner", 4, 10); var twin = Command("twin", 4, 10) with { Identity = Key("twin") with { SourceIndex = 5 } };
        static AreaDrawCommand[] Of(AreaDrawCommand owner, string name, params int[] slots) => [.. slots.SelectMany(slot => new[] { ("fore", AreaPartPlace.OverAll), ("back", AreaPartPlace.BeforeOwner), ("under", AreaPartPlace.UnderAll) }
            .Select(p => Part($"{p.Item1}{name}{slot}", p.Item2, owner) with { PartSlot = slot }))];
        var expected = "underA0 underA1 underA2 underB0 underB1 backA2 backA1 backA0 owner backB1 backB0 twin foreA2 foreA1 foreA0 foreB1 foreB0";
        Assert.AreEqual(expected, Order([owner, twin], [.. Of(owner, "A", 0, 1, 2), .. Of(twin, "B", 0, 1)]));
        Assert.AreEqual(expected, Order([owner, twin], [.. Of(twin, "B", 1), .. Of(owner, "A", 1, 2), .. Of(twin, "B", 0), .. Of(owner, "A", 0)]));
    }

    [TestMethod]
    public void Without_parts_the_lists_stay_as_they_are()
    {
        AreaDrawCommand[] bodies = [Command("thing", 3, 5), Command("body", 4, 1)];
        var order = new AreaPartOrder(bodies);
        Assert.AreSame(bodies, order.Bodies);
        Assert.AreEqual("thing body", Names(order.Arrange([bodies[0]], [bodies[1]])));
        Assert.AreEqual("", Names(new AreaPartOrder(null).Arrange([], [])));
    }
}
