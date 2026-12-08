using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4175 (ledger AR9): whom the installed scripts ask get armor (32) of, to decide whether any can see the answer for an NPC the session dressed
/// (<see cref="AreaUseScriptHost.ArmorOf"/> answers 0 for one without body armour whatever its stored art holds).
/// </summary>
[TestClass]
public sealed class GetArmorAskedCensusRealDataTests
{
    private const int ScriptsField = 31, NameField = 22, NpcType = 16, PcType = 15;

    private static IEnumerable<(ScrClause Clause, int Line)> Actions(ScrProgram program, int type) => program.Lines.SelectMany(line =>
        new[] { line.OnTrue, line.Condition.Type == ScrCatalogue.Condition.True ? null : line.OnFalse }
            .Where(clause => clause is not null && clause.Type == type).Select(clause => (clause!, line.Number)));

    // What a script on a slot of <paramref name="point"/> can run or attach on its own object: call script and change this script keep the point, change script on the attachee names one.
    private static IEnumerable<(int Point, int Script)> Next(int point, ScrProgram program) =>
        Actions(program, ScrCatalogue.Action.CallScript).Concat(Actions(program, ScrCatalogue.Action.ChangeThisScript)).Select(a => (point, a.Clause.Value(0)))
            .Concat(Actions(program, ScrCatalogue.Action.ChangeScript).Where(a => (ScrFocusKind)a.Clause.Kind(0) == ScrFocusKind.Attachee).Select(a => (a.Clause.Value(1), a.Clause.Value(2))))
            .Where(n => n.Item2 > 0);

    // The names a script tests the object of a focus kind for.
    private static long[] Named(ScrProgram program, ScrFocusKind kind) =>
        program.Lines.Where(l => l.Condition.Type == ScrCatalogue.Condition.IsNamed && l.Condition.Kind(0) == (byte)kind).Select(l => (long)l.Condition.Value(1)).ToArray();

    /// <summary>Opt-in (DAT_ROOT = the game folder): every get armor line asks the triggerer, only dialogs (point 9, the PC) and one tile script reach them, that tile script ends the same for any NPC, and no call script ex gives such a dialog script another triggerer.</summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void No_installed_script_can_see_get_armor_of_an_npc()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var programs = content.Names.Names.Select(name => (name.Number, content.Script(name.Number).Program)).Where(s => s.Program is not null)
            .ToDictionary(s => s.Number, s => s.Program!);

        // Every get armor line of the installation, whether or not a root reaches it: all ask the triggerer.
        var asked = programs.OrderBy(s => s.Key).SelectMany(s => Actions(s.Value, ScrCatalogue.Action.GetArmor).Select(a => (s.Key, a.Line, Kind: (ScrFocusKind)a.Clause.Kind(0)))).ToArray();
        CollectionAssert.AreEqual(new[] { (1000, 11), (1047, 12), (1474, 0), (2232, 6), (2234, 6), (2239, 6) }, asked.Select(a => (a.Key, a.Line)).ToArray());
        Assert.IsTrue(asked.All(a => a.Kind == ScrFocusKind.Triggerer), "a get armor line asks another object than the triggerer: read ledger AR9 again");
        var reached = census.Walk().Where(c => census.Reaches(c, ScrCatalogue.Action.GetArmor)).Select(c => (c.Kind, c.Script)).Distinct().Order().ToArray();
        CollectionAssert.AreEqual(new[] { (ScriptContextCensus.DialogKind, 1000), (ScriptContextCensus.DialogKind, 1047), (ScriptContextCensus.DialogKind, 2232),
            (ScriptContextCensus.DialogKind, 2234), (ScriptContextCensus.DialogKind, 2239), (ScriptContextCensus.TileKind, 1474) }, reached);

        // A call or change whose script or line is computed is not followed by the census: the installation holds none, so no context is missing above.
        Assert.AreEqual(0, census.Unfollowed.Count, "a computed call or change may enter a get armor script: " + string.Join(",", census.Unfollowed.Select(u => u.Script).Distinct().Order()));

        // Tile script 1474, which a walking NPC triggers too: it stores into a local variable (lost when the run ends), armour other than 0 returns at line 1, and 0 goes on to line 3, which returns the same way
        // for a triggerer that is no PC.
        var tile = programs[1474].Lines;
        var stored = (tile[0].OnTrue.Kind(1), tile[0].OnTrue.Value(1));
        Assert.AreEqual((byte)ScrValueKind.LocalVariable, stored.Item1, "1474:0 stores into a local variable");
        Assert.AreEqual((stored, ((byte)ScrValueKind.Number, 0)), ((tile[1].Condition.Kind(0), tile[1].Condition.Value(0)), (tile[1].Condition.Kind(1), tile[1].Condition.Value(1))), "1474:1 compares it with 0");
        foreach (var number in new[] { 1, 3 })
            Assert.AreEqual((ScrCatalogue.Condition.Equal, ScrCatalogue.Action.DoNothing, ScrCatalogue.Action.ReturnRunDefault), (tile[number].Condition.Type, tile[number].OnTrue.Type, tile[number].OnFalse.Type), $"1474:{number}");
        Assert.AreEqual((ScrCatalogue.Action.GetObjectType, (byte)ScrFocusKind.Triggerer), (tile[2].OnTrue.Type, tile[2].OnTrue.Kind(0)), "1474:2");
        Assert.AreEqual(PcType, tile[3].Condition.Value(1), "1474:3 tests the PC's object type");

        // The NPCs that can hold one of the dialog scripts, from the map data or by a script they run: every (point, script) their attachments reach through call script, change this script and change script on
        // their own slots, with their name.
        var dialogs = reached.Where(r => r.Kind == ScriptContextCensus.DialogKind).Select(r => r.Script).ToHashSet();
        var leading = new HashSet<int>(dialogs);
        for (var grown = true; grown;)
        {
            grown = false;
            foreach (var (number, program) in programs)
                if (!leading.Contains(number) && Next(0, program).Any(n => leading.Contains(n.Script))) grown = leading.Add(number);
        }
        var catalog = WorldCatalog.Open(stack);
        var carried = new HashSet<int>(); var names = new SortedSet<long>(); var holders = 0; var inData = 0;
        void Object(WorldObject instance)
        {
            var proto = instance.PrototypeNumber is { } number ? catalog.ReadPrototype(number).Prototype : null;
            var slots = (instance.Fields.TryGetValue(ScriptsField, out var own) ? own : proto?.Fields.GetValueOrDefault(ScriptsField))?.Elements
                .Where(e => e.Words.Count == 3 && e.Words[2] > 0).Select(e => (Point: e.Key, Script: (int)e.Words[2])).ToArray() ?? [];
            var chain = new HashSet<(int Point, int Script)>(slots);
            for (var work = new Queue<(int Point, int Script)>(slots); work.TryDequeue(out var slot);)
                if (programs.TryGetValue(slot.Script, out var program))
                    foreach (var next in Next(slot.Point, program))
                        if (chain.Add(next)) work.Enqueue(next);
            if (!chain.Any(c => c.Point == ScrPoint.Dialog && dialogs.Contains(c.Script))) return;
            Assert.AreEqual(NpcType, instance.Type);
            holders++;
            if (slots.Any(c => c.Point == ScrPoint.Dialog && dialogs.Contains(c.Script))) inData++;
            carried.UnionWith(chain.Select(c => c.Script));
            names.Add((instance.Fields.TryGetValue(NameField, out var name) ? name : proto!.Fields[NameField]).Number!.Value);
        }
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles)
                foreach (var item in catalog.ReadSector(map, coordinate).Sector?.Objects ?? []) Object(item);
            foreach (var item in catalog.ReadMobiles(map).Objects) Object(item);
        }
        // A change script that gives another object a dialog of such a chain makes it a holder too: the object is known by the name the script tests it for, and its chain joins the carried scripts.
        var given = new SortedSet<long>();
        foreach (var (number, program) in programs)
            foreach (var (change, _) in Actions(program, ScrCatalogue.Action.ChangeScript))
            {
                var target = (ScrFocusKind)change.Kind(0);
                if (target == ScrFocusKind.Attachee || change.Value(1) != ScrPoint.Dialog || !leading.Contains(change.Value(2))) continue;
                var tested = Named(program, target);
                Assert.AreNotEqual(0, tested.Length, $"script {number} gives an object of unknown name a get armor dialog");
                given.UnionWith(tested);
                for (var work = new Queue<int>([change.Value(2)]); work.TryDequeue(out var next);)
                    if (carried.Add(next) && programs.TryGetValue(next, out var then))
                        foreach (var after in Next(ScrPoint.Dialog, then)) work.Enqueue(after.Script);
            }
        CollectionAssert.AreEqual(new long[] { 6415 }, given.ToArray());
        names.UnionWith(given);
        Console.WriteLine($"ARC-SCRIPT-4175 holders={holders} in-data={inData} names=[{string.Join(",", names)}]");
        Assert.AreEqual((12, 10), (holders, inData));
        CollectionAssert.AreEqual(new long[] { 17079, 30001, 30037, 30421, 30422 }, names.Except(given).ToArray());

        // Call script ex of a dialog point with a triggerer other than the player: none can run one of those dialog scripts. On the caller's own object, the caller is on no holder; on another
        // object, every name the caller tests that object for is no holder's.
        var unproven = new SortedSet<int>(); var calls = 0;
        foreach (var (script, program) in programs)
            foreach (var (call, _) in Actions(program, ScrCatalogue.Action.CallScriptEx))
            {
                if (call.Kind(1) == (byte)ScrValueKind.Number && call.Value(1) != ScrPoint.Dialog || (ScrFocusKind)call.Kind(3) == ScrFocusKind.Player) continue;
                calls++;
                var target = (ScrFocusKind)call.Kind(0);
                if (target == ScrFocusKind.Attachee) { if (carried.Contains(script)) unproven.Add(script); continue; }
                var tested = Named(program, target);
                if (tested.Length == 0 || tested.Any(names.Contains)) unproven.Add(script);
            }
        Console.WriteLine($"ARC-SCRIPT-4175 holders={holders} dialog-point call-ex lines with another triggerer={calls} unproven=[{string.Join(",", unproven)}]");
        Assert.AreEqual(0, unproven.Count, "a call script ex may run a get armor dialog with another triggerer: " + string.Join(",", unproven));
    }
}
