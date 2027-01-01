using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;
using Clause = Arcanum.Scripting.Tests.Scr.ScrTestPrograms.Clause;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>The repairs of installed scripts (<see cref="ScrRepairs"/>). The programs are invented and hold only the actions a row names; the script numbers, flags and line numbers are the installed ones.</summary>
[TestClass]
public sealed class ScrRepairsTests
{
    private const byte Attachee = 1, AnyoneInVicinity = 9, Player = 21;
    private const int CameBack = 2449;
    private static readonly ScrAdmissionSet Commands = new("test-repairs", [ScrCatalogue.Condition.True, ScrCatalogue.Condition.Equal, ScrCatalogue.Condition.LocalFlag, ScrCatalogue.Condition.FollowingPc],
        [ScrCatalogue.Action.DoNothing, ScrCatalogue.Action.ReturnSkipDefault, ScrCatalogue.Action.ChangeScript, ScrCatalogue.Action.FloatLine, ScrCatalogue.Action.Assign], ScrAdmissionSet.S3.ValueKinds, ScrAdmissionSet.S3.FocusKinds);

    // The value of an object operand is what the editor left there, and so is an operand no type reads.
    private static Clause SetDialog(int script) => C(ScrCatalogue.Action.ChangeScript, (Attachee, 1244364), N(ScrPoint.Dialog), N(script), (204, 1));

    /// <summary>A script of <paramref name="count"/> lines that do nothing but the given ones; the last returns.</summary>
    private static ScrProgram Script(int count, params (int Line, Clause Action)[] actions) => Program(Enumerable.Range(0, count)
        .Select(i => Do(actions.Where(a => a.Line == i).Select(a => (Clause?)a.Action).FirstOrDefault() ?? C(i == count - 1 ? ScrCatalogue.Action.ReturnSkipDefault : ScrCatalogue.Action.DoNothing))).ToArray());

    private static ScrProgram Dying => Script(6, (2, SetDialog(1849)));
    private static ScrProgram Talk(int line = 30) => Script(12, (9, C(ScrCatalogue.Action.FloatLine, N(line), (Attachee, 7))), (10, SetDialog(1324)));
    private static ScrProgram Fight(int dialog) => Script(12, (8, SetDialog(dialog)));

    private static (int? Dialog, int[] Said) Run(int point, int number, ScrProgram program, ScrRuleProfile rules, bool cameBack = false, int dialog = 1324)
    {
        var host = new FakeHost();
        if (point != ScrPoint.Dialog) host.Slots[(Npc, ScrPoint.Dialog)] = new(dialog, 0, 0);
        host.Attach(Npc, point, number, program);
        if (cameBack) host.Flags.Add(CameBack);
        var run = ScrDispatcher.RunObject(new(point, Npc, Pc, null), new ScrTalkCommandTests.TalkHost(host) { Critters = { Npc, Pc } }, new() { Admission = Commands, Rules = rules });
        Assert.AreEqual(0, run.LineFailures.Count, string.Join("; ", run.LineFailures));
        var written = run.Effects.SlotWrites.Append(run.Effects.Writeback).Where(w => w?.Point == ScrPoint.Dialog).Select(w => (int?)w!.Slot.Script).SingleOrDefault();
        return (written, run.Effects.Floats.Select(f => f.Line).ToArray());
    }

    [TestMethod]
    [DataRow("steamwoven", false, 1849)]
    [DataRow("steamwoven", true, 1847)]
    [DataRow("original", false, 1849)]
    [DataRow("original", true, 1849)]
    public void The_dying_Virgil_gets_the_words_of_his_self(string rules, bool cameBack, int dialog) =>
        Assert.AreEqual(dialog, Run(ScrPoint.Dying, 1801, Dying, ScrRuleProfile.FromName(rules)!, cameBack).Dialog);

    [TestMethod]
    [DataRow("steamwoven", false, 34, 1324)]
    [DataRow("steamwoven", true, 34, 1712)]
    [DataRow("original", false, 30, 1324)]
    [DataRow("original", true, 30, 1324)]
    public void The_raised_Virgil_says_his_thanks_and_has_the_dialog_of_his_self(string rules, bool cameBack, int line, int dialog)
    {
        var (then, said) = Run(ScrPoint.Dialog, 1849, Talk(), ScrRuleProfile.FromName(rules)!, cameBack);
        Assert.AreEqual((dialog, line), (then, said.Single()));
    }

    [TestMethod]
    [DataRow(1849)]
    [DataRow(1847)]
    [DataRow(1841)]
    public void A_fight_leaves_the_dialog_of_the_dead_in_Steamwoven_only(int dead)
    {
        Assert.IsNull(Run(ScrPoint.EnterCombat, 1997, Fight(1324), ScrRuleProfile.Steamwoven, dialog: dead).Dialog);
        Assert.AreEqual(1324, Run(ScrPoint.EnterCombat, 1997, Fight(1324), ScrRuleProfile.Original, dialog: dead).Dialog);
        Assert.AreEqual(1324, Run(ScrPoint.EnterCombat, 1997, Fight(1324), ScrRuleProfile.Steamwoven, dialog: 1651).Dialog, "any other dialog is changed");
    }

    [TestMethod]
    public void Another_number_or_changed_data_runs_as_written()
    {
        Assert.AreEqual(30, Run(ScrPoint.Dialog, 700, Talk(), ScrRuleProfile.Steamwoven).Said.Single(), "another script");
        // One line of the row differs, so no line of it is repaired.
        Assert.AreEqual((1324, 20), (Run(ScrPoint.Dialog, 1849, Talk(20), ScrRuleProfile.Steamwoven, cameBack: true) is var (then, said) ? (then, said.Single()) : default), "a changed line");
        Assert.IsNull(ScrRepairs.Of(1849, Script(13, (9, C(ScrCatalogue.Action.FloatLine, N(30), (Attachee, 0))), (10, SetDialog(1324))), ScrRuleProfile.Steamwoven), "another length");
    }

    [TestMethod]
    public void A_row_for_a_conditional_line_fits_only_its_installed_condition()
    {
        static ScrClause Of(Clause clause) => Program(Do(clause)).Lines[0].OnTrue;
        static ScrProgram Asking(int flag) => Program(L(C(ScrCatalogue.Condition.Equal, (GlobalFlag, flag), N(1)), C(ScrCatalogue.Action.ReturnSkipDefault), C(ScrCatalogue.Action.DoNothing)));
        var line = new ScrLineRepair(0, Of(C(ScrCatalogue.Action.ReturnSkipDefault)), Of(C(ScrCatalogue.Condition.True)), Of(C(ScrCatalogue.Action.DoNothing)), Of(C(ScrCatalogue.Action.DoNothing)));
        var conditional = new ScrRepair(700, 1, _ => false, line with { InstalledCondition = Asking(5).Lines[0].Condition });
        Assert.IsTrue(ScrRepairs.Fits(conditional, Asking(5)));
        Assert.IsFalse(ScrRepairs.Fits(conditional, Asking(6)), "another flag");
        Assert.IsFalse(ScrRepairs.Fits(new ScrRepair(700, 1, _ => false, line), Asking(5)), "a row without a condition is for a line that always runs");
        var other = new ScrRepair(700, 1, _ => false, line with { InstalledCondition = Asking(5).Lines[0].Condition, InstalledOnFalse = Of(C(ScrCatalogue.Action.Goto, N(8))) });
        Assert.IsFalse(ScrRepairs.Fits(other, Asking(5)), "another action when the condition fails");
    }

    // The raised companions left behind and back in the party (ARC-SCRIPT-6935). The lines have the shape a row fits.
    private static readonly Clause Follows = C(ScrCatalogue.Condition.FollowingPc, (Attachee, 0), (Player, 0)), Asked = C(ScrCatalogue.Condition.LocalFlag, N(30)), Skip = C(ScrCatalogue.Action.ReturnSkipDefault);
    private static Clause Goto(int line) => C(ScrCatalogue.Action.Goto, N(line));
    private static Clause Open(int node) => C(ScrCatalogue.Action.Dialog, N(node));
    private static Clause Float(int line, byte over) => C(ScrCatalogue.Action.FloatLine, N(line), (over, 0));
    private static readonly Clause Nothing = C(ScrCatalogue.Action.DoNothing);

    // The way of the installed scripts with lines 20, 25 and 34.
    private static ScrProgram Offer(byte over, int own) => Program(Do(Goto(2)), Do(Skip), L(Follows, Nothing, Goto(6)), Do(Float(34, over)), Do(SetDialog(own)), Do(Skip), L(Asked, Open(25), Goto(8)), Do(Skip), Do(Open(1)), Do(Skip), Do(SetDialog(own)), Do(Skip));

    private static ScrRunResult Talk(int number, ScrProgram program, ScrRuleProfile rules, bool follows, bool asked = false, int line = 0)
    {
        var host = new FakeHost();
        if (follows) host.Leaders[Npc] = Pc;
        host.Attach(Npc, ScrPoint.Dialog, number, program, asked ? 1u << 30 : 0);
        var set = new ScrAdmissionSet("test-offers", Commands.Conditions, Commands.Actions.Concat([ScrCatalogue.Action.Goto, ScrCatalogue.Action.Dialog, ScrCatalogue.Action.ClearLocalFlag]), Commands.ValueKinds,
            Commands.FocusKinds.Append(ScrFocusKind.AnyoneInVicinity));
        var run = ScrDispatcher.RunObject(new(ScrPoint.Dialog, Npc, Pc, null) { Line = line }, new ScrTalkCommandTests.TalkHost(host) { Critters = { Npc, Pc } }, new() { Admission = set, Rules = rules });
        Assert.AreEqual(0, run.LineFailures.Count, string.Join("; ", run.LineFailures));
        return run;
    }

    [TestMethod]
    public void Dantes_talk_ends_when_he_took_the_offer_and_the_offers_flag_goes_off_in_Steamwoven_only()
    {
        var dante = Offer(Attachee, 1013);
        foreach (var rules in ScrRuleProfile.All)
        {
            Assert.AreEqual(1, Talk(2461, dante, rules, follows: false).Effects.Dialog?.Node, rules.Name);
            Assert.AreEqual(25, Talk(2461, dante, rules, follows: false, asked: true).Effects.Dialog?.Node, rules.Name);
            Assert.AreEqual(34, Talk(2461, dante, rules, follows: true, asked: true).Effects.Floats.Single().Line, rules.Name);
        }
        // The reply after the join leads to line 6.
        Assert.AreEqual(25, Talk(2461, dante, ScrRuleProfile.Original, follows: true, asked: true, line: 6).Effects.Dialog?.Node);
        foreach (var line in new[] { 0, 6 })
        {
            var run = Talk(2461, dante, ScrRuleProfile.Steamwoven, follows: true, asked: true, line);
            Assert.IsNull(run.Effects.Dialog, $"from line {line}");
            Assert.AreEqual((1013, 0u), (run.Effects.Writeback?.Slot.Script, run.Effects.Writeback?.Slot.LocalFlags), $"from line {line}");
        }
        Assert.AreEqual(1u << 30, Talk(2461, dante, ScrRuleProfile.Original, follows: true, asked: true).Effects.Writeback?.Slot.LocalFlags);
    }

    [TestMethod]
    public void Torian_Kels_thanks_float_over_him_alone_in_Steamwoven_only()
    {
        var torian = Offer(AnyoneInVicinity, 1661);
        CollectionAssert.AreEqual(new[] { Npc }, Talk(1844, torian, ScrRuleProfile.Steamwoven, follows: true).Effects.Floats.Select(f => f.Speaker).ToArray());
        CollectionAssert.AreEquivalent(new[] { Npc, Pc }, Talk(1844, torian, ScrRuleProfile.Original, follows: true).Effects.Floats.Select(f => f.Speaker).ToArray());
    }

    [TestMethod]
    public void Waromon_is_asked_whether_he_follows_in_Steamwoven_only()
    {
        var met = C(ScrCatalogue.Condition.MetPcBefore, (Attachee, 0), (Player, 0));
        var waromon = Program(Do(Nothing), L(met, Goto(9), Nothing), L(Asked, Goto(5), Nothing), Do(Open(1)), Do(Skip), Do(Open(7)), Do(Skip), Do(Float(16, Attachee)), Do(Skip), Do(Float(17, Attachee)), Do(SetDialog(1645)), Do(Skip));
        Assert.AreEqual(1, Talk(2277, waromon, ScrRuleProfile.Steamwoven, follows: false).Effects.Dialog?.Node);
        Assert.AreEqual(7, Talk(2277, waromon, ScrRuleProfile.Steamwoven, follows: false, asked: true).Effects.Dialog?.Node);
        Assert.AreEqual(17, Talk(2277, waromon, ScrRuleProfile.Steamwoven, follows: true).Effects.Floats.Single().Line);
        Assert.IsNull(ScrRepairs.Of(2277, waromon, ScrRuleProfile.Original), "as installed");
    }

    [TestMethod]
    public void Loghaires_raise_takes_the_flag_of_his_death_off_in_Steamwoven_only()
    {
        const int dead = 2690;
        var raise = Program(Do(C(ScrCatalogue.Action.Assign, (GlobalFlag, dead), N(1))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        var set = new ScrAdmissionSet("test-raise", Commands.Conditions, Commands.Actions.Append(ScrCatalogue.Action.ReturnRunDefault), Commands.ValueKinds, Commands.FocusKinds);
        // Only a changed flag is reported: the installed script is seen from a clear flag, the repaired one from a set flag.
        foreach (var rules in ScrRuleProfile.All)
        foreach (var before in new[] { true, false })
        {
            var host = new FakeHost();
            if (before) host.Flags.Add(dead);
            host.Attach(Npc, ScrPoint.Raise, 3054, raise);
            var run = ScrDispatcher.RunObject(new(ScrPoint.Raise, Npc, Pc, null), new ScrTalkCommandTests.TalkHost(host) { Critters = { Npc, Pc } }, new() { Admission = set, Rules = rules });
            Assert.AreEqual(0, run.LineFailures.Count, string.Join("; ", run.LineFailures));
            var after = rules.RaisedLoghaireCountsAsDead;
            CollectionAssert.AreEqual(before == after ? Array.Empty<ScrFlagWrite>() : [new ScrFlagWrite(dead, after)], run.Effects.GlobalFlags.ToArray(), $"{rules.Name}, flag {before} before");
        }
    }

    [TestMethod]
    public void The_stored_script_does_not_change_and_the_repaired_one_is_made_once()
    {
        var stored = Talk();
        var repaired = ScrRepairs.Of(1849, stored, ScrRuleProfile.Steamwoven)!;
        Assert.AreEqual(30, stored.Lines[9].OnTrue.Value(0));
        Assert.AreSame(repaired, ScrRepairs.Of(1849, stored, ScrRuleProfile.Steamwoven));
        Assert.IsNull(ScrRepairs.Of(1849, stored, ScrRuleProfile.Original));
        for (var i = 0; i < stored.Count; i++) if (i is not (9 or 10)) Assert.AreEqual(stored.Lines[i], repaired.Program.Lines[i], $"line {i}");
    }

    /// <summary>The marks of a run of the repaired end of the mastery test, and the line it leaves the table at: the reputations or the way back.</summary>
    private static (int[] Marks, int Then) EndOfTheTest(ScrProgram program, int[] medallions, int[] spells)
    {
        var marks = new List<int>(); var line = 0;
        for (var steps = 0; steps < 200; steps++)
        {
            var (condition, yes, no) = (program.Lines[line].Condition, program.Lines[line].OnTrue, program.Lines[line].OnFalse);
            var holds = condition.Type == ScrCatalogue.Condition.True || (condition.Type == ScrCatalogue.Condition.HasItemNamed ? medallions.Contains(condition.Value(1))
                : condition.Type == ScrCatalogue.Condition.KnowsSpell ? spells.Contains(condition.Value(1)) : marks.Contains(condition.Value(0)));
            var action = holds ? yes : no;
            line++;
            if (action.Type == ScrCatalogue.Action.Assign) marks.Add(action.Value(0));
            else if (action.Type == ScrCatalogue.Action.Goto && action.Value(0) < 53) return ([.. marks], action.Value(0));
            else if (action.Type == ScrCatalogue.Action.Goto) line = action.Value(0);
        }
        throw new AssertFailedException("the table does not end");
    }

    [TestMethod]
    [DataRow("steamwoven")]
    [DataRow("original")]
    public void The_end_of_the_mastery_test_counts_a_medallion_only_with_the_fifth_spell_of_its_college(string rules)
    {
        const byte triggerer = 0;
        var lines = Enumerable.Range(0, 53).Select(i => Do(C(i == 52 ? ScrCatalogue.Action.ReturnRunDefault : ScrCatalogue.Action.DoNothing))).ToArray();
        lines[0] = Do(C(ScrCatalogue.Action.Assign, (GlobalFlag, 2615), N(1)));
        lines[18] = L(C(ScrCatalogue.Condition.Equal, (GlobalFlag, 2412), N(1)), C(ScrCatalogue.Action.AddReputation, (triggerer, 5), N(1026)), C(ScrCatalogue.Action.DoNothing));
        lines[51] = Do(C(ScrCatalogue.Action.Teleport, (triggerer, 0), N(5031), N(507), N(221)));
        var stored = Program(lines);
        var program = ScrRepairs.Of(2698, stored, ScrRuleProfile.FromName(rules)!)!.Program;
        for (var college = 0; college < 16; college++)
        {
            var (marks, then) = EndOfTheTest(program, [2832 + college], [college * 5 + 4]);
            CollectionAssert.AreEqual(new[] { 2412 + college, 2615 }, marks, $"college {college}");
            Assert.AreEqual(18, then);
            // Four spells, or all five without the medallion: the way back and nothing marked.
            Assert.AreEqual((0, 51), EndOfTheTest(program, [2832 + college], [college * 5 + 3]) is var (none, back) ? (none.Length, back) : default);
            Assert.AreEqual((0, 51), EndOfTheTest(program, [], [college * 5 + 4]) is var (lost, home) ? (lost.Length, home) : default);
        }
        CollectionAssert.AreEqual(new[] { 2414, 2615 }, EndOfTheTest(program, [2832, 2834, 2847], [14]).Marks, "a second medallion without its spells counts nothing");
        Assert.AreEqual(53, stored.Count, "the stored script does not change");
        Assert.IsNull(ScrRepairs.Of(2698, Script(53), ScrRuleProfile.Steamwoven), "other data");
    }

    [TestMethod, TestCategory("RealData")]
    public void Every_row_fits_the_installed_script()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in installed script check; this is not a synthetic pass."); return; }
        using var content = ScriptContent.Open(ContentMountPlan.Discover(root).Plan!).Content!;
        foreach (var repair in ScrRepairs.Installed)
        {
            var program = content.Script(repair.Script).Program!;
            Assert.IsTrue(ScrRepairs.Fits(repair, program), $"script {repair.Script}");
            Assert.IsNotNull(ScrRepairs.Of(repair.Script, program, ScrRuleProfile.Steamwoven), $"script {repair.Script}, Steamwoven");
            // The end of the mastery test has no switch (owner decision 2027-01-01); nor have the talks of Sogg and Jyheirad, whose corrected lines a game under the Original rules from its start does not reach.
            Assert.AreEqual(repair.Script is 2698 or 2271 or 2715, ScrRepairs.Of(repair.Script, program, ScrRuleProfile.Original) is not null, $"script {repair.Script}, Original");
        }
    }
}
