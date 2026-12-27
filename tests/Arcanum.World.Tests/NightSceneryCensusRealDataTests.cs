using System.Globalization;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-RENDER-5759 opt-in census (<c>DAT_ROOT</c>): the placed scenery of every installed map that the original shows only at night (scenery flag 0x4 on an outdoor tile, 0x4F7940). Numbers only: maps by name, cells, prototypes, art ids and flags.
/// <c>ARC_NIGHT_SCENERY_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class NightSceneryCensusRealDataTests
{
    private const int LocationSlot = 1, LightArtSlot = 13, ObjectFlagsSlot = 18, NameSlot = 21, ArtSlot = 0, ScriptSlot = 31, TypeFlagsSlot = 36, Scenery = 3;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_night_scenery_is_known()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldFieldValue? Field(WorldObject placed, int slot)
        {
            if (placed.Fields.TryGetValue(slot, out var own)) return own;
            if (placed.PrototypeNumber is not { } number) return null;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype?.Fields.GetValueOrDefault(slot);
        }
        uint Word(WorldObject placed, int slot) => unchecked((uint)(Field(placed, slot)?.Number ?? 0));
        var rows = new List<string>();
        foreach (var map in catalog.Maps)
        {
            var sectors = map.SectorFiles.Select(c => (Coordinate: c, catalog.ReadSector(map, c).Sector)).ToArray();
            var tiles = sectors.Where(s => s.Sector is not null).ToDictionary(s => ((long)s.Coordinate.X, (long)s.Coordinate.Y), s => s.Sector!.Tiles);
            foreach (var o in sectors.SelectMany(s => s.Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
            {
                if (o.Type != Scenery || !o.Fields.ContainsKey(LocationSlot) || (Word(o, TypeFlagsSlot) & 0x4) == 0) continue;
                var at = Field(o, LocationSlot)!.Number!.Value; long x = at & 0xFFFFFFFF, y = at >> 32;
                var tile = tiles.TryGetValue((x >> 6, y >> 6), out var words) ? words[(int)((y & 63) << 6 | (x & 63))] : (uint?)null;
                rows.Add(string.Create(CultureInfo.InvariantCulture, $"{map.Name}\t{x},{y}\tproto {o.PrototypeNumber}\tname {Word(o, NameSlot)}\tart {Word(o, ArtSlot):X8}\tlight {Word(o, LightArtSlot):X8}\tflags {Word(o, ObjectFlagsSlot):X}\tscenery {Word(o, TypeFlagsSlot):X}\ttile {tile:X8}\tscripts {Field(o, ScriptSlot)?.Elements.Count ?? 0}"));
            }
        }
        rows.Sort(StringComparer.Ordinal);
        if (Environment.GetEnvironmentVariable("ARC_NIGHT_SCENERY_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, rows);
        Console.WriteLine($"ARC-RENDER-5759 night scenery {rows.Count}");
        Assert.IsTrue(rows.Count > 0);
    }
}
