using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c>, the game folder; ledger R6279-1): the installed NPCs whose data holds them (spell flag 0x10000 stoned, critter flags 0x40 paralysed and 0x20 stunned) and the scripts that take
/// the hold off. Numbers only.
/// </summary>
[TestClass]
public sealed class HoldFlagCensusRealDataTests
{
    private const int NpcType = 16, SpellFlagsSlot = 19, CritterFlagsSlot = 36, Guardian = 27355, GuardianScript = 2729, DisperseMagic = 41, DispelMagic = 42;
    private const uint Stoned = 0x10000, StunnedOrParalysed = 0x60;

    [TestMethod, TestCategory("RealData")]
    public void The_npcs_the_data_holds_are_the_stone_guardians_and_one_script_frees_them()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        static uint Flags(WorldObject npc, WorldObject? prototype, int slot) =>
            unchecked((uint)((npc.Fields.TryGetValue(slot, out var own) ? own : prototype?.Fields.GetValueOrDefault(slot))?.Number ?? 0));

        foreach (var number in catalog.PrototypeNumbers)
            if (catalog.ReadPrototype(number).Prototype is { Type: NpcType } prototype)
                Assert.IsTrue((Flags(prototype, null, SpellFlagsSlot) & Stoned) == 0 && (Flags(prototype, null, CritterFlagsSlot) & StunnedOrParalysed) == 0, $"prototype {number}");
        var stoned = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int placed = 0, other = 0;
        foreach (var map in catalog.Maps)
        {
            var objects = catalog.ReadMobiles(map).Objects.ToList();
            foreach (var coordinate in map.SectorFiles)
                if (catalog.ReadSector(map, coordinate).Sector is { ObjectIssue: null } sector) objects.AddRange(sector.Objects);
            foreach (var npc in objects.Where(o => o.Type == NpcType))
            {
                placed++;
                var prototype = npc.PrototypeNumber is { } number ? catalog.ReadPrototype(number).Prototype : null;
                if ((Flags(npc, prototype, CritterFlagsSlot) & StunnedOrParalysed) != 0) other++;
                if ((Flags(npc, prototype, SpellFlagsSlot) & Stoned) == 0) continue;
                Assert.AreEqual(Guardian, npc.PrototypeNumber);
                stoned[map.Name.ToLowerInvariant()] = stoned.GetValueOrDefault(map.Name.ToLowerInvariant()) + 1;
            }
        }
        Assert.AreEqual((3792, 0), (placed, other), "the placed NPCs, and those paralysed or stunned by their data");
        Assert.AreEqual("arcanum1-024-fixed=13 tulla interior=12", string.Join(' ', stoned.Select(p => $"{p.Key}={p.Value}")));

        // The two dispels are the only spells that clear a stoned flag no spell of theirs set; one script casts one of them, on its own NPC.
        int[] casts = [ScrCatalogue.Action.CastSpellOn, ScrCatalogue.Action.CastFreeSpell, ScrCatalogue.Action.CastUnresistableSpellBy, ScrCatalogue.Action.CastFreeUnresistableSpell, ScrCatalogue.Action.CastUnresistableSpellOn];
        var freeing = new List<string>();
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".scr", StringComparison.Ordinal)))
            foreach (var line in ScrProgram.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!).Program?.Lines ?? [])
                foreach (var clause in new[] { line.OnTrue, line.OnFalse }.Where(c => casts.Contains(c.Type)))
                    if (Enumerable.Range(0, 3).Any(i => clause.Kind(i) == (byte)ScrValueKind.Number && clause.Value(i) is DisperseMagic or DispelMagic)) freeing.Add(Path.GetFileName(key)[..5]);
        CollectionAssert.AreEqual(new[] { GuardianScript.ToString("00000", System.Globalization.CultureInfo.InvariantCulture) }, freeing);
    }
}
