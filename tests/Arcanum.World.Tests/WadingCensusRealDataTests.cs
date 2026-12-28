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
        var flat = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var tiles = new SortedDictionary<string, int>(StringComparer.Ordinal); var disallowed = 0; var walksOnWater = 0; var wrong = 0;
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
                if (wades && (flags & 0x4) != 0)
                {
                    var kind = $"{map.Name}: type {item.Type}";
                    flat[kind] = flat.GetValueOrDefault(kind) + 1;
                }
                if (!wades && !wet) continue;
                if (wades != wet && item.Type is 15 or 16) wrong++;
                var key = $"t{item.Type}{(mobile ? "m" : "s")}:{(wades ? "flag" : "none")}/{(wet ? "wet" : "dry")}{((flags & 0x4000000) != 0 ? "/no" : "")}";
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
            if (sinkable.Count > 0) tiles[map.Name] = walkable;
            if (sinkable.Count + counts.Count > 0)
                Console.WriteLine($"{map.Name}: sinkable={sinkable.Count} name-open={walkable} sample={sample} objects {string.Join(" ", counts.Select(p => $"{p.Key}={p.Value}"))}");
        }
        // Ledger ARC-RENDER-6355: weapons, ammunition, armour and one pile of money; no scenery.
        Assert.AreEqual((15, 0), (flat.Values.Sum(), flat.Count(p => p.Key.EndsWith("type 3", StringComparison.Ordinal))), "things that lie flat in water");
        Console.WriteLine("flat and wading: " + string.Join(", ", flat.Select(p => $"{p.Key} = {p.Value}")));
        Console.WriteLine($"disallowed={disallowed} walksOnWater={walksOnWater} creatures-flag-against-tile={wrong}");
        var protos = catalog.PrototypeNumbers.Select(n => (n, P: catalog.ReadPrototype(n).Prototype)).Where(p => p.P is not null)
            .Select(p => (p.n, p.P!.Type, F: unchecked((uint)(p.P.Fields.GetValueOrDefault(18)?.Number ?? 0)))).Where(p => (p.F & 0x4060000) != 0).ToArray();
        // The installed 1.0.7.4 data (2026-12-27, ledger R6282-2): no name of a sinkable tile closes it, and nothing stores the flag that keeps the wading.
        CollectionAssert.AreEqual(new[] { 120147, 7935, 1152, 831, 942, 25, 508, 2085, 14169, 5, 1317 }, tiles.Values.ToArray(), string.Join(" ", tiles));
        Assert.AreEqual((0, 0, 298, 0), (disallowed, walksOnWater, wrong, protos.Length));
    }

    /// <summary>Every item prototype lies flat (object flag 0x4), so an item no map data describes does too; the junk pile's prototype is upright (ledger R6356-2, R6356-3).</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_item_prototype_lies_flat()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var read = catalog.PrototypeNumbers.Select(n => (N: n, P: catalog.ReadPrototype(n).Prototype)).Where(p => p.P is not null)
            .Select(p => (p.N, p.P!.Type, F: unchecked((uint)(p.P.Fields.GetValueOrDefault(18)?.Number ?? 0)))).ToArray();
        var items = read.Where(p => p.Type is >= 5 and <= 14).ToArray();
        Assert.AreEqual((798, 798), (items.Length, items.Count(p => (p.F & 4) != 0)));
        Assert.AreEqual(0u, read.Single(p => p.N == Arcanum.Simulation.Items.JunkPileRules.Prototype).F & 4, "a pile a drop makes is upright: nothing but its prototype gives it flags");
    }

    /// <summary>The steps from dry ground onto a sinkable tile and back that nothing blocks, on the maps a player wades on and in the window of Shrouded Hills.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow("tarant sewers-01", null, true), DataRow("tarant sewers-02", null, true), DataRow("caladons sewers", null, true), DataRow("Arcanum1-024-fixed", "1409,1314", true),
        DataRow("cave of the bangellian scourge", null, true), DataRow("elven ruins", null, true), DataRow("k'na tha", null, true), DataRow("qintarra", null, false),
        DataRow("shrouded hills-panarii temple lev 1", null, true), DataRow("tulla interior", null, true)]
    public void A_walker_can_step_into_the_water(string map, string? sector, bool wades)
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var arguments = TerrainViewerArguments.Parse([
            "--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", map, .. sector is null ? Array.Empty<string>() : ["--area-map-sector", sector]]);
        var result = AreaLoadOperation.Execute(1, arguments, default);
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var names = TileSoundTable.Open(stack).Table!; var steps = result.AreaStepSnapshot!;
        var water = result.Area!.Snapshot.Terrain.Where(t => names.IsWater(t.RawArt)).Select(t => new Arcanum.Data.Traversal.AreaStepCell(t.WorldX, t.WorldY)).ToHashSet();
        var open = water.Where(w => AreaMapCensus.Stands(steps, w)).ToArray();
        var shore = open.SelectMany(w => AreaMapCensus.OpenNeighbours(steps, w).Where(d => !water.Contains(d)).Select(d => (Dry: d, Wet: w))).ToArray();
        Console.WriteLine($"WALK {map} {sector}: water={water.Count} walkable={open.Length} shores={shore.Length} first={(shore.Length == 0 ? "none" : $"{shore[0].Dry} -> {shore[0].Wet}")}");
        Assert.AreEqual(wades, shore.Length > 0);
    }
}
