using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4092 opt-in pin (DAT_ROOT = the game folder, ledger IAD2): the installed dialog and deferred-call runs with a path from a fade to a call script in, and from a
/// make follow to a loop over the triggerer's followers, the two orders the dialog host applies at the action.</summary>
[TestClass]
public sealed class ImmediateDialogRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_installed_talk_and_call_runs_that_see_a_fade_or_a_make_follow_inside_the_run()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var contexts = InstalledScriptRoots.Read(root).Census.Walk().Where(c => c.Kind is ScriptContextCensus.DialogKind or ScriptContextCensus.CallKind).ToArray();
        using var content = ConversationSessionFixture.Scripts(root);
        var fades = new SortedSet<string>(); var follows = new SortedSet<string>();
        foreach (var context in contexts)
        {
            if (content.Script(context.Script).Program is not { } program) continue;
            foreach (var number in ScrAdmission.ReachableLines(program, context.Line))
                foreach (var action in new[] { program.Lines[number].OnTrue, program.Lines[number].OnFalse })
                {
                    bool Later(Func<ScrClause, bool> match) => ScrAdmission.ReachableLines(program, number + 1).Any(n => match(program.Lines[n].OnTrue) || match(program.Lines[n].OnFalse));
                    if (action.Type == ScrCatalogue.Action.Fade && Later(a => a.Type == ScrCatalogue.Action.CallScriptIn)) fades.Add($"{context.Kind} {context.Script}@{number}");
                    if (action.Type == ScrCatalogue.Action.MakeFollow && Later(a => a.Type == ScrCatalogue.Action.LoopFor && a.Kind(0) == (byte)ScrFocusKind.EveryFollower))
                        follows.Add($"{context.Kind} {context.Script}@{number}");
                }
        }
        Console.WriteLine("IMMEDIATE-DIALOG|fade " + string.Join("; ", fades) + "|follow " + string.Join("; ", follows));
        CollectionAssert.AreEqual(new[] { "point 9 1098@12", "point 9 1875@8" }, fades.ToArray());
        CollectionAssert.AreEqual(new[] { "point 9 1116@22" }, follows.ToArray());
    }
}
