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
    private const byte Attachee = 1;
    private const int CameBack = 2449;
    private static readonly ScrAdmissionSet Commands = new("test-repairs", [ScrCatalogue.Condition.True, ScrCatalogue.Condition.Equal],
        [ScrCatalogue.Action.DoNothing, ScrCatalogue.Action.ReturnSkipDefault, ScrCatalogue.Action.ChangeScript, ScrCatalogue.Action.FloatLine], ScrAdmissionSet.S3.ValueKinds, ScrAdmissionSet.S3.FocusKinds);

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
            Assert.IsNull(ScrRepairs.Of(repair.Script, program, ScrRuleProfile.Original), $"script {repair.Script}, Original");
        }
    }
}
