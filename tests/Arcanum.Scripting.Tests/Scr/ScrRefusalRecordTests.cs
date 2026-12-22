using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>ARC-SCRIPT-3555: the run-time record of refusals. Programs and objects are invented.</summary>
[TestClass]
public sealed class ScrRefusalRecordTests
{
    private const byte Attachee = 1;
    private const int Script = 4001, Callee = 4002;
    private static readonly ScrAdmissionSet Set = new("test-refusal", ScrAdmissionSet.S5.Conditions.Concat(ScrAdmissionSet.StoryConditions),
        ScrAdmissionSet.S5.Actions.Concat(ScrAdmissionSet.StoryActions).Append(ScrCatalogue.Action.CallScript), ScrAdmissionSet.S5.ValueKinds, ScrAdmissionSet.S5.FocusKinds, counterIndexWraps: true);

    /// <summary>A host with no clock: the clock questions end the dispatch not modelled.</summary>
    private sealed class NoClockHost(FakeHost inner) : IScrHost, IScrStoryQueries
    {
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => inner.Slot(attachee, point);
        public ScrScriptLookup Script(int number) => inner.Script(number);
        public bool GlobalFlag(int index) => inner.GlobalFlag(index);
        public int StoryState() => inner.StoryState();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => inner.IsMonsterGenerator(attachee);
        public ScrDialogState DialogState(ScrObjectRef attachee) => inner.DialogState(attachee);
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => inner.CheckTrapBeforeUse(triggerer, attachee);
        public bool IsTrapObject(ScrObjectRef attachee) => inner.IsTrapObject(attachee);
        public ScrObjectRef? Player() => inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => inner.Leader(critter);
        public bool IsJilted(ScrObjectRef critter) => inner.IsJilted(critter);
        public bool IsPc(ScrObjectRef critter) => inner.IsPc(critter);
        public ScrGameTime? Time() => null;
        public int GlobalQuestState(int quest) => 0;
        public bool? RumorKnown(ScrObjectRef obj, int rumor) => null;
        public bool RumorQuelled(int rumor) => false;
        public bool? HasBlessing(ScrObjectRef obj, int number, bool curse) => null;
    }

    private static (IScrHost Host, ScrRefusalRecord Record, ScrRunOptions Options, FakeHost Inner) Setup(ScrProgram program, int point = ScrPoint.Use)
    {
        var host = new FakeHost();
        host.Attach(Npc, point, Script, program);
        var record = new ScrRefusalRecord();
        return (new NoClockHost(host), record, new ScrRunOptions { Admission = Set, Record = record }, host);
    }

    [TestMethod]
    public void A_failed_line_is_recorded_with_script_line_point_command_and_host()
    {
        var (host, record, options, inner) = Setup(Program(Do(C(ScrCatalogue.Action.ReturnRunDefault)), Do(C(UnsupportedAction))), ScrPoint.Heartbeat);
        // Line 0 runs fine; start the event at line 1 to reach the unsupported action.
        var run = ScrDispatcher.RunObject(new(ScrPoint.Heartbeat, Npc, Pc, null, 1), host, new ScrRunOptions { Admission = ScrAdmissionSet.S5, Record = record });
        Assert.AreEqual(1, run.LineFailures.Count);
        using (ScrRefusalRecord.ForHost("test-host"))
            ScrDispatcher.RunObject(new(ScrPoint.Heartbeat, Npc, Pc, null, 1), host, new ScrRunOptions { Admission = ScrAdmissionSet.S5, Record = record });
        var entries = record.Entries();
        Assert.AreEqual(2, entries.Count, "the unnamed host and the named host are two entries");
        var named = entries.Single(e => e.Host == "test-host");
        Assert.AreEqual(ScrRecordKind.LineFailed, named.Kind);
        Assert.AreEqual(Script, named.Script);
        Assert.AreEqual(1, named.Line);
        Assert.AreEqual(ScrPoint.Heartbeat, named.Point);
        Assert.AreEqual("action " + UnsupportedAction, named.Command);
        Assert.AreEqual(ScrRefusalRecord.UnnamedHost, entries.Single(e => e.Host != "test-host").Host);
        Assert.IsTrue(named.Format().Contains("script=4001 line=1 point=" + ScrPoint.Heartbeat + " command=action " + UnsupportedAction + " host=test-host"));
    }

    [TestMethod]
    public void An_unanswered_question_names_its_script_line_and_condition_and_a_repeat_only_counts()
    {
        var (host, record, options, inner) = Setup(Program(Do(C(ScrCatalogue.Action.Assign, (Counter, 1), N(3))), L(C(ScrCatalogue.Condition.Daytime), C(ScrCatalogue.Action.ReturnRunDefault), C(ScrCatalogue.Action.ReturnRunDefault))));
        var added = new List<ScrRefusalEntry>();
        record.Added += added.Add;
        for (var i = 0; i < 3; i++)
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Use, Npc, Pc, null), host, options);
            Assert.IsTrue(run.Unanswered());
        }
        var only = record.Entries().Single();
        Assert.AreEqual((ScrRecordKind.LineFailed, nameof(ScrRefusalCode.QuestionUnanswered)), (only.Kind, only.Reason));
        Assert.AreEqual((Script, 1, ScrPoint.Use, "condition " + ScrCatalogue.Condition.Daytime), (only.Script, only.Line, only.Point, only.Command));
        Assert.AreEqual(3, only.Count);
        Assert.AreEqual(1, added.Count, "one notification for a new entry, none for a repeat");
    }

    [TestMethod]
    public void A_nested_call_with_an_unanswered_question_or_an_unknown_command_is_recorded_with_the_callees_line_and_command()
    {
        var (host, record, options, inner) = Setup(Program(Do(C(ScrCatalogue.Action.CallScript, N(Callee), N(0), (Attachee, 0), (Attachee, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        inner.Scripts[Callee] = ScrScriptLookup.Of(Program(Do(C(ScrCatalogue.Action.Assign, (Counter, 0), N(1))),
            L(C(ScrCatalogue.Condition.Daytime), C(ScrCatalogue.Action.ReturnRunDefault), C(ScrCatalogue.Action.ReturnRunDefault))));
        var run = ScrDispatcher.RunObject(new(ScrPoint.Use, Npc, Pc, null), host, options);
        Assert.IsTrue(run.Unanswered(), run.FirstFailure()?.ToString());
        var failure = run.LineFailures.Single();
        Assert.AreEqual((Callee, 1, ScrClauseSide.Condition), (failure.Script, failure.Refusal.Line, failure.Refusal.Side), "the innermost command is named, not the caller's call");
        Assert.AreEqual(ScrStop.ReturnRunDefault, run.Stop, "the caller goes on after the callee");
        var entry = record.Entries().Single();
        Assert.AreEqual((Callee, 1), (entry.Script, entry.Line));

        inner.Scripts[Callee] = ScrScriptLookup.Of(Program(Do(C(UnsupportedAction))));
        var refused = ScrDispatcher.RunObject(new(ScrPoint.Use, Npc, Pc, null), host, new ScrRunOptions { Admission = Set, Record = record });
        Assert.AreEqual(Callee, refused.LineFailures.Single().Script);
        var last = record.Entries().Last();
        Assert.AreEqual((ScrRecordKind.LineFailed, Callee, 0, "action " + UnsupportedAction), (last.Kind, last.Script, last.Line, last.Command));
    }

    [TestMethod]
    public void A_host_rejection_is_recorded_with_its_reason_and_the_record_is_bounded()
    {
        var record = new ScrRefusalRecord();
        var entry = record.RejectEffects(77, ScrPoint.Use, "some-host", "the session refused its effects");
        Assert.AreEqual(ScrRecordKind.EffectsRejected, entry!.Kind);
        Assert.AreEqual("some-host", entry.Host);
        Assert.IsNull(record.RejectEffects(77, ScrPoint.Use, "some-host", "the session refused its effects"));
        Assert.AreEqual(2, record.Entries().Single().Count);
        record.RejectEffects(5, ScrPoint.Use, "h2", "create object npc.17 refused");
        Assert.IsNull(record.RejectEffects(5, ScrPoint.Use, "h2", "create object npc.99 refused"), "ids in the reason do not make a new entry");
        record.Clear();
        for (var i = 0; i < ScrRefusalRecord.MaxEntries + 10; i++) record.RejectEffects(i, null, "h", "r");
        Assert.AreEqual(ScrRefusalRecord.MaxEntries, record.Entries().Count);
        Assert.AreEqual(10, record.Dropped);
    }

    /// <summary>ARC-SCRIPT-3560: documented limit (docs/research/script-trigger-conditions.md section 8): reasons that differ only in a number are one entry.</summary>
    [TestMethod]
    public void Reasons_that_differ_only_in_a_number_fold_into_one_entry_that_keeps_the_first_wording()
    {
        var record = new ScrRefusalRecord();
        record.RejectEffects(9, ScrPoint.Use, "session-item", "global flag 12 is outside the session's domain");
        Assert.IsNull(record.RejectEffects(9, ScrPoint.Use, "session-item", "global flag 13 is outside the session's domain"));
        var entry = record.Entries().Single();
        Assert.AreEqual(2, entry.Count);
        Assert.AreEqual("global flag 12 is outside the session's domain", entry.Reason, "the first wording is kept, the second number is not shown");
        // A different word is a different entry.
        Assert.IsNotNull(record.RejectEffects(9, ScrPoint.Use, "session-item", "global flag 13 is read-only"));
        Assert.AreEqual(2, record.Entries().Count);
    }

    [TestMethod]
    public void A_collected_request_knows_the_line_that_made_it_a_called_scripts_included()
    {
        var (host, record, options, inner) = Setup(Program(Do(C(ScrCatalogue.Action.CallScript, N(Callee), N(0), (Attachee, 0), (Attachee, 0))),
            Do(C(ScrCatalogue.Action.ToggleState, (Attachee, -1))), Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        inner.Scripts[Callee] = ScrScriptLookup.Of(Program(Do(C(ScrCatalogue.Action.Assign, (Counter, 0), N(1))), Do(C(ScrCatalogue.Action.Kill, (Attachee, -1)))));
        var run = ScrDispatcher.RunObject(new(ScrPoint.Use, Npc, Pc, null), host, new ScrRunOptions { Admission = new("test-origins", Set.Conditions, Set.Actions.Append(ScrCatalogue.Action.ToggleState).Append(ScrCatalogue.Action.Kill), Set.ValueKinds, Set.FocusKinds), Record = record });
        var states = run.Effects.ObjectStates;
        Assert.AreEqual(2, states.Count, run.FirstFailure()?.ToString());
        Assert.AreEqual(new ScrRequestOrigin(Callee, 1, ScrCatalogue.Action.Kill), run.Effects.OriginOf(states[0]));
        Assert.AreEqual(new ScrRequestOrigin(Script, 1, ScrCatalogue.Action.ToggleState), run.Effects.OriginOf(states[1]));
        Assert.IsNull(run.Effects.OriginOf(null));
    }

    [TestMethod]
    public void A_rejection_keeps_the_whole_reason_and_the_line_and_entity_ids_do_not_split_it()
    {
        var record = new ScrRefusalRecord();
        var origin = new ScrRequestOrigin(1040, 8, ScrCatalogue.Action.TransferItem);
        string Reason(char id) => $"transfer from oid:{new string(id, 64)} to sector:12:3 is not modelled " + new string('x', 300) + " end";
        var entry = record.RejectEffects(77, ScrPoint.Dialog, "dialog", Reason('a'), origin)!;
        Assert.AreEqual((1040, 8, "action " + ScrCatalogue.Action.TransferItem), (entry.Script, entry.Line, entry.Command));
        Assert.AreEqual(Reason('a'), entry.Reason, "not cut off");
        Assert.IsNull(record.RejectEffects(77, ScrPoint.Dialog, "dialog", Reason('f'), origin), "another object is the same entry");
        Assert.AreEqual(2, record.Entries().Single().Count);
        Assert.AreEqual(ScrRefusalRecord.MaxReasonChars, record.RejectEffects(1, null, "h", new string('y', 5000))!.Reason.Length);
    }

    [TestMethod]
    public void A_host_scope_nests_and_restores_the_label()
    {
        Assert.AreEqual(ScrRefusalRecord.UnnamedHost, ScrRefusalRecord.CurrentHost);
        using (ScrRefusalRecord.ForHost("outer"))
        {
            using (ScrRefusalRecord.ForHost("inner")) Assert.AreEqual("inner", ScrRefusalRecord.CurrentHost);
            Assert.AreEqual("outer", ScrRefusalRecord.CurrentHost);
        }
        Assert.AreEqual(ScrRefusalRecord.UnnamedHost, ScrRefusalRecord.CurrentHost);
    }
}
