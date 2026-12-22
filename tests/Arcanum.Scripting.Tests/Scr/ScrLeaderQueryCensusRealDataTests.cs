using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>
/// Opt-in census of ARC-SCRIPT-2773 (<c>DAT_ROOT</c>, the game folder): which installed scripts test a leader (condition 18, the following test) or make a follower (the make follow action), and by which focus kinds
/// their object operands are named. Only script numbers, line numbers and focus kinds are printed, never original text.
/// </summary>
[TestClass]
public sealed class ScrLeaderQueryCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_that_test_a_leader_or_make_a_follower_and_their_operand_focus()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in leader-query census; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var rows = new List<string>();
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".scr", StringComparison.Ordinal)))
        {
            var read = ScrProgram.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!);
            if (read.Program is not { } program) continue;
            foreach (var line in program.Lines)
            {
                if (line.Condition.Type == ScrCatalogue.Condition.FollowingPc)
                    rows.Add($"{Path.GetFileNameWithoutExtension(key)}|line {line.Number}|following|follower {(ScrFocusKind)line.Condition.Kind(0)}|leader {(ScrFocusKind)line.Condition.Kind(1)}");
                foreach (var (side, clause) in new[] { ("true", line.OnTrue), ("false", line.OnFalse) })
                    if (clause.Type == ScrCatalogue.Action.MakeFollow)
                        rows.Add($"{Path.GetFileNameWithoutExtension(key)}|line {line.Number}|make follow {side}|follower {(ScrFocusKind)clause.Kind(0)}|leader {(ScrFocusKind)clause.Kind(1)}");
            }
        }
        foreach (var row in rows) Console.WriteLine("LEADER-CENSUS|" + row);
        Console.WriteLine($"LEADER-CENSUS|rows {rows.Count}");
        // 148 rows: 126 following tests (the follower is the attachee in 88, the looped object in 20, the triggerer in 19; the leader is the player in 89, the triggerer in 34, the looped object in 4) and 22 make follows
        // (the follower is the attachee in 20, the looped object in 1; the leader is the triggerer in 14, the looped object in 5, the player in 2), so a leader named by the triggerer or the looped object (an NPC when a companion triggers) is reached.
        var groups = rows.GroupBy(row => string.Join('|', row.Split('|')[2].Replace("make follow true", "make follow").Replace("make follow false", "make follow"), row.Split('|')[3], row.Split('|')[4])).ToDictionary(g => g.Key, g => g.Count());
        Assert.AreEqual(148, rows.Count);
        Assert.AreEqual(14, groups["make follow|follower Attachee|leader Triggerer"]);
        Assert.AreEqual(29, groups["following|follower Attachee|leader Triggerer"]);
    }
}
