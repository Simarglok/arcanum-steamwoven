using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-RENDER-5618 opt-in (<c>DAT_ROOT</c>, the game folder): the monster and unique NPC bodies with no stand (weapon part 0), walk or fall ART, who makes them in a session (the prototypes the Summon components,
/// their lists and the scripts create, the species of the Trait components), and that <see cref="AreaDataOwner.RepairedCritterArt"/> finds the pairs missing that <c>art/missing.dat</c> marks. Names and numbers only.
/// </summary>
[TestClass]
public sealed class MissingBodyArtCensusRealDataTests
{
    private const int ArtSlot = 0, PrototypeOffset = 20, CritterMasks = 10;
    // The 19 checked pairs (MA1): animation, weapon part.
    private static readonly (int Animation, int Weapon)[] Pairs =
        [(1, 1), (6, 1), (23, 1), (0, 0), (21, 1), (21, 2), (21, 3), (21, 4), (21, 5), (21, 6), (21, 7), (21, 8), (21, 10), (21, 13), (17, 1), (18, 1), (19, 1), (24, 1), (3, 0)];

    [TestMethod, TestCategory("RealData")]
    public void The_bodies_a_session_makes_without_a_stand_walk_or_fall_art_are_counted()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var arts = new[] { "art/critter/", "art/monster/", "art/unique_npc/" }.SelectMany(folder => stack.Keys(folder)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tables = new[] { AreaMappingRole.MonsterNames, AreaMappingRole.UniqueNpcNames }
            .ToDictionary(role => role, role => AreaObjectArt.ReadNameTable(stack.Read(stack.Resolve(AreaObjectArt.MappingPath(role)).Winner!).Bytes!)!);
        string? Name(AreaMappingRole role, int number) => tables[role].GetValueOrDefault(number);
        bool Drawn(uint aid) => arts.Contains(AreaDataOwner.CritterArtPath(AreaDataOwner.RepairedCritterArt(aid, Name, arts.Contains), Name));

        var bodies = Enumerable.Range(0, CritterMasks).Select(n => (Label: $"critter {n}", Aid: (2u << 28) | ((uint)(n & 1) << 27) | ((uint)(n / 2) << 24)))
            .Concat(tables[AreaMappingRole.MonsterNames].Select(row => (Label: $"species {row.Key} {row.Value}", Aid: (12u << 28) | ((uint)row.Key << 23))))
            .Concat(tables[AreaMappingRole.UniqueNpcNames].Select(row => (Label: $"unique {row.Key} {row.Value}", Aid: (13u << 28) | ((uint)row.Key << 20)))).ToArray();
        // The masks of art/missing.dat, one per body after the header (MA4).
        var masks = stack.Read(stack.Resolve("art/missing.dat").Winner!).Bytes!;
        Assert.IsTrue(masks.Length >= 4 * (1 + bodies.Length), "the table holds a mask for every body");
        var differ = new List<string>();
        foreach (var (body, index) in bodies.Select((b, i) => (b, i)))
        {
            var mask = BinaryPrimitives.ReadUInt32LittleEndian(masks.AsSpan(4 * (index + 1)));
            for (var pair = 0; pair < Pairs.Length; pair++)
                if ((mask & (1u << pair)) != 0 == arts.Contains(AreaDataOwner.CritterArtPath(body.Aid | ((uint)Pairs[pair].Animation << 6) | (uint)Pairs[pair].Weapon, Name))) differ.Add($"{body.Label} pair {pair}");
        }
        Console.WriteLine($"ARC-RENDER-5618 bodies={bodies.Length} mask-differences={differ.Count} {string.Join("; ", differ)}");

        // Who makes them: basic prototype numbers become file numbers + 20.
        var makers = new SortedDictionary<int, SortedSet<string>>();
        void Made(int basic, string by) { if (!makers.TryGetValue(basic + PrototypeOffset, out var held)) makers[basic + PrototypeOffset] = held = new(StringComparer.Ordinal); held.Add(by); }
        for (var list = 0; list < SummonLists.Count; list++) foreach (var entry in SummonLists.EntriesOf(list)) Made(entry.Prototype, $"summon list {list}");
        var species = new SortedDictionary<int, SortedSet<int>>();
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original);
        Assert.AreEqual(SpellDataStatus.Read, spells.Status, $"{spells.Refusal}");
        for (var number = 0; number < SpellRecord.Count; number++)
            foreach (var component in spells.Data!.Records[number].Components)
            {
                if (component.Data is SummonData { Prototype: > 0 } summon) Made(summon.Prototype, $"spell {number}");
                if (component.Data is TraitData { Field: 1, Value: >= 0 } trait) { if (!species.TryGetValue(trait.Value, out var held)) species[trait.Value] = held = []; held.Add(number); }
            }
        using (var content = ScriptContent.Over(stack))
            foreach (var key in stack.Keys("scr/"))
                if (int.TryParse(key.AsSpan(4, 5), out var number) && content.Script(number).Program is { } program)
                    foreach (var clause in program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Where(c => c.Type == ScrCatalogue.Action.CreateObject && c.Kind(0) == (byte)ScrValueKind.Number))
                        Made(clause.Value(0), $"script {number}");
        var users = new Dictionary<uint, List<string>>();
        foreach (var number in catalog.PrototypeNumbers.OrderBy(n => n))
        {
            if (catalog.ReadPrototype(number).Prototype is not { Type: 16 } prototype || prototype.Fields.GetValueOrDefault(ArtSlot)?.Number is not { } art) continue;
            var aid = unchecked((uint)art);
            var body = aid >> 28 == 12 ? aid & 0xFF800000 : aid >> 28 == 13 ? aid & 0xFFF00000 : 0;
            if (body == 0) continue;
            if (!users.TryGetValue(body, out var held)) users[body] = held = [];
            held.Add($"{number}{(makers.TryGetValue(number, out var by) ? $" ({string.Join(", ", by)})" : "")}");
        }

        var standless = new List<string>();
        foreach (var body in bodies.Where(b => b.Aid >> 28 != 2))
        {
            bool Has(uint animation, uint weapon) => arts.Contains(AreaDataOwner.CritterArtPath(body.Aid | (animation << 6) | weapon, Name));
            var (stand, walk, armedWalk, fall) = (Has(0, 0), Has(1, 0), Has(1, 1), Has(7, 0));
            if (stand && walk && fall) continue;
            var drawn = Drawn(body.Aid);
            if (!stand) { standless.Add(body.Label); Assert.IsFalse(armedWalk, $"{body.Label}: a body that stands on part 1 has a part 1 walk, which the move set would take for part 0"); }
            Console.WriteLine($"ARC-RENDER-5618 {body.Label} stand={stand} walk={walk} fall={fall} drawn-now={drawn} trait-spells={(body.Aid >> 28 == 12 && species.TryGetValue((int)(body.Aid >> 23 & 31), out var by) ? string.Join(",", by) : "-")} prototypes={string.Join(", ", users.GetValueOrDefault(body.Aid) ?? [])}");
        }
        Console.WriteLine($"ARC-RENDER-5618 trait species: {string.Join("; ", species.Select(p => $"{p.Key} by {string.Join(",", p.Value)}"))}");
        Assert.AreEqual((82, 0), (bodies.Length, differ.Count), "the held files tell the pairs art/missing.dat marks");
        // First observation 2026-12-25: the air elemental (Summon Air Elemental, Body of Air) and the familiars (unique 33, summon list 3) are the ones a spell makes; the repair gives each its stand.
        CollectionAssert.AreEqual(new[] { "species 28 AIR", "unique 20 dgnuw", "unique 29 Kr2uw", "unique 33 FM1uw" }, standless, "the bodies without a stand of weapon part 0 changed");
        Assert.IsTrue(bodies.Where(b => b.Aid >> 28 != 2).All(b => Drawn(b.Aid)), "every monster and unique NPC body has a stand after the repair");
    }
}
