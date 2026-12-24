using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-1842 (#1322, ledger TI6): the use host's set holds make follow (21) and stays inside the latest set; the opt-in check counts the installed scripts that carry it and how many each set admits whole.</summary>
[TestClass]
public sealed class AreaScriptMakeFollowAdmissionTests
{
    [TestMethod]
    public void The_heartbeat_and_dying_sets_hold_make_follow_and_stay_inside_the_latest_set()
    {
        foreach (var set in new[] { AreaUseScriptHost.Admission })
        {
            Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.MakeFollow), set.Id);
            Assert.IsTrue(set.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest), set.Id);
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_with_a_make_follow_are_admitted_by_the_hosts_sets()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in make follow check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var content = ScriptContent.Over(opened.Stack!);
        var sets = new (string Name, ScrAdmissionSet Set)[] { ("thrown", AreaThrownItemScripts.Admission), ("use host", AreaUseScriptHost.Admission), ("talk", AreaScriptHost.TalkAdmission) };
        var counts = sets.ToDictionary(s => s.Name, _ => new List<int>());
        var carriers = new List<int>();
        foreach (var number in Enumerable.Range(0, ScrCatalogue.MaxScriptNumber + 1))
        {
            if (content.Script(number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            if (!program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Any(c => c.Type == ScrCatalogue.Action.MakeFollow)) continue;
            carriers.Add(number);
            foreach (var (name, set) in sets)
            {
                if (ScrAdmission.Admit(program, set).IsAdmitted) counts[name].Add(number);
            }
        }
        Console.WriteLine($"installed scripts with a make follow {carriers.Count} [{string.Join(",", carriers)}]; admitted whole: " + string.Join("; ", counts.Select(c => $"{c.Key} [{string.Join(",", c.Value)}]")));
        // 20 installed scripts carry the action. The thrown item set admits the four creature item scripts (1022, 1343, 30008, 30300, ledger TI6) and, with the use host's effect actions (ARC-SCRIPT-3587), 1058; that
        // set gained the weapons' hit and miss readings with ARC-SCRIPT-2835, which admits 30117, 30119, 30124 and 30126 too; the use host's one set
        // (ARC-SCRIPT-3914) admits eighteen: with transform object (ARC-SCRIPT-3915) the item scripts 1022, 1343, 30008 and 30300 too.
        CollectionAssert.AreEqual(new[] { 1022, 1046, 1058, 1116, 1196, 1280, 1343, 1605, 1647, 1673, 1680, 1825, 2201, 2632, 30008, 30117, 30119, 30124, 30126, 30300 }, carriers);
        CollectionAssert.AreEqual(new[] { 1022, 1058, 1343, 30008, 30117, 30119, 30124, 30126, 30300 }, counts["thrown"]);
        // ARC-SCRIPT-4067: with has max followers the two that ask it (1116, 1605) too, so the set admits every carrier.
        CollectionAssert.AreEqual(carriers, counts["use host"]);
        // ARC-SCRIPT-3563: the talk set holds make follow too (the use host's one object-state path applies it).
        Assert.AreEqual(19, counts["talk"].Count);
        // The dying scripts 30118 and 30127 (a free Create Undead, spell 58, by the looped leader at the dying attachee) carry no follow and run whole under the use host's set.
        foreach (var number in new[] { 30118, 30127 })
        {
            Assert.IsTrue(content.Script(number) is { Status: ScriptContentStatus.Read, Program: { } program } && ScrAdmission.Admit(program, AreaUseScriptHost.Admission).IsAdmitted, number.ToString());
        }
    }
}
