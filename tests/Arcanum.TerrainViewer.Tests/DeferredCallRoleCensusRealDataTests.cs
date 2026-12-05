using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4120 opt-in census (DAT_ROOT = the game folder, ledger PC4): the reachable installed lines that queue a call (call script in 54, call script at 55), and among them the ones a script placed on an
/// NPC (object type 16) runs with that NPC as a role: the NPC does not travel, so a PC that leaves while the call waits parks it. <c>ARC_DEFERRED_CALL_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class DeferredCallRoleCensusRealDataTests
{
    private const int ScriptsField = 31, Npc = 16;

    [TestMethod, TestCategory("RealData")]
    public void The_queued_calls_that_can_name_an_npc_the_pc_leaves_are_named()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var roots = InstalledScriptRoots.Read(root);
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number) => prototypes.TryGetValue(number, out var known) ? known : prototypes[number] = catalog.ReadPrototype(number).Prototype;
        var held = new HashSet<(int Point, int Script)>();
        foreach (var map in catalog.Maps)
            foreach (var placed in map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects).Where(o => o.Type == Npc))
            {
                if (!placed.Fields.TryGetValue(ScriptsField, out var field)) field = placed.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(ScriptsField) : null;
                foreach (var e in field?.Elements ?? [])
                    if (e.Words.Count == 3 && e.Words[2] is > 0 and <= ScrCatalogue.MaxScriptNumber && e.Key is >= 0 and < ScrPoint.Count) held.Add(((int)e.Key, (int)e.Words[2]));
            }
        var queued = new SortedSet<(int Script, int Line, bool Branch)>();
        var npc = new SortedDictionary<(int Script, int Line, bool Branch), string>();
        foreach (var context in roots.Census.Walk())
        {
            if (content.Script(context.Script).Program is not { } program) continue;
            foreach (var number in ScrAdmission.ReachableLines(program, context.Line))
            {
                var line = program.Lines[number];
                foreach (var (branch, clause) in new[] { (true, line.OnTrue), (false, line.OnFalse) })
                {
                    if (!branch && line.Condition.Type == ScrCatalogue.Condition.True) continue;
                    if (clause.Type is not (ScrCatalogue.Action.CallScriptIn or ScrCatalogue.Action.CallScriptAt)) continue;
                    var key = (context.Script, number, branch);
                    queued.Add(key);
                    var onNpc = context.Kind.StartsWith("point ", StringComparison.Ordinal) && held.Contains((int.Parse(context.Kind.AsSpan(6), System.Globalization.CultureInfo.InvariantCulture), context.Script));
                    if (onNpc && ((ScrFocusKind)clause.Kind(2) == ScrFocusKind.Attachee || (ScrFocusKind)clause.Kind(3) == ScrFocusKind.Attachee))
                        npc[key] = $"script {context.Script} line {number}: script {clause.Value(0)} line {clause.Value(1)}, {(ScrFocusKind)clause.Kind(2)} {(ScrFocusKind)clause.Kind(3)}, operand {clause.Value(4)}";
                }
            }
        }
        var scripts = npc.Keys.Select(k => k.Script).Distinct().ToArray();
        var report = npc.Values.Append($"queued lines {queued.Count}, naming the NPC attachee of a placed NPC {npc.Count} in {scripts.Length} scripts: {string.Join(",", scripts)}").ToArray();
        if (Environment.GetEnvironmentVariable("ARC_DEFERRED_CALL_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);
        Console.WriteLine(report[^1]);
        Assert.AreEqual((283, 75, 60), (queued.Count, npc.Count, scripts.Length), report[^1]);
    }
}
