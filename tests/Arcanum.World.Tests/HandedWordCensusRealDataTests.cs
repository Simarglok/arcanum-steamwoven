using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c>, ledger R6787-2): the installed replies whose return line loops over everyone in the vicinity for the next speaker, and how the loops name them. Static: every condition open both ways,
/// each reply of the dialog of the same number followed through its own script. Numbers only; no game text.
/// </summary>
[TestClass]
public sealed class HandedWordCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_installed_replies_that_hand_the_word_on_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root, ContentMountPlan.DefaultModule).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var members = new SortedSet<int>(); var found = new List<(int Script, int Loop, int Replies, int Name)>(); var unnamed = new SortedSet<string>(StringComparer.Ordinal);
        for (var number = 1; number <= 31_000; number++)
        {
            if (content.Script(number).Program is not { } program || content.Dialog(number).Document is not { } dialog) continue;
            // A name a dialog asks the party for (its pa condition) is a companion's.
            foreach (var reply in dialog.Records)
                foreach (System.Text.RegularExpressions.Match party in System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString([.. reply.Condition.Bytes]), @"\bpa -?(\d+)"))
                    members.Add(int.Parse(party.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            foreach (var back in dialog.Records.Where(r => r.ResponseValue < 0).GroupBy(r => -r.ResponseValue!.Value))
                foreach (var at in ScrAdmission.ReachableLines(program, back.Key))
                {
                    var line = program.Lines[at];
                    if (line.OnTrue.Type != ScrCatalogue.Action.LoopFor || (ScrFocusKind)line.OnTrue.Kind(0) != ScrFocusKind.EveryoneInVicinity) continue;
                    if (ScrNextSpeaker.LookedFor(program, at) is { } name) found.Add((number, at, back.Count(), name));
                    // A loop that hands the word on in a shape LookedFor does not read (a call in either action of a line up to the loop's end) would stay as in the original.
                    else if (Enumerable.Range(at + 1, Math.Max(0, Math.Min(program.Count, ScrAdmission.AfterLoopEnd(program, at)) - at - 1)).Any(l => Hands(program.Lines[l].OnTrue)
                        || program.Lines[l].Condition.Type != ScrCatalogue.Condition.True && Hands(program.Lines[l].OnFalse))) unnamed.Add($"{number}:{at}");
                }
        }
        var companions = found.Where(f => members.Contains(f.Name)).ToArray();
        var said = $"scripts {found.Select(f => f.Script).Distinct().Count()} loops {found.Select(f => (f.Script, f.Loop)).Distinct().Count()} pairs of reply and loop {found.Sum(f => f.Replies)}; to a companion: loops "
            + $"{companions.Select(f => (f.Script, f.Loop)).Distinct().Count()} pairs {companions.Sum(f => f.Replies)} names {string.Join(",", companions.Select(f => f.Name).Distinct().Order())}; other shapes {string.Join(",", unnamed)}";
        Console.WriteLine("ARC-SCRIPT-6787 " + said);
        // The record of 2026-12-31. Loop 1046:41 looked like another shape until the loop end on the test's own line was read; a new row there is a hand-over the rule misses.
        Assert.AreEqual("scripts 54 loops 138 pairs of reply and loop 248; to a companion: loops 98 pairs 187 names 6409,6410,6411,6426,6436,6557,6577,6591,6613,6614,6616; other shapes ", said);
    }

    private static bool Hands(ScrClause call) => call.Type == ScrCatalogue.Action.CallScriptEx && (ScrFocusKind)call.Kind(0) == ScrFocusKind.CurrentLoopedObject && call.Value(1) == ScrPoint.Dialog
        || call.Type == ScrCatalogue.Action.CallScript && (ScrFocusKind)call.Kind(3) == ScrFocusKind.CurrentLoopedObject;
}
