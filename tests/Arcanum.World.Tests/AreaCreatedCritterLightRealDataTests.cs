using Arcanum.Data.Content;
using Arcanum.Data.Lighting;
using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Objects;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in (<c>DAT_ROOT</c>, the game folder): which critters the game creates at run time carry a saved primary light (field 14, slot 13 of the row): the prototypes a script's create object, a summon
/// component or a random encounter names, and a monster generator's template. Prototype numbers and counts only.
/// </summary>
[TestClass]
public sealed class AreaCreatedCritterLightRealDataTests
{
    private const int LightArtSlot = 13, NpcFlagsSlot = 69, PrototypeOffset = 20;
    private const uint GeneratorNpc = 0x80000;

    [TestMethod, TestCategory("RealData")]
    public void Created_critters_with_a_light_of_their_own_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var files = ContentPrototypes.Open(stack);
        ObjectLight? Light(int prototype) => CreatedObjectRows.Critter(files.Read, prototype, "oid:critter:1", 1, 5, 5).Row is { } row ? ObjectLightReader.CritterPrimary(row) : null;
        string Lit(IEnumerable<int> numbers) => string.Join(",", numbers.Distinct().Order().Where(n => Light(n) is not null));

        long? Field(WorldObject placed, int slot) =>
            (placed.Fields.TryGetValue(slot, out var own) ? own : placed.PrototypeNumber is { } number ? catalog.ReadPrototype(number).Prototype?.Fields.GetValueOrDefault(slot) : null)?.Number;
        var generators = new List<string>();
        foreach (var map in catalog.Maps)
            foreach (var placed in map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
                if (placed.Type == CreatedObjectRows.NpcType && Field(placed, NpcFlagsSlot) is { } flags && (unchecked((uint)flags) & GeneratorNpc) != 0 && Field(placed, LightArtSlot) is { } art && unchecked((uint)art) != uint.MaxValue)
                    generators.Add($"{map.Name}:p{placed.PrototypeNumber}:flags{Field(placed, 12) ?? 0:X}");

        var scripted = new List<(int Script, int Prototype)>();
        foreach (var key in stack.Keys("scr/"))
            if (int.TryParse(key.AsSpan(4, 5), out var number) && content.Script(number).Program is { } program)
                scripted.AddRange(program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Where(c => c.Type == ScrCatalogue.Action.CreateObject && c.Kind(0) == (byte)ScrValueKind.Number)
                    .Select(c => (number, c.Value(0) + PrototypeOffset)));

        var summons = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original).Data!.Records.Records.SelectMany(r => r.Components).Select(c => c.Data).OfType<SummonData>().ToArray();
        var summoned = summons.Where(s => s.Prototype > 0).Select(s => s.Prototype + PrototypeOffset)
            .Concat(summons.Where(s => s.Prototype <= 0).SelectMany(s => SummonLists.EntriesOf(s.List)).Select(e => e.Prototype + PrototypeOffset));
        var encounters = AreaWorldMap.ReadEncounterTables(stack).Tables.SelectMany(t => t).SelectMany(r => r.Groups).Select(g => g.Prototype);

        var makers = string.Join(",", scripted.Where(s => Light(s.Prototype) is not null).Select(s => $"{s.Script}>{s.Prototype}").Distinct().Order(StringComparer.Ordinal));
        var found = $"prototypes={Lit(catalog.PrototypeNumbers)} scripts={makers} summons={Lit(summoned)} encounters={Lit(encounters)} generators={string.Join(",", generators)}";
        Console.WriteLine("ARC-RENDER-5857 " + found);
        // An inventory source would let the creation's restock dress the critter, which is the one thing that changes the light at creation (ledger R5857-3).
        var sources = string.Join(",", catalog.PrototypeNumbers.Where(n => Light(n) is not null)
            .Select(n => $"{n}:{Arcanum.Data.Combat.CombatFieldReader.Read(CreatedObjectRows.Critter(files.Read, n, "oid:critter:1", 1, 5, 5).Row!).Fields?.Critter?.InventorySource}"));
        Console.WriteLine("ARC-RENDER-5857 sources=" + sources);
        Assert.AreEqual("prototypes=27332,27333,27334,27335,27336,27337,27338,27387,27389 scripts=30098>27337,30121>27334 summons= encounters= generators=arcanum1-024-fixed:p27333:flags0", found);
    }
}
