using Arcanum.Data.Area;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>A see-through wall under a faded roof is not drawn (0x43B390, ledger R6486-1): by rotation, by the state of the roof over its own tile and by its fade.</summary>
[TestClass]
public sealed class AreaRoofWallsTests
{
    private static readonly AreaSectorKey Sector = new("s", 1, 0);

    private static AreaObjectKey Key(int index) => new("s", 1, default, null, index, 0, "id" + index, 0);
    private static AreaWallPiece Wall(int index, long x, long y, int rotation, bool locked = false) => new(Key(index), x, y, rotation, locked);

    // One centre roof piece (8) over the tiles 64..67 on both axes.
    private static AreaRoofGrid Grid(bool fill = false, bool fade = false)
    {
        var raw = (10u << 28) | (8u << 14) | (fill ? 0x2000u : 0) | (fade ? 0x1000u : 0);
        return new AreaRoofGrid([new AreaRoofRecord(Sector, 0, 64, 64, raw, 8, fill, fade, new(AreaSourceKind.Terrain, Sector, 4096, string.Empty, AreaLayerKind.Roof))]);
    }

    private static AreaWallCheckState State(params (AreaWallPiece Wall, AreaWallFade Fade)[] fades) => new(64, 64, AreaWallRegions.LowY,
        fades.Where(f => !f.Wall.FadeDisallowed).ToDictionary(f => f.Wall.Key, f => f.Fade), true, 0, fades.Select(f => f.Wall.Key).ToHashSet());

    [TestMethod]
    [DataRow(0, true)]
    [DataRow(1, true)]
    [DataRow(2, false)]
    [DataRow(3, false)]
    [DataRow(4, false)]
    [DataRow(5, false)]
    [DataRow(6, true)]
    [DataRow(7, true)]
    public void A_faded_wall_under_a_faded_roof_is_left_out_by_its_rotation(int rotation, bool leftOut)
    {
        var wall = Wall(1, 65, 66, rotation);
        foreach (var fade in new[] { AreaWallFade.Left, AreaWallFade.Right, AreaWallFade.Both })
        {
            Assert.AreEqual(leftOut, AreaRoofWalls.IsLeftOut(wall, fade, Grid(fade: true)), $"faded roof, {fade}");
            Assert.IsFalse(AreaRoofWalls.IsLeftOut(wall, fade, Grid()), "a roof that is not faded");
            Assert.IsFalse(AreaRoofWalls.IsLeftOut(wall, fade, Grid(fill: true, fade: true)), "a filled roof");
            Assert.IsFalse(AreaRoofWalls.IsLeftOut(wall with { X = 68 }, fade, Grid(fade: true)), "no roof over its own tile");
        }
        Assert.IsFalse(AreaRoofWalls.IsLeftOut(wall, AreaWallFade.None, Grid(fade: true)), "an opaque wall");
    }

    [TestMethod]
    public void The_wall_check_fades_the_roof_and_leaves_its_walls_out_until_it_lets_them_go()
    {
        AreaWallPiece front = Wall(1, 65, 66, 0), side = Wall(2, 66, 66, 2), far = Wall(3, 90, 66, 0);
        var grid = Grid();
        var walls = new AreaRoofWalls(grid, [front, side, far]);
        var state = State((front, AreaWallFade.Both), (side, AreaWallFade.Both), (far, AreaWallFade.Both));
        walls.Follow(state);
        Assert.IsTrue(grid.IsFaded(65, 66));
        CollectionAssert.AreEquivalent(new[] { front.Key }, walls.LeftOut.ToArray());
        var same = walls.LeftOut;
        walls.Follow(state with { Recalculated = false });
        Assert.AreSame(same, walls.LeftOut);
        walls.Follow(AreaWallCheckState.Empty);
        Assert.IsFalse(grid.IsFaded(65, 66));
        Assert.AreEqual(0, walls.LeftOut.Count);
    }

    [TestMethod]
    public void A_roof_the_player_walks_under_brings_its_faded_walls_back()
    {
        var wall = Wall(1, 65, 66, 7);
        var grid = Grid();
        var walls = new AreaRoofWalls(grid, [wall]);
        var state = State((wall, AreaWallFade.Left));
        walls.Follow(state);
        Assert.AreEqual(1, walls.LeftOut.Count);
        grid.Recalc(65, 65);
        walls.Follow(state);   // the same fades: only the roof changed
        Assert.AreEqual(0, walls.LeftOut.Count);
        grid.FillOff(65, 65);
        walls.Follow(state);
        Assert.AreEqual(1, walls.LeftOut.Count);
    }

    [TestMethod]
    public void A_wall_whose_flags_forbid_fading_fades_the_roof_and_stays_drawn()
    {
        AreaWallPiece locked = Wall(1, 65, 66, 0, locked: true), other = Wall(2, 66, 66, 1);
        var grid = Grid();
        var walls = new AreaRoofWalls(grid, [locked, other]);
        walls.Follow(State((locked, AreaWallFade.Both)));
        Assert.IsTrue(grid.IsFaded(66, 66));
        Assert.AreEqual(0, walls.LeftOut.Count);
    }
}
