using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-RENDER-5700 opt-in (<c>DAT_ROOT</c>, the game folder): which critters the game creates at run time are not drawn at the size of their art, by the object scale (slot 11) or the shrunk flag (0x80) of the row they are
/// built from: a monster generator's template, a script's create object with a number prototype, a summon component's prototype or list, a random encounter's groups. Prototype numbers and counts only.
/// </summary>
[TestClass]
public sealed class CreatedCritterScaleCensusRealDataTests
{
    private const int ScaleSlot = 11, FlagsSlot = 18, NpcFlagsSlot = 69, PrototypeOffset = 20;
    private const uint GeneratorNpc = 0x80000;

    [TestMethod, TestCategory("RealData")]
    public void Created_critters_with_a_size_of_their_own_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number) => prototypes.TryGetValue(number, out var known) ? known : prototypes[number] = catalog.ReadPrototype(number).Prototype;
        long? Field(WorldObject placed, int slot) =>
            (placed.Fields.TryGetValue(slot, out var own) ? own : placed.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(slot) : null)?.Number;
        (int Scale, bool Shrunk) Size(WorldObject of) => ((int)(Field(of, ScaleSlot) ?? 100), ((Field(of, FlagsSlot) ?? 0) & AreaBodyStyleRules.Shrunk) != 0);
        var report = new List<string>();
        string Count(string source, IEnumerable<(string Name, WorldObject? Of)> made)
        {
            var critters = made.Where(m => m.Of is { Type: AreaNpcRouteReader.NpcType }).Select(m => (m.Name, Size: Size(m.Of!))).ToArray();
            var own = critters.Where(c => c.Size != (100, false)).ToArray();
            report.Add($"ARC-RENDER-5700 {source}: critters={critters.Length} own-size={own.Length} shrunk={own.Count(c => c.Size.Shrunk)} {string.Join(" ", own.Select(c => $"{c.Name}:{c.Size.Scale}{(c.Size.Shrunk ? "s" : "")}"))}");
            return $"{critters.Length}/{own.Length}";
        }
        IEnumerable<(string, WorldObject?)> Files(IEnumerable<int> numbers) => numbers.Distinct().Order().Select(n => ($"p{n}", Prototype(n)));

        var generators = new List<(string, WorldObject?)>();
        foreach (var map in catalog.Maps)
            foreach (var placed in map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
                if (placed.Type == AreaNpcRouteReader.NpcType && Field(placed, NpcFlagsSlot) is { } flags && (unchecked((uint)flags) & GeneratorNpc) != 0) generators.Add(($"{map.Name}:p{placed.PrototypeNumber}", placed));

        var scripted = new List<int>();
        foreach (var key in stack.Keys("scr/"))
            if (int.TryParse(key.AsSpan(4, 5), out var number) && content.Script(number).Program is { } program)
                scripted.AddRange(program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Where(c => c.Type == ScrCatalogue.Action.CreateObject && c.Kind(0) == (byte)ScrValueKind.Number).Select(c => c.Value(0) + PrototypeOffset));

        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original).Data!.Records.Records;
        var summons = spells.SelectMany(r => r.Components).Select(c => c.Data).OfType<SummonData>().ToArray();
        var summoned = summons.Where(s => s.Prototype > 0).Select(s => s.Prototype + PrototypeOffset)
            .Concat(summons.Where(s => s.Prototype <= 0).SelectMany(s => SummonLists.EntriesOf(s.List)).Select(e => e.Prototype + PrototypeOffset));

        var tables = AreaWorldMap.ReadEncounterTables(stack);
        var encounters = tables.Tables.SelectMany(t => t).SelectMany(r => r.Groups).Select(g => g.Prototype);

        var counts = string.Join(" ", Count("prototypes", Files(catalog.PrototypeNumbers)), Count("generators", generators), Count("scripts", Files(scripted)), Count("summons", Files(summoned)), Count("encounters", Files(encounters)));
        foreach (var line in report) Console.WriteLine(line);
        // First observation 2026-12-25 (critters/with a scale of their own). The scales run from 25 to 125; no NPC prototype and no generator stores the shrunk flag, which only a spell writes.
        Assert.AreEqual("497/124 27/4 9/5 27/7 80/41", counts);
        Assert.IsTrue(report.All(line => line.Contains(" shrunk=0 ", StringComparison.Ordinal)), "no created critter is shrunk by its data");
    }
}
