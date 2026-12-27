using System.Globalization;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5587 opt-in census (<c>DAT_ROOT</c>, ledger VL9): the installed scripts that ask for the critters in vicinity (0x440FF0, focus kinds 8 and 9) in a run a host starts, and what their loops do to a critter the session
/// created: one no script names (a summon, most creatures) and one whose name a loop tests (a generator's copy, a script's create object or transform, a summon). Static: a loop body is walked with the looped object an NPC of that
/// name, every other condition open both ways. Numbers only: scripts, lines, names, action types; no game text.
/// </summary>
[TestClass]
public sealed class VicinityCreatedCritterCensusRealDataTests
{
    private const int PrototypeOffset = 20, NameSlot = 21, NpcFlagsField = 69, NpcObject = 16, PcObject = 15, NoName = -1;
    private const uint GeneratorNpc = 0x80000;

    // What a loop body reads or where it goes, no effect on anyone.
    private static readonly HashSet<int> Quiet = [ScrCatalogue.Action.DoNothing, ScrCatalogue.Action.Goto, ScrCatalogue.Action.LoopEnd, ScrCatalogue.Action.GetObjectType,
        ScrCatalogue.Action.DistanceBetween, ScrCatalogue.Action.GetStat, ScrCatalogue.Action.GetReaction];

    [TestMethod, TestCategory("RealData")]
    public void The_installed_vicinity_loops_that_meet_a_created_critter_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        var names = CreatedNames(root, census);
        var asking = new SortedSet<int>();
        var any = new SortedDictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        var named = new SortedDictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        foreach (var context in census.Walk())
        {
            if (census.ProgramOf(context.Script) is not { } program) continue;
            foreach (var number in ScrAdmission.ReachableLines(program, context.Line))
            {
                var line = program.Lines[number];
                foreach (var clause in line.Condition.Type == ScrCatalogue.Condition.True ? [line.OnTrue] : new[] { line.OnTrue, line.OnFalse })
                {
                    if (!Asks(clause)) continue;
                    asking.Add(context.Script);
                    var row = string.Create(CultureInfo.InvariantCulture, $"{context.Script}:{number}");
                    if (clause.Type != ScrCatalogue.Action.LoopFor) { any[row] = [clause.Type]; continue; }
                    var plain = Effects(program, number, NoName);
                    if (plain.Count > 0) any[row] = plain;
                    foreach (var name in names)
                        if (Effects(program, number, name).Except(plain).ToArray() is { Length: > 0 } more) named[row + " name " + name.ToString(CultureInfo.InvariantCulture)] = [.. more];
                }
            }
        }
        static string Show(SortedDictionary<string, SortedSet<int>> rows) => string.Join("; ", rows.Select(r => r.Key + " a" + string.Join(",", r.Value)));
        Console.WriteLine($"ARC-MAGIC-5587 asking={asking.Count} created-names={names.Count}");
        Console.WriteLine("ARC-MAGIC-5587 any created critter: " + Show(any));
        Console.WriteLine("ARC-MAGIC-5587 created critter by name: " + Show(named));
        // The record of 2026-12-24. Action types: 1 and 2 returns, 3 the loop is left, 20 loop break, 6 change script, 10 to 12 variables, 21 follow, 23 float line, 36 attack, 37 random, 45 and 46 standpoints, 54 call in, 61 and 120 spell and eye candy,
        // 74 run to, 77 add effect, 81 call script ex, 109 stop attacking, 127 toggle item display.
        Assert.AreEqual((201, 14), (asking.Count, names.Count));
        Assert.AreEqual("1033:1 a3; 1041:8 a45,46,74; 1105:18 a3; 1105:57 a10,20,23; 1243:23 a10; 1287:18 a23,36; 1387:2 a3; 1405:12 a36; 1441:16 a3; 1452:72 a37; 1475:0 a37,54; 1627:2 a36; 1632:1 a36; 1844:3 a23; "
            + "1864:3 a10; 2106:2 a2; 2145:33 a127; 2712:9 a36,61,120; 29006:0 a1,54,77; 29017:1 a36; 2969:3 a10; 30064:11 a61,120; 30070:2 a11; 30070:7 a12,20,36,61,120; 30074:8 a61; "
            + "30117:0 a3; 30118:0 a3; 30119:0 a3; 30120:0 a3; 30124:0 a3; 30125:0 a3; 30126:0 a3; 30127:0 a3", Show(any));
        Assert.AreEqual("1942:1 name 6648 a6,20,36; 2198:11 name 6660 a109; 2198:5 name 6659 a10,81,109; 2201:4 name 6659 a6,21; 2798:13 name 6680 a11; 30098:3 name 6676 a11; 30128:3 name 6680 a11; 30129:3 name 6681 a11", Show(named));
    }

    /// <summary>ARC-MAGIC-5646 (ledger VL11): Steamwoven lists the PC first of its sector in a tile script's run. For each installed tile script that loops over the critters: what a pass does to an NPC it does not look for and to a PC. The PC's place
    /// counts only where one of the two passes leaves the loop (3) and the other acts: script 1387 alone. A new row here is a tile script to check by hand.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_tile_scripts_that_read_the_critter_list_go_through_it_but_1387()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        var rows = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var context in census.Walk().Where(c => c.Kind is ScriptContextCensus.TileKind))
            if (census.ProgramOf(context.Script) is { } program)
                foreach (var number in ScrAdmission.ReachableLines(program, context.Line))
                {
                    var line = program.Lines[number];
                    foreach (var clause in line.Condition.Type == ScrCatalogue.Condition.True ? [line.OnTrue] : new[] { line.OnTrue, line.OnFalse })
                        if (Asks(clause))
                            rows.Add(clause.Type != ScrCatalogue.Action.LoopFor ? $"{context.Script}:{number} no loop"
                                : $"{context.Script}:{number} npc {string.Join(",", Effects(program, number, NoName))} pc {string.Join(",", Effects(program, number, NoName, PcObject))}");
                }
        Console.WriteLine("ARC-MAGIC-5646 tile scripts: " + string.Join("; ", rows));
        // 1387: an NPC ends the loop, a PC gets the quest state (16). 1451 acts for a PC and passes over an NPC; 1475 acts for NPCs and passes over a PC. The others pass over both: they look for one name.
        string[] quiet = ["1361:5", "1362:4", "1369:3", "1438:4", "1596:10", "1608:5", "1648:2", "1713:4", "2061:4", "2198:11", "2198:5", "2258:3", "2286:6", "2287:3", "2296:2", "2296:6", "2768:6", "2930:5", "3004:4", "3032:3", "3071:3"];
        CollectionAssert.AreEquivalent(quiet.Select(r => r + " npc  pc ").Concat(["1387:2 npc 3 pc 16", "1451:2 npc  pc 5,7,20", "1475:0 npc 37,54 pc "]).ToArray(), rows.ToArray());
    }

    private static bool Asks(ScrClause clause) => ScrCatalogue.Signature(ScrClauseSide.OnTrue, clause.Type) is { } roles
        && Enumerable.Range(0, roles.Count).Any(slot => roles[slot] == ScrOperandRole.Object && (ScrFocusKind)clause.Kind(slot) is ScrFocusKind.EveryoneInVicinity or ScrFocusKind.AnyoneInVicinity);

    /// <summary>The action types a pass of the loop at <paramref name="loop"/> can reach for an NPC of <paramref name="name"/> (or a PC, <paramref name="type"/>), less the quiet ones; a goto (3) stands for a pass that leaves the loop, so the critters listed after it are not met.</summary>
    private static SortedSet<int> Effects(ScrProgram program, int loop, int name, int type = NpcObject)
    {
        var effects = new SortedSet<int>(); var seen = new HashSet<int>(); var work = new Stack<int>([loop + 1]);
        var end = Enumerable.Range(loop + 1, program.Count - loop - 1).FirstOrDefault(i => program.Lines[i] is var l && (l.OnTrue.Type == ScrCatalogue.Action.LoopEnd || l.Condition.Type != ScrCatalogue.Condition.True && l.OnFalse.Type == ScrCatalogue.Action.LoopEnd), program.Count - 1);
        // The variables the body fills with the looped object's type.
        var types = Enumerable.Range(loop + 1, end - loop - 1).Select(i => program.Lines[i].OnTrue)
            .Where(c => c.Type == ScrCatalogue.Action.GetObjectType && Looped(c, 0)).Select(c => (c.Kind(1), c.Value(1))).ToHashSet();
        while (work.TryPop(out var at))
        {
            if (at <= loop || at > end) { effects.Add(ScrCatalogue.Action.Goto); continue; }
            if (!seen.Add(at)) continue;
            var line = program.Lines[at];
            bool? holds = line.Condition.Type switch
            {
                ScrCatalogue.Condition.True => true,
                ScrCatalogue.Condition.IsNamed when Looped(line.Condition, 0) => line.Condition.Value(1) == name,
                ScrCatalogue.Condition.Equal when types.Contains((line.Condition.Kind(0), line.Condition.Value(0))) && line.Condition.Value(1) is PcObject or NpcObject => line.Condition.Value(1) == type,
                _ => null,
            };
            foreach (var clause in holds is { } known ? [known ? line.OnTrue : line.OnFalse] : new[] { line.OnTrue, line.OnFalse })
            {
                if (!Quiet.Contains(clause.Type)) effects.Add(clause.Type);
                if (clause.Type is ScrCatalogue.Action.ReturnSkipDefault or ScrCatalogue.Action.ReturnRunDefault or ScrCatalogue.Action.LoopBreak or ScrCatalogue.Action.LoopEnd) continue;
                work.Push(clause.Type == ScrCatalogue.Action.Goto ? clause.Value(0) : at + 1);
            }
        }
        return effects;
    }

    private static bool Looped(ScrClause clause, int slot) => (ScrFocusKind)clause.Kind(slot) == ScrFocusKind.CurrentLoopedObject;

    /// <summary>The names of the critters the game creates at run time: the monster generators' templates, the prototypes a script's create object (52) or transform (40) gives as a number and the summons'.</summary>
    private static SortedSet<int> CreatedNames(string root, ScriptContextCensus census)
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var read = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number) => read.TryGetValue(number, out var known) ? known : read[number] = catalog.ReadPrototype(number).Prototype;
        long? Field(WorldObject placed, int slot) =>
            (placed.Fields.TryGetValue(slot, out var own) ? own : placed.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(slot) : null)?.Number;
        var names = new SortedSet<int>();
        foreach (var map in catalog.Maps)
            foreach (var placed in map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
                if (placed.Type == NpcObject && Field(placed, NpcFlagsField) is { } flags && (unchecked((uint)flags) & GeneratorNpc) != 0 && Field(placed, NameSlot) is { } name) names.Add((int)name);
        var prototypes = new SortedSet<int>(SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original).Data!.Records.Records.SelectMany(r => r.Components).Select(c => c.Data).OfType<SummonData>()
            .Where(s => s.Prototype > 0).Select(s => s.Prototype + PrototypeOffset));
        foreach (var program in census.Walk().Select(c => c.Script).Distinct().Select(census.ProgramOf).OfType<ScrProgram>())
            foreach (var clause in program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }))
                if (clause.Type is ScrCatalogue.Action.CreateObject or ScrCatalogue.Action.TransformObject && clause.Kind(0) == (byte)ScrValueKind.Number) prototypes.Add(clause.Value(0) + PrototypeOffset);
        foreach (var number in prototypes)
            if (Prototype(number) is { Type: NpcObject } made && Field(made, NameSlot) is { } name) names.Add((int)name);
        return names;
    }
}
