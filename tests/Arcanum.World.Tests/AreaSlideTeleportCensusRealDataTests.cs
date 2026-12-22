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

        // No other script calls a 132 script by a constant number (so a slide script cannot run one and teleport on return); the slide roots 997-999 call none of them either.
        foreach (var p in programs)
            foreach (var a in Actions(p.Program!).Where(a => Calls.Contains(a.Type) && a.Kind(0) == 3))
                Assert.IsFalse(users.Contains(a.Value(0)) && a.Value(0) != p.Number, // a script may call itself (a deferred call of itself, 1105 and 2862)
                     $"script {p.Number} calls the action-132 script {a.Value(0)}");
        var edges = new List<string>();
        foreach (var n in users)
        {
            var actions = Actions(Read(n)!);
            var first = actions.FindIndex(a => a.Type == End);
            // Stronger than line order (a jump may go back): no teleport anywhere in a script that holds action 132.
            Assert.IsFalse(actions.Any(a => Teleports.Contains(a.Type)), $"script {n}: a teleport in a script that holds action 132");
            // Only a call made after the 132 line can run a teleport after it. The census lists those calls: each must be a constant-script call (the script is operand 0) whose closure is teleport-free;
            // a call of another shape is recorded by action type and fails the pin until it is read.
            var later = actions.Skip(first + 1).Where(a => Calls.Contains(a.Type)).ToList();
            foreach (var a in later) edges.Add($"{n}>type{a.Type}");
            var queue = new Queue<int>(later.Where(a => a.Kind(0) == 3).Select(a => a.Value(0)));
            // The one call whose script is not a constant: script 1105's call-ex (action 81) of the dialog point (9), line 103, of a script object held in a variable; its target is the
            // object's own dialog script, chosen at run time, so the census states it as a limit (ledger SS8) instead of following it.
            foreach (var a in later.Where(a => a.Kind(0) != 3)) CollectionAssert.AreEqual(new byte[] { 1, 3, 3 }, new[] { a.Kind(0), a.Kind(1), a.Kind(2) }, "the call-ex's object is a variable, its point and line are numbers");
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
