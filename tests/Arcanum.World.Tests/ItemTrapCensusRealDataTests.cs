using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Traps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (DAT_ROOT = the game folder; ledger OD4, issue #6246): every installed use script (point 1) of an item, over every prototype and every map's sector files and mobiles, and whether it is a trap as the trap test (0x4BBDD0) asks: the script file's header
/// flags 0x1 or 0x2. An object without its own script field takes its prototype's. A script may leave another number in a slot: its own (change this script), so the numbers an item's use script can reach are asked too, or any object's (change script), so every installed one that writes a use slot is asked. Counts and numbers only.
/// </summary>
[TestClass]
public sealed class ItemTrapCensusRealDataTests
{
    private const int ScriptsField = 31, FirstItemType = 5, LastItemType = 14;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_trapped_items_are_the_two_trap_devices()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var scripts = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number)
        {
            if (!prototypes.TryGetValue(number, out var known)) prototypes[number] = known = catalog.ReadPrototype(number).Prototype;
            return known;
        }
        ScrProgram? Program(int script) => scripts.Script(script) is { Status: ScriptContentStatus.Read, Program: { } program } ? program : null;
        bool Trap(int script) => Program(script) is { } program && TrapRules.Classify(script, program.FileFlags) != TrapClass.None;
        IEnumerable<ScrClause> Actions(int script) => Program(script)?.Lines.SelectMany(line => new[] { line.OnTrue, line.OnFalse }) ?? [];
        var items = new SortedDictionary<int, int>();
        var trapped = new SortedDictionary<(int Type, int Script), int>();
        var traps = new List<(string Where, long Prototype, int Script)>();
        var objects = 0;
        void Note(string where, WorldObject instance)
        {
            var item = instance.Type is >= FirstItemType and <= LastItemType;
            if (item) objects++;
            if (!instance.Fields.TryGetValue(ScriptsField, out var field)) field = instance.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(ScriptsField) : null;
            foreach (var element in field?.Elements ?? [])
            {
                if (element.Words.Count != 3 || element.Key != ScrPoint.Use || element.Words[2] <= 0) continue;
                var script = (int)element.Words[2];
                if (item) items[script] = items.GetValueOrDefault(script) + 1;
                if (item && Trap(script)) traps.Add((where, instance.PrototypeNumber ?? 0, script));
                if (Trap(script)) trapped[(instance.Type, script)] = trapped.GetValueOrDefault((instance.Type, script)) + 1;
            }
        }
        foreach (var number in catalog.PrototypeNumbers.Order())
            if (Prototype(number) is { } prototype) Note($"prototype {number}", prototype);
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles)
                foreach (var instance in catalog.ReadSector(map, coordinate).Sector?.Objects ?? []) Note(map.Name, instance);
            foreach (var instance in catalog.ReadMobiles(map).Objects) Note(map.Name, instance);
        }
        var reached = new SortedSet<int>(items.Keys);
        for (var open = new Queue<int>(items.Keys); open.TryDequeue(out var script);)
            foreach (var action in Actions(script))
                if (action.Type == ScrCatalogue.Action.ChangeThisScript && reached.Add(action.Value(0))) open.Enqueue(action.Value(0));
        var written = new SortedSet<(int By, int Kind, int Script)>();
        foreach (var script in scripts.Names.Names.Select(name => name.Number))
            foreach (var action in Actions(script))
                if (action.Type == ScrCatalogue.Action.ChangeScript && (action.Kind(1) != (byte)ScrValueKind.Number || action.Value(1) == ScrPoint.Use))
                    written.Add((script, action.Kind(2), action.Value(2)));
        Console.WriteLine($"ITEM-TRAP-CENSUS|items {objects} use scripts {string.Join(" ", items.Select(i => $"{i.Key}x{i.Value}"))}");
        Console.WriteLine($"ITEM-TRAP-CENSUS|reached by change this script {string.Join(" ", reached.Except(items.Keys))}; unread {string.Join(" ", reached.Where(script => Program(script) is null))}");
        Console.WriteLine($"ITEM-TRAP-CENSUS|trapped objects {string.Join(" ", trapped.Select(t => $"type{t.Key.Type}:{t.Key.Script}x{t.Value}"))}");
        Console.WriteLine($"ITEM-TRAP-CENSUS|use slots written {string.Join(" ", written)}");
        Console.WriteLine($"ITEM-TRAP-CENSUS|trapped items {string.Join(" ", traps)}");
        // The two script trap devices (15100, 15120), which the hero makes, buys and drops, and one of each in a holder's list on the main map.
        CollectionAssert.AreEquivalent(new[] { ("prototype 15100", 0L, 30001), ("prototype 15120", 0L, 30001), ("arcanum1-024-fixed", 15100L, 30001), ("arcanum1-024-fixed", 15120L, 30001) }, traps);
        Assert.AreEqual(0, reached.Except(items.Keys).Count(), "no item's use script changes its number");
        CollectionAssert.AreEqual(new[] { (2942, (int)ScrValueKind.Number, 2943) }, written.ToArray());
        Assert.IsFalse(Trap(2943), "nor does another script make an object a trap");
        Assert.IsTrue(items.Count > 0 && trapped.Count > 0, "the census reads use scripts, and traps on other objects");
    }
}
