using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The tiles a random encounter's creatures may stand on, in the shown window and outside it (0x4D7110). Invented tiles; under <c>RealData</c> the installed start map.</summary>
[TestClass]
public sealed class AreaEncounterTilesTests
{
    private static IReadOnlyList<bool> Sector(params int[] blocked) { var cells = new bool[SectorTileBlocks.Cells]; foreach (var i in blocked) cells[i] = true; return cells; }

    [TestMethod]
    public void A_tile_of_any_sector_is_answered_and_each_sector_is_read_once()
    {
        var reads = new List<WorldSectorCoordinate>();
        var tiles = new AreaStartMapTiles(sector => { reads.Add(sector); return sector == new WorldSectorCoordinate(2, 3) ? Sector(5 + 64 * 7) : null; });
        Assert.IsTrue(tiles.Blocked(new(2 * 64 + 5, 3 * 64 + 7)));
        Assert.IsFalse(tiles.Blocked(new(2 * 64 + 7, 3 * 64 + 5)));
        Assert.IsFalse(tiles.Blocked(new(10, 10)), "a sector that does not read blocks nothing");
        Assert.IsFalse(tiles.Blocked(new(10, 11)));
        Assert.IsFalse(tiles.Blocked(new(-1, 10)));
        CollectionAssert.AreEqual(new[] { new WorldSectorCoordinate(2, 3), new WorldSectorCoordinate(0, 0) }, reads);
        for (var i = 0; i < AreaStartMapTiles.MaxSectors + 2; i++) tiles.Blocked(new(64 * (10 + i), 0));
        Assert.IsTrue(tiles.Blocked(new(2 * 64 + 5, 3 * 64 + 7)), "a dropped sector is read again");
    }

    [TestMethod]
    public void The_tile_search_on_open_ground_ends_on_the_first_tile_without_a_critter()
    {
        var centre = new CellCoord(500, 500);
        CellCoord? Search(Func<CellCoord, bool> blocked, Func<CellCoord, bool> critter) => DropPlacementRules.PlaceOnce(centre, EncounterRules.Ring, DropOwner.PcSide, new AreaOpenGroundMap(blocked, critter), 5);
        Assert.AreEqual(new CellCoord(501, 500), Search(_ => false, cell => cell == centre));
        Assert.AreEqual(new CellCoord(503, 500), Search(_ => false, cell => cell.Y == 500 && cell.X is >= 500 and < 503));
        Assert.AreEqual(centre, Search(cell => cell.X == 506, cell => cell == centre), "the tile six steps on is blocked: no path, the search's own tile");
        Assert.IsNull(new AreaOpenGroundMap(_ => false, _ => false).Step(new(0, 5), 1), "off the map");
    }

    private const string StartMap = "arcanum1-024-fixed";
    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : throw new AssertFailedException("DAT_ROOT is required for the opt-in check.");

    [TestMethod, TestCategory("RealData")]
    public void The_light_read_of_a_sector_gives_the_tile_verdicts_of_a_loaded_window()
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(Root()).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var tiles = SectorTileBlocks.Open(stack, StartMap)!;
        Assert.IsNull(SectorTileBlocks.Open(stack, "no such map"));
        Assert.IsNull(tiles.Read(new(1_000_000, 5)));
        long blocked = 0, compared = 0;
        // The crash site's authored sector and two template ones.
        foreach (var at in new WorldSectorCoordinate[] { new(1452, 1291), new(1384, 239), new(1236, 1648) })
        {
            using var owner = AreaMapPlans.CreateWindow(stack, catalog, StartMap, at, 0).Plan!.Open();
            var steps = AreaStepInspector.InspectWholeMap(owner.Inspect().Snapshot!, stack, catalog.Find(StartMap)!.AggregatePath, 1);
            var cells = tiles.Read(at)!;
            for (var i = 0; i < cells.Count; i++)
            {
                var tile = steps.Terrain(new(at.X * 64 + (i & 63), at.Y * 64 + (i >> 6)))!;
                Assert.AreEqual(tile.Disposition == CardinalTraversalDisposition.Blocked, cells[i], $"{at} {i}");
                compared++; if (cells[i]) blocked++;
            }
        }
        Console.WriteLine($"compared={compared} blocked={blocked}");
        Assert.AreEqual(3 * 4096, compared);
        Assert.IsTrue(blocked > 0);
    }

    /// <summary>Where a player meets it: the first ring spot of a roll at the middle of a sector a journey may cross, over a grid of the start map.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Journeys_cross_sectors_whose_ring_spots_are_blocked()
    {
        var data = AreaWorldMap.LoadData(System.IO.Path.Combine(Root(), "modules", "Arcanum.dat")).Data!;
        using var stack = ContentStack.Open(ContentMountPlan.Discover(Root()).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack); var map = catalog.Find(data.StartMap)!; var grid = catalog.ReadTerrain(map).Grid;
        var tiles = SectorTileBlocks.Open(stack, data.StartMap)!;
        // The marker stands on sector centres. Each source (an authored sector, a terrain template) is read once; the rolled ring spots lie in the marker's own sector.
        var bySource = new Dictionary<string, (long X, long Y)?>();
        int sectors = 0, met = 0; CellCoord? first = null; var where = new SortedDictionary<string, int>();
        for (var y = 0; y < data.Width; y++)
            for (var x = 0; x < data.Width; x++)
            {
                var word = new TerrainWord(data.Sectors.TerrainWordAt(x, y));
                if (!data.Passes(new(x, y)) || word.Value == TerrainWord.OutsideGrid || EncounterRules.TerrainValue(word.Base, word.Second) == 0) continue;
                sectors++;
                var centre = WorldTravelGeometry.Centre(new(x, y));
                var source = catalog.ResolveSector(map, new(x, y), grid).Path!;
                if (!bySource.TryGetValue(source, out var spot))
                {
                    var cells = tiles.Read(new(x, y));
                    var hits = new[] { true, false }.SelectMany(west => Enumerable.Range(0, 8).Select(n => EncounterRules.Spot(centre, west, n)))
                        .Where(s => cells?[(int)((s.Y & 63) << 6 | (s.X & 63))] == true).Select(s => ((long X, long Y)?)(s.X & 63, s.Y & 63));
                    bySource[source] = spot = hits.FirstOrDefault();
                }
                if (spot is not { } hit || AreaStartMapAreas.InTownMapSector(data, [], centre)) continue; // a town-map sector stops the roll
                met++; where[source] = where.GetValueOrDefault(source) + 1;
                first ??= new((int)(x * 64 + hit.X), (int)(y * 64 + hit.Y));
            }
        Console.WriteLine($"sectors={sectors} sources={bySource.Count} withBlockedSpot={met} blockedSources={where.Count} first={first} top={string.Join(" ", where.OrderByDescending(p => p.Value).Take(8))}");
        Assert.IsTrue(met > 0 && first is not null);
        // The start map's data answers the same tile through the reader the viewer holds.
        Assert.IsTrue(data.Tiles!.Blocked(first.Value));
        // The site of a roll with the window elsewhere: before, a tile the window does not hold counted as free.
        var site = AreaEncounterSites.At(new Elsewhere(data, first.Value));
        Assert.IsTrue(site!.Blocked!(first.Value));
        Assert.IsNotNull(site.RollDropMap);
    }

    private sealed class Elsewhere(AreaWorldMapData data, CellCoord marker) : IEncounterSiteLive
    {
        public AreaWorldMapData? Data => data;
        public int? ShownMap => data.StartRuntime;
        public IReadOnlyList<AreaSectorRecord> Sectors => [];
        public (long X, long Y) HeroTile => (1384 * 64 + 32, 239 * 64 + 32);
        public TravelLocation? Marker => new((uint)marker.X, (uint)marker.Y);
        public bool RestWindowOpen => false;
        public IReadOnlyList<SessionResident>? ResidentsAt(CellCoord cell) => null;
        public SessionMapId Map => new(data.StartRuntime);
        public IDropMap? DropMap => null;
        public bool? Blocked(CellCoord cell) => null;
    }
}
