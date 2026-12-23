using System.Collections.Concurrent;
using System.Diagnostics;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-SCRIPT-5363 (epic #4341, layer 2, slice 2): opt-in (<c>DAT_ROOT</c> = the game folder) walk of every response of every record of the installed dialog files; the known findings are pinned and explained in
/// docs/workflow/completability-checks.md. Identifiers and counts only.
/// </summary>
[TestClass]
public sealed class DialogWalkRealDataTests
{
    private const string Pins = "tests/Arcanum.Presentation.Tests/DialogWalkRealDataTests.pins.txt";

    private static readonly ConcurrentDictionary<string, Lazy<CompletabilityReport>> Walks = new();

    /// <summary>ARC-DEV-5510: the one walk of the dialog files installed in <paramref name="root"/> of this test process, which the dead-end report reads too: the report is immutable, every talk of the walk has its own stage, and a walk
    /// that throws throws for both.</summary>
    internal static CompletabilityReport InstalledWalk(string root) => Walks.GetOrAdd(root, _ => new(() =>
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var data = DialogStageData.Installed(root, stack);
        return DialogWalk.Check(DialogWalk.Files(stack, data.Content!, DataFixProfile.Steamwoven), data, stack: stack);
    })).Value;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_response_of_every_dialog_record_runs_but_the_pinned_ones()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        var clock = Stopwatch.StartNew();
        var report = InstalledWalk(root);
        foreach (var line in report.Rows.Concat(report.PinLines())) Console.WriteLine(line);
        Console.WriteLine($"walk {clock.Elapsed.TotalSeconds:F0} s");
        RealDataPins.Verify(Pins,
        [
            "ARC-SCRIPT-5363: the walk of every dialog file of the installed 1.0.7.4 module; docs/workflow/completability-checks.md says what each line counts and why each finding is known.",
            "Written by DialogWalkRealDataTests with ARC_PINS_WRITE=1; identifiers and counts only.",
        ], report.PinLines());
    }

    // ARC-SCRIPT-5426 (data fix DF6)
    [TestMethod, TestCategory("RealData")]
    public void The_talk_goes_on_after_the_refused_expert_teacher_of_reply_66_in_both_modes()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var data = DialogStageData.Installed(root, stack);
        foreach (var profile in DataFixProfile.All)
        {
            var document = data.Content!.Dialog(1718, profile).Document!;
            Assert.IsTrue(document.TryGetRecord(66, out var reply));
            var owner = document.Records.Where(r => r.Id < 66 && r.Role == DlgRecordRole.Npc).MaxBy(r => r.Id)!;
            using var stage = new DialogStage(1718, data, _ => { });
            var conversation = stage.Begin(DialogWalk.Alone(document, owner, reply!), owner.Id);
            stage.Choose(conversation.Options.Single());
            Assert.AreEqual(DialogConversationPhase.AwaitingSelection, conversation.Phase, profile.Name);
            Assert.AreEqual(new DialogNodeId(owner.Id), conversation.CurrentNode, "the refusal line; the teacher's node is not entered");
            Assert.AreEqual(new DialogNodeId(72), conversation.Options.Single().Target, profile.Name);
            stage.Choose(conversation.Options.Single());
            Assert.AreEqual((DialogConversationPhase.AwaitingSelection, (DialogNodeId?)new DialogNodeId(72)), (conversation.Phase, conversation.CurrentNode), profile.Name);
            Assert.IsTrue(conversation.NpcLine!.Text.Length > 0 && conversation.Options.Count > 0, profile.Name);
        }
    }

    // ARC-SCRIPT-5437 (data fix DF7)
    [TestMethod, TestCategory("RealData")]
    public void The_accepted_join_of_reply_294_enters_the_acceptance_line_in_both_modes()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var data = DialogStageData.Installed(root, stack);
        foreach (var profile in DataFixProfile.All)
        {
            var document = data.Content!.Dialog(1605, profile).Document!;
            Assert.IsTrue(document.TryGetRecord(294, out var reply));
            var owner = document.Records.Where(r => r.Id < 294 && r.Role == DlgRecordRole.Npc).MaxBy(r => r.Id)!;
            using var stage = new DialogStage(1605, data, _ => { });
            var conversation = stage.Begin(DialogWalk.Alone(document, owner, reply!), owner.Id);
            stage.Choose(conversation.Options.Single());
            Assert.IsTrue(conversation.Effects.Any(effect => effect.Command is JoinCommand { Force: true } && effect.Outcome == DialogCommandAttemptOutcome.Applied), profile.Name);
            Assert.AreEqual((DialogConversationPhase.AwaitingSelection, (DialogNodeId?)new DialogNodeId(300)), (conversation.Phase, conversation.CurrentNode), profile.Name);
            Assert.IsTrue(conversation.NpcLine!.Text.Length > 0 && conversation.Options.Count > 0, profile.Name);
        }
    }
}
