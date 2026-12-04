using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-1620 (ledger TI6): the use host's set and the talk sets hold the script action attack (36) and stay inside the latest set; the opt-in check counts the installed scripts that carry it and how many each set admits whole.</summary>
[TestClass]
public sealed class AreaScriptAttackAdmissionTests
{
    [TestMethod]
    public void The_use_placed_heartbeat_dying_and_talk_sets_hold_attack_and_stay_inside_the_latest_set()
    {
        foreach (var set in new[] { AreaUseScriptHost.Admission, AreaScriptHost.TalkAdmission, AreaScriptHost.SkillTalkAdmission })
        {
            Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.Attack), set.Id);
            Assert.IsTrue(set.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest), set.Id);
        }
        // A talk with no use host of its map has no AI path to raise the event through: the plain dialog sets do not hold it.
        foreach (var set in new[] { AreaScriptHost.Admission, AreaScriptHost.SkillAdmission })
            Assert.IsFalse(set.Actions.Contains(ScrCatalogue.Action.Attack), set.Id);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_with_an_attack_are_admitted_by_the_hosts_sets()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in attack check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var content = ScriptContent.Over(opened.Stack!);
        var sets = new (string Name, ScrAdmissionSet Set)[] { ("S33", ScrAdmissionSet.S33), ("use host", AreaUseScriptHost.Admission), ("talk", AreaScriptHost.TalkAdmission), ("skill talk", AreaScriptHost.SkillTalkAdmission) };
        var counts = sets.ToDictionary(s => s.Name, _ => 0);
        var carriers = new List<int>();
        foreach (var number in Enumerable.Range(0, ScrCatalogue.MaxScriptNumber + 1))
        {
            if (content.Script(number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            if (!program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Any(c => c.Type == ScrCatalogue.Action.Attack)) continue;
            carriers.Add(number);
            foreach (var (name, set) in sets) if (ScrAdmission.Admit(program, set).IsAdmitted) counts[name]++;
        }
        Console.WriteLine($"installed scripts with an attack {carriers.Count}; admitted whole: " + string.Join(", ", counts.Select(c => $"{c.Key} {c.Value}")));
        // 79 installed scripts carry the action (111 clauses, the census of ScrAttackActionCensusRealDataTests): S33 admits 32 whole, the use host's one set (ARC-SCRIPT-3914; with transform object, ARC-SCRIPT-3915, scripts 1105, 1198, 3087 and the thrown item's 29017 too) 76, the talk sets 75 and 76.
        // ARC-SCRIPT-3528: with the combat readings (get weapon type, get armor coverage) the whole-interpreter sets admit the script that held one of them.
        // ARC-SCRIPT-4067: with the gold and follower commands the use host's set admits every carrier.
        Assert.AreEqual((79, 32, 79, 78, 79), (carriers.Count, counts["S33"], counts["use host"], counts["talk"], counts["skill talk"]));
    }
}
