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
        // The slide chain: 997-999 and 2921-2928 call only each other by constant CallScript (no call-ex), and none holds action 132 or a teleport.
        var slideSet = new[] { 997, 998, 999, 2921, 2922, 2923, 2924, 2925, 2926, 2927, 2928 };
        foreach (var n in slideSet)
        {
            var actions = Actions(Read(n)!);
            Assert.IsFalse(actions.Any(a => a.Type == End || Teleports.Contains(a.Type)), $"slide script {n} holds 132 or a teleport");
            foreach (var a in actions.Where(a => Calls.Contains(a.Type)))
            {
                Assert.AreEqual(ScrCatalogue.Action.CallScript, a.Type, $"slide script {n}: a call other than call script");
                Assert.AreEqual(3, a.Kind(0), $"slide script {n}: a call whose script is not a number");
                CollectionAssert.Contains(slideSet, a.Value(0), $"slide script {n} calls outside the slide set");
            }
        }
        var edges = new List<string>();
        foreach (var n in users)
        {
            var actions = Actions(Read(n)!);
            var first = actions.FindIndex(a => a.Type == End);
            // Stronger than line order (a jump may go back): no teleport anywhere in a script that holds action 132.
            Assert.IsFalse(actions.Any(a => Teleports.Contains(a.Type)), $"script {n}: a teleport in a script that holds action 132");
            // A call made after the 132 line (or, after a backward jump, any call of the script) can run a teleport after it. The census lists every call: each must be a constant-script call (the script is operand 0) whose closure is teleport-free;
            // a call of another shape is recorded by action type and fails the pin until it is read.
            var later = actions.Where(a => Calls.Contains(a.Type)).ToList(); // every call, not only the ones after the 132 line: a jump may go back
            foreach (var a in later) edges.Add($"{n}>type{a.Type}");
            var queue = new Queue<int>(later.Where(a => a.Kind(0) == 3).Select(a => a.Value(0)));
            // The calls whose script is not a constant are script 1105's five call-ex (action 81) of the dialog point (9): line 103 of the attachee (Kerghan's own dialog script) and lines 2, 2, 3 and 5 of the
            // current looped object (each NPC of the vicinity loop). Their targets are the objects' own dialog scripts, chosen at run time, so the census states them as a limit (ledger SS8).
            foreach (var a in later.Where(a => a.Type == ScrCatalogue.Action.CallScriptEx)) { Assert.AreEqual(3, a.Kind(1), $"script {n}: call-ex point is a number"); Assert.AreEqual(3, a.Kind(2), $"script {n}: call-ex line is a number"); }
            var dynamic = later.Where(a => a.Kind(0) != 3).Select(a => $"{n}:type{a.Type}:focus{a.Kind(0)}:point{a.Value(1)}:line{a.Value(2)}").OrderBy(x => x, StringComparer.Ordinal).ToArray();
            CollectionAssert.AreEqual(n == 1105 ? new[] { "1105:type81:focus10:point9:line2", "1105:type81:focus10:point9:line2", "1105:type81:focus10:point9:line3", "1105:type81:focus10:point9:line5", "1105:type81:focus1:point9:line103" } : Array.Empty<string>(), dynamic, $"script {n}: calls whose script is not a constant: {string.Join(';', dynamic)}");
            var visited = new HashSet<int>();
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (!visited.Add(cur)) continue;
                Assert.IsNotNull(Read(cur), $"script {n} calls unreadable script {cur}");
                Assert.IsFalse(Actions(Read(cur)!).Any(a => Teleports.Contains(a.Type)), $"script {cur}: a teleport in a script called after the 132 line of {n}");
                foreach (var a in Actions(Read(cur)!).Where(a => Calls.Contains(a.Type)))
                {
                    if (a.Type == ScrCatalogue.Action.CallScriptEx) { Assert.AreEqual(3, a.Kind(1), $"script {cur}: call-ex point is a number"); Assert.AreEqual(3, a.Kind(2), $"script {cur}: call-ex line is a number"); }
                    if (a.Kind(0) != 3) { edges.Add($"{cur}>type{a.Type}:focus{a.Kind(0)}:point{a.Value(1)}:line{a.Value(2)}"); continue; } // a run-time target: the limit of ledger SS8
                    edges.Add($"{cur}>{a.Value(0)}");
                    queue.Enqueue(a.Value(0));
                }
            }
        }
        var pinned = string.Join(",", edges.Distinct().OrderBy(e => e, StringComparer.Ordinal));
        Console.WriteLine("call edges: " + pinned);
        var expected = new[] { "1105>1105", "1105>2719", "1105>type54", "1105>type7", "1105>type81", "1105>type81:focus1:point9:line103", "1105>type81:focus10:point9:line2", "1105>type81:focus10:point9:line3", "1105>type81:focus10:point9:line5",
            "2719>type81:focus10:point9:line54", "2719>type81:focus10:point9:line55", "2862>2862", "2862>type54", "2863>2863", "2863>type54" };
        Assert.AreEqual(string.Join(",", expected.OrderBy(e => e, StringComparer.Ordinal)), pinned, "the calls of the 132 scripts and of the scripts they call by number");
    }
}
