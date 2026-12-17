using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-3208 opt-in (<c>DAT_ROOT</c>, the game folder): the census behind ledger FL8 and FL9, the operations a float line's action string holds in the installed
/// scripts. Script and line numbers and operation codes only, no original text.
/// </summary>
[TestClass]
public sealed class FloatActionCensusRealDataTests
{
    // The writes a float line ran before this task (FL7).
    private static readonly string[] Story = ["lf", "lc", "gf", "ru", "qr", "gv", "pv", "pf", "ss"];

    [TestMethod, TestCategory("RealData")]
    public void The_installed_float_lines_add_only_the_reaction_change_and_the_quest_state()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var content = ScriptContent.Over(stack);
        var beyond = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var computed = 0;
        foreach (var name in content.Names.Names)
        {
            if (content.Script(name.Number).Program is not { } program) continue;
            var document = content.Dialog(name.Number).Document;
            var clauses = program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).ToArray();
            string[] Ops(int line) => document is not null && document.TryGetRecord(line, out var record) && record is not null
                ? Regex.Matches(Encoding.Latin1.GetString(record.Action.Bytes.ToArray()), "[A-Za-z$]+").Select(m => m.Value.ToLowerInvariant()).ToArray() : [];
            foreach (var clause in clauses.Where(c => c.Type == ScrCatalogue.Action.FloatLine))
            {
                if (clause.Kind(0) == (byte)ScrValueKind.Number)
                {
                    var ops = Ops(clause.Value(0));
                    if (ops.Any(o => !Story.Contains(o))) beyond[$"{name.Number}:{clause.Value(0)}"] = string.Join(' ', ops);
                    continue;
                }
                // A computed line number: every installed one is a local variable a random action of the same script fills.
                if (document is null || !document.Records.Any(r => Ops(r.Id).Any(o => !Story.Contains(o)))) continue;
                computed++;
                Assert.AreEqual((byte)ScrValueKind.LocalVariable, clause.Kind(0), $"script {name.Number}");
                var ranges = clauses.Where(c => c.Type == ScrCatalogue.Action.Random && c.Kind(2) == (byte)ScrValueKind.LocalVariable && c.Value(2) == clause.Value(0)).ToArray();
                Assert.AreNotEqual(0, ranges.Length, $"script {name.Number}");
                foreach (var range in ranges)
                    for (var line = range.Value(0); line <= range.Value(1); line++)
                        Assert.IsTrue(Ops(line).All(Story.Contains), $"script {name.Number} computed float line {line}");
            }
        }
        CollectionAssert.AreEqual(new[] { "1352:380=lf qu", "1377:110=re", "1680:344=re" }, beyond.Select(p => $"{p.Key}={p.Value}").ToArray());
        Assert.AreNotEqual(0, computed, "the computed floats of scripts with such lines were checked");

        // The production planner admits each of the three lines; the use-host one changes the reaction only.
        foreach (var (script, line, reactionOnly) in new[] { (1352, 380, false), (1377, 110, true), (1680, 344, true) })
        {
            var ports = new AreaUseFloatPorts((_, _) => { });
            var request = new DialogConversationRequest(new DialogNodeId(line),
                new DialogParticipants(new DialogId(script), AreaConversationState.PcParticipant, AreaConversationState.Npc(0)),
                new DialogScriptLine(0), AreaConversationProfile.Diagnostic.Pc, AreaConversationProfile.Diagnostic.Names);
            var planned = DialogConversation.PrepareNpcLine(content.Dialog(script).Document!, request, new DialogConversationPorts(ports, ports, null, World: ports));
            Assert.IsTrue(planned.NpcLinePrepared, $"script {script} line {line}: {planned.Frontier} {planned.Failure}");
            Assert.AreEqual(reactionOnly, planned.NpcLineChangesReactionsOnly, $"script {script} line {line}");
        }
    }
}
