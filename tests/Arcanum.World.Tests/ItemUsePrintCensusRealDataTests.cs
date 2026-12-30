using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The use scripts (point 1) of the installed items that hold a print line (24), themselves or in a script they call. Opt-in census (<c>DAT_ROOT</c>, the game folder; ledger R6691-2, ARC-SCRIPT-6691).
/// Numbers only: script and prototype numbers, item types and counts, no original text.
/// </summary>
[TestClass]
public sealed class ItemUsePrintCensusRealDataTests
{
    private const int ScriptsSlot = 31, FirstItemType = 5, LastItemType = 14;

    [TestMethod, TestCategory("RealData")]
    public void Use_scripts_of_installed_items_print_lines()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var holders = new SortedDictionary<int, SortedDictionary<string, int>>();
        void Look(string where, WorldObject item)
        {
            if (item.Type is < FirstItemType or > LastItemType || !item.Fields.TryGetValue(ScriptsSlot, out var scripts) || scripts.Presence != WorldFieldPresence.Array) return;
            foreach (var slot in scripts.Elements.Where(e => e.Key == ScrPoint.Use && e.Words.Count == 3 && e.Words[2] > 0))
            {
                if (!holders.TryGetValue((int)slot.Words[2], out var held)) holders[(int)slot.Words[2]] = held = new(StringComparer.Ordinal);
                var name = $"{where}type {item.Type}";
                held[name] = held.GetValueOrDefault(name) + 1;
            }
        }
        foreach (var number in catalog.PrototypeNumbers) if (catalog.ReadPrototype(number).Prototype is { } prototype) Look($"prototype {number} ", prototype);
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles)
                if (catalog.ReadSector(map, coordinate).Sector is { } sector && sector.ObjectIssue is null) foreach (var item in sector.Objects) Look("placed ", item);
            foreach (var item in catalog.ReadMobiles(map).Objects) Look("placed ", item);
        }
        var printing = new List<int>();
        foreach (var (script, held) in holders)
        {
            var lines = new List<string>();
            var (queue, seen) = (new Queue<int>([script]), new HashSet<int>());
            while (queue.Count > 0)
            {
                var next = queue.Dequeue();
                if (!seen.Add(next) || content.Script(next).Program is not { } program) continue;
                foreach (var line in program.Lines)
                    foreach (var clause in new[] { line.OnTrue, line.OnFalse })
                    {
                        if (clause.Type == ScrCatalogue.Action.PrintLine) lines.Add($"{next}:{line.Number} type {clause.Value(1)}");
                        if (clause.Type is ScrCatalogue.Action.CallScript or ScrCatalogue.Action.CallScriptIn or ScrCatalogue.Action.CallScriptAt) queue.Enqueue(clause.Value(0));
                    }
            }
            if (lines.Count == 0) continue;
            printing.Add(script);
            Console.WriteLine($"ITEM-USE-PRINT script {script}: {string.Join(", ", lines)}; held by {string.Join(", ", held.Take(6).Select(p => $"{p.Key} x{p.Value}"))}{(held.Count > 6 ? $" and {held.Count - 6} more" : string.Empty)}");
        }
        Console.WriteLine($"ITEM-USE-PRINT {printing.Count} of {holders.Count} use scripts print; food script prints: {printing.Contains(30282)}");
        CollectionAssert.AreEqual(new[] { 1946, 2978, 3047 }, printing, "the use scripts of installed items that print");
    }
}
