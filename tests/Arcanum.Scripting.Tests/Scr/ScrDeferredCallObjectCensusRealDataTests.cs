using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>
/// Opt-in census of ARC-SCRIPT-4154 (<c>DAT_ROOT</c>, the game folder): the installed deferred script calls (actions 54 and 55), the objects they name, and which of the scripts on either end of a call destroy (68) or transform (40) an
/// object. A destroyed object a pending call names is the case the original drops (ledger Q6). Only script numbers, line numbers, focus kinds and delay operands are printed, never original text.
/// </summary>
[TestClass]
public sealed class ScrDeferredCallObjectCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_installed_deferred_calls_and_the_destroys_beside_them()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in deferred call census; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var calls = new List<(int Script, int Line, int Called, ScrFocusKind Triggerer, ScrFocusKind Attachee)>();
        var destroys = new Dictionary<int, SortedSet<string>>();
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".scr", StringComparison.Ordinal)))
        {
            if (ScrProgram.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!).Program is not { } program) continue;
            var script = int.Parse(Path.GetFileNameWithoutExtension(key)[..5], System.Globalization.CultureInfo.InvariantCulture);
            foreach (var line in program.Lines)
                foreach (var clause in new[] { line.OnTrue, line.OnFalse })
                {
                    if (clause.Type is ScrCatalogue.Action.CallScriptIn or ScrCatalogue.Action.CallScriptAt)
                        calls.Add((script, line.Number, clause.Value(0), (ScrFocusKind)clause.Kind(2), (ScrFocusKind)clause.Kind(3)));
                    if (clause.Type is ScrCatalogue.Action.Destroy or ScrCatalogue.Action.TransformObject)
                    {
                        if (!destroys.TryGetValue(script, out var set)) destroys.Add(script, set = new(StringComparer.Ordinal));
                        set.Add($"{(clause.Type == ScrCatalogue.Action.Destroy ? "destroy" : "transform")} {(ScrFocusKind)clause.Kind(0)}");
                    }
                }
        }
        string Destroys(int script) => destroys.TryGetValue(script, out var set) ? string.Join(",", set) : "-";
        var ordered = calls.OrderBy(c => c.Script).ThenBy(c => c.Line).ToArray();
        foreach (var c in ordered)
            Console.WriteLine($"CALL-CENSUS|{c.Script}|line {c.Line}|calls {c.Called}|triggerer {c.Triggerer}|attachee {c.Attachee}|caller destroys {Destroys(c.Script)}|called destroys {Destroys(c.Called)}");
        Console.WriteLine($"CALL-CENSUS|clauses {ordered.Length}|calling scripts {ordered.Select(c => c.Script).Distinct().Count()}|scripts with destroy or transform {destroys.Count}"
            + $"|calls whose caller destroys {ordered.Count(c => destroys.ContainsKey(c.Script))}|calls whose called script destroys {ordered.Count(c => destroys.ContainsKey(c.Called))}");
    }
}
