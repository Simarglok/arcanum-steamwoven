using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>Opt-in check of the installed original (DAT_ROOT = the game folder): every script whose region from line 0
/// the S3 set admits runs to a typed end in both modes with a synthetic host (the trap scripts go to trap code), and the others are refused before running.</summary>
[TestClass]
public sealed class ScrDispatcherRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Every_admitted_installed_script_runs_to_a_typed_end_in_both_modes()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in SCR dispatcher check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var stack = opened.Stack!;
        var host = new FakeHost();
        var total = 0; var admitted = 0; var wholeS2 = 0; var regionS3 = 0; var stops = new Dictionary<ScrStop, int>();
        foreach (var key in stack.Keys("scr/").Where(k => k.EndsWith(".scr", StringComparison.Ordinal) && k.Count(c => c == '/') == 1))
        {
            var program = ScrProgram.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!).Program!;
            total++;
            // The script number is the file name's leading digits, as the original names its files.
            var number = int.Parse(key[4..].TakeWhile(char.IsAsciiDigit).ToArray(), System.Globalization.CultureInfo.InvariantCulture);
            host.Slots.Clear(); host.Scripts.Clear();
            host.Attach(Npc, 19, number, program);
            if (ScrAdmission.Admit(program, ScrAdmissionSet.S2).IsAdmitted) wholeS2++;
            // The dispatcher admits the region a run from the event's line reaches (ARC-SCRIPT-009).
            var isAdmitted = ScrAdmission.AdmitFrom(program, ScrAdmissionSet.S5, 0).IsAdmitted;
            if (ScrAdmission.AdmitFrom(program, ScrAdmissionSet.S3, 0).IsAdmitted) regionS3++;
            var trap = number is >= ScrDispatcher.FirstTrapScript and <= ScrDispatcher.LastTrapScript &&
                (program.FileFlags & (ScrCatalogue.FileFlag.NonmagicalTrap | ScrCatalogue.FileFlag.MagicalTrap)) != 0;
            if (isAdmitted) admitted++;
            var steamwoven = ScrDispatcher.RunObject(new(19, Npc, Pc, null), host);
            var original = ScrDispatcher.RunObject(new(19, Npc, Pc, null), host, new() { Rules = ScrRuleProfile.Original });
            if (trap) Assert.AreEqual(ScrStop.TrapScript, steamwoven.Stop, key);
            else if (isAdmitted) Assert.AreEqual(0, steamwoven.LineFailures.Count, key);
            if (!trap) Assert.IsTrue(steamwoven.Stop is ScrStop.ReturnSkipDefault or ScrStop.ReturnRunDefault or ScrStop.FellOffEnd or ScrStop.LineOutOfRange or ScrStop.Budget or ScrStop.IndexOutOfRange or ScrStop.Dialog or ScrStop.MissingObject, key);
            // With a host holding no flags, the modes differ only in effects, never in how a run ends, except tile script 1779 (ARC-SCRIPT-4083):
            // its computed jump lands on itself in the Original setting (budget) and on a run-to line, then a return, in Steamwoven.
            if (number == 1779)
                Assert.AreEqual((ScrStop.ReturnSkipDefault, (int?)7, ScrStop.Budget, (int?)5), (steamwoven.Stop, steamwoven.StopLine, original.Stop, original.StopLine), key);
            else Assert.AreEqual((steamwoven.Outcome, steamwoven.Stop, steamwoven.StopLine), (original.Outcome, original.Stop, original.StopLine), key);
            stops[original.Stop] = stops.GetValueOrDefault(original.Stop) + 1;
        }
        Assert.AreEqual(2399, total);
        // Measured on the 1.0.7.4 GOG installation: S2 admits 148 scripts whole (ARC-SCRIPT-008), the S3 region from line
        // 0 376 (ARC-SCRIPT-009), the dispatcher's S5 region 385 (ARC-SCRIPT-010).
        Assert.AreEqual(148, wholeS2);
        Assert.AreEqual(376, regionS3);
        // ARC-SCRIPT-010: the S5 region (call script in, remove script call) admits 385.
        Assert.AreEqual(385, admitted);
        // ARC-SCRIPT-3527: every script runs under the default set (counted in the Original setting), a line outside it failing alone (before, 2,014 were refused); the seven trap scripts go to trap code.
        CollectionAssert.AreEquivalent(new Dictionary<ScrStop, int>
        {
            [ScrStop.TrapScript] = 7, [ScrStop.ReturnSkipDefault] = 724, [ScrStop.ReturnRunDefault] = 1250, [ScrStop.LineOutOfRange] = 30,
            [ScrStop.Dialog] = 383, [ScrStop.Budget] = 1, [ScrStop.FellOffEnd] = 4,
        }, stops);
    }
}
