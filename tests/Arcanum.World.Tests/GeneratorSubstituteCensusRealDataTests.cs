using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c>, the game folder) of what the installed monster generators name outside their own record (ledger GS5): the substitute container (field 0x126) and every other object reference. A copy's row carries all
/// fields of the generator's row, so only what a map's build derives from a reference can get lost. Counts, prototypes and slots only.
/// </summary>
[TestClass]
public sealed class GeneratorSubstituteCensusRealDataTests
{
    private const int NpcType = 16, ContainerType = 2, LocationSlot = 1, NpcFlagsSlot = 69, GeneratorBit = 0x80000, CritterSourceSlot = 57, ContainerSourceSlot = 41, SubstituteSlot = 83, GoldHandleSlot = 50, ArrowsHandleSlot = 51, QuantitySlot = 60;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_generators_that_name_a_substitute_container_and_their_other_references()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var patch = AreaMapPlans.ReadMapPatch(stack, data: null);
        long Value(WorldObject o, int slot)
        {
            if (o.Fields.TryGetValue(slot, out var own) && own.Number is { } n) return n;
            return o.PrototypeNumber is { } p && catalog.ReadPrototype(p).Prototype?.Fields.GetValueOrDefault(slot)?.Number is { } v ? v : 0;
        }
        var areas = WorldAreaTable.Open(stack).Table!.Areas;
        string Town(long at) => areas.Where(area => area.Name.Length > 0 && area.Index != 0).MinBy(area => Math.Max(Math.Abs(area.Location.X - (at & uint.MaxValue)), Math.Abs(area.Location.Y - (at >> 32))))!.Name;
        var generators = 0;
        var merchants = new List<string>();
        var handles = new List<string>();
        var references = new SortedDictionary<int, int>();
        foreach (var map in catalog.Maps.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            var objects = (patch is null ? catalog.ReadMobiles(map) : patch.ReadMobiles(catalog, map)).Objects;
            foreach (var generator in objects.Where(o => o.Type == NpcType && (Value(o, NpcFlagsSlot) & GeneratorBit) != 0))
            {
                generators++;
                foreach (var slot in generator.Fields.Where(pair => pair.Value.Fingerprint is not null).Select(pair => pair.Key)) references[slot] = references.GetValueOrDefault(slot) + 1;
                foreach (var handle in new[] { GoldHandleSlot, ArrowsHandleSlot })
                    if (generator.Fields.GetValueOrDefault(handle)?.Fingerprint is { } stackId)
                    {
                        var named = objects.FirstOrDefault(o => o.OwnIdSha256 == stackId);
                        handles.Add($"{map.Name}: npc {generator.PrototypeNumber} slot {handle} source {Value(generator, CritterSourceSlot)} units {(named is null ? "missing" : Value(named, QuantitySlot))} cap {Arcanum.Simulation.Ai.GeneratorSettings.Unpack(unchecked((uint)Value(generator, 90))).Cap}");
                    }
                if (generator.Fields.GetValueOrDefault(SubstituteSlot)?.Fingerprint is not { } id) continue;
                var chest = objects.FirstOrDefault(o => o.Type == ContainerType && o.OwnIdSha256 == id);
                long n = Value(generator, LocationSlot), c = chest is null ? 0 : Value(chest, LocationSlot);
                var distance = Math.Max(Math.Abs((n & uint.MaxValue) - (c & uint.MaxValue)), Math.Abs((n >> 32) - (c >> 32)));
                var settings = Arcanum.Simulation.Ai.GeneratorSettings.Unpack(unchecked((uint)Value(generator, 90)));
                Console.WriteLine($"npc {generator.PrototypeNumber} near {Town(n)} cell {n & uint.MaxValue},{n >> 32} budget {settings.Budget} options 0x{settings.Options:X} slot {settings.Slot}");
                merchants.Add($"{map.Name}: npc {generator.PrototypeNumber} cap {settings.Cap} own source {Value(generator, CritterSourceSlot)} chest {(chest is null ? "missing" : $"source {Value(chest, ContainerSourceSlot)} distance {distance}")}"
                    + $" shared by {objects.Count(o => o.Type == NpcType && o.Fields.GetValueOrDefault(SubstituteSlot)?.Fingerprint == id)}");
            }
        }
        Console.WriteLine(string.Join("\n", handles));
        // Ledger R6402-5: only a generator without an inventory source makes copies that keep reading its stack (one with a source is restocked at its creation): 5 of the 10 gold handles.
        CollectionAssert.AreEqual(new[] { "17096x1", "17098x1", "17100x2", "17102x1" },
            handles.Where(line => line.Contains($"slot {GoldHandleSlot} source 0 ", StringComparison.Ordinal)).GroupBy(line => line.Split(' ')[2]).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => $"{group.Key}x{group.Count()}").ToArray(),
            "the census changed: update ledger R6402");
        Assert.IsFalse(handles.Any(line => line.Contains("missing", StringComparison.Ordinal)), "every handle names a record of the generator's map");
        // Slot 50 is the gold handle (0xE8) and 51 the arrows handle (0xE9): the copy's still name the generator's own stacks in the original (ledger R6391), ours reads the copy's list.
        Assert.AreEqual((27, "50x10,51x1,83x2"), (generators, string.Join(",", references.Select(pair => $"{pair.Key}x{pair.Value}"))), "the census changed: update ledger R6391");
        // Both have a cap of 1, so one living copy at a time; neither has a source of its own and no other NPC names either chest.
        CollectionAssert.AreEqual(new[]
        {
            "arcanum1-024-fixed: npc 17096 cap 1 own source 0 chest source 78 distance 5 shared by 1",
            "arcanum1-024-fixed: npc 17139 cap 1 own source 0 chest source 5 distance 5 shared by 1",
        }, merchants, "the census changed: update ledger R6391");
        Console.WriteLine($"generators={generators} references={string.Join(",", references.Select(pair => $"{pair.Key}x{pair.Value}"))}\n{string.Join("\n", merchants)}");
    }
}
