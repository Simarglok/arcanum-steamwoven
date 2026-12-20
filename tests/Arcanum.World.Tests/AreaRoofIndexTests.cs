using Arcanum.Data.Area;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-RENDER-3458: the roof cover's lookups built on the load worker equal the five expressions the viewer used to run at the window swap (invented rows, no original data).
[TestClass]
public sealed class AreaRoofIndexTests
{
    private static readonly AreaSectorCoordinate Sector = new(32, 31);

    private static AreaObjectRecord Object(int index, long? x, long? y) =>
        new(new(new string('a', 64), 79, AreaSourceKind.Static, Sector.Packed, index, index * 10, new string((char)('b' + index), 64), 10), 119, 1, 4000,
            "", "", "", "", AreaScope.Core, null, x, y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    private static AreaTerrainRecord Tile(long x, long y, uint art, AreaScope scope = AreaScope.Core) =>
        new(new(AreaSourceKind.Static, new(new string('a', 64), 5051, Sector.Packed), 0, ""), (int)(x & 63), (int)(y & 63), x, y, art, art, scope,
            new(AreaSourceKind.Static, new(new string('a', 64), 5051, Sector.Packed), 0, ""));

    private static AreaSnapshot Snapshot(AreaObjectRecord[] objects, AreaTerrainRecord[] terrain)
    {
        var key = new AreaInputKey(AreaSourceRole.Module);
        var record = new AreaSectorRecord(new(new string('a', 64), 5051, Sector.Packed), Sector, AreaScope.Core, true, 0, 2, 0, 1, 0xAA0003, 0, [], [], null, null);
        var plan = new AreaSourcePlan(5078, 79, Sector, 2, "maps/test", [new AreaInputIdentity(key, 1, new string('a', 64))], []);
        return new AreaSnapshot(new object(), 1, plan, [record], terrain, objects, [], new AreaReconciliation(1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), []);
    }

    private static (AreaScenePlan Plan, AreaObjectRecord[] Objects) Fixture()
    {
        var (plan, a, b, _, _) = AreaCompositionFixture.Create(AreaCompositionFixture.Cases[0]);
        return (plan, [a, b, Object(10, 10, 20), Object(11, 10, 20), Object(12, 11, 20), Object(13, null, null)]);
    }

    [TestMethod]
    public void Build_gives_the_lookups_the_viewer_built_before()
    {
        var (plan, objects) = Fixture();
        var terrain = new[] { Tile(10, 20, 0x100), Tile(11, 20, 0x2000000), Tile(12, 20, 7, AreaScope.Context) };
        var snapshot = Snapshot(objects, terrain);

        var index = AreaRoofIndex.Build(snapshot, plan);

        // The viewer's former expressions, character for character.
        var draws = plan.Roofs.ToDictionary(roof => (roof.Roof.BlockX >> 2, roof.Roof.BlockY >> 2));
        var tileCommands = plan.Commands.Where(command => command.Identity is null).GroupBy(command => ((long)command.MapX, (long)command.MapY))
            .ToDictionary(group => group.Key, group => group.ToArray());
        var bodies = snapshot.Objects.Where(row => row.WorldX is not null && row.WorldY is not null)
            .GroupBy(row => (row.WorldX!.Value, row.WorldY!.Value)).ToDictionary(group => group.Key, group => group.Select(row => row.Key).ToArray());
        var tileArt = snapshot.Terrain.Where(tile => tile.Scope == AreaScope.Core).ToDictionary(tile => (tile.WorldX, tile.WorldY), tile => tile.RawArt);
        var rows = snapshot.Objects.ToDictionary(row => row.Key);

        Assert.AreEqual(draws.Count, index.Draws.Count);
        CollectionAssert.AreEquivalent(tileCommands.Keys.ToArray(), index.TileCommands.Keys.ToArray());
        foreach (var (key, commands) in tileCommands) CollectionAssert.AreEqual(commands, index.TileCommands[key]);
        CollectionAssert.AreEquivalent(bodies.Keys.ToArray(), index.Bodies.Keys.ToArray());
        foreach (var (key, keys) in bodies) CollectionAssert.AreEqual(keys, index.Bodies[key]);
        CollectionAssert.AreEquivalent(tileArt.Keys.ToArray(), index.TileArt.Keys.ToArray());
        CollectionAssert.AreEquivalent(rows.Keys.ToArray(), index.Objects.Keys.ToArray());
        Assert.AreEqual(2, index.Bodies[(10, 20)].Length);
        Assert.AreEqual(2, index.TileArt.Count);
        Assert.AreEqual(objects.Length, index.Objects.Count);
        Assert.IsFalse(index.Bodies.Values.SelectMany(keys => keys).Contains(objects[^1].Key));
    }

    [TestMethod]
    public void A_copy_of_the_plan_with_a_moved_spawn_gives_the_same_lookups()
    {
        var (plan, objects) = Fixture();
        var snapshot = Snapshot(objects, [Tile(10, 20, 0x100)]);

        var a = AreaRoofIndex.Build(snapshot, plan); var b = AreaRoofIndex.Build(snapshot, plan.WithSpawn(new(3, 4)));

        CollectionAssert.AreEquivalent(a.TileCommands.Keys.ToArray(), b.TileCommands.Keys.ToArray());
        CollectionAssert.AreEquivalent(a.Bodies.Keys.ToArray(), b.Bodies.Keys.ToArray());
        CollectionAssert.AreEquivalent(a.TileArt.Keys.ToArray(), b.TileArt.Keys.ToArray());
        Assert.AreEqual(a.Draws.Count, b.Draws.Count);
    }

    [TestMethod]
    public void A_repeated_key_gives_no_index_and_no_exception_so_the_viewer_fails_where_it_did_before()
    {
        var (plan, objects) = Fixture();
        var snapshot = Snapshot(objects, [Tile(10, 20, 0x100), Tile(10, 20, 0x200)]);

        Assert.IsNull(AreaRoofIndex.TryBuild(snapshot, plan));
        Assert.ThrowsExactly<ArgumentException>(() => AreaRoofIndex.Build(snapshot, plan));
    }

    private static AreaVisualRecord Visual(AreaVisualKey key) => new(key, 0u, 0, new(new(AreaSourceRole.Resource2), 1, 0, 100, 100, 0, new string('a', 64)), new string('a', 64), 100,
        0, 0, 0, 0, 0, 0, false, 300, 150, -95, 7, 777, -999, 0, 0, 100, 1, 300 * 150 * 4, new string('a', 64), "synthetic");

    [TestMethod]
    public void A_roof_block_and_a_terrain_command_land_on_their_cells_and_the_tile_art_keeps_the_raw_value()
    {
        var digest = new string('a', 64);
        var sectorKey = new AreaSectorKey(digest, 5051, 100);
        var tileKey = new AreaVisualKey(AreaSourceKind.Terrain, sectorKey, 0, "");
        var roofKey = new AreaVisualKey(AreaSourceKind.Terrain, sectorKey, 4096, "", AreaLayerKind.Roof);
        var roofRecord = new AreaRoofRecord(sectorKey, 0, 92932, 82560, 10u << 28, 9, false, false, roofKey);
        var tile = new AreaTerrainRecord(tileKey, 0, 0, 92928, 82560, 0x100, 0x777, AreaScope.Core, tileKey);
        var plan = AreaScenePlan.Create([tile], [], [Visual(tileKey), Visual(roofKey) with { RawArt = 10u << 28 }], null, [roofRecord]);
        var snapshot = Snapshot([], [tile]);

        var index = AreaRoofIndex.Build(snapshot, plan);

        Assert.AreEqual(1, plan.Roofs.Count);
        CollectionAssert.AreEqual(new[] { (92932L >> 2, 82560L >> 2) }, index.Draws.Keys.ToArray());
        Assert.AreSame(plan.Roofs[0], index.Draws[(92932L >> 2, 82560L >> 2)]);
        var command = plan.Commands.Single(c => c.Identity is null);
        CollectionAssert.AreEquivalent(new[] { ((long)command.MapX, (long)command.MapY) }, index.TileCommands.Keys.ToArray());
        CollectionAssert.AreEqual(new[] { command }, index.TileCommands[((long)command.MapX, (long)command.MapY)]);
        Assert.AreEqual(0x100u, index.TileArt[(92928, 82560)], "the raw art, not the looked-up art");
    }
}
