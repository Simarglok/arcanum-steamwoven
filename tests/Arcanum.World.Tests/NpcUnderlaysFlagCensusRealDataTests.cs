using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-5428 opt-in (<c>DAT_ROOT</c>, the game folder): the placed NPC rows of every installed map, the main world map included, whose object flags carry bit 0x10000 (has underlays) and whose
/// spell flags carry it (stoned), and (ARC-MAGIC-5580) those whose spell flags carry a no-wear form (0x2003C, the wear check 0x464D20); the instance's field, else its prototype's. One read per sector file and per mobile aggregate; numbers only.
/// </summary>
[TestClass]
public sealed class NpcUnderlaysFlagCensusRealDataTests
{
    private const int ObjectFlagsSlot = 18, SpellFlagsSlot = 19, NpcType = AreaNpcRouteReader.NpcType;
    private const uint Bit = 0x10000, NoWearForm = 0x2003C;

    [TestMethod, TestCategory("RealData")]
    public void The_placed_npc_rows_with_bit_0x10000_in_their_object_or_spell_flags_are_counted()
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

        int maps = 0, issues = 0, refused = 0, npcs = 0, underlays = 0, stoned = 0, formed = 0;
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
                if ((Flags(item, ObjectFlagsSlot) & Bit) != 0) underlays++;
                if ((Flags(item, SpellFlagsSlot) & Bit) != 0) stoned++;
                if ((Flags(item, SpellFlagsSlot) & NoWearForm) != 0) formed++;
            }
        }
        Console.WriteLine($"ARC-AI-5428 census maps={maps} mobile-issues={issues} refused-sectors={refused} npc-rows={npcs} object-flag={underlays} spell-flag={stoned} no-wear-form={formed}");
        Assert.AreEqual((81, 0, 0), (maps, issues, refused), "a map, a mobile aggregate or a sector file was not read: the census would be short");
        Assert.AreEqual((3792, 0, 25), (npcs, underlays, stoned), "the installed data's NPC rows with the bit changed (ledger VIG2)");
        Assert.AreEqual(0, formed, "a placed NPC row starts in a no-wear form: the wear checks read only the spell flags the session wrote");
    }
}
