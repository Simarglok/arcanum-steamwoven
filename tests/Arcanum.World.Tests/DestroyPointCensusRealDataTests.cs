using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-2686 opt-in census (DAT_ROOT = the game folder, ledger BS2, BS3a): the destroy points (2) the 79 maps' objects carry, by object type and script, each script against
/// <see cref="AreaUseScriptHost.Admission"/>. The original always runs the point (0x43CCA0); the host keeps the object when a point's run does not apply, so a script the set refuses
/// would make an object that can never be broken. <c>ARC_DESTROY_POINT_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class DestroyPointCensusRealDataTests
{
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_destroy_points_by_object_type_against_the_destroy_point_set()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var report = new List<string>();
        var first = InteriorLoads.Load(root, "crematorium-lev 1")!;
        var rows = new Dictionary<(int Type, int Script), int>();
        // ARC-SCRIPT-2722 (OD4): the original fires a trap before the break, whose destroy point runs inside it; the host runs the destroy point first. It matters only for an object that has both, so count them.
        var trappedWithPoint = new List<string>();
        var maps = 0;
        foreach (var destination in first.Destinations!.Values)
        {
            if (InteriorLoads.Load(root, destination.Name) is not { } load) continue;
            maps++;
            foreach (var row in load.Snapshot.Objects.GroupBy(AreaUseScriptHost.EntityId).Select(g => g.First()))
                if (AreaUseScriptHost.LoadedSlot(row, ScrPoint.Destroy) is { Script: > 0 } slot)
                {
                    rows[(row.Type, slot.Script)] = rows.GetValueOrDefault((row.Type, slot.Script)) + 1;
                    // The trap test (0x4BBDD0): the use script's header carries the non-magical (0x1) or magical (0x2) trap flag.
                    if (AreaUseScriptHost.LoadedSlot(row, ScrPoint.Use) is { Script: > 0 } use && content.Script(use.Script) is { Status: ScriptContentStatus.Read, Program: { } useProgram } && (useProgram.FileFlags & 3) != 0)
                        trappedWithPoint.Add($"{destination.Name}: type {row.Type} destroy {slot.Script} use {use.Script}");
                }
        }
        var refused = new List<(int Type, int Script, string Why)>();
        foreach (var ((type, script), count) in rows.OrderBy(r => r.Key.Type).ThenBy(r => r.Key.Script))
        {
            var admitted = content.Script(script) is { Status: ScriptContentStatus.Read, Program: { } program } && ScrAdmission.Admit(program, AreaUseScriptHost.Admission) is { IsAdmitted: true };
            var why = content.Script(script) is { Status: ScriptContentStatus.Read, Program: { } read } ? ScrAdmission.Admit(read, AreaUseScriptHost.Admission).Refusal is { } r ? $"{r.Code}@{r.Line}/{r.Type}/{r.Kind}" : "-" : "unreadable";
            report.Add($"destroy point: object type {type} script {script}: {count} rows, admitted {admitted} {why}");
            if (!admitted) refused.Add((type, script, why));
        }
        // ARC-SCRIPT-3529: the original has no guard against a destroy point that destroys its own object (flag 0x1 is set last), so a script that did would run the point again without end;
        // the nesting policy leaves the object to the running point. The lines below say which destroys the installed point scripts hold.
        var destroys = new List<string>();
        foreach (var script in rows.Keys.Select(k => k.Script).Distinct().Order())
            if (content.Script(script) is { Status: ScriptContentStatus.Read, Program: { } holder })
                foreach (var line in holder.Lines)
                    foreach (var action in new[] { line.OnTrue, line.OnFalse })
                        if (action.Type is ScrCatalogue.Action.Destroy or ScrCatalogue.Action.CallScript or ScrCatalogue.Action.CallScriptEx or ScrCatalogue.Action.ChangeThisScript)
                            destroys.Add($"{script} line {line.Number} action {action.Type} operand0 kind {action.Kind(0)} value {action.Value(0)}");
        report.AddRange(destroys);
        report.Add($"destroy point rows with a trap use script: {trappedWithPoint.Count}");
        report.Add($"maps {maps}");
        if (Environment.GetEnvironmentVariable("ARC_DESTROY_POINT_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);
        foreach (var line in report) Console.WriteLine("DESTROY-POINT-CENSUS|" + line);
        Assert.AreEqual(79, maps);
        // Ledger BS3f: 17 rows over seven scripts; no door (1), container (2) or trap carries a point, and the set admits every script (a run that did not apply keeps the object, so a refused one would never break).
        CollectionAssert.AreEqual(new[] { (3, 2403, 1), (3, 2560, 16), (5, 1275, 1), (7, 1256, 2), (14, 2519, 1), (16, 1257, 1), (16, 2687, 4) },
            rows.OrderBy(r => r.Key.Type).ThenBy(r => r.Key.Script).Select(r => (r.Key.Type, r.Key.Script, r.Value)).ToArray());
        // ARC-SCRIPT-2722: no object with a destroy point is a trap by its use script, so the order of the trap and the destroy point (the original fires the trap first) cannot show with the installed data.
        Assert.AreEqual(0, trappedWithPoint.Count, string.Join("; ", trappedWithPoint));
        // ARC-SCRIPT-3529 (ledger NSC8): no installed destroy-point script reaches its own destroy again, so the original's rerun is not built.
        Assert.AreEqual(0, destroys.Count, string.Join("; ", destroys));
        Assert.AreEqual(0, refused.Count, string.Join("; ", refused.Select(r => $"type {r.Type} script {r.Script}: {r.Why}")));
    }
}
