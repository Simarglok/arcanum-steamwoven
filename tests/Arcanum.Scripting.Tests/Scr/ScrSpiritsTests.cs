using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;
using Clause = Arcanum.Scripting.Tests.Scr.ScrTestPrograms.Clause;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>The spirits that say the words of their scripts by rule mode (<see cref="ScrSpirits"/>). The programs are invented and hold the lines a row names; the script and line numbers are the installed ones.</summary>
[TestClass]
public sealed class ScrSpiritsTests
{
    private const byte Attachee = 1, Player = 21;
    private const int Raven = 1874, RavenAlive = 1074, Fenwick = 1072, Joachim = 1863, HasSpoken = 29;
    private static readonly ScrAdmissionSet Commands = new("test-spirits",
        [ScrCatalogue.Condition.True, ScrCatalogue.Condition.IsDead, ScrCatalogue.Condition.LocalFlag, ScrCatalogue.Condition.FollowingPc],
        [ScrCatalogue.Action.DoNothing, ScrCatalogue.Action.ReturnSkipDefault, ScrCatalogue.Action.Goto, ScrCatalogue.Action.Dialog, ScrCatalogue.Action.FloatLine, ScrCatalogue.Action.ChangeThisScript,
            ScrCatalogue.Action.CallScriptEx], ScrAdmissionSet.S3.ValueKinds, ScrAdmissionSet.S3.FocusKinds);

    /// <summary>The talk host with the one question of these scripts it lacks: whether the NPC is dead.</summary>
    private sealed class SpiritHost(FakeHost inner) : ScrTalkCommandTests.TalkHost(inner), IScrObjectStateQueries
    {
        public bool? IsDead(ScrObjectRef obj) => obj == Npc && Inner.Dialog == ScrDialogState.Dead;
        public bool? IsSwitchedOff(ScrObjectRef obj) => false;
    }

    private static readonly Clause Dead = C(ScrCatalogue.Condition.IsDead, (Attachee, 0)), Nothing = C(ScrCatalogue.Action.DoNothing), Skip = C(ScrCatalogue.Action.ReturnSkipDefault);
    private static Clause Goto(int line) => C(ScrCatalogue.Action.Goto, N(line));
    private static Clause Open(int node) => C(ScrCatalogue.Action.Dialog, N(node));
    private static Clause Say(int line) => C(ScrCatalogue.Action.FloatLine, N(line), (Attachee, 0));

    private static ScrProgram Companion(int word = 16) => Program(L(Dead, Goto(7), Nothing), L(C(ScrCatalogue.Condition.FollowingPc, (Attachee, 0), (Player, 0)), Goto(9), Nothing),
        L(C(ScrCatalogue.Condition.LocalFlag, N(30)), Goto(5), Nothing), Do(Open(1)), Do(Skip), Do(Open(7)), Do(Skip), Do(Say(word)), Do(Skip), Do(Say(17)), Do(C(ScrCatalogue.Action.ChangeThisScript, N(RavenAlive))), Do(Skip));

    private static ScrProgram Doctor => Program(L(Dead, Open(178), Goto(2)), Do(Skip), Do(Open(1)), Do(Skip));

    private static ScrProgram Elder => Program(Enumerable.Range(0, 40).Select(line => line switch
    {
        0 => Do(Goto(32)),
        32 => L(Dead, Goto(35), Nothing),
        33 => Do(Open(1)),
        35 => L(C(ScrCatalogue.Condition.LocalFlag, N(HasSpoken)), Goto(38), Nothing),
        36 => Do(Open(60)),
        38 => Do(Say(65)),
        _ => Do(Skip),
    }).ToArray());

    private static ScrRunResult Talk(int number, ScrProgram program, ScrRuleProfile rules, bool dead = true, uint flags = 0)
    {
        var host = new FakeHost { Dialog = dead ? ScrDialogState.Dead : ScrDialogState.Normal };
        host.Attach(Npc, ScrPoint.Dialog, number, program, flags);
        return Run(host, ScrPoint.Dialog, rules);
    }

    private static ScrRunResult Run(FakeHost host, int point, ScrRuleProfile rules)
    {
        var run = ScrDispatcher.RunObject(new(point, Npc, Pc, null), new SpiritHost(host) { Critters = { Npc, Pc } }, new() { Admission = Commands, Rules = rules });
        Assert.AreEqual(0, run.LineFailures.Count, string.Join("; ", run.LineFailures));
        return run;
    }

    [TestMethod]
    public void A_companions_spirit_says_its_line_in_Steamwoven_only_and_keeps_its_script()
    {
        var run = Talk(Raven, Companion(), ScrRuleProfile.Steamwoven);
        Assert.AreEqual(16, run.Effects.Floats.Single().Line);
        Assert.IsTrue(run.Effects.Dialog is null && run.Effects.Writeback is null, "no window, and the script for the talk after a raise stays");
        Assert.AreEqual(1, Talk(Raven, Companion(), ScrRuleProfile.Steamwoven, dead: false).Effects.Dialog?.Node, "raised, it makes its offer");
        Silent(Talk(Raven, Companion(), ScrRuleProfile.Original), "as installed");
    }

    [TestMethod]
    public void Fenwicks_and_Joachims_spirits_open_their_windows_in_Steamwoven_only()
    {
        Assert.AreEqual(178, Talk(Fenwick, Doctor, ScrRuleProfile.Steamwoven).Effects.Dialog?.Node);
        Assert.AreEqual(60, Talk(Joachim, Elder, ScrRuleProfile.Steamwoven).Effects.Dialog?.Node);
        Assert.AreEqual(69, Talk(Joachim, Elder, ScrRuleProfile.Steamwoven, flags: 1u << HasSpoken).Effects.Floats.Single().Line, "his own line, not the hero's reply");
        Silent(Talk(Fenwick, Doctor, ScrRuleProfile.Original), "Fenwick as installed");
        Silent(Talk(Joachim, Elder, ScrRuleProfile.Original, flags: 1u << HasSpoken), "Joachim as installed");
        foreach (var rules in ScrRuleProfile.All) Assert.AreEqual((1, 1), (Talk(Fenwick, Doctor, rules, dead: false).Effects.Dialog?.Node, Talk(Joachim, Elder, rules, dead: false).Effects.Dialog?.Node), rules.Name);
    }

    /// <summary>Vollinger's words go with the switch of his raise, not with that of the other spirits.</summary>
    [TestMethod]
    public void Vollingers_spirit_has_the_switch_of_his_raise()
    {
        Assert.AreEqual(16, Talk(2273, Companion(), ScrRuleProfile.Steamwoven with { Name = "mix", SpiritWordsUnheard = true }).Effects.Floats.Single().Line);
        Silent(Talk(2273, Companion(), ScrRuleProfile.Steamwoven with { Name = "mix", RaiseScriptsMisplaced = true }), "as installed");
    }

    [TestMethod]
    public void Another_number_or_changed_data_has_the_flag_of_its_file_only()
    {
        Silent(Talk(700, Companion(), ScrRuleProfile.Steamwoven), "another script");
        Silent(Talk(Raven, Companion(20), ScrRuleProfile.Steamwoven), "another line for the dead");
        foreach (var rules in ScrRuleProfile.All)
            Assert.AreEqual(5, Talk(700, Program(ScrCatalogue.FileFlag.DeathSpeech, Do(Say(5)), Do(Skip)), rules).Effects.Floats.Single().Line, "the flag of the file counts in both modes");
    }

    /// <summary>A script that calls a line of the dead companion's script gets nothing, as before: line 9 would say the thanks for a raise and line 10 give the living dialog back.</summary>
    [TestMethod]
    public void A_called_line_of_the_dead_stays_refused()
    {
        foreach (var (rules, state) in ScrRuleProfile.All.SelectMany(rules => new[] { (rules, ScrDialogState.Dead), (rules, ScrDialogState.Normal) }))
        {
            var host = new FakeHost { Dialog = state };
            host.Attach(Npc, ScrPoint.Dialog, Raven, Companion());
            host.Attach(Npc, ScrPoint.Dying, 700, Program(Do(C(ScrCatalogue.Action.CallScriptEx, (Attachee, 0), N(ScrPoint.Dialog), N(9), (Player, 0))), Do(Skip)));
            var run = Run(host, ScrPoint.Dying, rules);
            Assert.AreEqual(ScrStop.ReturnSkipDefault, run.Stop, "the calling script goes on to its end");
            // The living one shows that the call itself works.
            CollectionAssert.AreEqual(state == ScrDialogState.Dead ? [] : new[] { 17 }, run.Effects.Floats.Select(f => f.Line).ToArray(), $"{rules.Name}, {state}");
            CollectionAssert.AreEqual(state == ScrDialogState.Dead ? [] : new[] { RavenAlive }, run.Effects.SlotWrites.Select(w => w.Slot.Script).ToArray(), $"{rules.Name}, {state}");
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void Every_row_fits_the_installed_script_without_the_flag()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in installed script check; this is not a synthetic pass."); return; }
        using var content = ScriptContent.Open(ContentMountPlan.Discover(root).Plan!).Content!;
        Assert.AreEqual(17, ScrSpirits.Installed.Count);
        foreach (var spirit in ScrSpirits.Installed)
        {
            var program = content.Script(spirit.Script).Program!;
            Assert.AreEqual(0u, program.FileFlags & ScrCatalogue.FileFlag.DeathSpeech, $"script {spirit.Script}");
            Assert.IsTrue(ScrSpirits.Fits(spirit, program), $"script {spirit.Script}");
            Assert.IsTrue(ScrDispatcher.SpeaksWhenDead(spirit.Script, program, ScrRuleProfile.Steamwoven), $"script {spirit.Script}, Steamwoven");
            Assert.IsFalse(ScrDispatcher.SpeaksWhenDead(spirit.Script, program, ScrRuleProfile.Original), $"script {spirit.Script}, Original");
        }
    }

    private static void Silent(ScrRunResult run, string why) => Assert.IsTrue(run.Stop == ScrStop.DeadWithoutSpeech && run.Effects.IsEmpty, $"{why}: {run.Stop}");
}
