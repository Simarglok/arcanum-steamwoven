using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrItemEffectTests;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>ARC-SCRIPT-4041 (ledger IV115): a wield-off script that call-exes its wield-on script's adding loop instead of the
/// removal loop. The programs are invented in the shape of the installed pair; only the two script numbers are the installed ones.</summary>
[TestClass]
public sealed class ScrHelmetUnwieldTests
{
    private const byte Triggerer = 0, Attachee = 1;
    private const int Applied = 50, Repeated = 216;
    private static readonly ScrObjectRef Helmet = new(1, "kit:3");

    // In the shape of 30293: lines 2..6 add counter 2's effect counter 0 times; lines 7..11 take it off as often. Line 6 is the
    // adding loop's "goto 3".
    private static ScrProgram WieldOn() => Program(
        Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(Applied), N(5))),
        Do(C(ScrCatalogue.Action.DoNothing)),
        Do(C(ScrCatalogue.Action.Assign, (Local, 0), (Counter, 0))),
        L(C(ScrCatalogue.Condition.Equal, (Local, 0), N(0)), C(ScrCatalogue.Action.ReturnRunDefault), C(0)),
        Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), (Counter, 2), N(5))),
        Do(C(ScrCatalogue.Action.Subtract, (Local, 0), (Local, 0), N(1))),
        Do(C(ScrCatalogue.Action.Goto, N(3))),
        Do(C(ScrCatalogue.Action.Assign, (Local, 0), (Counter, 0))),
        L(C(ScrCatalogue.Condition.Equal, (Local, 0), N(0)), C(ScrCatalogue.Action.ReturnRunDefault), C(0)),
        Do(C(ScrCatalogue.Action.RemoveEffect, (Triggerer, 0), (Counter, 2))),
        Do(C(ScrCatalogue.Action.Subtract, (Local, 0), (Local, 0), N(1))),
        Do(C(ScrCatalogue.Action.Goto, N(8))));

    private static ScrEffectRequest[] TakeOff(ScrRuleProfile rules, int caller = 30294, int callee = 30293, int line = 6, ScrProgram? wieldOn = null)
    {
        var host = new FakeHost();
        host.Attach(Helmet, 24, callee, wieldOn ?? WieldOn(), counters: 2 | (uint)Repeated << 16);
        host.Attach(Helmet, 25, caller, Program(Do(C(ScrCatalogue.Action.RemoveEffect, (Triggerer, 0), N(Applied))),
            Do(C(ScrCatalogue.Action.CallScriptEx, (Attachee, 0), N(24), N(line), (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        var run = ScrDispatcher.RunObject(new(25, Helmet, Pc, null), new ItemHost(host), new() { Admission = ScrAdmissionSet.S14, Rules = rules });
        Assert.AreEqual(ScrOutcome.RunDefault, run.Outcome);
        return run.Effects.EffectChanges.ToArray();
    }

    private static readonly ScrEffectRequest Unapplied = new(ScrEffectChange.Remove, Pc, Applied), Unrepeated = new(ScrEffectChange.Remove, Pc, Repeated);

    [TestMethod]
    public void Steamwoven_runs_the_removal_loop_the_installed_call_misses_by_a_line() =>
        CollectionAssert.AreEqual(new[] { Unapplied, Unrepeated, Unrepeated }, TakeOff(ScrRuleProfile.Steamwoven));

    [TestMethod]
    public void Original_runs_the_line_as_written_and_leaves_the_repeated_effect() =>
        CollectionAssert.AreEqual(new[] { Unapplied }, TakeOff(ScrRuleProfile.Original));

    [TestMethod]
    public void Another_caller_callee_line_or_program_shape_runs_as_written()
    {
        CollectionAssert.AreEqual(new[] { Unapplied }, TakeOff(ScrRuleProfile.Steamwoven, caller: 701), "another caller");
        CollectionAssert.AreEqual(new[] { Unapplied }, TakeOff(ScrRuleProfile.Steamwoven, callee: 700), "another callee");
        // Line 3 returns at once (a fresh local is 0), so line 3 written in the call removes nothing either.
        CollectionAssert.AreEqual(new[] { Unapplied }, TakeOff(ScrRuleProfile.Steamwoven, line: 3), "another line");
        CollectionAssert.AreEqual(new[] { Unapplied }, TakeOff(ScrRuleProfile.Steamwoven, wieldOn: Other()), "changed data");
    }

    // Changed data: line 6 is no longer the adding loop's jump, so the call runs from it.
    private static ScrProgram Other() => Program(
        Do(C(ScrCatalogue.Action.DoNothing)), Do(C(ScrCatalogue.Action.DoNothing)), Do(C(ScrCatalogue.Action.DoNothing)), Do(C(ScrCatalogue.Action.DoNothing)),
        Do(C(ScrCatalogue.Action.DoNothing)), Do(C(ScrCatalogue.Action.DoNothing)), Do(C(ScrCatalogue.Action.ReturnRunDefault)),
        Do(C(ScrCatalogue.Action.RemoveEffect, (Triggerer, 0), (Counter, 2))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
}
