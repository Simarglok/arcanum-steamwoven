using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Residency;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The critters a random encounter's creature finds on its tile outside the shown window (0x559260 with 0x4407C0). Invented rows; under <c>RealData</c> the installed start map.</summary>
[TestClass]
public sealed class AreaEncounterCrittersTests
{
    private static readonly SessionMapId Map = new(1);
    private static readonly TravelLocation Marker = new(64 * 80 + 32, 64 * 90 + 32);

    [TestMethod]
    public void A_far_critter_is_seen_where_the_session_has_it_now()
    {
        using var session = ConversationSessionFixture.Create(Map.RuntimeMap);
        CellCoord At(int n) => new(5000 + n, 5000);
        SessionResidentRow Npc(string name, int n) => new("oid:" + name, SessionResidentKind.Npc, At(n));
        Assert.AreEqual(ResidencyStatus.Open, session.OpenResidency(Map, [Npc("still", 0), Npc("moved", 1), Npc("dead", 2), Npc("destroyed", 3), Npc("off", 4), Npc("away", 5),
            Npc("dataOff", 6) with { Off = true }, new("oid:chest", SessionResidentKind.Container, At(7)), Npc("shown", 8)]).Status);
        void Set(MapChangeKey key, long value) => Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, Map, key, value).Disposition);
        Set(SessionNpcPlacement.Key("oid:moved"), SessionNpcPlacement.Encode(At(11), NeighborDirection.XPlus));
        Set(MapChangeKey.ForEntity("oid:destroyed", "obj.destroyed"), 1);
        Set(MapChangeKey.ForEntity("oid:off", "obj.off"), 1);
        Set(MapChangeKey.ForEntity("oid:away", "npc.map"), 2);
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter("oid:dead", new LifeFacts(), default)).Disposition);

        // The window holds the tile of "shown" and says that nobody stands there: the live map wins over the record.
        var live = new Live(Data(), session, Marker) { Shown = cell => cell == At(8) };
        var site = AreaEncounterSites.At(live)!;
        CollectionAssert.AreEqual(new[] { 0, 2, 11 }, Enumerable.Range(-1, 14).Where(n => site.Critter!(At(n))).ToArray(), "still, dead and moved");
        Assert.IsTrue(site.RollDropMap!.HasCritter(At(0)), "the search round the marker walks past it");
        Assert.IsFalse(AreaEncounterSites.At(live with { Session = null })!.Critter!(At(0)));

        // The window's map keeps a created critter on the tile it was made on; far away only the residency speaks, and without one the window's map.
        var made = session.CreateObject(session.Version, SessionCreatedKind.Critter, 27337, Map, At(20)).Object!;
        Assert.IsTrue(site.Critter!(At(20)));
        Set(SessionNpcPlacement.Key(made.Entity), SessionNpcPlacement.Encode(At(22), NeighborDirection.XPlus));
        var everywhere = AreaEncounterSites.At(live with { DropMap = new Everywhere() })!;
        Assert.IsFalse(everywhere.Critter!(At(20)), "it walked off");
        Assert.IsTrue(everywhere.Critter(At(22)));
        Assert.IsTrue(everywhere.Critter(At(8)), "the window's own tile");
        Assert.IsTrue(AreaEncounterSites.At(live with { Session = null, DropMap = new Everywhere() })!.Critter!(At(20)), "no residency");
    }

    /// <summary>
    /// Where a player meets it: the critters of the start map's data that stand on a ring spot of a marker, over every sector a journey may cross and a roll may fire in; a spot counts as met when a row of the
    /// sector's own tables makes a group large enough to reach it.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void A_journey_crosses_one_sector_where_a_critter_of_the_data_stands_on_a_ring_spot()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } given ? given : throw new AssertFailedException("DAT_ROOT is required for the opt-in check.");
        var data = AreaWorldMap.LoadData(System.IO.Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var whole = AreaWholeMobileCache.Get(stack, catalog, catalog.Find(data.StartMap)!, DataFixProfile.Original);
        var tables = data.Encounters;
        var largest = tables.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups).Max(group => group.Max);
        var critters = whole.Rows.Rows!.Where(row => row is { Kind: SessionResidentKind.Npc, Cell: not null, Off: false, Destroyed: false }).ToArray();
        var firing = 0; var onSpot = new List<(TravelSector Sector, CellCoord Cell, int N, bool Met)>();
        foreach (var group in critters.GroupBy(row => new TravelSector(row.Cell!.Value.X >> 6, row.Cell.Value.Y >> 6)))
        {
            var word = new TerrainWord(data.Sectors.TerrainWordAt(group.Key.X, group.Key.Y));
            var centre = WorldTravelGeometry.Centre(group.Key);
            var terrain = word.Value == TerrainWord.OutsideGrid ? 0 : EncounterRules.TerrainValue(word.Base, word.Second);
            if (!data.Passes(group.Key) || terrain == 0 || AreaStartMapAreas.InTownMapSector(data, [], centre)) continue;
            firing++;
            var power = EncounterRules.RegionValue(tables.Power, centre) ?? EncounterRules.DefaultPower;
            var chance = EncounterRules.RegionValue(tables.Frequency, centre) ?? EncounterRules.DefaultChance;
            var over = EncounterRules.RegionValue(tables.Override, centre) ?? -1;
            var size = new[] { 0, 1 }.Select(night => over != -1 ? over : EncounterRules.TableIndex(night, power, terrain)).Where(table => table >= 0 && table < tables.Tables.Count)
                .SelectMany(table => tables.Tables[table]).SelectMany(row => row.Groups.TakeWhile(slot => slot.BasicNumber != 0)).Select(slot => slot.Max).DefaultIfEmpty(0).Max();
            foreach (var row in group)
                foreach (var n in Enumerable.Range(0, largest))
                    if (new[] { true, false }.Any(west => EncounterRules.Spot(centre, west, n) == (row.Cell!.Value.X, row.Cell.Value.Y))) onSpot.Add((group.Key, row.Cell!.Value, n, power > 0 && chance > 0 && n < size));
        }
        Console.WriteLine($"critters={critters.Length} firingSectorsWithCritters={firing} largestGroup={largest} onSpot={string.Join(" ", onSpot)}");
        Assert.AreEqual((1299, 8), (critters.Length, largest));
        Assert.AreEqual((new TravelSector(268, 822), new CellCoord(17186, 52636), 5), onSpot.Where(spot => !spot.Met).Select(spot => (spot.Sector, spot.Cell, spot.N)).Single(), "a sixth creature, which no row there makes");
        var met = onSpot.Single(spot => spot.Met);
        Assert.AreEqual((new TravelSector(1545, 656), new CellCoord(98907, 42017), 1), (met.Sector, met.Cell, met.N));

        // The journey's roll there, with the window elsewhere, as the viewer's map load opens the residency.
        using var session = ConversationSessionFixture.Create(data.StartRuntime);
        Assert.AreEqual(ResidencyStatus.Open, AreaResidency.OpenWhole(session, new(data.StartRuntime), whole, null)!.Residency.Status);
        var site = AreaEncounterSites.At(new Live(data, session, WorldTravelGeometry.Centre(met.Sector)))!;
        Assert.IsFalse(site.Blocked!(met.Cell));
        Assert.IsTrue(site.Critter!(met.Cell));
        Assert.IsFalse(site.Critter(new(met.Cell.X - 1, met.Cell.Y)), "the first creature's tile is free");
    }

    private static AreaWorldMapData Data()
    {
        const int width = 100;
        var types = TerrainTypeTable.Create(MesFile.Parse(Encoding.ASCII.GetBytes("{0}{grass}")).File!, _ => true).Table!;
        var grid = new WorldTerrainGrid(new(1.2f, false, width, width, 0), new ushort[width * width]);
        var map = new WorldMap("start", new(0, 0, width * 64, width * 64), grid.Header, null, null, [], [], [], null, []);
        var sectors = new WorldTravelSectors(map, grid, types);
        var size = (int)(width / AreaWorldMap.PictureScale);
        return new("start", Map.RuntimeMap, WorldAreaTable.Create(["0, 0, 0, 0 /None/x"]), sectors, width, size, AreaWorldMap.Draw(width, size, grid, types, sectors));
    }

    private sealed class Everywhere : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => null;
        public DropPath Path(CellCoord from, CellCoord to, DropOwner owner) => DropPath.None;
        public bool HasCritter(CellCoord cell) => true;
    }

    private sealed record Live(AreaWorldMapData? Data, GameSessionOwner? Session, TravelLocation? Marker) : IEncounterSiteLive
    {
        public Func<CellCoord, bool> Shown { get; init; } = _ => false;
        public int? ShownMap => Data!.StartRuntime;
        public IReadOnlyList<AreaSectorRecord> Sectors => [];
        public (long X, long Y) HeroTile => (1384 * 64 + 32, 239 * 64 + 32);
        public bool RestWindowOpen => false;
        public SessionMapId Map => new(Data!.StartRuntime);
        public IDropMap? DropMap { get; init; }
        public IReadOnlyList<SessionResident>? ResidentsAt(CellCoord cell) => Session?.QueryResidentsInCells(Map, cell, cell) is { Status: ResidencyStatus.Open } open ? open.Residents : null;
        public bool? Blocked(CellCoord cell) => Shown(cell) ? false : null;
    }
}
