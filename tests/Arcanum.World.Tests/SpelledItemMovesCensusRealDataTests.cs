using System.Globalization;
using System.Text;
using Arcanum.Data;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c> = the game folder): which installed items with item spells the three moves of an item can meet that a script or a default asks for: destroy item named (126), the dialog's hand-over
/// <c>in n</c>, and the attack with a "default throws" weapon. The items are every prototype, every map's mobiles and every sector object, each with its own field or its prototype's. Numbers only, never original text.
/// </summary>
[TestClass]
public sealed class SpelledItemMovesCensusRealDataTests
{
    private const int NameField = 21, FirstSpellField = 49, LastSpellField = 53, WeaponFlagsField = 59, NoSpell = 10000, WeaponType = 5, FirstItemType = 5, LastItemType = 14;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_items_with_item_spells_that_the_named_destroy_the_hand_over_and_the_default_throw_name()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var destroyed = new SortedDictionary<int, SortedSet<int>>();
        foreach (var entry in content.Names.Names)
            if (content.Script(entry.Number) is { Status: ScriptContentStatus.Read, Program: { } program })
                foreach (var action in program.Lines.SelectMany(line => new[] { line.OnTrue, line.OnFalse }).Where(action => action.Type == ScrCatalogue.Action.DestroyItemNamed))
                {
                    Assert.AreEqual((int)ScrValueKind.Number, action.Kind(0), $"script {entry.Number} names the item by a constant");
                    Add(destroyed, action.Value(0), entry.Number);
                }
        var handed = new SortedDictionary<int, SortedSet<int>>();
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".dlg", StringComparison.Ordinal)))
            foreach (var record in DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!, new DlgReaderOptions { Mode = DlgReadMode.Original }).Records)
                foreach (var name in Taken(record.Action.Bytes))
                    Add(handed, name, int.Parse(string.Concat(key[(key.LastIndexOf('/') + 1)..].TakeWhile(char.IsAsciiDigit)), CultureInfo.InvariantCulture));

        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number)
        {
            if (!prototypes.TryGetValue(number, out var known)) prototypes[number] = known = catalog.ReadPrototype(number).Prototype;
            return known;
        }
        var spelled = new SortedDictionary<(int Name, int Type, string Spells), int>();
        var throwing = new SortedDictionary<(int Name, string Spells), int>();
        void Note(WorldObject item, WorldObject? prototype)
        {
            if (item.Type is < FirstItemType or > LastItemType) return;
            long? Number(int field) => (item.Fields.GetValueOrDefault(field) ?? prototype?.Fields.GetValueOrDefault(field))?.Number;
            var name = (int)(Number(NameField) ?? 0);
            var spells = string.Join(',', Enumerable.Range(FirstSpellField, LastSpellField - FirstSpellField + 1).Select(Number).Where(spell => spell is { } known && known != NoSpell));
            if (spells.Length > 0) spelled[(name, item.Type, spells)] = spelled.GetValueOrDefault((name, item.Type, spells)) + 1;
            if (item.Type == WeaponType && ((CombatWeaponFlags)(uint)(Number(WeaponFlagsField) ?? 0) & CombatWeaponFlags.DefaultThrows) != 0)
                throwing[(name, spells)] = throwing.GetValueOrDefault((name, spells)) + 1;
        }
        foreach (var number in catalog.PrototypeNumbers.Order()) if (Prototype(number) is { } prototype) Note(prototype, null);
        foreach (var map in catalog.Maps)
        {
            foreach (var item in catalog.ReadMobiles(map).Objects) Note(item, item.PrototypeNumber is { } own ? Prototype((int)own) : null);
            foreach (var coordinate in map.SectorFiles)
                foreach (var item in catalog.ReadSector(map, coordinate).Sector!.Objects) Note(item, item.PrototypeNumber is { } own ? Prototype((int)own) : null);
        }
        string[] Met(SortedDictionary<int, SortedSet<int>> asked) =>
            [.. spelled.Where(item => asked.ContainsKey(item.Key.Name)).Select(item => $"name {item.Key.Name} type {item.Key.Type} spells {item.Key.Spells} by {string.Join(',', asked[item.Key.Name])}")];
        Console.WriteLine($"SPELLED-MOVES|spelled names {spelled.Keys.Select(k => k.Name).Distinct().Count()}; destroyed names {destroyed.Count}; handed names {handed.Count}");
        foreach (var line in Met(destroyed)) Console.WriteLine("SPELLED-MOVES|destroy: " + line);
        foreach (var line in Met(handed)) Console.WriteLine("SPELLED-MOVES|hand-over: " + line);
        foreach (var (key, count) in throwing) Console.WriteLine($"SPELLED-MOVES|throws: name {key.Name} spells [{key.Spells}] objects {count}");
        Assert.AreEqual(17, destroyed.Count);
        Assert.AreEqual(102, handed.Count);
        // The named destroy asks for one food only: never worn, and the use that casts its spell destroys it, so no run has it as its source.
        CollectionAssert.AreEqual(new[] { "name 3608 type 9 spells 172 by 1644,2834" }, Met(destroyed));
        // The hand-over takes two weapons (prototypes 6134 and 6132) and a generic item besides food.
        CollectionAssert.AreEqual(new[] { "name 2020 type 5 spells 9,6,4 by 1625", "name 2028 type 5 spells 62 by 1930", "name 5643 type 14 spells 115 by 1929" }, Met(handed).Where(line => !line.Contains(" type 9 ", StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEqual(new[] { (2000, "") }, throwing.Keys.ToArray(), "no weapon that throws by default holds a spell");
    }

    private static void Add(SortedDictionary<int, SortedSet<int>> asked, int name, int by)
    {
        if (!asked.TryGetValue(name, out var known)) asked[name] = known = [];
        known.Add(by);
    }

    // The original's scan (ledger DS1): what is no letter and no '$' is skipped, two characters are the code, the operand is read from right after them.
    private static IEnumerable<int> Taken(IReadOnlyList<byte> field)
    {
        var text = Encoding.Latin1.GetString([.. field]);
        for (var index = 0; index < text.Length;)
        {
            if (!char.IsAsciiLetter(text[index]) && text[index] != '$') { index++; continue; }
            if (index + 1 >= text.Length) yield break;
            if (text.AsSpan(index, 2).Equals("in", StringComparison.OrdinalIgnoreCase))
            {
                var digits = string.Concat(text[(index + 2)..].TrimStart().TakeWhile(char.IsAsciiDigit));
                if (digits.Length > 0) yield return int.Parse(digits, CultureInfo.InvariantCulture);
            }
            index += 2;
        }
    }
}
