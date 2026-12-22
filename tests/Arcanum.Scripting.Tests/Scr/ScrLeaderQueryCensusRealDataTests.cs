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
                    rows.Add($"{ScriptNumber(key)}|line {line.Number}|following|follower {(ScrFocusKind)line.Condition.Kind(0)}|leader {(ScrFocusKind)line.Condition.Kind(1)}");
                foreach (var (side, clause) in new[] { ("true", line.OnTrue), ("false", line.OnFalse) })
                    if (clause.Type == ScrCatalogue.Action.MakeFollow)
                        rows.Add($"{ScriptNumber(key)}|line {line.Number}|make follow {side}|follower {(ScrFocusKind)clause.Kind(0)}|leader {(ScrFocusKind)clause.Kind(1)}");
            }
        }
        foreach (var row in rows) Console.WriteLine("LEADER-CENSUS|" + row);
        Console.WriteLine($"LEADER-CENSUS|rows {rows.Count}");
        // 148 rows: 127 following tests (follower, leader): attachee-player 58, attachee-triggerer 29, triggerer-player 16, looped-player 15, looped-triggerer 5, triggerer-looped 3, attachee-looped 1; and 21 make follows:
        // attachee-triggerer 14, attachee-looped 5, looped-player 1, attachee-player 1. A leader named by the triggerer or the looped object is the player or an NPC, so a leader of another map is reached when a carried companion is it.
        var groups = rows.GroupBy(row => string.Join('|', row.Split('|')[2].Replace("make follow true", "make follow").Replace("make follow false", "make follow"), row.Split('|')[3], row.Split('|')[4])).ToDictionary(g => g.Key, g => g.Count());
        Assert.AreEqual(148, rows.Count);
        CollectionAssert.AreEquivalent(new Dictionary<string, int>
        {
            ["following|follower Attachee|leader Player"] = 58, ["following|follower Attachee|leader Triggerer"] = 29, ["following|follower Triggerer|leader Player"] = 16, ["following|follower CurrentLoopedObject|leader Player"] = 15,
            ["following|follower CurrentLoopedObject|leader Triggerer"] = 5, ["following|follower Triggerer|leader CurrentLoopedObject"] = 3, ["following|follower Attachee|leader CurrentLoopedObject"] = 1,
            ["make follow|follower Attachee|leader Triggerer"] = 14, ["make follow|follower Attachee|leader CurrentLoopedObject"] = 5, ["make follow|follower CurrentLoopedObject|leader Player"] = 1, ["make follow|follower Attachee|leader Player"] = 1,
        }, groups);
    }

    // The script's number only (the file name's leading digits), never its name.
    private static string ScriptNumber(string key) => new(Path.GetFileNameWithoutExtension(key).TakeWhile(char.IsDigit).ToArray());
}
