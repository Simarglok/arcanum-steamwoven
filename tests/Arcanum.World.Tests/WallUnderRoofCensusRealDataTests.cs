using System.Collections.Concurrent;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Terrain;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): how many installed walls the original leaves out of the picture because they are faded under a faded roof (0x43B390, ledger R6486-1), and from how
/// many open tiles a player sees that. Every sector file of every map is read (its walls, roof words and block mask, with the sectors around it); the wall check and the roofs are then
/// followed for a player on each open tile of a sector. Mobile files, template sectors and the map patch are not read. Cells and counts only; <c>ARC_WALL_ROOF_REPORT</c> names a file for the rows.</summary>
[TestClass]
public sealed class WallUnderRoofCensusRealDataTests
{
    private const int WallType = 0, ObjectFlags = 18, WallFlags = 36;
    private sealed record Sector(AreaWallPiece[] Walls, int WithParts, AreaRoofRecord[] Roofs, Func<int, int, bool> Blocked);
    private sealed record Row(string Map, WorldSectorCoordinate At, int Walls, int Candidates, int WithParts, IReadOnlySet<(long, long, int)> Seen, int Tiles, (long X, long Y, int Walls) Best);

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_walls_that_are_left_out_under_a_faded_roof_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var refused = new ConcurrentBag<string>(); var rows = new ConcurrentBag<Row>();
        var work = catalog.Maps.SelectMany(map => map.SectorFiles.Select(at => (Map: map, At: at))).ToArray();
        var limit = new ParallelOptions { MaxDegreeOfParallelism = 4 };
        var sectors = new ConcurrentDictionary<(string, WorldSectorCoordinate), Sector>();
        Parallel.ForEach(work, limit, item =>
        {
            if (Read(catalog, item.Map, item.At) is { } sector) sectors[(item.Map.Name, item.At)] = sector; else refused.Add($"{item.Map.Name} {item.At.X},{item.At.Y}");
        });
        Parallel.ForEach(work, limit, item =>
        {
            if (sectors.TryGetValue((item.Map.Name, item.At), out var own) && Follow(item.Map.Name, item.At, own, sectors) is { } row) rows.Add(row);
        });
        var report = rows.GroupBy(row => row.Map).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group =>
            $"{group.Key}: {group.SelectMany(r => r.Seen).Distinct().Count()} walls left out, from {group.Sum(r => r.Tiles)} tiles, of {group.Sum(r => r.Candidates)} with the rotation and a roof").ToList();
        var total = (Refused: refused.Count, Candidates: rows.Sum(r => r.Candidates), LeftOut: rows.SelectMany(r => r.Seen.Select(w => (r.Map, w))).Distinct().Count(), Tiles: rows.Sum(r => r.Tiles),
            Maps: rows.Where(r => r.Tiles > 0).Select(r => r.Map).Distinct().Count());
        report.Add($"all: {total}, walls with an overlay or underlay in the sectors with roofs {rows.Sum(r => r.WithParts)}");
        report.AddRange(rows.OrderByDescending(r => r.Best.Walls).Take(12).Select(r => $"most at once: {r.Map} sector {r.At.X},{r.At.Y}: {r.Best.Walls} from {r.Best.X},{r.Best.Y}"));
        if (Environment.GetEnvironmentVariable("ARC_WALL_ROOF_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);
        foreach (var line in report) Console.WriteLine(line);
        Assert.AreEqual((0, 13182, 11245, 144178, 6), total);
        Assert.AreEqual(0, rows.Sum(r => r.WithParts), "no installed wall there carries an overlay or underlay");
    }

    private static Sector? Read(WorldCatalog catalog, WorldMap map, WorldSectorCoordinate at)
    {
        if (catalog.ReadSector(map, at) is not { Status: WorldSectorStatus.Read, Sector: { ObjectIssue: null } sector }) return null;
        long? Number(WorldObject row, int slot) => row.Fields.TryGetValue(slot, out var own) ? own.Number
            : row.PrototypeNumber is { } number && catalog.ReadPrototype(number).Prototype is { } prototype && prototype.Fields.TryGetValue(slot, out var value) ? value.Number : null;
        var key = new AreaSectorKey(map.Name, 1, at.Id);
        var walls = sector.Objects.Select((row, index) => (Row: row, Index: index)).Where(o => o.Row.Type == WallType && o.Row.Location is not null && (Number(o.Row, ObjectFlags) & 3) == 0)
            .Select(o => new AreaWallPiece(new(map.Name, 1, AreaSourceKind.Terrain, at.Id, o.Index, 0, o.Row.Sha256, 0), o.Row.Location!.Value.X, o.Row.Location.Value.Y,
                (int)((Number(o.Row, 0)!.Value >> 11) & 7), (Number(o.Row, WallFlags) & 1) != 0)).ToArray();
        var roofs = (sector.Roofs ?? []).Select((raw, slot) => (Raw: raw, Slot: slot)).Where(r => r.Raw != uint.MaxValue).Select(r => new AreaRoofRecord(key, r.Slot, at.X * 64L + 4 * (r.Slot & 15),
            at.Y * 64L + 4 * (r.Slot >> 4), r.Raw, AreaRoofGrid.Piece(r.Raw), (r.Raw & 0x2000) != 0, (r.Raw & 0x1000) != 0, new(AreaSourceKind.Terrain, key, 4096 + r.Slot, string.Empty, AreaLayerKind.Roof))).ToArray();
        // Fields 5, 6 and 7 hold the overlays and underlays drawn with a body; the original leaves them out with their wall.
        var parts = sector.Objects.Count(row => row.Type == WallType && Enumerable.Range(5, 3).Any(slot => row.Fields.TryGetValue(slot, out var value) && value.Elements.Any(e => e.Words.Any(w => w is not 0 and not -1 and not uint.MaxValue))));
        return new(walls, parts, roofs, (x, y) => sector.BlockMask?.GetDisposition(x, y) == TerrainObstructionDisposition.Blocked);
    }

    private static Row? Follow(string map, WorldSectorCoordinate at, Sector own, ConcurrentDictionary<(string, WorldSectorCoordinate), Sector> sectors)
    {
        var around = Enumerable.Range(0, 9).Select(i => sectors.GetValueOrDefault((map, new(at.X + i % 3 - 1, at.Y + i / 3 - 1)))).OfType<Sector>().ToArray();
        var roofs = around.SelectMany(s => s.Roofs).ToArray();
        if (roofs.Length == 0) return null;
        var walls = around.SelectMany(s => s.Walls).ToArray(); var pieces = walls.ToDictionary(w => w.Key);
        var grid = new AreaRoofGrid(roofs); var check = new AreaWallCheck(walls); var follow = new AreaRoofWalls(grid, walls);
        bool Candidate(AreaWallPiece wall) => !wall.FadeDisallowed && wall.Rotation is 0 or 1 or 6 or 7 && grid.Art(wall.X, wall.Y) is not null;
        var near = walls.Where(Candidate).Select(w => (w.X >> 4, w.Y >> 4)).ToHashSet();
        var seen = new HashSet<(long, long, int)>(); var tiles = 0; (long X, long Y, int Walls) best = default;
        for (var index = 0; index < 4096; index++)
        {
            long x = at.X * 64L + (index & 63), y = at.Y * 64L + (index >> 6);
            // The wall check reaches at most twelve tiles from the player's block.
            if (own.Blocked(index & 63, index >> 6) || !Enumerable.Range(0, 9).Any(i => near.Contains(((x >> 4) + i % 3 - 1, (y >> 4) + i / 3 - 1)))) continue;
            check.Reset(); grid.Recalc(x, y);
            follow.Follow(check.Recalculate(x, y));
            if (follow.LeftOut.Count > 0)
            {
                tiles++; foreach (var key in follow.LeftOut) seen.Add((pieces[key].X, pieces[key].Y, pieces[key].Rotation));
                if (follow.LeftOut.Count > best.Walls) best = (x, y, follow.LeftOut.Count);
            }
            grid.FillOff(x, y);
        }
        return new(map, at, own.Walls.Length, own.Walls.Count(Candidate), own.WithParts, seen, tiles, best);
    }
}
