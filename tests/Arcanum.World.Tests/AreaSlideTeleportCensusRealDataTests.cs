using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-5285 opt-in (<c>DAT_ROOT</c>; ledger SS3): census of the installed scripts that use action 132 (997, 1105, 2862, 2863, 3061 and the slide chains 2921-2928):
/// does any teleport (action 44 or 102) stand after a 132 line of the same script, or in a script a 132 script calls? Script numbers and line counts only.
/// </summary>
[TestClass]
public sealed class AreaSlideTeleportCensusRealDataTests
{
    private const int End = 132;
    private static readonly int[] Teleports = [ScrCatalogue.Action.Teleport, ScrCatalogue.Action.FadeAndTeleport];
    private static readonly int[] Calls = [ScrCatalogue.Action.CallScript, ScrCatalogue.Action.CallScriptIn, ScrCatalogue.Action.CallScriptAt, ScrCatalogue.Action.CallScriptEx];

    private static IEnumerable<ScrClause> Actions(ScrProgram p) => p.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse });

    [TestMethod, TestCategory("RealData")]
    public void No_installed_script_puts_a_teleport_after_action_132_in_its_chain()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var content = ScriptContent.Over(stack);
        ScrProgram Read(int n) { var r = content.Script(n); Assert.AreEqual(ScriptContentStatus.Read, r.Status, $"script {n}"); return r.Program!; }

        var users = new List<int>();
        var all = new[] { 997, 998, 999, 1105, 2862, 2863, 3061, 2921, 2922, 2923, 2924, 2925, 2926, 2927, 2928 };
        foreach (var n in all) if (Actions(Read(n)).Any(a => a.Type == End)) users.Add(n);
        Console.WriteLine("scripts with action 132: " + string.Join(",", users));
        CollectionAssert.AreEqual(new[] { 1105, 2862, 2863, 3061 }, users, "the installed users of action 132");
        var slideTeleports = new[] { 997, 2921, 2922, 2923, 2924, 2925, 2926, 2927, 2928 }.Where(n => Actions(Read(n)).Any(a => Teleports.Contains(a.Type))).ToArray();
        Console.WriteLine("slide chain scripts with a teleport: " + string.Join(",", slideTeleports));
        Assert.AreEqual(0, slideTeleports.Length, "no slide or ending script teleports");

        foreach (var n in users)
        {
            var program = Read(n);
            var seen = false;
            var inScript = 0;
            foreach (var a in Actions(program).Where(a => a.Type != 0))
            {
                if (a.Type == End) seen = true;
                else if (seen && Teleports.Contains(a.Type)) inScript++;
            }
            Assert.AreEqual(0, inScript, $"script {n}: teleport after 132 in its own lines");
            // The scripts it calls (constant script operand, any kind), one level then transitively.
            var queue = new Queue<int>([n]);
            var visited = new HashSet<int>();
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (!visited.Add(cur)) continue;
                foreach (var a in Actions(Read(cur)).Where(a => Calls.Contains(a.Type)))
                    for (var s = 0; s < ScrClause.Operands; s++)
                        if (a.Kind(s) == 3 && a.Value(s) is > 0 and < 4000 && a.Value(s) != cur && (a.Type != ScrCatalogue.Action.CallScript || s == 0 || s == 1))
                            TryEnqueue(a.Value(s));
            }
            void TryEnqueue(int target) { if (content.Script(target).Status == ScriptContentStatus.Read) queue.Enqueue(target); }
            var callTeleports = visited.Where(v => v != n && Actions(Read(v)).Any(a => Teleports.Contains(a.Type))).ToArray();
            Console.WriteLine($"script {n}: callees {string.Join(",", visited.Where(v => v != n).OrderBy(v => v))}; teleport in callees: {string.Join(",", callTeleports)}");
        }
    }
}
