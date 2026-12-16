using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>ARC-SCRIPT-1163 (E5-a, ledger NS1–NS8): the NPC state actions of set S36 on synthetic programs: critter disband (22), set and adjust reaction (30, 31), the day and night standpoints (45, 46, 140, 141),
/// change art number (59) and change script (99). The meaning of each request (the session's party, reaction and object fields) is the host's; these tests pin what the interpreter asks and reads back.</summary>
[TestClass]
public sealed class ScrNpcStateTests
{
    private const byte TriggererKind = 0, AttacheeKind = 1, PlayerKind = 21;
    private const int Script = 2820;
    // A set the FakeHost can run (the full S36 needs every query interface): the control flow of S1, the following test and the nine actions.
    private static readonly ScrAdmissionSet Narrow = new("test-npc-state", ScrAdmissionSet.S1.Conditions.Append(ScrCatalogue.Condition.FollowingPc),
        ScrAdmissionSet.S1.Actions.Concat(ScrAdmissionSet.NpcStateActions).Append(ScrCatalogue.Action.CallScriptEx).Append(ScrCatalogue.Action.SetLocalFlag), ScrAdmissionSet.S1.ValueKinds, [ScrFocusKind.Triggerer, ScrFocusKind.Attachee, ScrFocusKind.Player], counterIndexWraps: true);
    private static readonly ScrRunOptions Options = new() { Admission = Narrow };

    private static ScrRunResult Run(ScrProgram program, FakeHost? host = null, int point = ScrPoint.Heartbeat)
    {
        host ??= new FakeHost();
        host.Attach(Npc, point, Script, program);
        return ScrDispatcher.RunObject(new(point, Npc, Pc, null), host, Options);
    }

    [TestMethod]
    public void The_set_adds_exactly_the_nine_actions_to_the_fade_set()
    {
        CollectionAssert.AreEquivalent(new[] { 22, 30, 31, 45, 46, 59, 99, 140, 141 }, ScrAdmissionSet.S36.Actions.Except(ScrAdmissionSet.S35.Actions).ToArray());
        Assert.IsTrue(ScrAdmissionSet.S35.IsSubsetOf(ScrAdmissionSet.S36));
        Assert.IsTrue(ScrAdmissionSet.NpcStateHostActions.Contains(ScrCatalogue.Action.ChangeArtNumber), "ARC-SCRIPT-1735: the area hosts apply it");
    }

    [TestMethod]
    public void Disband_hands_the_first_object_to_the_host_and_the_run_reads_its_leader()
    {
        // NS1: the original lets the object go at once; a host that applies at the line answers the run's later following test.
        var program = Program(
            L(C(ScrCatalogue.Condition.FollowingPc, (AttacheeKind, 0), (TriggererKind, 0)), C(ScrCatalogue.Action.CritterDisband, (AttacheeKind, 0)), C(ScrCatalogue.Action.ReturnRunDefault)),
            L(C(ScrCatalogue.Condition.FollowingPc, (AttacheeKind, 0), (TriggererKind, 0)), C(ScrCatalogue.Action.ReturnRunDefault), C(ScrCatalogue.Action.ReturnSkipDefault)));
        var host = new FakeHost();
        host.Leaders[Npc] = Pc;
        host.Attach(Npc, ScrPoint.Heartbeat, Script, program);
        var requests = new List<ScrObjectStateRequest>();
        var run = ScrDispatcher.RunObject(new(ScrPoint.Heartbeat, Npc, Pc, null), host, Live(host, requests));
        CollectionAssert.AreEqual(new[] { new ScrObjectStateRequest(ScrObjectStateChange.Disband, Npc) }, requests);
        Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, "not following after the disband");
    }

    // ARC-SCRIPT-1899: the narrow set with make follow (21), whose join the host applies after the run.
    private static readonly ScrRunOptions JoinOptions = new()
    {
        Admission = new("test-npc-join", Narrow.Conditions, Narrow.Actions.Append(ScrCatalogue.Action.MakeFollow), Narrow.ValueKinds, Narrow.FocusKinds, counterIndexWraps: true),
    };

    // A run whose follows and disbands write the host's leaders at their line.
    private static ScrRunOptions Live(FakeHost host, List<ScrObjectStateRequest> requests) => JoinOptions with
    {
        ApplyAtAction = request =>
        {
            requests.Add(request);
            if (request.Change == ScrObjectStateChange.MakeFollow) host.Leaders[request.Object] = request.Other!.Value;
            else host.Leaders.Remove(request.Object);
            return true;
        },
    };

    private static ScrRunResult RunJoin(ScrProgram program, FakeHost host)
    {
        host.Attach(Npc, ScrPoint.Heartbeat, Script, program);
        return ScrDispatcher.RunObject(new(ScrPoint.Heartbeat, Npc, Pc, null), host, JoinOptions);
    }

    [TestMethod]
    public void A_make_follow_at_its_line_is_read_by_the_later_following_test()
    {
        // 0x45DE90: the original joins inline.
        var program = Program(
            L(C(ScrCatalogue.Condition.FollowingPc, (AttacheeKind, 0), (TriggererKind, 0)), C(ScrCatalogue.Action.ReturnRunDefault), C(ScrCatalogue.Action.MakeFollow, (AttacheeKind, 0), (TriggererKind, 0))),
            L(C(ScrCatalogue.Condition.FollowingPc, (AttacheeKind, 0), (TriggererKind, 0)), C(ScrCatalogue.Action.ReturnSkipDefault), C(ScrCatalogue.Action.ReturnRunDefault)));
        var host = new FakeHost();
        var requests = new List<ScrObjectStateRequest>();
        host.Attach(Npc, ScrPoint.Heartbeat, Script, program);
        var run = ScrDispatcher.RunObject(new(ScrPoint.Heartbeat, Npc, Pc, null), host, Live(host, requests));
        CollectionAssert.AreEqual(new[] { new ScrObjectStateRequest(ScrObjectStateChange.MakeFollow, Npc, Other: Pc) }, requests);
        Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, "following after the make follow");
    }

    [TestMethod]
    public void The_last_of_disband_and_make_follow_at_their_lines_is_the_leader_read()
    {
        ScrRunOutcome(ScrCatalogue.Action.CritterDisband, ScrCatalogue.Action.MakeFollow, ScrOutcome.SkipDefault, "disband then join: following again");
        ScrRunOutcome(ScrCatalogue.Action.MakeFollow, ScrCatalogue.Action.CritterDisband, ScrOutcome.RunDefault, "join then disband: following no one");

        static void ScrRunOutcome(int first, int second, ScrOutcome expected, string message)
        {
            Clause Act(int type) => type == ScrCatalogue.Action.MakeFollow ? C(type, (AttacheeKind, 0), (TriggererKind, 0)) : C(type, (AttacheeKind, 0));
            var host = new FakeHost();
            host.Leaders[Npc] = Pc;
            host.Attach(Npc, ScrPoint.Heartbeat, Script, Program(Do(Act(first)), Do(Act(second)),
                L(C(ScrCatalogue.Condition.FollowingPc, (AttacheeKind, 0), (TriggererKind, 0)), C(ScrCatalogue.Action.ReturnSkipDefault), C(ScrCatalogue.Action.ReturnRunDefault))));
            Assert.AreEqual(expected, ScrDispatcher.RunObject(new(ScrPoint.Heartbeat, Npc, Pc, null), host, Live(host, [])).Outcome, message);
        }
    }

    [TestMethod]
    public void The_following_test_asks_the_host_whether_the_leader_and_the_second_object_are_one_object()
    {
        // A carried follower's leader named by another map than the second object: the host's identity test says they are one object.
        var named = new ScrObjectRef(2, "npc.1");
        var host = new FakeHost();
        host.Leaders[Npc] = named;
        var program = Program(L(C(ScrCatalogue.Condition.FollowingPc, (AttacheeKind, 0), (TriggererKind, 0)), C(ScrCatalogue.Action.ReturnSkipDefault), C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual(ScrOutcome.RunDefault, Run(program, host).Outcome, "the plain reference test tells two maps apart");
        host.Same = (a, b) => a == b || a.Code == b.Code;
        var triggerer = new ScrObjectRef(1, "npc.1");
        host.Attach(Npc, ScrPoint.Heartbeat, Script, program);
        Assert.AreEqual(ScrOutcome.SkipDefault, ScrDispatcher.RunObject(new(ScrPoint.Heartbeat, Npc, triggerer, null), host, Options).Outcome);
    }

    [TestMethod]
    public void Set_and_adjust_reaction_name_the_npc_the_pc_and_the_number()
    {
        // NS2: operand 0 the NPC, operand 1 the PC, operand 2 the number (a literal or a variable).
        var run = Run(Program(
            Do(C(ScrCatalogue.Action.SetReaction, (AttacheeKind, 0), (PlayerKind, 0), N(60))),
            Do(C(ScrCatalogue.Action.AdjustReaction, (AttacheeKind, 0), (PlayerKind, 0), N(-15))),
            Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        CollectionAssert.AreEqual(new[]
        {
            new ScrObjectStateRequest(ScrObjectStateChange.SetReaction, Npc, 60, Other: Pc),
            new ScrObjectStateRequest(ScrObjectStateChange.AdjustReaction, Npc, -15, Other: Pc),
        }, run.Effects.ObjectStates.ToArray());
    }

    [TestMethod]
    public void An_adjust_reaction_is_offered_at_its_line_unless_it_would_pass_a_collected_request()
    {
        // ARC-SCRIPT-4090, ARC-SCRIPT-4675: an adjust is offered after a change the host took, and held behind one the host declined or one with no applier (an effect change, a blessing).
        var offered = new List<ScrObjectStateRequest>();
        var declined = new HashSet<ScrObjectStateChange>();
        var options = new ScrRunOptions
        {
            Admission = new("test-npc-immediate", Narrow.Conditions, Narrow.Actions.Append(ScrCatalogue.Action.AddEffect).Append(ScrCatalogue.Action.AddBlessing).Append(ScrCatalogue.Action.MakeFollow), Narrow.ValueKinds, Narrow.FocusKinds, counterIndexWraps: true),
            ApplyAtAction = request => { offered.Add(request); return !declined.Contains(request.Change); },
        };
        ScrRunResult Offer(params (Clause, Clause, Clause)[] lines)
        {
            offered.Clear();
            var host = new FakeHost();
            host.Attach(Npc, ScrPoint.Dying, Script, Program(lines));
            return ScrDispatcher.RunObject(new(ScrPoint.Dying, Npc, Pc, null), host, options);
        }
        var adjust = C(ScrCatalogue.Action.AdjustReaction, (AttacheeKind, 0), (PlayerKind, 0), N(-5));
        var taken = Offer(Do(adjust), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual(1, offered.Count);
        Assert.AreEqual(0, taken.Effects.ObjectStates.Count, "what the host applied is not collected");
        declined.UnionWith([ScrObjectStateChange.SetReaction, ScrObjectStateChange.Disband]);
        var afterSet = Offer(Do(C(ScrCatalogue.Action.SetReaction, (AttacheeKind, 0), (PlayerKind, 0), N(60))), Do(adjust), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual(1, offered.Count);
        Assert.AreEqual(2, afterSet.Effects.ObjectStates.Count);
        var afterEffect = Offer(Do(C(ScrCatalogue.Action.AddEffect, (PlayerKind, 0), N(1), N(0))), Do(adjust), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual(0, offered.Count, "the effect change waits for the finish");
        Assert.AreEqual(1, afterEffect.Effects.ObjectStates.Count);
        var afterBlessing = Offer(Do(C(ScrCatalogue.Action.AddBlessing, N(1), (PlayerKind, 0))), Do(adjust), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual(0, offered.Count, "the blessing waits for the finish");
        Assert.AreEqual(1, afterBlessing.Effects.ObjectStates.Count);
        var afterDisband = Offer(Do(C(ScrCatalogue.Action.CritterDisband, (AttacheeKind, 0))), Do(adjust), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual(1, offered.Count, "the declined disband waits for the finish");
        Assert.AreEqual(2, afterDisband.Effects.ObjectStates.Count);
        // ARC-SCRIPT-4092: a make follow the host applied at its line is not collected, so the adjust after it is offered; one the host refuses holds the adjust back.
        var afterFollow = Offer(Do(C(ScrCatalogue.Action.MakeFollow, (AttacheeKind, 0), (TriggererKind, 0))), Do(adjust), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        CollectionAssert.AreEqual(new[] { ScrObjectStateChange.MakeFollow, ScrObjectStateChange.AdjustReaction }, offered.Select(r => r.Change).ToArray());
        Assert.AreEqual(0, afterFollow.Effects.ObjectStates.Count);
    }

    [TestMethod]
    public void A_make_follow_is_offered_at_its_line_unless_it_would_pass_a_collected_request()
    {
        // ARC-SCRIPT-4092 (IAD1): the arrays keep the order of make follows and disbands, and an object state naming either object stays ahead of the join.
        var offered = new List<ScrObjectStateRequest>();
        var taken = true;
        var options = new ScrRunOptions { Admission = new("test-follow-immediate", Narrow.Conditions, Narrow.Actions.Append(ScrCatalogue.Action.MakeFollow).Append(ScrCatalogue.Action.CritterDisband).Append(ScrCatalogue.Action.StopAttacking)
            .Append(ScrCatalogue.Action.SetDayStandpoint).Distinct(), Narrow.ValueKinds, Narrow.FocusKinds), ApplyAtAction = request => { offered.Add(request); return taken; } };
        ScrRunResult Offer(params (Clause, Clause, Clause)[] lines)
        {
            offered.Clear();
            var host = new FakeHost();
            host.Attach(Npc, ScrPoint.Dying, Script, Program(lines));
            return ScrDispatcher.RunObject(new(ScrPoint.Dying, Npc, Pc, null), host, options);
        }
        var follow = C(ScrCatalogue.Action.MakeFollow, (AttacheeKind, 0), (TriggererKind, 0));
        var end = Do(C(ScrCatalogue.Action.ReturnRunDefault));
        var applied = Offer(Do(follow), end);
        Assert.AreEqual((1, 0), (offered.Count, applied.Effects.ObjectStates.Count));
        taken = false;
        var refused = Offer(Do(follow), Do(follow), end);
        Assert.AreEqual((1, 2), (offered.Count, refused.Effects.ObjectStates.Count), "a second join does not pass a collected one");
        foreach (var earlier in new[] { C(ScrCatalogue.Action.CritterDisband, (AttacheeKind, 0)), C(ScrCatalogue.Action.StopAttacking, (AttacheeKind, 0)),
            C(ScrCatalogue.Action.SetDayStandpoint, (AttacheeKind, 0), N(1), N(2)) })
        {
            // ARC-SCRIPT-4675: each of them is offered; a declined one holds the join behind it, a taken one does not.
            var held = Offer(Do(earlier), Do(follow), end);
            Assert.AreEqual((1, 2), (offered.Count, held.Effects.ObjectStates.Count), earlier.ToString());
            taken = true;
            var after = Offer(Do(earlier), Do(follow), end);
            Assert.AreEqual((2, 0), (offered.Count, after.Effects.ObjectStates.Count), earlier.ToString());
            taken = false;
        }
    }

    [TestMethod]
    public void A_damage_heal_or_attack_is_offered_at_its_line_and_is_collected_when_the_host_declines_or_a_request_is_held()
    {
        // ARC-SCRIPT-4360 (IAT14): offered as its line runs, so the host applies it before the next line; a declined request, and every request after it, is collected.
        var offered = new List<ScrObjectStateRequest>();
        var taken = true;
        var options = new ScrRunOptions { Admission = new("test-damage-immediate", Narrow.Conditions, Narrow.Actions.Append(ScrCatalogue.Action.Damage).Append(ScrCatalogue.Action.DamageUnresistable).Append(ScrCatalogue.Action.HealHitPoints)
            .Append(ScrCatalogue.Action.HealFatigue).Append(ScrCatalogue.Action.HealPoison).Append(ScrCatalogue.Action.Attack).Distinct(), Narrow.ValueKinds, Narrow.FocusKinds), ApplyAtAction = request => { offered.Add(request); return taken; } };
        ScrRunResult Offer(params (Clause, Clause, Clause)[] lines)
        {
            offered.Clear();
            var host = new FakeHost();
            host.Attach(Npc, ScrPoint.Dying, Script, Program(lines));
            return ScrDispatcher.RunObject(new(ScrPoint.Dying, Npc, Pc, null), host, options);
        }
        var end = Do(C(ScrCatalogue.Action.ReturnRunDefault));
        var all = new[] { C(ScrCatalogue.Action.Damage, (AttacheeKind, 0), N(5), N(0)), C(ScrCatalogue.Action.DamageUnresistable, (AttacheeKind, 0), N(5), N(0)), C(ScrCatalogue.Action.HealHitPoints, (AttacheeKind, 0), N(3)),
            C(ScrCatalogue.Action.HealFatigue, (AttacheeKind, 0), N(3)), C(ScrCatalogue.Action.HealPoison, (AttacheeKind, 0), N(3)), C(ScrCatalogue.Action.Attack, (TriggererKind, 0), (AttacheeKind, 0)) };
        var applied = Offer([.. all.Select(Do), end]);
        Assert.AreEqual((6, 0), (offered.Count, applied.Effects.ObjectStates.Count), "each is offered and, applied, not collected");
        taken = false;
        var declined = Offer([.. all.Select(Do), end]);
        Assert.AreEqual((1, 6), (offered.Count, declined.Effects.ObjectStates.Count), "the first declined request is collected and holds every later one back");
    }

    [TestMethod]
    public void The_standpoints_carry_the_location_with_the_sign_extension_the_original_ors_into_the_high_word()
    {
        // NS3 (0x447220 cases 45, 46): low word x, high word y | (x >> 31): a negative x gives −1 in the high word.
        var run = Run(Program(
            Do(C(ScrCatalogue.Action.SetDayStandpoint, (AttacheeKind, 0), N(480), N(521))),
            Do(C(ScrCatalogue.Action.SetNightStandpoint, (AttacheeKind, 0), N(-3), N(7))),
            Do(C(ScrCatalogue.Action.SetDayStandpointEx, (AttacheeKind, 0), N(10), N(20), N(5012))),
            Do(C(ScrCatalogue.Action.SetNightStandpointEx, (AttacheeKind, 0), N(11), N(21), N(5013))),
            Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        CollectionAssert.AreEqual(new[]
        {
            new ScrObjectStateRequest(ScrObjectStateChange.SetDayStandpoint, Npc, 480, 521),
            new ScrObjectStateRequest(ScrObjectStateChange.SetNightStandpoint, Npc, -3, -1),
            new ScrObjectStateRequest(ScrObjectStateChange.SetDayStandpoint, Npc, 10, 20, Map: 5012),
            new ScrObjectStateRequest(ScrObjectStateChange.SetNightStandpoint, Npc, 11, 21, Map: 5013),
        }, run.Effects.ObjectStates.ToArray());
    }

    [TestMethod]
    public void Change_art_number_asks_one_request_per_object_of_the_list()
    {
        var run = Run(Program(
            Do(C(ScrCatalogue.Action.ChangeArtNumber, (AttacheeKind, 0), N(12))),
            Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        CollectionAssert.AreEqual(new[] { new ScrObjectStateRequest(ScrObjectStateChange.ChangeArtNumber, Npc, 12) }, run.Effects.ObjectStates.ToArray());
    }

    [TestMethod]
    public void Change_script_of_the_runs_own_slot_is_the_runs_own_change()
    {
        // NS4: the attachee and the run's own point: the number takes effect when the run ends, as change this script does; no slot write.
        var host = new FakeHost();
        var run = Run(Program(
            Do(C(ScrCatalogue.Action.ChangeScript, (AttacheeKind, 0), N(ScrPoint.Heartbeat), N(2999))),
            Do(C(ScrCatalogue.Action.ReturnSkipDefault))), host);
        Assert.AreEqual(2999, run.Effects.Writeback!.Slot.Script);
        Assert.AreEqual(0, run.Effects.SlotWrites.Count);
    }

    [TestMethod]
    public void Change_script_of_another_slot_keeps_its_flags_and_counters_and_writes_it_back()
    {
        // NS4: another object, or another point: the slot keeps its local flags and counters and takes the script; a later call-ex reads the new number.
        var host = new FakeHost();
        var run = Run(Program(
            Do(C(ScrCatalogue.Action.ChangeScript, (TriggererKind, 0), N(ScrPoint.Dialog), N(1))),
            Do(C(ScrCatalogue.Action.ReturnSkipDefault))), host);
        // The triggerer (the PC) has no dialog slot: a new one is made with flags and counters 0.
        CollectionAssert.AreEqual(new[] { new ScrWriteback(ScrSource.Object, Pc, ScrPoint.Dialog, new ScrSlot(1, 0, 0)) }, run.Effects.SlotWrites.ToArray());
        Assert.IsNull(run.Effects.Writeback, "the run's own slot is untouched");
    }

    [TestMethod]
    public void Change_script_of_a_held_slot_keeps_its_local_flags_and_counters()
    {
        var host = new FakeHost();
        host.Slots[(Npc, ScrPoint.Dialog)] = new ScrSlot(1100, 0x5, 0x30);
        var run = Run(Program(
            Do(C(ScrCatalogue.Action.ChangeScript, (AttacheeKind, 0), N(ScrPoint.Dialog), N(2000))),
            Do(C(ScrCatalogue.Action.ReturnSkipDefault))), host);
        CollectionAssert.AreEqual(new[] { new ScrWriteback(ScrSource.Object, Npc, ScrPoint.Dialog, new ScrSlot(2000, 0x5, 0x30)) }, run.Effects.SlotWrites.ToArray());
    }

    [TestMethod]
    public void Change_script_of_a_call_ex_callees_own_slot_is_kept_with_the_callees_flags()
    {
        // NS4 (review): the exe tests the event's object and point at any depth, so the callee's change of its own slot is its pending result, which call-ex writes back with the flags the callee set.
        var host = new FakeHost();
        host.Attach(Npc, ScrPoint.Dialog, 2821, Program(
            Do(C(ScrCatalogue.Action.SetLocalFlag, N(2))),
            Do(C(ScrCatalogue.Action.ChangeScript, (AttacheeKind, 0), N(ScrPoint.Dialog), N(1200))),
            Do(C(ScrCatalogue.Action.ReturnSkipDefault))));
        var run = Run(Program(
            Do(C(ScrCatalogue.Action.CallScriptEx, (AttacheeKind, 0), N(ScrPoint.Dialog), N(0), (TriggererKind, 0))),
            Do(C(ScrCatalogue.Action.ReturnSkipDefault))), host);
        CollectionAssert.AreEqual(new[] { new ScrWriteback(ScrSource.Object, Npc, ScrPoint.Dialog, new ScrSlot(1200, 1u << 2, 0)) }, run.Effects.SlotWrites.ToArray());
    }

    [TestMethod]
    public void Change_script_names_a_point_outside_the_array_and_the_dispatch_ends_applying_nothing()
    {
        var run = Run(Program(
            Do(C(ScrCatalogue.Action.ChangeScript, (AttacheeKind, 0), N(36), N(5))),
            Do(C(ScrCatalogue.Action.ReturnSkipDefault))));
        Assert.AreEqual(ScrStop.CallExPoint, run.Stop);
        Assert.IsTrue(run.Effects.IsEmpty);
    }

    [TestMethod]
    public void The_actions_are_refused_outside_the_set()
    {
        var program = Program(Do(C(ScrCatalogue.Action.CritterDisband, (AttacheeKind, 0))), Do(C(ScrCatalogue.Action.ReturnSkipDefault)));
        var host = new FakeHost();
        host.Attach(Npc, ScrPoint.Heartbeat, Script, program);
        var run = ScrDispatcher.RunObject(new(ScrPoint.Heartbeat, Npc, Pc, null), host, new() { Admission = new("test-without", Narrow.Conditions, Narrow.Actions.Except(ScrAdmissionSet.NpcStateActions), Narrow.ValueKinds, Narrow.FocusKinds, counterIndexWraps: true) });
        Assert.AreEqual((ScrStop.ReturnSkipDefault, ScrCatalogue.Action.CritterDisband), (run.Stop, run.FirstFailure()!.Type));
        Assert.IsTrue(run.Effects.IsEmpty);
    }
}
