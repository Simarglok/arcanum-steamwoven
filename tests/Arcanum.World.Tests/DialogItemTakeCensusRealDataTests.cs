using System.Globalization;
using System.Text;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-5456 opt-in census (<c>DAT_ROOT</c> = the game folder): the installed dialog actions <c>in n</c> with n ≥ 0 (the party hands item n to the NPC, ledger TK1), and what the items of those names are over every prototype and every
/// map's mobiles: their types, their own move scripts (wield off 25, remove item 28, insert item 21) and the no-drop flag. It bounds what the hand-over by a follower has to run. Numbers only, never original text.
/// </summary>
[TestClass]
public sealed class DialogItemTakeCensusRealDataTests
{
    private const int NameField = 21, ScriptsField = 31, ItemFlagsField = 36, FirstItemType = 5, LastItemType = 14, NoDrop = 0x20;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_items_the_installed_replies_take_from_the_party()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var report = new List<string>();
        var (player, npc, files) = (0, 0, new SortedSet<string>(StringComparer.Ordinal));
        var names = new SortedDictionary<int, int>();
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".dlg", StringComparison.Ordinal)))
            foreach (var record in DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!, new DlgReaderOptions { Mode = DlgReadMode.Original }).Records)
            {
                var taken = Taken(record.Action.Bytes).ToArray();
                if (taken.Length == 0) continue;
                if (record.Role == DlgRecordRole.Npc) npc++; else player++;
                files.Add(key);
                foreach (var name in taken) names[name] = names.GetValueOrDefault(name) + 1;
            }
        report.Add($"fields: player {player} npc {npc} files {files.Count} names {names.Count}");

        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number)
        {
            if (!prototypes.TryGetValue(number, out var known)) prototypes[number] = known = catalog.ReadPrototype(number).Prototype;
            return known;
        }
        var found = new SortedDictionary<(int Name, int Type, string Marks), int>();
        void Item(WorldObject item, WorldObject? prototype)
        {
            if (item.Type is < FirstItemType or > LastItemType) return;
            WorldFieldValue? Field(int field) => item.Fields.GetValueOrDefault(field) ?? prototype?.Fields.GetValueOrDefault(field);
            if (Field(NameField)?.Number is not { } name || !names.ContainsKey((int)name)) return;
            var points = (Field(ScriptsField)?.Elements ?? []).Where(e => e.Words.Count == 3 && e.Words[2] > 0 && e.Key is Arcanum.Session.SessionScriptPoint.WieldOff or Arcanum.Session.SessionScriptPoint.RemoveItem or Arcanum.Session.SessionScriptPoint.InsertItem).Select(e => $"s{e.Key}:{e.Words[2]}");
            var marks = string.Join(" ", points.Concat(((Field(ItemFlagsField)?.Number ?? 0) & NoDrop) != 0 ? new[] { "no-drop" } : []));
            found[((int)name, item.Type, marks)] = found.GetValueOrDefault(((int)name, item.Type, marks)) + 1;
        }
        foreach (var number in catalog.PrototypeNumbers.Order()) if (Prototype(number) is { } prototype) Item(prototype, null);
        foreach (var map in catalog.Maps)
            foreach (var item in catalog.ReadMobiles(map).Objects) Item(item, item.PrototypeNumber is { } number ? Prototype(number) : null);
        foreach (var ((name, type, marks), count) in found) report.Add($"item: name {name} fields {names[name]} type {type} [{marks}] objects {count}");
        foreach (var name in names.Keys.Where(n => found.Keys.All(k => k.Name != n))) report.Add($"no item: name {name} fields {names[name]}");
        foreach (var group in found.Keys.GroupBy(k => k.Type).OrderBy(g => g.Key)) report.Add($"type {group.Key}: names {group.Select(k => k.Name).Distinct().Count()}");
        if (Environment.GetEnvironmentVariable("ARC_DIALOG_TAKE_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);
        foreach (var line in report.Where(l => !l.StartsWith("item:", StringComparison.Ordinal))) Console.WriteLine("DIALOG-TAKE-CENSUS|" + line);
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
                var operand = text.AsSpan(index + 2).TrimStart();
                var digits = 0;
                while (digits < operand.Length && char.IsAsciiDigit(operand[digits])) digits++;
                if (digits > 0) yield return int.Parse(operand[..digits], CultureInfo.InvariantCulture);
            }
            index += 2;
        }
    }
}
