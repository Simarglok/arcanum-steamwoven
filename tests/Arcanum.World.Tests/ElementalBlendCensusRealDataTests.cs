using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-RENDER-5610 opt-in (<c>DAT_ROOT</c>, the game folder): which installed NPC prototypes store a blend of their own (the blit flags, field 9 of the original, slot 8), by monster species; numbers only.
/// </summary>
[TestClass]
public sealed class ElementalBlendCensusRealDataTests
{
    private const int ArtSlot = 0, BlitSlot = 8;

    [TestMethod, TestCategory("RealData")]
    public void The_fire_water_and_air_elemental_prototypes_are_additive()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var found = new SortedDictionary<(int Species, long Blit), List<int>>();
        foreach (var number in catalog.PrototypeNumbers.OrderBy(n => n))
        {
            if (catalog.ReadPrototype(number).Prototype is not { Type: AreaNpcRouteReader.NpcType } prototype) continue;
            var art = unchecked((uint)(prototype.Fields.GetValueOrDefault(ArtSlot)?.Number ?? 0));
            var species = art >> 28 == 12 ? (int)(art >> 23 & 31) : -1;
            var blit = prototype.Fields.GetValueOrDefault(BlitSlot)?.Number ?? 0;
            if (blit == 0 && species is not (>= 26 and <= 28)) continue;
            if (!found.TryGetValue((species, blit), out var held)) found[(species, blit)] = held = [];
            held.Add(number);
        }
        // The four summoned elementals (28330 air, 28331 earth, 28332 fire, 28333 water): the earth one alone, species 3, stores no blend.
        var earth = catalog.ReadPrototype(28331).Prototype!;
        Assert.AreEqual((3, 0L), ((int)(unchecked((uint)earth.Fields[ArtSlot].Number!.Value) >> 23 & 31), earth.Fields.GetValueOrDefault(BlitSlot)?.Number ?? 0L), "the earth elemental is opaque");
        foreach (var (key, numbers) in found) Console.WriteLine($"ARC-RENDER-5610 species={key.Species} blit=0x{key.Blit:X} count={numbers.Count} prototypes={string.Join(",", numbers)}");
        // First observation 2026-12-24: all twelve prototypes of the fire, water and air species are additive; so are 37 others (ghosts and other spirits), and no other blend is stored.
        foreach (var species in new[] { 26, 27, 28 })
            Assert.AreEqual((1, 4), (found.Keys.Count(k => k.Species == species), found.GetValueOrDefault((species, 0x10L))?.Count ?? 0), $"every prototype of species {species} is additive");
        Assert.IsTrue(found.Keys.All(k => k.Blit == 0x10), "additive is the only blend an NPC prototype stores");
        Assert.AreEqual(49, found.Values.Sum(v => v.Count), "the additive NPC prototypes");
    }
}
