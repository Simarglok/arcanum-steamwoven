using Arcanum.Data.Scripts;
using System.Buffers.Binary;
using Arcanum.Session;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-2961 (ledger TG10): a conversation a use, tile or call-script run opened reads the speaker's dialog slot (point 9) for its LF and LC, and its "return to script" end resumes that slot
/// at the held line + 1 or the reply's line, as the original's 0x567E30 → 0x568480 does whatever script started the talk. Synthetic content (the fixture's SCR: line 0 dialog node 1, line 1 return skip default).
/// </summary>
[TestClass]
public sealed class AreaScriptedResumeTests
{
    // The fixture's dialog slot loads the local flags 4 (bit 2 set) and the counters 0x0201 (counter 0 is 1, counter 1 is 2). "Fresh." is offered while counter 1 is 2, sets counter 1 to 9 and local flag 3, and ends with
    // "return to script" (response 0); "Back." is offered while flag 2 is set and answers with the special response -1 (line 1).
    private const string Dialog = "{1}{Hello.}{}{}{}{}{}"
        + "{2}{Fresh.}{}{1}{lc 1 2}{0}{lc 1 9, lf 3 1}"
        + "{3}{Back.}{}{1}{lf 2 1}{-1}{}";

    private static ScrDialogStart Use(AreaReactionConversationTests.Fixture f, int line) =>
        new(f.Host.Scripts.Pc, f.Host.Scripts.Object(f.Speaker), 777, line, 1) { Point = ScrPoint.Use };

    [TestMethod]
    public void A_use_started_talk_reads_and_writes_lf_and_lc_of_the_speakers_dialog_slot_and_its_end_names_the_held_line_plus_one()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        var start = f.Host.BeginScripted(f.Speaker, Use(f, 5));
        Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
        var talk = start.Conversation!;
        CollectionAssert.AreEqual(new[] { "Fresh.", "Back." }, talk.Options.Select(option => option.Text).ToArray(), "lc reads the dialog slot's counters (1, 2)");
        Assert.AreEqual(DialogConversationSelectStatus.Ended, talk.Select(talk.Options.Single(option => option.Text == "Fresh.").Token).Status);
        Assert.AreEqual(new DialogConversationEnd(DialogEndKind.ReturnToScript, new DialogScriptLine(6)), talk.End, "the held line is the use script's own line 5, plus one");
        Assert.AreEqual(0x0901L, f.Session.QueryObjectChange(f.Host.State.MapOf(0), MapChangeKey.ForEntity(f.Entity, AreaScriptHost.CountersProperty)), "lc wrote the dialog slot's counter");
        Assert.AreEqual(12L, f.Session.QueryObjectChange(f.Host.State.MapOf(0), MapChangeKey.ForEntity(f.Entity, AreaConversationState.LocalFlagsProperty)), "lf wrote bit 3 beside the loaded bit 2 of the dialog slot's flags");
    }

    [TestMethod]
    public void The_resume_runs_the_speakers_point_nine_script_at_the_held_line_of_the_script_that_started_the_talk()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        // Held line 0 of a use script: the resume starts the dialog script at line 1 (return, skip default), a line of another script applied to this one (TG10).
        var talk = f.Host.BeginScripted(f.Speaker, Use(f, 0)).Conversation!;
        Assert.AreEqual(DialogConversationSelectStatus.Ended, talk.Select(talk.Options.Single(option => option.Text == "Fresh.").Token).Status);
        var resumed = f.Host.Resume(f.Speaker, talk.End!.ScriptLine!.Value);
        Assert.AreEqual(AreaConversationStartStatus.ScriptEnded, resumed.Status, resumed.Detail);
        Assert.AreEqual(1, f.Host.LastRun!.StopLine);
        // (The second talk needs the first one's flag, which the first half left set.) A reply's own line, -1, runs line 1 too; line 0 would be the dialog action again (a new talk).
        var again = f.Host.BeginScripted(f.Speaker, Use(f, 3)).Conversation!;
        Assert.AreEqual(DialogConversationSelectStatus.Ended, again.Select(again.Options.Single(option => option.Text == "Back.").Token).Status);
        Assert.AreEqual(new DialogConversationEnd(DialogEndKind.ReturnToScript, new DialogScriptLine(1)), again.End);
        Assert.AreEqual(AreaConversationStartStatus.ScriptEnded, f.Host.Resume(f.Speaker, again.End!.ScriptLine!.Value).Status);
    }

    [TestMethod]
    public void A_resume_line_past_the_script_runs_nothing()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        var resumed = f.Host.Resume(f.Speaker, new DialogScriptLine(6));
        Assert.AreNotEqual(AreaConversationStartStatus.Started, resumed.Status, resumed.Detail);
        Assert.IsNull(resumed.Conversation);
        Assert.IsNull(f.Session.QueryObjectChange(f.Host.State.MapOf(0), MapChangeKey.ForEntity(f.Entity, AreaScriptHost.CountersProperty)), "nothing ran, nothing was stored");
        Assert.AreEqual(0, f.Host.LastRun?.Effects.ObjectStates.Count ?? 0);
    }

    [TestMethod]
    public void A_speaker_with_no_dialog_script_still_refuses_a_scripted_talk_that_reads_lf_or_lc_but_admits_one_that_does_not()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog, dialogSlotScript: 0);
        var refused = f.Host.BeginScripted(f.Speaker, Use(f, 0));
        Assert.AreEqual(AreaConversationStartStatus.EntryNotAdmitted, refused.Status, refused.Detail);
        using var plain = AreaReactionConversationTests.Fixture.Create("{1}{Hello.}{}{}{}{}{}{2}{Bye.}{}{1}{}{0}{}", dialogSlotScript: 0);
        var admitted = plain.Host.BeginScripted(plain.Speaker, Use(plain, 0));
        Assert.AreEqual(AreaConversationStartStatus.Started, admitted.Status, admitted.Detail);
    }

    // ARC-SCRIPT-3250 (ledger TG10, inferred): the talk opens inside the dialog action, so the run's end store of its changed working copy lies over what the first NPC line's action string wrote.
    // Script: line 0 sets local flag 5, line 1 is the dialog action (node 1). The node's action clears flag 5 and sets flag 6; its reply is offered while flag 6 is set.
    private static byte[] FlagThenDialog()
    {
        var bytes = new byte[64 + 2 * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), 2);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), 2);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(64 + 44), ScrCatalogue.Action.SetLocalFlag);
        bytes[64 + 44 + 4] = 3;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(64 + 44 + 12), 5);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(64 + 132 + 44), ScrCatalogue.Action.Dialog);
        bytes[64 + 132 + 44 + 4] = 3;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(64 + 132 + 44 + 12), 1);
        return bytes;
    }

    [TestMethod]
    public void In_Original_mode_a_point_nine_run_that_changed_its_flags_stores_them_over_the_first_npc_lines_lf_writes_and_the_replies_saw_the_lines_own()
    {
        using var f = AreaReactionConversationTests.Fixture.Create("{1}{Hello.}{}{}{}{}{lf 5 0, lf 6 1}{2}{Ok.}{}{1}{lf 6 1}{0}{}", program: FlagThenDialog(), rules: RuleMode.Original);
        var start = f.Host.Begin(f.Speaker);
        Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
        CollectionAssert.AreEqual(new[] { "Ok." }, start.Conversation!.Options.Select(option => option.Text).ToArray(), "the reply's condition read the first line's own lf write");
        // loaded flags 4, the run set bit 5 (36); the line's string cleared bit 5 and set bit 6 (68), the end store puts the run's copy back
        Assert.AreEqual(36L, f.Session.QueryObjectChange(f.Host.State.MapOf(0), MapChangeKey.ForEntity(f.Entity, AreaConversationState.LocalFlagsProperty)));
    }

    // ARC-SCRIPT-5301 (owner decision 2026-12-22): Steamwoven keeps what the first NPC line's lf writes did.
    [TestMethod]
    public void In_Steamwoven_mode_the_first_npc_lines_lf_writes_stay_after_the_point_nine_run()
    {
        using var f = AreaReactionConversationTests.Fixture.Create("{1}{Hello.}{}{}{}{}{lf 5 0, lf 6 1}{2}{Ok.}{}{1}{lf 6 1}{0}{}", program: FlagThenDialog(), rules: RuleMode.Steamwoven);
        var start = f.Host.Begin(f.Speaker);
        Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
        CollectionAssert.AreEqual(new[] { "Ok." }, start.Conversation!.Options.Select(option => option.Text).ToArray());
        // the line cleared bit 5 and set bit 6 on the loaded flags 4: 68
        Assert.AreEqual(68L, f.Session.QueryObjectChange(f.Host.State.MapOf(0), MapChangeKey.ForEntity(f.Entity, AreaConversationState.LocalFlagsProperty)));
    }

    [TestMethod]
    public void The_dialog_end_store_switch_is_on_in_Original_and_off_in_Steamwoven()
    {
        Assert.IsTrue(ScrRuleProfile.Original.DialogEndStoreOverwritesFirstLine);
        Assert.IsFalse(ScrRuleProfile.Steamwoven.DialogEndStoreOverwritesFirstLine);
    }
}
