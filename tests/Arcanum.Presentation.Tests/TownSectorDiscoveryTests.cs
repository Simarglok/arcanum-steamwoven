using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The area a hero who enters a town's sector gets to know, over an invented start map (no original data).</summary>
[TestClass]
public sealed class TownSectorDiscoveryTests
{
    private const long Width = 40;
    private const int StartMap = 1, House = 7;

    // Area 1 covers 100 tiles round the first tile of sector (10, 10); area 2 is the far one a talk may name; area 3 lies in the corner (0, 0).
    private static AreaWorldMapData Data()
    {
        var types = TerrainTypeTable.Create(MesFile.Parse(Encoding.ASCII.GetBytes("{0}{grass}")).File!, _ => true).Table!;
        var grid = new WorldTerrainGrid(new(1.2f, false, Width, Width, 0), new ushort[Width * Width]);
        var map = new WorldMap("start", new(0, 0, Width * 64, Width * 64), grid.Header, null, null, [], [], [], null, []);
        var areas = WorldAreaTable.Create(["0, 0, 0, 0 /Unknown/none", "640, 640, 0, 0 /West/w/Radius:1", "1952, 2272, 0, 0 /East/e/Radius:1", "0, 0, 0, 0 /Corner/c/Radius:1"]);
        var size = (int)(Width / AreaWorldMap.PictureScale);
        return new("start", StartMap, areas, new(map, grid, types), Width, size, new byte[size * size * 4]);
    }

    private static AreaSectorRecord Shown(long x, long y, int? townMap, bool present = true) =>
        new(new(new string('a', 64), 1, new AreaSectorCoordinate(x, y).Packed), new(x, y), AreaScope.Core, present, 0, townMap, 0, 1, 0, 0, [], [], null, null);

    private static readonly AreaSectorRecord[] Window = [Shown(0, 0, 4), Shown(9, 10, 0), Shown(10, 10, 3), Shown(11, 10, 3), Shown(12, 10, 3), Shown(10, 9, null), Shown(10, 11, 3, present: false)];

    private static TravelLocation At(long x, long y, long off = 5) => new(x * 64 + off, y * 64 + off);

    [TestMethod]
    public void A_sector_with_a_town_map_makes_its_area_known_once_and_others_make_none()
    {
        using var session = ConversationSessionFixture.Create();
        var data = Data(); var town = new TownSectorDiscovery();
        // Without a town map, without a town-map word and without a file of its own: each lies within the area's radius of 64 tiles or beside it, and discovers nothing.
        foreach (var (x, y) in new[] { (9, 10), (10, 9), (10, 11) }) Assert.AreEqual(0, town.Stand(session, StartMap, Window, At(x, y), data), $"sector {x},{y}");
        Assert.AreEqual(0, session.QueryKnownAreas().Count);
        Assert.AreEqual(1, town.Stand(session, StartMap, Window, At(10, 10), data));
        CollectionAssert.AreEqual(new[] { 1 }, session.QueryKnownAreas().ToArray());
        Assert.AreEqual(0, session.QueryLastDiscoveredArea(), "the record does not name the area a walk found");
        var version = session.Version;
        Assert.AreEqual(0, town.Stand(session, StartMap, Window, At(10, 10, 60), data), "the same sector");
        Assert.AreEqual(0, town.Stand(session, StartMap, Window, At(9, 10), data));
        Assert.AreEqual(0, town.Stand(session, StartMap, Window, At(10, 10), data), "a known area");
        Assert.AreEqual(version, session.Version, "nothing was written");
    }

    [TestMethod]
    public void The_first_tile_of_the_sector_is_asked_and_not_the_heros_or_the_middle()
    {
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(new TravelLocation(704, 640), TownSectorDiscovery.FirstTile(new(11, 10)));
        // Sector (11, 10) begins 64 tiles from the area, which its radius of 64 does not reach (strict); sector (10, 10) begins on it, though the hero stands at its far edge.
        Assert.AreEqual(0, new TownSectorDiscovery().Stand(session, StartMap, Window, At(11, 10, 0), Data()));
        Assert.AreEqual(1, new TownSectorDiscovery().Stand(session, StartMap, Window, At(10, 10, 63), Data()));
    }

    [TestMethod]
    public void The_entry_waits_for_the_areas_and_for_the_window_that_holds_the_sector()
    {
        using var session = ConversationSessionFixture.Create();
        var town = new TownSectorDiscovery();
        Assert.AreEqual(0, town.Stand(session, StartMap, Window, At(10, 10), null), "the world-map data is still read");
        Assert.AreEqual(0, town.Stand(session, StartMap, [Shown(9, 10, 0)], At(10, 10), Data()), "the window moves");
        Assert.AreEqual(1, town.Stand(session, StartMap, Window, At(10, 10), Data()));
    }

    [TestMethod]
    public void Another_session_in_the_same_sector_is_an_entry()
    {
        using var first = ConversationSessionFixture.Create(); using var loaded = ConversationSessionFixture.Create();
        var town = new TownSectorDiscovery();
        Assert.AreEqual(1, town.Stand(first, StartMap, Window, At(10, 10), Data()));
        Assert.AreEqual(1, town.Stand(loaded, StartMap, Window, At(10, 10), Data()));
    }

    [TestMethod]
    public void The_last_discovered_record_goes_when_it_names_the_area_and_stays_when_it_names_another()
    {
        var data = Data();
        using var same = ConversationSessionFixture.Create();
        same.DiscoverArea(same.Version, 1);
        Assert.AreEqual(0, new TownSectorDiscovery().Stand(same, StartMap, Window, At(10, 10), data));
        Assert.AreEqual(0, same.QueryLastDiscoveredArea(), "told of the town, then walked into it");
        using var other = ConversationSessionFixture.Create();
        other.DiscoverArea(other.Version, 1); other.DiscoverArea(other.Version, 2);
        Assert.AreEqual(0, new TownSectorDiscovery().Stand(other, StartMap, Window, At(10, 10), data));
        Assert.AreEqual(2, other.QueryLastDiscoveredArea(), "the place told of last keeps its mark");
    }

    [TestMethod]
    public void A_house_with_a_town_map_finds_the_corner_area_under_Original_alone()
    {
        foreach (var (rules, found) in new[] { (GameRules.Steamwoven, 0), (GameRules.Original, 3) })
        {
            using var session = ConversationSessionFixture.Create();
            session.SelectRules(rules.Mode);
            Assert.AreEqual(found, new TownSectorDiscovery().Stand(session, House, Window, At(0, 0), Data()), rules.Name);
            // The same sector of the start map itself is asked in both modes.
            Assert.AreEqual(3 - found, new TownSectorDiscovery().Stand(session, StartMap, Window, At(0, 0), Data()), rules.Name);
        }
    }
}
