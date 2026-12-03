using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-1163 (E5-a, ledger NS1–NS8): the use, placed, heartbeat and dying sets hold the nine NPC state actions the area hosts apply (change art number 59 since ARC-SCRIPT-1735); the opt-in check counts the installed scripts
/// that use one of the nine actions and how many each set admits whole.</summary>
[TestClass]
public sealed class AreaNpcStateScriptAdmissionTests
{
    [TestMethod]
    public void The_use_placed_heartbeat_and_dying_sets_hold_the_nine_applied_actions_change_art_included()
    {
        foreach (var set in new[] { AreaUseScriptHost.Admission, AreaUseScriptHost.PlacedAdmission, AreaUseScriptHost.HeartbeatAdmission, AreaUseScriptHost.DyingAdmission })
        {
            foreach (var action in ScrAdmissionSet.NpcStateHostActions) Assert.IsTrue(set.Actions.Contains(action), $"{set.Id}: action {action}");
            Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.ChangeArtNumber), set.Id);
            Assert.IsTrue(set.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest), set.Id);
        }
        // The dialog host applies two of them while the shown map's use host answers (ARC-SCRIPT-2198: critter disband through the party, change script through the use host's slot writes): its bare sets stay without the nine, its talk sets hold those two (ARC-SCRIPT-3563: and the reactions and standpoints, which the use host's one object-state path applies in a talk run too).
        foreach (var set in new[] { AreaScriptHost.Admission, AreaScriptHost.SkillAdmission })
            foreach (var action in ScrAdmissionSet.NpcStateActions) Assert.IsFalse(set.Actions.Contains(action), $"{set.Id}: action {action}");
        foreach (var set in new[] { AreaScriptHost.TalkAdmission, AreaScriptHost.SkillTalkAdmission })
            foreach (var action in ScrAdmissionSet.NpcStateActions)
                Assert.AreEqual(action is ScrCatalogue.Action.CritterDisband or ScrCatalogue.Action.ChangeScript or ScrCatalogue.Action.SetReaction or ScrCatalogue.Action.AdjustReaction or ScrCatalogue.Action.SetDayStandpoint or ScrCatalogue.Action.SetNightStandpoint, set.Actions.Contains(action), $"{set.Id}: action {action}");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_with_the_npc_state_actions_are_admitted_by_the_hosts_sets()
    {
        using var content = ScriptAdmissionPins.OpenInstalled();
        var sets = new (string Name, ScrAdmissionSet Set)[] { ("S35", ScrAdmissionSet.S35), ("S36", ScrAdmissionSet.S36), ("use", AreaUseScriptHost.Admission), ("placed", AreaUseScriptHost.PlacedAdmission),
            ("heartbeat", AreaUseScriptHost.HeartbeatAdmission), ("dying", AreaUseScriptHost.DyingAdmission) };
        var perAction = ScrAdmissionSet.NpcStateActions.ToDictionary(a => a, _ => 0);
        IEnumerable<int> Used(ScrProgram program) => program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Select(c => c.Type).Where(ScrAdmissionSet.NpcStateActions.Contains).Distinct();
        // Ledger NS8: the scripts that use one of the nine actions, and per action how many use it.
        var counts = ScriptAdmissionPins.Verify("tests/Arcanum.TerrainViewer.Tests/AreaNpcStateScriptAdmissionTests.pins.txt", "one of the nine NPC state actions (using action N: those with that one)", content,
            program => Used(program).Any(), sets,
            program => { foreach (var action in Used(program)) perAction[action]++; },
            () => perAction.OrderBy(p => p.Key).Select(p => $"using action {p.Key}|{p.Value}"));
        Assert.AreEqual(0, counts["S35"], "S35 refuses every one of them by construction");
    }
}
