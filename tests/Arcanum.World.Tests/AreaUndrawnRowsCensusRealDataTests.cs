using System.Collections.Concurrent;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Traps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-INPUT-6271 opt-in census (<c>DAT_ROOT</c>, ledger R6271-4): the placed objects the installed maps store undrawn (don't-draw 0x100) that the screen pick could still find: not carried, destroyed, off or click-through. By type; numbers only.
/// </summary>
[TestClass]
public sealed class AreaUndrawnRowsCensusRealDataTests
{
    private const int Parts = 4;

    [TestMethod, TestCategory("RealData")]
    public void The_undrawn_rows_of_the_installed_maps_are_counted_by_type()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var found = new ConcurrentBag<(string Map, int Type, int Prototype, bool Reached)>();
        var refused = 0;
        // Each part has a content stack of its own; the largest maps are dealt out first.
        Parallel.For(0, Parts, new ParallelOptions { MaxDegreeOfParallelism = Parts }, part =>
        {
            using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
            var catalog = WorldCatalog.Open(stack);
            var prototypes = new Dictionary<int, WorldObject?>();
            foreach (var map in catalog.Maps.OrderByDescending(m => m.SectorFiles.Count).ThenBy(m => m.Name, StringComparer.Ordinal).Where((_, index) => index % Parts == part))
            {
                foreach (var coordinate in map.SectorFiles)
                    if (catalog.ReadSector(map, coordinate).Sector is { ObjectIssue: null } sector) foreach (var item in sector.Objects) Count(map, item);
                    else Interlocked.Increment(ref refused);
                foreach (var item in catalog.ReadMobiles(map).Objects) Count(map, item);
            }
            void Count(WorldMap map, WorldObject item)
            {
                var flags = Flags(item);
                if ((flags & SpellTargetObject.DontDraw) == 0) return;
                const int unreached = SpellTargetObject.Destroyed | SpellTargetObject.Off | SpellTargetObject.Inventory | SpellUiRules.ClickThrough;
                found.Add((map.Name, item.Type, item.PrototypeNumber ?? -1, (flags & unreached) == 0));
            }
            long Flags(WorldObject item)
            {
                if (item.Fields.TryGetValue(AreaHoverIndex.FlagsSlot, out var own)) return own.Number ?? 0;
                if (item.PrototypeNumber is not { } number) return 0;
                if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
                return prototype is not null && prototype.Fields.TryGetValue(AreaHoverIndex.FlagsSlot, out var held) ? held.Number ?? 0 : 0;
            }
        });
        foreach (var type in found.GroupBy(f => (f.Type, f.Reached)).OrderBy(g => g.Key))
            Console.WriteLine($"ARC-INPUT-6271 undrawn type={type.Key.Type} reached={type.Key.Reached} rows={type.Count()} maps={type.Select(f => f.Map).Distinct().Count()} prototypes={string.Join(",", type.Select(f => f.Prototype).Distinct().Order().Take(12))}");
        Assert.AreEqual(0, refused, "a sector was refused: the census would be short");
        Assert.AreEqual((2063, 2063), (found.Count, found.Count(f => f.Reached && f.Type == TrapDeviceRules.ObjectTypeTrap)), "only traps are stored undrawn: any other row needs a picture for the pick (AreaDataOwner.SuppressingFlags)");
    }
}
