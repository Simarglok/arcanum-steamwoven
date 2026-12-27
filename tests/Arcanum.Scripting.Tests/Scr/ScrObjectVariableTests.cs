using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>Call script, assign object, get object type and the object variables of set S12 (ARC-SCRIPT-018, ledger
/// OV1–OV4). Programs, objects and numbers are invented.</summary>
[TestClass]
public sealed class ScrObjectVariableTests
{
    private const byte Triggerer = 0, Attachee = 1, Extra = 12, LocalObject = 11, LocalVariable = 2, Player = 21;
    private static readonly ScrRunOptions S12 = new() { Admission = ScrAdmissionSet.S12 };
    private static (byte, int) Var(int index) => (LocalVariable, index);
    private static (byte, int) Obj(int index) => (LocalObject, index);

    /// <summary>A recording host that also answers object types (and skills, which S12 holds through S11).</summary>
    private sealed class TypeHost(FakeHost inner) : IScrHost, IScrObjectQueries, IScrSkillQueries
    {
        public FakeHost Inner { get; } = inner;
        public Dictionary<ScrObjectRef, int> Types { get; } = new() { [Pc] = 15, [Npc] = 16, [Chest] = 2 };
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => Inner.Slot(attachee, point);
        public List<int> Looked { get; } = new();
        public ScrScriptLookup Script(int number) { Looked.Add(number); return Inner.Script(number); }
        public bool GlobalFlag(int index) => Inner.GlobalFlag(index);
        public int StoryState() => Inner.StoryState();
        public HashSet<ScrObjectRef> Generators { get; } = new();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => Generators.Contains(attachee) || Inner.IsMonsterGenerator(attachee);
        public ScrDialogState DialogState(ScrObjectRef attachee) => Inner.DialogState(attachee);
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => Inner.CheckTrapBeforeUse(triggerer, attachee);
        public bool IsTrapObject(ScrObjectRef attachee) => Inner.IsTrapObject(attachee);
        public ScrObjectRef? Player() => Inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => Inner.Leader(critter);
        public bool IsJilted(ScrObjectRef critter) => Inner.IsJilted(critter);
        public bool IsPc(ScrObjectRef critter) => Inner.IsPc(critter);
        public int QuestState(ScrObjectRef obj, int quest) => 0;
        public bool HoldsItemNamed(ScrObjectRef obj, int name) => false;
        public int NameOf(ScrObjectRef obj) => 0;
        public bool IsMindControlled(ScrObjectRef obj) => false;
        public int? WieldedItemName(ScrObjectRef obj, int location) => null;
        public bool HasReputation(ScrObjectRef obj, int reputation) => false;
        public int? ObjectType(ScrObjectRef obj) => Types.TryGetValue(obj, out var type) ? type : null;
        public int? SkillLevel(ScrObjectRef obj, int skill) => 0;
    }

    private static TypeHost With(ScrProgram program)
    {
        var host = new FakeHost();
        host.Attach(Chest, ScrPoint.Use, 2793, program);
        return new TypeHost(host);
    }

    private static ScrRunResult Use(IScrHost host, ScrRunOptions? options = null, ScrObjectRef? extra = null) =>
        ScrDispatcher.RunObject(new(ScrPoint.Use, Chest, Pc, extra), host, options ?? S12);

    // A program with header local flags and counters (the bytes a called script starts from, OV1).
    private static ScrProgram WithHeader(ScrProgram program, uint localFlags, uint counters)
    {
        var bytes = new byte[64 + program.Count * 132];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, localFlags);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), counters);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(48), program.FileFlags);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), program.Count);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), program.Count);
        for (var line = 0; line < program.Count; line++)
            foreach (var (offset, clause) in new[] { (0, program.Lines[line].Condition), (44, program.Lines[line].OnTrue), (88, program.Lines[line].OnFalse) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < ScrClause.Operands; i++) { slot[4 + i] = clause.Kind(i); BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Value(i)); }
            }
        return ScrProgram.Read(bytes).Program!;
    }

    [TestMethod]
    public void Assign_object_and_get_object_type_fill_the_run_s_object_and_number_stores()
    {
        // obj0 := attachee; var0 := type(obj0); if var0 == 2 set flag 7; obj1 := triggerer; var1 := type(obj1); if var1 == 15 set flag 8.
        var host = With(Program(Do(C(15, Obj(0), (Attachee, 0))), Do(C(34, Obj(0), Var(0))), L(C(ScrCatalogue.Condition.Equal, Var(0), N(2)), C(100, N(7)), C(0)),
            Do(C(15, Obj(1), (Triggerer, 0))), Do(C(34, Obj(1), Var(1))), L(C(ScrCatalogue.Condition.Equal, Var(1), N(15)), C(100, N(8)), C(0)), Do(C(1))));
        var run = Use(host);
        Assert.AreEqual(ScrStop.ReturnSkipDefault, run.Stop);
        CollectionAssert.AreEqual(new[] { 7, 8 }, run.Effects.GlobalFlags.Select(f => f.Index).ToArray());
    }

    [TestMethod]
    public void Assign_object_can_replace_the_run_s_own_roles()
    {
        // triggerer := attachee, then teleport the triggerer; extra := triggerer (now the chest), then play a sound on the extra.
        var host = With(Program(Do(C(15, (Triggerer, 0), (Attachee, 0))), Do(C(44, (Triggerer, 0), N(5001), N(1), N(2))),
            Do(C(15, (Extra, 0), (Triggerer, 0))), Do(C(83, N(4000), (Extra, 0))), Do(C(15, (21, 0), (Attachee, 0))), Do(C(1))));
        var run = Use(host);
        Assert.AreEqual(Chest, run.Effects.Teleports.Single().Object, "the triggerer is the chest now");
        Assert.AreEqual(Chest, run.Effects.Sounds.Single().Object);
        Assert.AreEqual(ScrStop.ReturnSkipDefault, run.Stop, "a store the original does not write (the player) is ignored");
    }

    [TestMethod]
    public void An_unset_object_variable_names_no_object()
    {
        // An absent extra object assigned into obj2 leaves it empty; sound on it plays nothing, its type is the null handle's.
        var host = With(Program(Do(C(15, Obj(2), (Extra, 0))), Do(C(83, N(4000), Obj(2))), Do(C(10, Var(0), N(9))), Do(C(34, Obj(3), Var(0))), L(C(ScrCatalogue.Condition.Equal, Var(0), N(0)), C(100, N(7)), C(0)), Do(C(1))));
        var run = Use(host);
        Assert.AreEqual(ScrStop.ReturnSkipDefault, run.Stop);
        Assert.AreEqual(7, run.Effects.GlobalFlags.Single().Index);
        Assert.AreEqual(0, run.Effects.Sounds.Count);
        host.Types.Remove(Chest);
        var unknown = With(Program(Do(C(34, (Attachee, 0), Var(0))), Do(C(1))));
        unknown.Types.Remove(Chest);
        Assert.AreEqual(ScrStop.MissingObject, Use(unknown).Stop, "an object the host does not know");
    }

    /// <summary>The shape of the installed taking-damage script 3087 past its threshold, asked for damage nobody dealt (poison, a script's own): the missing attacker reads as a wall that follows nobody, and the damage goes on.</summary>
    [TestMethod]
    [DataRow(true), DataRow(false)]
    public void A_missing_triggerer_reads_as_a_wall_that_follows_nobody_and_the_run_goes_on(bool original)
    {
        var following = new ScrAdmissionSet("following", ScrAdmissionSet.S12.Conditions.Append(ScrCatalogue.Condition.FollowingPc), ScrAdmissionSet.S12.Actions, ScrAdmissionSet.S12.ValueKinds, ScrAdmissionSet.S12.FocusKinds);
        var host = With(Program(Do(C(34, (Triggerer, 0), Var(0))), L(C(ScrCatalogue.Condition.Equal, Var(0), N(15)), C(1), C(0)),
            L(C(ScrCatalogue.Condition.FollowingPc, (Triggerer, 0), (Player, 0)), C(1), C(2)), Do(C(1))));
        var run = ScrDispatcher.RunObject(new(ScrPoint.Use, Chest, null, null), host, new() { Admission = following, Rules = original ? ScrRuleProfile.Original : ScrRuleProfile.Steamwoven });
        Assert.AreEqual((ScrStop.ReturnRunDefault, ScrOutcome.RunDefault), (run.Stop, run.Outcome));
    }

    [TestMethod]
    public void Admission_refuses_a_literal_type_store_and_an_object_variable_outside_ten()
    {
        var literal = ScrAdmission.Admit(Program(Do(C(34, (Attachee, 0), N(3)))), ScrAdmissionSet.S12);
        Assert.AreEqual((ScrRefusalCode.WriteToNumber, 1), (literal.Refusal!.Code, literal.Refusal.Slot));
        var outside = ScrAdmission.Admit(Program(Do(C(15, Obj(10), (Attachee, 0)))), ScrAdmissionSet.S12);
        Assert.AreEqual(ScrRefusalCode.IndexOutOfRange, outside.Refusal!.Code);
        Assert.AreEqual(ScrRefusalCode.ActionNotAdmitted, ScrAdmission.Admit(Program(Do(C(7, N(1), N(0), (Triggerer, 0), (Attachee, 0)))), ScrAdmissionSet.S11).Refusal!.Code);
        Assert.IsTrue(ScrAdmissionSet.S11.IsSubsetOf(ScrAdmissionSet.S12));
    }

    [TestMethod]
    public void A_set_with_get_object_type_needs_object_queries()
    {
        var plain = new FakeHost();
        plain.Attach(Chest, ScrPoint.Use, 2793, Program(Do(C(1))));
        var types = new ScrAdmissionSet("types", ScrAdmissionSet.S5.Conditions, ScrAdmissionSet.S5.Actions.Append(34), ScrAdmissionSet.S5.ValueKinds, ScrAdmissionSet.S5.FocusKinds);
        Assert.ThrowsExactly<ArgumentException>(() => Use(plain, new() { Admission = types }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Use(With(Program(Do(C(1)))), S12 with { MaxCallDepth = 0 }));
        // ARC-SCRIPT-2198: a dialog-point event runs call script now; the callee meets the dialog gates of its attachee (ScrHeartbeatTalkTests).
    }

    [TestMethod]
    public void A_print_line_carries_the_triggerer_and_attachee_as_the_action_meets_them()
    {
        // ARC-SCRIPT-2811 (NM4): a line printed after assign object triggerer := extra names the extra object as its first object, the attachee unchanged; one printed before keeps the event's triggerer.
        var host = With(Program(Do(C(24, N(1), N(0))), Do(C(ScrCatalogue.Action.AssignObject, (Triggerer, 0), (Extra, 0))), Do(C(24, N(2), N(0))), Do(C(1))));
        var run = Use(host, extra: Npc);
        var lines = run.Effects.Lines.ToArray();
        Assert.AreEqual(2, lines.Length);
        Assert.AreEqual((Pc, Chest), (lines[0].Triggerer, lines[0].Attachee));
        Assert.AreEqual((Npc, Chest), (lines[1].Triggerer, lines[1].Attachee));
    }

    [TestMethod]
    public void A_called_script_runs_with_its_own_header_and_roles_and_the_caller_goes_on()
    {
        // The callee (600) from line 1: it sees the caller's flag write, prints a line on its attachee, sets a local flag of its
        // own and returns skip default; the caller then sets flag 9.
        var callee = WithHeader(Program(Do(C(100, N(50))), L(C(ScrCatalogue.Condition.GlobalFlag, N(20)), C(100, N(21)), C(0)), Do(C(24, N(3), N(0))), Do(C(8, N(4))),
            L(C(ScrCatalogue.Condition.LocalFlag, N(1)), C(100, N(22)), C(0)), Do(C(1))), 0b10, 0);
        var host = With(Program(Do(C(100, N(20))), Do(C(7, N(600), N(1), (Attachee, 0), (Triggerer, 0))), Do(C(100, N(9))), Do(C(1))));
        host.Inner.Scripts[600] = ScrScriptLookup.Of(callee);
        var run = Use(host);
        Assert.AreEqual(ScrStop.ReturnSkipDefault, run.Stop);
        CollectionAssert.AreEqual(new[] { 9, 20, 21, 22 }, run.Effects.GlobalFlags.Select(f => f.Index).ToArray(),
            "line 0 of the callee is skipped, the caller's flag 20 is seen, the header's local flag 1 holds, the caller goes on");
        Assert.AreEqual((600, 3, 0), (run.Effects.Lines.Single().Script, run.Effects.Lines.Single().Line, run.Effects.Lines.Single().Kind), "the callee's own DLG, on its attachee (the PC)");
        Assert.IsNull(run.Effects.Writeback, "the caller's slot is unchanged; the callee's local flag is not kept");
    }

    [TestMethod]
    public void A_missing_callee_runs_nothing_a_callee_line_outside_the_set_fails_alone_and_a_too_deep_one_ends_the_dispatch()
    {
        var host = With(Program(Do(C(7, N(601), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(100, N(9))), Do(C(1))));
        Assert.AreEqual(9, Use(host).Effects.GlobalFlags.Single().Index, "a missing script returns at once");

        host.Inner.Scripts[601] = ScrScriptLookup.Of(Program(Do(C(UnsupportedAction))));
        var refused = Use(host);
        Assert.AreEqual((601, ScrRefusalCode.ActionNotAdmitted), (refused.LineFailures.Single().Script, refused.FirstFailure()!.Code));
        Assert.AreEqual(9, refused.Effects.GlobalFlags.Single().Index, "the caller goes on");

        // 601 sets a flag and calls itself: the bound ends the whole dispatch with nothing applied.
        host.Inner.Scripts[601] = ScrScriptLookup.Of(Program(Do(C(100, N(30))), Do(C(7, N(601), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        var deep = Use(host, S12 with { MaxCallDepth = 4 });
        Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.CallDepth), (deep.Outcome, deep.Stop));
        Assert.AreSame(ScrEffects.None, deep.Effects);
    }
    // Runs the action on a thread with a stated stack size and gives its result back (an overflow would end the test host, so these sizes are what the tests prove).
    private static T OnStack<T>(int bytes, Func<T> run)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(() => { try { result = run(); } catch (Exception e) { failure = e; } }, bytes);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new AssertFailedException("the run threw " + failure, failure);
        return result;
    }

    // ARC-DEV-5845: runs `run` where the budget has room for about `kilobytes` more. A small thread stack alone does not say so: Linux may give a new thread the larger stack of
    // an ended one, so the stack is used up from the top to that point.
    private static T WithRoomFor<T>(int kilobytes, Func<T> run)
    {
        T result = default!;
        var room = Descend(-1, () => { });
        Assert.IsTrue(room > kilobytes, $"the thread's stack has room for {room} levels");
        Descend(room - kilobytes, () => result = run());
        return result;
    }

    // Goes `levels` frames of a little over 1 KB down (-1: until the budget has no room), runs `run` there and returns how many frames it went.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Descend(int levels, Action run)
    {
        Span<byte> frame = stackalloc byte[1024];
        frame[0] = 1;
        if (levels < 0 ? ScrStackBudget.HasRoom : levels > 0) return frame[0] + Descend(levels < 0 ? levels : levels - 1, run);
        run();
        return frame[0] - 1;
    }

    // ARC-SCRIPT-4475: a chain of nested calls at the default depth limit (16) refuses by the limit on a stack of 512 KB. Before the nested run left Action's frame (about 25 KB a level) 16 levels took about 560 KB in Debug and overflowed.
    [TestMethod]
    public void A_call_chain_at_the_default_depth_refuses_by_the_limit_on_a_small_stack()
    {
        var host = With(Program(Do(C(7, N(601), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        host.Inner.Scripts[601] = ScrScriptLookup.Of(Program(Do(C(100, N(30))), Do(C(7, N(601), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        Assert.AreEqual(16, S12.MaxCallDepth);
        var deep = OnStack(512 * 1024, () => Use(host, S12));
        Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.CallDepth), (deep.Outcome, deep.Stop));
        Assert.AreSame(ScrEffects.None, deep.Effects);
        // 16 levels are the limit: the caller plus 16 nested runs look the script up, the 17th call is refused before it looks anything up.
        Assert.AreEqual(1 + 16, host.Looked.Count);
    }

    // ARC-SCRIPT-4475: the stack budget ends a chain the depth bound would allow when the thread's stack is too small for it (the depth bound is raised to its largest, 64).
    [TestMethod]
    public void A_call_chain_on_a_stack_too_small_for_its_depth_refuses_like_the_depth_bound()
    {
        var host = With(Program(Do(C(7, N(601), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        host.Inner.Scripts[601] = ScrScriptLookup.Of(Program(Do(C(100, N(30))), Do(C(7, N(601), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        var deep = OnStack(512 * 1024, () => WithRoomFor(64, () => Use(host, S12 with { MaxCallDepth = 64 })));
        Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.CallDepth), (deep.Outcome, deep.Stop));
        Assert.AreSame(ScrEffects.None, deep.Effects);
        Assert.IsTrue(host.Looked.Count < 1 + 64, $"the budget ended the chain before the depth bound ({host.Looked.Count} lookups)");
    }

    [TestMethod]
    public void Callee_gates_stops_and_refusals_cross_the_levels_as_specified()
    {
        var host = With(Program(Do(C(7, N(610), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(100, N(9))), Do(C(1))));
        // A callee that stops on an absent object ends only itself; its earlier flag write stays, the caller goes on.
        host.Inner.Scripts[610] = ScrScriptLookup.Of(Program(Do(C(100, N(40))), Do(C(83, N(1), (Extra, 0))), L(C(39, (Extra, 0)), C(100, N(41)), C(100, N(41)))));
        var contained = Use(host);
        CollectionAssert.AreEqual(new[] { 9, 40 }, contained.Effects.GlobalFlags.Select(f => f.Index).ToArray());

        // A trap callee (30000..30007 with a trap flag) and a monster-generator attachee run nothing.
        var generator = With(Program(Do(C(7, N(610), N(0), (Attachee, 0), (Triggerer, 0))), Do(C(100, N(9))), Do(C(1))));
        generator.Inner.Scripts[610] = ScrScriptLookup.Of(Program(Do(C(100, N(40)))));
        generator.Generators.Add(Pc);
        Assert.AreEqual(9, Use(generator).Effects.GlobalFlags.Single().Index);
        var trap = With(Program(Do(C(7, N(30001), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(100, N(9))), Do(C(1))));
        trap.Inner.Scripts[30001] = ScrScriptLookup.Of(Program(ScrCatalogue.FileFlag.NonmagicalTrap, Do(C(100, N(40)))));
        Assert.AreEqual(9, Use(trap).Effects.GlobalFlags.Single().Index);

        // An unreadable callee ends the dispatch, nothing applied, no refusal.
        host.Inner.Scripts[610] = ScrScriptLookup.Unreadable;
        var unreadable = Use(host);
        Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.UnreadableScript, (ScrRefusal?)null), (unreadable.Outcome, unreadable.Stop, unreadable.FirstFailure()));
        Assert.AreSame(ScrEffects.None, unreadable.Effects);
        Assert.IsNull(unreadable.StoppedSlot, "a run that changed no slot has none to keep");

        // ARC-SCRIPT-4377: the slot a run had reached when the call ended it (a local flag set before the call) travels apart from the effects, which stay none.
        var flagged = With(Program(Do(C(8, N(3))), Do(C(7, N(610), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        flagged.Inner.Scripts[610] = ScrScriptLookup.Unreadable;
        var stopped = Use(flagged);
        Assert.AreEqual(ScrStop.UnreadableScript, stopped.Stop);
        Assert.AreSame(ScrEffects.None, stopped.Effects);
        Assert.AreEqual(1u << 3, stopped.StoppedSlot!.Slot.LocalFlags & (1u << 3), "the local flag set before the failed call is kept");

        // A line outside the set two levels down fails alone.
        host.Inner.Scripts[610] = ScrScriptLookup.Of(Program(Do(C(100, N(40))), Do(C(7, N(611), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        host.Inner.Scripts[611] = ScrScriptLookup.Of(Program(Do(C(100, N(41))), Do(C(UnsupportedAction))));
        var deep = Use(host);
        Assert.AreEqual((611, ScrRefusalCode.ActionNotAdmitted, 1), (deep.LineFailures.Single().Script, deep.FirstFailure()!.Code, deep.FirstFailure()!.Line));
        CollectionAssert.AreEqual(new[] { 9, 40, 41 }, deep.Effects.GlobalFlags.Select(f => f.Index).ToArray());
    }

    [TestMethod]
    public void A_dialog_action_in_a_callee_starts_its_conversation_stores_its_flags_and_lets_the_caller_go_on()
    {
        // ARC-SCRIPT-046 (0x447282, ledger X11): two levels down, 611 (header local flags 0b100, counters 0x0102) asks for node 5 of
        // its own DLG with the PC and its attachee (the chest), which first takes 611's flags and counters at the run's point (use),
        // its own script kept; only 611 ends, so 610 and the caller go on.
        var host = With(Program(Do(C(7, N(610), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(100, N(9))), Do(C(1))));
        host.Inner.Scripts[610] = ScrScriptLookup.Of(Program(Do(C(100, N(40))), Do(C(7, N(611), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        host.Inner.Scripts[611] = ScrScriptLookup.Of(WithHeader(Program(Do(C(100, N(41))), Do(C(ScrCatalogue.Action.Dialog, N(5))), Do(C(100, N(42)))), 0b100, 0x0102));
        var talk = Use(host);
        Assert.AreEqual(ScrStop.ReturnSkipDefault, talk.Stop);
        Assert.AreEqual(new ScrDialogStart(Pc, Chest, 611, 1, 5) { Point = ScrPoint.Use }, talk.Effects.Dialog);
        CollectionAssert.AreEqual(new[] { 9, 40, 41 }, talk.Effects.GlobalFlags.Select(f => f.Index).ToArray(), "611 ends at its dialog, 610 and the caller go on");
        Assert.AreEqual(new ScrWriteback(ScrSource.Object, Chest, ScrPoint.Use, new ScrSlot(2793, 0b100, 0x0102)), talk.Effects.SlotWrites.Single());
        Assert.IsNull(talk.Effects.Writeback, "the caller's own slot is unchanged");

        // The callee runs at its caller's point: an event at point 2 (destroy) stores into the chest's slot of point 2.
        var destroy = new FakeHost();
        destroy.Attach(Chest, 2, 2794, Program(Do(C(7, N(611), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        var typed = new TypeHost(destroy);
        typed.Inner.Scripts[611] = host.Inner.Scripts[611];
        var stored = ScrDispatcher.RunObject(new(2, Chest, Pc, null), typed, S12);
        Assert.AreEqual(new ScrWriteback(ScrSource.Object, Chest, 2, new ScrSlot(2794, 0b100, 0x0102)), stored.Effects.SlotWrites.Single());

        // Equal flags and counters store nothing; a second conversation in one dispatch is not started and its line recorded; a callee run for
        // another triggerer than a PC starts none and ends there all the same.
        host.Inner.Scripts[611] = ScrScriptLookup.Of(Program(Do(C(ScrCatalogue.Action.Dialog, N(5)))));
        Assert.AreEqual(0, Use(host).Effects.SlotWrites.Count);
        host.Inner.Scripts[610] = ScrScriptLookup.Of(Program(Do(C(7, N(611), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(7, N(611), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(1))));
        var twice = Use(host);
        Assert.AreEqual((611, ScrCatalogue.Action.Dialog, 0, 611), (twice.LineFailures.Single().Script, twice.FirstFailure()!.Type, twice.FirstFailure()!.Line, twice.Effects.Dialog!.Script));
        host.Inner.Scripts[610] = ScrScriptLookup.Of(Program(Do(C(7, N(611), N(0), (Attachee, 0), (Attachee, 0))), Do(C(100, N(40))), Do(C(1))));
        var other = Use(host);
        Assert.AreEqual((null, 2), (other.Effects.Dialog, other.Effects.GlobalFlags.Count));
    }

    [TestMethod]
    public void A_callee_shares_story_state_and_keeps_nothing_of_itself_and_loops_are_bounded()
    {
        // The callee raises the story state and removes itself; the caller reads the raised state into a variable.
        var host = With(Program(Do(C(7, N(620), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(42, Var(0))), L(C(ScrCatalogue.Condition.Equal, Var(0), N(7)), C(100, N(9)), C(0)), Do(C(1))));
        host.Inner.Scripts[620] = ScrScriptLookup.Of(Program(Do(C(43, N(7))), Do(C(5)), Do(C(1))));
        var run = Use(host);
        Assert.AreEqual((7, 9), (run.Effects.StoryState, run.Effects.GlobalFlags.Single().Index));
        Assert.IsNull(run.Effects.Writeback, "the callee's remove this script is not kept");

        // A chain of callees that loop back to their calls is bounded for the whole dispatch.
        var loop = With(Program(Do(C(7, N(630), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(3, N(0)))));
        loop.Inner.Scripts[630] = ScrScriptLookup.Of(Program(Do(C(7, N(631), N(0), (Triggerer, 0), (Attachee, 0))), Do(C(3, N(0)))));
        loop.Inner.Scripts[631] = ScrScriptLookup.Of(Program(Do(C(100, N(50))), Do(C(3, N(0)))));
        var bounded = Use(loop, S12 with { MaxCallDepth = 3, MaxExecutedLines = 50 });
        Assert.AreEqual(ScrStop.CallDepth, bounded.Stop);
        Assert.AreSame(ScrEffects.None, bounded.Effects);
    }
}
