using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-3976 (AC1) opt-in (<c>DAT_ROOT</c>, the game folder): the placed NPC rows of every installed map, the main world map included, whose critter
/// flags 2 carry the auto-animate bit (0x2; the instance's field, else its prototype's), and how many of those are wanderers (NPC flags 0x1000 or
/// 0x2000), whose wander start the fidget refuses. One read per sector file and per mobile aggregate; numbers only.
/// </summary>
[TestClass]
public sealed class AutoAnimatingCritterCensusRealDataTests
{
    private const int ObjectFlagsSlot = 18, CritterFlags2Slot = 37, NpcFlagsSlot = 69, NpcType = AreaNpcRouteReader.NpcType;
    private const uint AutoAnimates = 0x2, OffOrDestroyed = 0x102, Wanders = 0x1000, WandersInDark = 0x2000;

    [TestMethod, TestCategory("RealData")]
    public void The_placed_npc_rows_with_the_auto_animate_bit_are_counted()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldFieldValue? Effective(WorldObject item, int slot)
        {
            if (item.Fields.TryGetValue(slot, out var own)) return own;
            if (item.PrototypeNumber is not { } number) return null;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype is not null && prototype.Fields.TryGetValue(slot, out var held) ? held : null;
        }
        uint Flags(WorldObject item, int slot) => unchecked((uint)(Effective(item, slot)?.Number ?? 0));

        int maps = 0, issues = 0, refused = 0, npcs = 0, auto = 0, off = 0, wanderers = 0, autoWanderers = 0, autoDarkWanderers = 0;
        var autoPrototypes = new SortedSet<int>();
        var autoMaps = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var map in catalog.Maps)
        {
            maps++;
            var rows = new List<WorldObject>();
            var mobiles = catalog.ReadMobiles(map);
            issues += mobiles.Issues.Count;
            rows.AddRange(mobiles.Objects);
            foreach (var coordinate in map.SectorFiles)
            {
                if (catalog.ReadSector(map, coordinate).Sector is not { ObjectIssue: null } sector) { refused++; continue; }
                rows.AddRange(sector.Objects);
            }
            foreach (var item in rows.Where(o => o.Type == NpcType))
            {
                npcs++;
                var npcFlags = Flags(item, NpcFlagsSlot);
                var wanders = (npcFlags & (Wanders | WandersInDark)) != 0;
                if (wanders) wanderers++;
                if ((Flags(item, CritterFlags2Slot) & AutoAnimates) == 0) continue;
                auto++; autoMaps.Add(map.Name); autoPrototypes.Add(item.PrototypeNumber ?? -1);
                if ((Flags(item, ObjectFlagsSlot) & OffOrDestroyed) != 0) off++;
                if (wanders) autoWanderers++;
                if ((npcFlags & WandersInDark) != 0) autoDarkWanderers++;
            }
        }
        Console.WriteLine($"ARC-AI-3976 auto-animate census maps={maps} mobile-issues={issues} refused-sectors={refused} npc-rows={npcs} wanderers={wanderers} auto-animate={auto} " +
            $"auto-off-or-destroyed={off} auto-wanderers={autoWanderers} auto-wanderers-in-dark={autoDarkWanderers} auto-maps={autoMaps.Count} auto-prototypes={autoPrototypes.Count}");
        Console.WriteLine($"ARC-AI-3976 maps with auto-animating NPCs: {string.Join(", ", autoMaps)}");
        Assert.AreEqual((81, 0, 0), (maps, issues, refused), "a map, a mobile aggregate or a sector file was not read: the census would be short");
        Assert.AreEqual((3792, 98, 1, 82, 1), (npcs, auto, off, autoWanderers, autoDarkWanderers), "the installed data's auto-animating NPC rows changed (ledger ATB28)");
        Assert.AreEqual((11, 12), (autoMaps.Count, autoPrototypes.Count), "the installed data's maps or prototypes with auto-animating NPCs changed (ledger ATB28)");
    }
}
