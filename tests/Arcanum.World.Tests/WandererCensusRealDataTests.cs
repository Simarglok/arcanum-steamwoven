using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-1443 opt-in (<c>DAT_ROOT</c>, the game folder): the census of wandering NPCs of the installed data, numbers only. A wanderer is an NPC row with a readable route whose effective NPC flags carry WANDERS 0x1000 or
/// WANDERS_IN_DARK 0x2000 (the wander goals 65 and 66 of the standpoint step, ledger WG1 to WG5). Per map it counts the NPC rows with a readable route, the wanderers by kind, those that store a standpoint and those whose
/// day or night standpoint is the tile of a placed bed. Same sector-by-sector reader as <see cref="BedCensusRealDataTests"/>: one <c>ReadSector</c> per file for the beds, the map's mobile aggregate once for the NPC rows.
/// </summary>
[TestClass]
public sealed class WandererCensusRealDataTests
{
    private sealed class Counts
    {
        public int Routes, Wanders, InDark, Both, WithStandpoint, OnBed, RefusedSectors, NoPlace;
        /// <summary>Wanderers by the sector of their night standpoint and kind (plain only, dark only, both).</summary>
        public readonly SortedDictionary<(long X, long Y, string Kind), int> PerSector = [];
    }

    [TestMethod, TestCategory("RealData")]
    public void The_wandering_npc_rows_of_every_installed_map_are_counted()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);

        var total = new Counts(); Counts? main = null;
        var protos = new Dictionary<int, WorldObject?>();
        foreach (var map in catalog.Maps)
        {
            var one = Read(catalog, map, protos);
            if (one.Routes == 0) continue;
            if (map.SectorFiles.Count > AreaMapPlans.MaxSectorFiles)
                foreach (var pair in one.PerSector) Console.WriteLine($"ARC-AI-1443 main sector={pair.Key.X},{pair.Key.Y} kind={pair.Key.Kind} n={pair.Value}");
            Console.WriteLine($"ARC-AI-1443 map {map.Name}: routes={one.Routes} wanders={one.Wanders} in-dark={one.InDark} both={one.Both} with-standpoint={one.WithStandpoint} on-bed={one.OnBed} refused-sectors={one.RefusedSectors}");
            if (map.SectorFiles.Count > AreaMapPlans.MaxSectorFiles) main = one;
            total.Routes += one.Routes; total.Wanders += one.Wanders; total.InDark += one.InDark; total.Both += one.Both; total.WithStandpoint += one.WithStandpoint; total.OnBed += one.OnBed; total.RefusedSectors += one.RefusedSectors; total.NoPlace += one.NoPlace;
        }
        Console.WriteLine($"ARC-AI-1443 total: routes={total.Routes} wanders={total.Wanders} in-dark={total.InDark} both={total.Both} with-standpoint={total.WithStandpoint} on-bed={total.OnBed} refused-sectors={total.RefusedSectors}");
        Assert.IsNotNull(main, "the main world map was not read");
        Assert.AreEqual(0, total.RefusedSectors, "a sector file was refused: the census would be short");
        Console.WriteLine($"ARC-WORLD-6844 without a day or night standpoint: total={total.NoPlace} main={main.NoPlace}");
        Assert.AreEqual((0, 0), (total.NoPlace, main.NoPlace), "every NPC row stores both standpoints (ledger R6844-2)");
        Assert.AreEqual((RoutesTotal, WandersTotal, InDarkTotal, BothTotal, WithStandpointTotal, OnBedTotal), (total.Routes, total.Wanders, total.InDark, total.Both, total.WithStandpoint, total.OnBed), "the wanderer census of the installed data changed");
        Assert.AreEqual((MainRoutes, MainWanders, MainInDark, MainBoth, MainWithStandpoint, MainOnBed), (main.Routes, main.Wanders, main.InDark, main.Both, main.WithStandpoint, main.OnBed), "the main map's wanderer census changed");
    }

    /// <summary>The pinned result of the installed 1.0.7.4 data (2026-12-21): NPC rows with a readable route, with WANDERS (any), with WANDERS_IN_DARK (any), with both, wanderers that store a standpoint, wanderers on a bed tile; all maps, then the main world map alone.</summary>
    private const int RoutesTotal = 3792, WandersTotal = 2010, InDarkTotal = 248, BothTotal = 134, WithStandpointTotal = 2124, OnBedTotal = 15;
    private const int MainRoutes = 1556, MainWanders = 551, MainInDark = 82, MainBoth = 78, MainWithStandpoint = 555, MainOnBed = 9;

    private static Counts Read(WorldCatalog catalog, WorldMap map, Dictionary<int, WorldObject?> protos)
    {
        var census = new Counts();
        WorldFieldValue? Effective(WorldObject item, int slot)
        {
            if (item.Fields.TryGetValue(slot, out var own)) return own;
            if (item.PrototypeNumber is not { } number) return null;
            if (!protos.TryGetValue(number, out var prototype)) protos[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype is not null && prototype.Fields.TryGetValue(slot, out var held) ? held : null;
        }
        bool Bed(WorldObject item) => item.Type == 3 && Effective(item, 0) is { Presence: WorldFieldPresence.Value, Number: { } art } && AreaBeds.IsBedArt(unchecked((uint)art));
        var bedTiles = new HashSet<(long X, long Y)>();
        foreach (var coordinate in map.SectorFiles)
        {
            var read = catalog.ReadSector(map, coordinate);
            if (read.Sector is not { } sector || sector.ObjectIssue is not null) { census.RefusedSectors++; continue; }
            foreach (var item in sector.Objects)
            {
                if (!Bed(item) || Effective(item, 1) is not { Presence: WorldFieldPresence.Value, Number: { } packed }) continue;
                var location = WorldLocation.FromPacked(packed);
                bedTiles.Add((((long)sector.Coordinate.X << 6) + (location.X & 63), ((long)sector.Coordinate.Y << 6) + (location.Y & 63)));
            }
        }
        var mobiles = catalog.ReadMobiles(map);
        foreach (var item in mobiles.Objects)
            if (Bed(item) && Effective(item, 1) is { Presence: WorldFieldPresence.Value, Number: { } packed }) { var l = WorldLocation.FromPacked(packed); bedTiles.Add((l.X, l.Y)); }
        foreach (var item in mobiles.Objects.Where(o => o.Type == AreaNpcRouteReader.NpcType))
        {
            if (AreaNpcRouteReader.Read(Row(item, Effective)) is not { Status: AreaNpcRouteStatus.Ready, Route: { } route }) continue;
            census.Routes++;
            // The forced step would put such an NPC on the map's corner (ledger R6844-2).
            if (route.StandpointDay is { X: 0, Y: 0 } || route.StandpointNight is { X: 0, Y: 0 }) census.NoPlace++;
            var wanders = (route.NpcFlags & 0x1000) != 0; var dark = (route.NpcFlags & 0x2000) != 0;
            if (!wanders && !dark) continue;
            if (wanders) census.Wanders++; if (dark) census.InDark++; if (wanders && dark) census.Both++;
            if (route.HasStandpoints) census.WithStandpoint++;
            var kind = wanders && dark ? "both" : wanders ? "plain" : "dark";
            var key = (route.StandpointNight.X >> 6, route.StandpointNight.Y >> 6, kind);
            census.PerSector[key] = census.PerSector.GetValueOrDefault(key) + 1;
            if (bedTiles.Contains((route.StandpointDay.X, route.StandpointDay.Y)) || bedTiles.Contains((route.StandpointNight.X, route.StandpointNight.Y))) census.OnBed++;
        }
        return census;
    }

    private static AreaObjectRecord Row(WorldObject item, Func<WorldObject, int, WorldFieldValue?> effective)
    {
        var fields = new List<AreaFieldValue>();
        foreach (var slot in new[] { 61, 69, 76, 77, 78, 79 })
            if (effective(item, slot) is { } value)
                fields.Add(new(slot, (AreaPresence)((int)value.Presence + 1), item.Fields.ContainsKey(slot) ? AreaValueOrigin.Instance : AreaValueOrigin.Prototype, value.Number,
                    value.Elements.Select(e => new AreaSparseElement(e.Key, e.Words)).ToArray(), value.Fingerprint));
        return new(default, 119, item.Type, item.PrototypeNumber ?? 0, "", "", "", "", Arcanum.Data.Area.AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }
}
