using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c>, the game folder) of where the installed maps let an object wade: the sinkable tiles (name flag 2) no block mask closes, and how the wading flag the
/// map data stores on its creatures agrees with the tile each stands on. Numbers and map names only (ARC-WORLD-6282).
/// </summary>
[TestClass]
public sealed class WadingCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Sinkable_tiles_and_stored_wading_flags_of_the_installed_maps()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var names = TileSoundTable.Open(stack).Table!;
        var prototypes = new Dictionary<int, WorldObject?>();
        long Effective(WorldObject item, int slot)
        {
            if (item.Fields.TryGetValue(slot, out var own)) return own.Number ?? 0;
            if (item.PrototypeNumber is not { } number) return 0;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype is not null && prototype.Fields.TryGetValue(slot, out var held) ? held.Number ?? 0 : 0;
        }
        var disallowed = 0; var walksOnWater = 0; var wrong = 0;
        foreach (var map in catalog.Maps)
        {
            var sinkable = new HashSet<(long, long)>(); var walkable = 0; (long, long)? sample = null;
            var objects = new List<(WorldObject Item, bool Mobile)>();
            foreach (var coordinate in map.SectorFiles)
            {
                if (catalog.ReadSector(map, coordinate).Sector is not { } sector) continue;
                for (var i = 0; i < sector.Tiles.Count; i++)
                {
                    if (!names.IsWater(sector.Tiles[i])) continue;
                    var at = ((long)coordinate.X * 64 + (i & 63), (long)coordinate.Y * 64 + (i >> 6));
                    sinkable.Add(at);
                    if (((names.NameFlags(sector.Tiles[i]) ?? 0) & 1) == 0) { walkable++; sample ??= at; }
                }
                objects.AddRange(sector.Objects.Select(o => (o, false)));
            }
            objects.AddRange(catalog.ReadMobiles(map).Objects.Select(o => (o, true)));
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var (item, mobile) in objects)
            {
                if (item.Location is not { } place) continue;
                var flags = unchecked((uint)Effective(item, 18));
                if ((flags & 0x4000000) != 0) disallowed++;
                if ((flags & 0x40000) != 0) walksOnWater++;
                var wades = (flags & 0x20000) != 0; var wet = sinkable.Contains((place.X, place.Y));
                if (!wades && !wet) continue;
                if (wades != wet && item.Type is 15 or 16) wrong++;
                var key = $"t{item.Type}{(mobile ? "m" : "s")}:{(wades ? "flag" : "none")}/{(wet ? "wet" : "dry")}{((flags & 0x4000000) != 0 ? "/no" : "")}";
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
            if (map.Name.Contains("024")) foreach (var g in sinkable.GroupBy(t => (t.Item1 >> 6, t.Item2 >> 6)).OrderBy(g => g.Key))
                Console.WriteLine($"SEC {g.Key} {g.Count()} start={map.StartLocation}");
            if (sinkable.Count + counts.Count > 0)
                Console.WriteLine($"{map.Name}: sinkable={sinkable.Count} name-open={walkable} sample={sample} objects {string.Join(" ", counts.Select(p => $"{p.Key}={p.Value}"))}");
        }
        Console.WriteLine($"disallowed={disallowed} walksOnWater={walksOnWater} creatures-flag-against-tile={wrong}");
        var protos = catalog.PrototypeNumbers.Select(n => (n, P: catalog.ReadPrototype(n).Prototype)).Where(p => p.P is not null)
            .Select(p => (p.n, p.P!.Type, F: unchecked((uint)(p.P.Fields.GetValueOrDefault(18)?.Number ?? 0)))).Where(p => (p.F & 0x4060000) != 0).ToArray();
        Console.WriteLine("prototypes: " + string.Join(" ", protos.Select(p => $"{p.n}/t{p.Type}/{p.F:X}")));
    }
}
