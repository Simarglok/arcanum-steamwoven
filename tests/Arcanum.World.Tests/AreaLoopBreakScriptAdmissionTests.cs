using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-1166 (E5-e, ledger PG15): the use host's set holds loop break (20); the opt-in check counts the installed scripts that use it and how many each set admits whole.</summary>
[TestClass]
public sealed class AreaLoopBreakScriptAdmissionTests
{
    [TestMethod]
    public void The_use_hosts_set_holds_loop_break_and_stay_inside_the_latest_set()
    {
        foreach (var set in new[] { AreaUseScriptHost.Admission })
        {
            Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.LoopBreak), set.Id);
            Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.LoopFor) && set.Actions.Contains(ScrCatalogue.Action.LoopEnd), set.Id);
            Assert.IsTrue(set.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest), set.Id);
        }
        // The dialog host's bare sets run no loops; since ARC-SCRIPT-2198 its talk sets (a use host of the map answering) hold the loop with its break and end.
        foreach (var set in new[] { AreaScriptHost.Admission, AreaScriptHost.SkillAdmission })
            Assert.IsFalse(set.Actions.Contains(ScrCatalogue.Action.LoopBreak), set.Id);
        foreach (var set in new[] { AreaScriptHost.TalkAdmission, AreaScriptHost.SkillTalkAdmission })
            Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.LoopBreak) && set.Actions.Contains(ScrCatalogue.Action.LoopFor) && set.Actions.Contains(ScrCatalogue.Action.LoopEnd), set.Id);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_with_a_loop_break_are_admitted_by_the_hosts_sets()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in loop break check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var content = ScriptContent.Over(opened.Stack!);
        var sets = new (string Name, ScrAdmissionSet Set)[] { ("S38", ScrAdmissionSet.S38), ("S40", ScrAdmissionSet.S40), ("use host", AreaUseScriptHost.Admission) };
        var counts = sets.ToDictionary(s => s.Name, _ => 0);
        var withBreak = 0;
        foreach (var number in Enumerable.Range(0, ScrCatalogue.MaxScriptNumber + 1))
        {
            if (content.Script(number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            if (!program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Any(c => c.Type == ScrCatalogue.Action.LoopBreak)) continue;
            withBreak++;
            foreach (var (name, set) in sets) if (ScrAdmission.Admit(program, set).IsAdmitted) counts[name]++;
        }
        Console.WriteLine($"installed scripts with a loop break {withBreak}; admitted whole: " + string.Join(", ", counts.Select(c => $"{c.Key} {c.Value}")));
        // 22 installed scripts carry a loop break; S40 admits 12 whole and the use host's one set (ARC-SCRIPT-3914; with transform object, ARC-SCRIPT-3915, script 1105 too) 21 (the others hold a command of another slice).
        Assert.AreEqual(0, counts["S38"], "S38 refuses every one of them by construction");
        // ARC-SCRIPT-3528: with the combat readings (get weapon type, get armor coverage) the whole-interpreter sets admit the script that held one of them.
        Assert.AreEqual((22, 12, 22), (withBreak, counts["S40"], counts["use host"]));
    }
}
