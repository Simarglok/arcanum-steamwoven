using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;
using Clause = Arcanum.Scripting.Tests.Scr.ScrTestPrograms.Clause;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>The scripts for a raise that run at another point than the installed one (<see cref="ScrPlacements"/>), and the corrected lines that go with them. The programs are invented and hold the lines a row names; the numbers are the installed ones.</summary>
[TestClass]
public sealed class ScrPlacementsTests
{
    private const byte Attachee = 1, Player = 21, GlobalVariable = 1;
    private static readonly ScrAdmissionSet Commands = new("test-placements", [ScrCatalogue.Condition.True, ScrCatalogue.Condition.LocalFlag, ScrCatalogue.Condition.FollowingPc],
        [ScrCatalogue.Action.DoNothing, ScrCatalogue.Action.ReturnSkipDefault, ScrCatalogue.Action.ReturnRunDefault, ScrCatalogue.Action.Goto, ScrCatalogue.Action.ChangeScript, ScrCatalogue.Action.ChangeThisScript, ScrCatalogue.Action.FloatLine,
            ScrCatalogue.Action.Assign, ScrCatalogue.Action.Dialog, ScrCatalogue.Action.SetLocalFlag, ScrCatalogue.Action.CallScriptEx, ScrCatalogue.Action.CallScriptIn], ScrAdmissionSet.S3.ValueKinds, ScrAdmissionSet.S3.FocusKinds);

    private static readonly Clause Nothing = C(ScrCatalogue.Action.DoNothing), Skip = C(ScrCatalogue.Action.ReturnSkipDefault), GoOn = C(ScrCatalogue.Action.ReturnRunDefault);
    private static Clause Goto(int line) => C(ScrCatalogue.Action.Goto, N(line));
    private static Clause Open(int node) => C(ScrCatalogue.Action.Dialog, N(node));
    private static Clause Say(int line) => C(ScrCatalogue.Action.FloatLine, N(line), (Attachee, 0));
    private static Clause Change(int script) => C(ScrCatalogue.Action.ChangeThisScript, N(script));
    private static Clause Flag(int flag) => C(ScrCatalogue.Condition.LocalFlag, N(flag));

    private static ScrProgram Vollinger(int word = 16) => Program(Enumerable.Range(0, 12).Select(line => line switch { 0 => Do(Goto(7)), 7 => Do(Say(word)), _ => Do(Skip) }).ToArray());
    private static ScrProgram SoggsDeath => Program(Do(Nothing), Do(C(ScrCatalogue.Action.ChangeScript, (Attachee, 61), N(ScrPoint.Dialog), N(2271))), Do(GoOn));
    private static ScrProgram SoggsThanks => Program(Do(Nothing), L(Flag(30), Goto(4), Nothing), Do(Open(1)), Do(Skip), Do(Open(7)), Do(Skip), Do(Say(16)), Do(Skip), Do(Say(17)), Do(Change(1646)), Do(Skip));
    private static ScrProgram Bates(int count = 4) => Program(Enumerable.Range(0, count).Select(line => line switch { 1 => Do(Say(2)), 2 => Do(C(ScrCatalogue.Action.Assign, (GlobalVariable, 1009), N(0))), 3 => Do(GoOn), _ => Do(Nothing) }).ToArray());
    private static ScrProgram Jyheirad => Program(L(Flag(5), Goto(9), Goto(2)), Do(Skip), Do(Open(1)), Do(Skip), Do(Nothing), Do(Nothing), Do(Skip), Do(Open(210)), Do(Skip), Do(Open(230)), Do(Skip));
    private static ScrProgram JyheiradsRaise => Program(Do(Nothing), Do(Nothing), Do(C(ScrCatalogue.Action.CallScriptEx, (Attachee, 0), N(ScrPoint.Dialog), N(9), (Player, 0))), Do(GoOn));

    private static ScrRunResult Run(FakeHost host, int point, ScrRuleProfile rules, int line = 0)
    {
        var run = ScrDispatcher.RunObject(new(point, Npc, Pc, null, line), new ScrTalkCommandTests.TalkHost(host) { Critters = { Npc, Pc } }, new() { Admission = Commands, Rules = rules });
        Assert.AreEqual(0, run.LineFailures.Count, string.Join("; ", run.LineFailures));
        return run;
    }

    private static FakeHost Raised(int dying, int raise, int number, ScrProgram program)
    {
        var host = new FakeHost();
        host.Slots[(Npc, ScrPoint.Dying)] = new(dying, 0, 0);
        host.Slots[(Npc, ScrPoint.Raise)] = new(raise, 0, 0);
        host.Scripts[number] = ScrScriptLookup.Of(program);
        return host;
    }

    [TestMethod]
    public void Vollingers_raise_runs_nothing_in_Steamwoven_and_is_refused_in_Original()
    {
        Assert.AreEqual((ScrOutcome.RunDefault, ScrStop.NoScript), Run(Raised(2274, 2273, 2273, Vollinger()), ScrPoint.Raise, ScrRuleProfile.Steamwoven) is var free ? (free.Outcome, free.Stop) : default);
        var refused = Run(Raised(2274, 2273, 2273, Vollinger()), ScrPoint.Raise, ScrRuleProfile.Original);
        Assert.AreEqual((ScrOutcome.SkipDefault, 16), (refused.Outcome, refused.Effects.Floats.Single().Line));
        foreach (var (why, host) in new[] { ("another man", Raised(700, 2273, 2273, Vollinger())), ("changed data", Raised(2274, 2273, 2273, Vollinger(20))) })
            Assert.AreEqual(ScrOutcome.SkipDefault, Run(host, ScrPoint.Raise, ScrRuleProfile.Steamwoven).Outcome, why);
    }

    [TestMethod]
    public void Sogg_dies_with_the_script_written_for_him_in_Steamwoven_only()
    {
        ScrRunResult Die(int dialog, ScrRuleProfile rules)
        {
            var host = new FakeHost();
            host.Slots[(Npc, ScrPoint.Dialog)] = new(dialog, 0, 0);
            host.Scripts[2272] = ScrScriptLookup.Of(SoggsDeath);
            return Run(host, ScrPoint.Dying, rules);
        }
        var died = Die(1644, ScrRuleProfile.Steamwoven);
        Assert.AreEqual((ScrOutcome.RunDefault, ScrPoint.Dialog, 2271), (died.Outcome, died.Effects.SlotWrites.Single().Point, died.Effects.SlotWrites.Single().Slot.Script));
        Assert.IsNull(died.Effects.Writeback, "nothing is written into the point itself");
        Assert.AreEqual(ScrStop.NoScript, Die(1644, ScrRuleProfile.Original).Stop);
        Assert.AreEqual(ScrStop.NoScript, Die(1646, ScrRuleProfile.Steamwoven).Stop, "another man");
    }

    [TestMethod]
    [DataRow("steamwoven", true, 0u, 17, 0, 1644)]
    [DataRow("steamwoven", false, 0u, 0, 1, 0)]
    [DataRow("steamwoven", false, 1u << 30, 0, 7, 0)]
    [DataRow("original", true, 0u, 17, 0, 1644)]
    public void Soggs_talk_after_a_raise_asks_whether_he_follows_also_when_the_game_goes_on_in_Original(string rules, bool follows, uint flags, int said, int node, int then)
    {
        var host = new FakeHost();
        host.Attach(Npc, ScrPoint.Dialog, 2271, SoggsThanks, flags);
        if (follows) host.Leaders[Npc] = Pc;
        var run = Run(host, ScrPoint.Dialog, ScrRuleProfile.FromName(rules)!);
        Assert.AreEqual((said, node, then), (run.Effects.Floats.Select(f => f.Line).SingleOrDefault(), run.Effects.Dialog?.Node ?? 0, run.Effects.Writeback?.Slot.Script ?? 0));
        // The reply after the join leads to line 10.
        Assert.AreEqual(1644, Run(host, ScrPoint.Dialog, ScrRuleProfile.FromName(rules)!, line: 10).Effects.Writeback?.Slot.Script);
    }

    [TestMethod]
    public void Bates_says_his_line_at_the_raise_and_the_flag_of_his_death_goes_off_in_Steamwoven_only()
    {
        FakeHost Dead(ScrProgram program) { var host = Raised(1037, 0, 1051, program); host.Flags.Add(1009); return host; }
        var raised = Run(Dead(Bates()), ScrPoint.Raise, ScrRuleProfile.Steamwoven);
        Assert.AreEqual((ScrOutcome.RunDefault, 2), (raised.Outcome, raised.Effects.Floats.Single().Line));
        Assert.AreEqual((1009, false), raised.Effects.GlobalFlags.Single() is var flag ? (flag.Index, flag.Value) : default);
        Assert.AreEqual(0, raised.Effects.GlobalVariables.Count, "the count of the Pit fights stays");
        Assert.AreEqual(ScrStop.NoScript, Run(Dead(Bates()), ScrPoint.Raise, ScrRuleProfile.Original).Stop);
        Assert.AreEqual(ScrStop.NoScript, Run(Dead(Bates(5)), ScrPoint.Raise, ScrRuleProfile.Steamwoven).Stop, "changed data");
        var without = Dead(Bates()); without.Scripts.Clear();
        Assert.AreEqual((ScrOutcome.RunDefault, ScrStop.NoScript), Run(without, ScrPoint.Raise, ScrRuleProfile.Steamwoven) is var none ? (none.Outcome, none.Stop) : default, "a script the data lacks refuses no raise");
    }

    [TestMethod]
    public void Jyheirads_thanks_are_asked_for_a_second_later_in_Steamwoven_only()
    {
        FakeHost Host(uint flags = 0) { var host = new FakeHost(); host.Attach(Npc, ScrPoint.Dialog, 2715, Jyheirad, flags); host.Attach(Npc, ScrPoint.Raise, 2717, JyheiradsRaise); return host; }
        var raised = Run(Host(), ScrPoint.Raise, ScrRuleProfile.Steamwoven);
        Assert.IsNull(raised.Effects.Dialog);
        var call = raised.Effects.Calls.Single();
        Assert.AreEqual((ScrCallKind.Schedule, 2717, 4, Npc), (call.Kind, call.Script, call.Line, call.Attachee));
        Assert.AreEqual(ScrOutcome.RunDefault, raised.Outcome);
        Assert.AreEqual(0, Run(Host(), ScrPoint.Raise, ScrRuleProfile.Original).Effects.Calls.Count);

        Assert.AreEqual(1, Run(Host(), ScrPoint.Dialog, ScrRuleProfile.Steamwoven).Effects.Dialog?.Node, "never raised");
        Assert.AreEqual(230, Run(Host(1u << 6), ScrPoint.Dialog, ScrRuleProfile.Steamwoven).Effects.Dialog?.Node, "raised, and the thanks are still due");
        Assert.AreEqual(1, Run(Host(1u << 6 | 1u << 5), ScrPoint.Dialog, ScrRuleProfile.Steamwoven).Effects.Dialog?.Node, "said");
        // A game that goes on under the Original rules keeps his usual talk; one that began there never sets the flags.
        Assert.AreEqual((1, 1), (Run(Host(1u << 5), ScrPoint.Dialog, ScrRuleProfile.Original).Effects.Dialog?.Node, Run(Host(), ScrPoint.Dialog, ScrRuleProfile.Original).Effects.Dialog?.Node));
    }

    [TestMethod, TestCategory("RealData")]
    public void Every_row_fits_the_installed_script()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in installed script check; this is not a synthetic pass."); return; }
        using var content = ScriptContent.Open(ContentMountPlan.Discover(root).Plan!).Content!;
        foreach (var row in ScrPlacements.Installed)
        {
            var script = row.Runs != 0 ? row.Runs : row.Stands;
            Assert.IsTrue(ScrPlacements.Fits(row, content.Script(script).Program!), $"script {script}");
        }
    }
}
