using System.Text;
using Arcanum.Data;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-SCRIPT-5363: the generated dialog walk over synthetic dialog files (docs/workflow/completability-checks.md).</summary>
[TestClass]
public sealed class DialogWalkTests
{
    private static DlgDocument Read(string text) => DlgReader.Read(Encoding.ASCII.GetBytes(text), new DlgReaderOptions { Mode = DlgReadMode.Original });

    private static CompletabilityReport Walk(string text, int maxSteps = DialogWalk.MaxSteps) => DialogWalk.Check([new("1500", 1500, Read(text))], DialogStageData.Synthetic, maxSteps);

    private static int Count(CompletabilityReport report, string name) => report.Counts.Single(c => c.Name == name).Value;

    private static string[] Findings(CompletabilityReport report, string kind) => [.. report.Findings.Where(f => f.Kind == kind).Select(f => $"{f.Subject} {f.Detail}")];

    [TestMethod]
    public void Every_response_is_chosen_once_whether_or_not_the_hero_would_see_it()
    {
        // Six replies (the window shows five), one of them for another gender, one for a cleverer hero and one behind a flag.
        var report = Walk("{1}{n}{n}{}{}{}{}{2}{a}{}{1}{}{10}{}{3}{b}{0}{1}{}{0}{}{4}{c}{}{20}{}{0}{}{5}{d}{}{1}{gf 7 1}{0}{gf 8 1}{6}{e}{}{1}{}{0}{}{7}{f}{}{1}{}{0}{}{10}{m}{m}{}{}{}{}");

        Assert.AreEqual((2, 6), (Count(report, "records-opened"), Count(report, "responses-chosen")));
        Assert.AreEqual((1, 5), (Count(report, "chosen-to-AwaitingSelection"), Count(report, "chosen-to-ReturnToScript")));
        Assert.AreEqual(1, Count(report, "effects-run"));
        Assert.AreEqual(0, report.Findings.Count(f => f.Kind != "script-refused"), string.Join("; ", report.PinLines()));
    }

    [TestMethod]
    public void A_refused_effect_is_reported_by_record_and_operation()
    {
        // Quest 9 is outside the session's quests: the command is rejected, in the reply's own action and in the record it is opened at.
        var report = Walk("{1}{n}{n}{}{}{}{}{2}{a}{}{1}{}{0}{gf 7 1, qu 9 2}{3}{b}{}{1}{}{0}{}");

        CollectionAssert.AreEqual(new[] { "1500:2:1 QuestStateCommand Rejected" }, Findings(report, "effect-refused"));
        CollectionAssert.AreEqual(new[] { "1500:2 CommandRejected at 2 Action 1 qu" }, Findings(report, "response-stops"));
        CollectionAssert.Contains(report.PinLines().ToArray(), "effect-refused 1500:2:1|QuestStateCommand Rejected");
        Assert.AreEqual(1, Count(report, "effect-refused"));
    }

    [TestMethod]
    public void A_record_that_stops_is_told_apart_from_the_responses_that_lead_to_it_and_the_watchdog_names_it()
    {
        // Record 10's reply has a condition outside the grammar's domains; the talk opened there fails before its window.
        var report = Walk("{1}{n}{n}{}{}{}{}{2}{a}{}{1}{}{10}{}{3}{b}{}{1}{}{0}{jo 1 1}{10}{m}{m}{}{}{}{}{11}{c}{}{1}{in -2147483648}{0}{}");

        CollectionAssert.AreEqual(new[] { "1500:10 InvalidOperation at 11 Condition 0 in" }, Findings(report, "record-stops"));
        CollectionAssert.AreEqual(new[] { "1500:2 to 10" }, Findings(report, "response-target-stops"));
        CollectionAssert.AreEqual(new[] { "1500:3 UnsupportedOperation at 3 Action 0 jo" }, Findings(report, "response-blocked"));
        CollectionAssert.AreEqual(new[] { "1500:10:dialog-without-node fail x1" }, Findings(report, "watchdog"));
    }

    [TestMethod]
    public void An_unwait_meets_a_holder_that_waits()
    {
        var report = Walk("{1}{n}{n}{}{}{}{}{2}{a}{}{1}{wa 1}{0}{uw 0 10}{10}{m}{m}{}{}{}{}");
        Assert.AreEqual(1, Count(report, "chosen-to-AwaitingSelection"), string.Join("; ", report.PinLines()));
        Assert.AreEqual(0, Count(report, "effect-refused"));
    }

    [TestMethod]
    public void A_file_that_reaches_the_step_limit_is_reported()
    {
        var report = Walk("{1}{n}{n}{}{}{}{}{2}{a}{}{1}{}{0}{}{3}{b}{}{1}{}{0}{}", maxSteps: 2);
        CollectionAssert.AreEqual(new[] { "1500 1 records opened, 1 responses chosen in 2 steps" }, Findings(report, "step-limit"));
        Assert.AreEqual(0, Count(Walk("{1}{n}{n}{}{}{}{}{2}{a}{}{1}{}{0}{}{3}{b}{}{1}{}{0}{}", maxSteps: 3), "step-limit"));
    }

    [TestMethod]
    public void A_response_with_no_record_before_it_and_a_file_without_records_are_counted()
    {
        var report = DialogWalk.Check([new("7", 7, null), new("1500", 1500, Read("{1}{a}{}{1}{}{0}{}{2}{n}{n}{}{}{}{}"))], DialogStageData.Synthetic);
        Assert.AreEqual((2, 1), (Count(report, "files"), Count(report, "files-without-records")));
        CollectionAssert.AreEqual(new[] { "1500:1 no NPC record before it" }, Findings(report, "response-without-record"));
    }

    [TestMethod]
    public void The_stage_opens_a_file_without_a_map()
    {
        using var stage = new DialogStage(1500, DialogStageData.Synthetic, _ => { });
        var conversation = stage.Begin(Read("{1}{n}{n}{}{}{}{}{2}{a}{}{1}{}{0}{re +5}"), 1);
        Assert.AreEqual(DialogConversationPhase.AwaitingSelection, conversation.Phase);
        Assert.IsTrue(stage.ConversationOpen);
        Assert.AreEqual(DialogConversationSelectStatus.Ended, stage.Choose(conversation.Options.Single()));
        Assert.IsFalse(stage.ConversationOpen);
    }

    // ARC-SCRIPT-5411 (ledger FLT1, FLT2): on the game's own session the operations on both sides of a final line happen once.
    [TestMethod]
    public void A_payment_before_and_a_reaction_behind_a_final_line_happen_once()
    {
        using var stage = new DialogStage(1500, DialogStageData.Synthetic, _ => { });
        var conversation = stage.Begin(Read("{1}{n}{n}{}{}{}{}{2}{a}{}{1}{}{0}{$$ 50, fl 10, re +5, lf 3 1}{10}{m}{m}{}{}{}{$$ 7}"), 1);
        var gold = stage.Session.QueryGold();
        Assert.AreEqual(DialogConversationSelectStatus.Ended, stage.Choose(conversation.Options.Single()));
        Assert.AreEqual("m", conversation.NpcLine!.Text);
        Assert.AreEqual(gold + 57, stage.Session.QueryGold());
        CollectionAssert.AreEqual(new[] { "GoldCommand", "GoldCommand", "ReactionCommand", "LocalFlagWriteCommand" }, conversation.Effects.Select(effect => effect.Command.GetType().Name).ToArray());
        Assert.IsTrue(conversation.Effects.All(effect => effect.Outcome == DialogCommandAttemptOutcome.Applied));
    }
}
