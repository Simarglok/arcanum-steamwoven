using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-2852 opt-in census (DAT_ROOT = the game folder, ledger TQ12a): the start-combat (15) and end-combat (16) points the 79 maps' objects carry, by object type and script, each script against
/// <see cref="AreaUseScriptHost.Admission"/>. The points are asked on every AI pass of an NPC in combat mode, so what they hold bounds what the pass-level checks (one slot test, one nesting counter) must serve.
/// </summary>
[TestClass]
public sealed class CombatPointCensusRealDataTests
{
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_combat_points_by_object_type_against_the_admitted_set()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var first = InteriorLoads.Load(root, "crematorium-lev 1")!;
        var rows = new Dictionary<(int Point, int Type, int Script), int>();
        var maps = 0;
        foreach (var destination in first.Destinations!.Values)
        {
            if (InteriorLoads.Load(root, destination.Name) is not { } load) continue;
            maps++;
            foreach (var row in load.Snapshot.Objects.GroupBy(AreaUseScriptHost.EntityId).Select(g => g.First()))
                foreach (var point in new[] { ScrPoint.StartCombat, ScrPoint.EndCombat })
                    if (AreaUseScriptHost.LoadedSlot(row, point) is { Script: > 0 } slot)
                        rows[(point, row.Type, slot.Script)] = rows.GetValueOrDefault((point, row.Type, slot.Script)) + 1;
        }
        var refused = new List<int>();
        var chained = new List<string>();
        foreach (var script in rows.Keys.Select(k => k.Script).Distinct().Order())
        {
            if (content.Script(script) is not { Status: ScriptContentStatus.Read, Program: { } program } || !ScrAdmission.Admit(program, AreaUseScriptHost.Admission).IsAdmitted) { refused.Add(script); continue; }
            foreach (var line in program.Lines)
                foreach (var action in new[] { line.OnTrue, line.OnFalse })
                    if (action.Type is ScrCatalogue.Action.CallScript or ScrCatalogue.Action.CallScriptEx or ScrCatalogue.Action.StopAttacking)
                        chained.Add($"{script} line {line.Number} action {action.Type}");
        }
        Assert.AreEqual(79, maps);
        // Ledger TQ12a: two NPC rows carry a start-combat script (1557, 2454), none an end-combat one; both scripts are admitted and neither reaches the danger setter or another script again.
        CollectionAssert.AreEqual(new[] { (ScrPoint.StartCombat, 16, 1557, 1), (ScrPoint.StartCombat, 16, 2454, 1) },
            rows.OrderBy(r => r.Key.Point).ThenBy(r => r.Key.Script).Select(r => (r.Key.Point, r.Key.Type, r.Key.Script, r.Value)).ToArray());
        Assert.AreEqual(0, refused.Count, string.Join(", ", refused));
        Assert.AreEqual(0, chained.Count, string.Join("; ", chained));
    }
}
