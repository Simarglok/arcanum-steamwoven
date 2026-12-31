using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in (<c>DAT_ROOT</c>, the game folder): no NPC the installed game places, in a mobile aggregate, a sector file or a prototype, stores NPC flag 0x20000000 (NO_ATTACK), which the AI host reads from the record in the
/// danger setter's facts. So the read concerns only creatures of our own table (<see cref="Arcanum.Data.Objects.OwnPrototypes"/>).
/// </summary>
[TestClass]
public sealed class NoAttackFlagCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void No_installed_npc_stores_the_no_attack_flag()
    {
        const int npcFlagsSlot = 69; const long noAttack = 0x20000000;
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        static bool Holds(WorldObject item) => item.Type == AreaNpcRouteReader.NpcType && item.Fields.TryGetValue(npcFlagsSlot, out var flags) && ((flags.Number ?? 0) & noAttack) != 0;
        int npcs = 0, refused = 0;
        var found = new List<string>();
        foreach (var map in catalog.Maps)
        {
            var rows = catalog.ReadMobiles(map).Objects.ToList();
            foreach (var coordinate in map.SectorFiles)
                if (catalog.ReadSector(map, coordinate).Sector is { ObjectIssue: null } sector) rows.AddRange(sector.Objects); else refused++;
            npcs += rows.Count(row => row.Type == AreaNpcRouteReader.NpcType);
            found.AddRange(rows.Where(Holds).Select(row => $"{map.Name}:{row.PrototypeNumber}"));
        }
        var prototypes = Enumerable.Range(27_000, 2_000).Select(number => (Number: number, catalog.ReadPrototype(number).Prototype)).Where(read => read.Prototype is not null).ToArray();
        found.AddRange(prototypes.Where(read => Holds(read.Prototype!)).Select(read => $"prototype {read.Number}"));
        Console.WriteLine($"no-attack census npcs={npcs} refused-sectors={refused} npc-prototypes={prototypes.Count(p => p.Prototype!.Type == AreaNpcRouteReader.NpcType)} found={string.Join(",", found)}");
        Assert.IsTrue(npcs > 3000 && prototypes.Length > 200 && refused == 0, "the census read the installation");
        Assert.AreEqual(0, found.Count, string.Join(",", found));
    }
}
