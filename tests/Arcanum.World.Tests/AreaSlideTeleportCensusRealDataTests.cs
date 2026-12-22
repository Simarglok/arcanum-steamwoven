using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-5285 opt-in (<c>DAT_ROOT</c>; ledger SS8): census of every installed script (the whole name index): which use action 132, and does a teleport (action 44 or 102)
/// stand after a 132 line of the same script, in a script it calls, or anywhere in the slide scripts 997 and 2921-2928? Script numbers only.
/// </summary>
[TestClass]
public sealed class AreaSlideTeleportCensusRealDataTests
{
    private const int End = 132;
    private static readonly int[] Teleports = [ScrCatalogue.Action.Teleport, ScrCatalogue.Action.FadeAndTeleport];
    private static readonly int[] Calls = [ScrCatalogue.Action.CallScript, ScrCatalogue.Action.CallScriptIn, ScrCatalogue.Action.CallScriptAt, ScrCatalogue.Action.CallScriptEx];

    // Actions in line order (line number, then the true clause before the false one); a line's own clause order is not an execution claim, so a teleport on the same line counts as "after".
    private static List<ScrClause> Actions(ScrProgram p) => p.Lines.OrderBy(l => l.Number).SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Where(a => a.Type != 0).ToList();

    [TestMethod, TestCategory("RealData")]
    public void No_installed_script_puts_a_teleport_after_action_132_in_its_chain()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var content = ScriptContent.Over(stack);
        ScrProgram? Read(int n) => content.Script(n) is { Status: ScriptContentStatus.Read } r ? r.Program : null;

        var programs = content.Names.Names.Select(n => (n.Number, Program: Read(n.Number))).ToList();
        Assert.IsTrue(programs.Count > 1000, "the whole script index is read");
        Assert.AreEqual(0, programs.Count(p => p.Program is null), "every indexed script reads");
        var users = programs.Where(p => Actions(p.Program!).Any(a => a.Type == End)).Select(p => p.Number).OrderBy(n => n).ToArray();
        Console.WriteLine("scripts with action 132: " + string.Join(",", users));
        CollectionAssert.AreEqual(new[] { 1105, 2862, 2863, 3061 }, users, "the installed users of action 132");

        var slideTeleports = programs.Where(p => (p.Number == 997 || p.Number is >= 2921 and <= 2928) && Actions(p.Program!).Any(a => Teleports.Contains(a.Type))).Select(p => p.Number).ToArray();
        Assert.AreEqual(0, slideTeleports.Length, "no slide or ending script teleports");

        var edges = new List<string>();
        foreach (var n in users)
        {
            var actions = Actions(Read(n)!);
            var first = actions.FindIndex(a => a.Type == End);
            Assert.IsFalse(actions.Skip(first).Any(a => Teleports.Contains(a.Type)), $"script {n}: a teleport after its 132 line");
            // Only a call made after the 132 line can run a teleport after it. The census lists those calls: each must be a constant-script call (the script is operand 0) whose closure is teleport-free;
            // a call of another shape is recorded by action type and fails the pin until it is read.
            var later = actions.Skip(first + 1).Where(a => Calls.Contains(a.Type)).ToList();
            foreach (var a in later) edges.Add($"{n}>type{a.Type}");
            var queue = new Queue<int>(later.Where(a => a.Kind(0) == 3).Select(a => a.Value(0)));
            // The one call whose script is not a constant: script 1105's call-ex (action 81) of the dialog point (9), line 103, of a script object held in a variable; its target is the
            // object's own dialog script, chosen at run time, so the census states it as a limit (ledger SS8) instead of following it.
            var dynamic = later.Where(a => a.Kind(0) != 3).Select(a => $"{n}:type{a.Type}:point{a.Value(1)}:line{a.Value(2)}").ToArray();
            CollectionAssert.AreEqual(n == 1105 ? new[] { "1105:type81:point9:line103" } : Array.Empty<string>(), dynamic, $"script {n}: calls after its 132 line whose script is not a constant");
            var visited = new HashSet<int>();
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (!visited.Add(cur)) continue;
                Assert.IsNotNull(Read(cur), $"script {n} calls unreadable script {cur}");
                Assert.IsFalse(Actions(Read(cur)!).Any(a => Teleports.Contains(a.Type)), $"script {cur}: a teleport in a script called after the 132 line of {n}");
                foreach (var a in Actions(Read(cur)!).Where(a => Calls.Contains(a.Type)))
                {
                    Assert.AreEqual(3, a.Kind(0), $"script {cur}: a call whose script is not a constant");
                    edges.Add($"{cur}>{a.Value(0)}");
                    queue.Enqueue(a.Value(0));
                }
            }
        }
        Console.WriteLine("call edges: " + string.Join(",", edges.Distinct().OrderBy(e => e)));
    }
}
