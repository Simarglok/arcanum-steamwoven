using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-COMBAT-1934 (0x4ADE00, ledger RA7, VC56): the line of fire of a cast starts at the pixel offset of its parent. The cast map asks its <see cref="AreaSpellCastMap.ParentOffset"/> hook
/// (the viewer wires the AI host's shooter offset) with the parent's id; with no hook, or no map, the line starts at the cell centre. Invented rows, no original data.
/// </summary>
[TestClass]
public sealed class AreaSpellCastMapParentOffsetTests
{
    private static AreaSpellCastMap Map(AreaAiHostRebindTests.Fixture f)
    {
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        return new AreaSpellCastMap(f.Session, 1, steps, [f.RowA, f.RowB], f.Combat, () => new CellCoord(58, 12),
            () => new AreaLineOfFire(steps, [f.RowA, f.RowB], new HashSet<AreaObjectKey>(), new Dictionary<CellCoord, AreaObjectRecord>(), _ => false, _ => false, _ => null));
    }

    // A living critter (the second invented row) stands on the cell (60, 12), straight between the parent on (60, 10) and the tile (60, 14): a live actor of the line map.
    private static readonly CellCoord Crate = new(60, 12);

    private static AreaSpellCastMap CrateCast(AreaAiHostRebindTests.Fixture f)
    {
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        return new AreaSpellCastMap(f.Session, 1, steps, [f.RowA, f.RowB], f.Combat, () => new CellCoord(58, 12),
            () => new AreaLineOfFire(steps, [f.RowA, f.RowB], new HashSet<AreaObjectKey>(), new Dictionary<CellCoord, AreaObjectRecord> { [Crate] = f.RowB }, _ => false, _ => false, _ => null));
    }

    // One tile to the +x side of the cell on the screen: the offset that moves the line's start past the crate (the projection of +x is (-40, 20)).
    private static readonly (int X, int Y) SideStep = (-40, 20);

    [TestMethod]
    public void A_parent_offset_moves_the_cast_line_past_the_blocker_that_the_cell_centre_line_hits()
    {
        using var f = AreaAiHostRebindTests.Open();
                var parent = new SpellObjectFacts(f.A, 16, new(60, 10), 0, 0);

        var unhooked = CrateCast(f).LineOfFire(parent, new(60, 14));
        Assert.IsNotNull(unhooked.Blocker, "from the cell centre the crate stands on the line");
        Assert.AreEqual(f.B, unhooked.Blocker.Id, "and it is the critter that blocks");

        var hooked = CrateCast(f);
        hooked.ParentOffset = _ => SideStep;
        var shifted = hooked.LineOfFire(parent, new(60, 14));
        Assert.IsNull(shifted.Blocker, "a line that starts one tile to the side passes the crate");

        var zero = CrateCast(f);
        zero.ParentOffset = _ => (0, 0);
        Assert.AreEqual(unhooked, zero.LineOfFire(parent, new(60, 14)), "a hook that answers (0, 0) is the line without a hook");
    }

    [TestMethod]
    public void A_parent_offset_can_also_move_the_line_onto_a_blocker_the_cell_centre_line_passes()
    {
        using var f = AreaAiHostRebindTests.Open();
                var parent = new SpellObjectFacts(f.A, 16, new(61, 10), 0, 0);
        var plain = CrateCast(f).LineOfFire(parent, new(61, 14));
        Assert.IsNull(plain.Blocker, "from the centre of the cell beside it the line passes the crate");
        var hooked = CrateCast(f);
        hooked.ParentOffset = _ => (40, -20);
        Assert.IsNotNull(hooked.LineOfFire(parent, new(61, 14)).Blocker, "a start one tile toward the critter (the projection of -x is (40, -20)) hits it");
    }

    [TestMethod]
    public void The_cast_line_asks_the_parent_offset_with_the_parents_id()
    {
        using var f = AreaAiHostRebindTests.Open();
        var map = Map(f);
        var asked = new List<string>();
        map.ParentOffset = id => { asked.Add(id); return (-40, 20); };
        var parent = new SpellObjectFacts(f.A, 16, new(60, 10), 0, 0);
        var line = map.LineOfFire(parent, new(60, 14));
        CollectionAssert.AreEqual(new[] { f.A }, asked);
        Assert.IsNull(line.Blocker);
    }

    [TestMethod]
    public void The_cast_line_without_a_hook_starts_at_the_cell_centre()
    {
        using var f = AreaAiHostRebindTests.Open();
        var map = Map(f);
        var parent = new SpellObjectFacts(f.A, 16, new(60, 10), 0, 0);
        var line = map.LineOfFire(parent, new(60, 14));
        Assert.IsNull(line.Blocker);
        Assert.IsNull(map.ParentOffset);
    }
}
