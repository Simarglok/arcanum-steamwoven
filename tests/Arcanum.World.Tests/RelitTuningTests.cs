using Arcanum.Data.Lighting;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-RENDER-2208: the numbers of the relit look by surface kind and light source kind.
[TestClass]
public sealed class RelitTuningTests
{
    private static RelitTuning Read(params (string Name, string Value)[] values) =>
        RelitTuning.FromEnvironment(RelitTuning.Shipped, name => values.Where(v => v.Name == name).Select(v => v.Value).FirstOrDefault() ?? "");

    [TestMethod]
    public void The_shipped_numbers_add_little_light_and_stay_inside_the_chunk_apron()
    {
        var shipped = RelitTuning.Shipped;
        foreach (var kind in Enum.GetValues<RelitSurfaceKind>())
        {
            var surface = shipped.Of(kind);
            Assert.IsTrue(surface.Reach is >= 1 and <= RelitSurface.MaxReach, kind.ToString());
            Assert.IsTrue(surface.Light < 1f, "the original light says where it is bright: " + kind);
        }
        Assert.IsTrue(shipped.Of(RelitSurfaceKind.None).Dark);
        Assert.IsTrue(shipped.Roof.Dark, "a roof keeps the outdoor light alone");
        Assert.IsTrue(shipped.Cap > 1f && shipped.Floor is > 0f and < 1f);
    }

    [TestMethod]
    public void Each_group_of_a_look_changes_only_its_own_numbers()
    {
        var shipped = RelitTuning.Shipped;
        foreach (var look in new[] { RelitLook.Softer, RelitLook.Brighter })
        {
            var ground = RelitTuning.For(look, RelitLook.OriginalLike, RelitLook.OriginalLike);
            Assert.AreNotEqual(shipped.Ground, ground.Ground);
            Assert.AreEqual(shipped, ground with { Ground = shipped.Ground });
            var objects = RelitTuning.For(RelitLook.OriginalLike, look, RelitLook.OriginalLike);
            Assert.AreNotEqual(shipped.Wall, objects.Wall);
            Assert.AreEqual(look != RelitLook.Brighter, objects.Roof.Dark, "only the brighter look lights the roofs");
            Assert.AreEqual(shipped, objects with { Wall = shipped.Wall, Scenery = shipped.Scenery, Item = shipped.Item, Roof = shipped.Roof });
            var people = RelitTuning.For(RelitLook.OriginalLike, RelitLook.OriginalLike, look);
            Assert.AreNotEqual(shipped.Critter, people.Critter);
            Assert.AreEqual(shipped, people with { Critter = shipped.Critter, Fire = shipped.Fire, Lamp = shipped.Lamp, Magic = shipped.Magic, Room = shipped.Room, Glow = shipped.Glow });
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RelitTuning.For((RelitLook)3, default, default));
    }

    [TestMethod]
    public void A_drawn_command_has_the_surface_kind_of_its_art_class()
    {
        Assert.AreEqual(RelitSurfaceKind.Ground, RelitTuning.KindOf(true, 0));
        foreach (var (art, kind) in new[] { (1, RelitSurfaceKind.Wall), (3, RelitSurfaceKind.Wall), (4, RelitSurfaceKind.Scenery), (7, RelitSurfaceKind.Scenery), (14, RelitSurfaceKind.Scenery),
            (6, RelitSurfaceKind.Item), (2, RelitSurfaceKind.Critter), (12, RelitSurfaceKind.Critter), (13, RelitSurfaceKind.Critter) })
            Assert.AreEqual(kind, RelitTuning.KindOf(false, art), art.ToString());
    }

    [TestMethod]
    public void The_environment_changes_single_numbers()
    {
        Assert.AreEqual(RelitTuning.Shipped, Read());
        var changed = Read(("ARC_RELIGHT_WALL", "0.5,2,0.25,0,1"), ("ARC_RELIGHT_FIRE", "1.5"), ("ARC_RELIGHT_CAP", "3"));
        Assert.AreEqual(RelitTuning.Shipped with { Wall = new(.5f, 2f, .25f, 0f, 1), Fire = 1.5f, Cap = 3f }, changed);
        Assert.AreEqual(1.5f, changed.Of(LightSourceKind.Fire));
        Assert.AreEqual(1f, Read(("ARC_RELIGHT_FLOOR", "3")).Floor, "a share of the original's brightness");
    }

    [TestMethod]
    [DataRow("1,1,1,1")]
    [DataRow("1,1,1,1,0")]
    [DataRow("1,1,1,1,3")]
    [DataRow("-1,1,1,1,1")]
    [DataRow("9,1,1,1,1")]
    [DataRow("NaN,1,1,1,1")]
    [DataRow("1,x,1,1,1")]
    public void A_surface_that_is_not_whole_or_out_of_range_is_left_out(string text)
    {
        Assert.IsFalse(RelitTuning.TryParse(text, out _));
        Assert.AreEqual(RelitTuning.Shipped, Read(("ARC_RELIGHT_GROUND", text), ("ARC_RELIGHT_LAMP", "-2"), ("ARC_RELIGHT_ROOM", "much")));
    }
}
