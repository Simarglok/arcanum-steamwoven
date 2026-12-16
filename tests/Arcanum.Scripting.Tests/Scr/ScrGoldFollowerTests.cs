using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>
/// ARC-SCRIPT-4067 (ledger MSC9–MSC11, MSC13): has gold (2), has max followers (23), waiting for leader (52) and adjust gold (35) of set S67. Programs, objects and answers are invented.
/// </summary>
[TestClass]
public sealed class ScrGoldFollowerTests
{
    private const byte Triggerer = 0, Attachee = 1;
    private static readonly ScrObjectRef Stranger = new(1, "npc.2");

    private sealed class Host(FakeHost inner) : IScrHost, IScrGoldFollowerQueries
    {
        public Dictionary<ScrObjectRef, int> Gold { get; } = new();
        public Dictionary<ScrObjectRef, bool> Full { get; } = new();
        public Dictionary<ScrObjectRef, bool> Waiting { get; } = new();
        public bool Refuses { get; set; }

        public int? GoldHeld(ScrObjectRef obj) => Gold.TryGetValue(obj, out var value) ? value : null;
        public bool CanAdjustGold(ScrObjectRef obj, int amount) => !Refuses;
        public bool? HasMaxFollowers(ScrObjectRef obj) => Full.TryGetValue(obj, out var value) ? value : null;
        public bool? IsWaitingForLeader(ScrObjectRef obj) => Waiting.TryGetValue(obj, out var value) ? value : null;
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
    }

    private static readonly ScrAdmissionSet Set = new("gold", ScrAdmissionSet.S5.Conditions.Concat(ScrAdmissionSet.GoldFollowerConditions),
        ScrAdmissionSet.S5.Actions.Append(ScrCatalogue.Action.AdjustGold), ScrAdmissionSet.S5.ValueKinds, ScrAdmissionSet.S5.FocusKinds);

    private static Host With(params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
    {
        var inner = new FakeHost();
        inner.Attach(Npc, 7, 700, Program([.. lines, Do(C(ScrCatalogue.Action.ReturnRunDefault))]));
        return new Host(inner);
    }

    private static ScrRunResult Run(Host host) => ScrDispatcher.RunObject(new(7, Npc, Pc, null), host, new() { Admission = Set });
    private static uint Stored(ScrRunResult run) => (run.Effects.Writeback?.Slot.Counters ?? 0) & 0xFF;
    private static Clause Store(int value) => C(ScrCatalogue.Action.Assign, (Counter, 0), N(value));
    private static Clause Gold(int amount) => C(ScrCatalogue.Condition.HasGold, (Triggerer, 0), N(amount));
    private static Clause Adjust(int amount) => C(ScrCatalogue.Action.AdjustGold, (Triggerer, 0), N(amount));
    private static (int, int)[] Requests(ScrRunResult run) => run.Effects.States.Select(s => ((int)s.Kind, s.Value)).ToArray();

    [TestMethod]
    public void Has_gold_passes_a_member_whose_gold_is_at_least_the_signed_amount()
    {
        foreach (var (gold, amount, expected) in new[] { (500, 500, 1u), (499, 500, 2u), (0, 0, 1u), (0, -1, 1u) })
        {
            var host = With(L(Gold(amount), Store(1), Store(2)));
            host.Gold[Pc] = gold;
            Assert.AreEqual(expected, Stored(Run(host)), $"{gold} against {amount}");
        }
        Assert.AreEqual(ScrStop.MissingObject, Run(With(L(Gold(1), Store(1), Store(2)))).Stop, "an object the host knows no gold of");
    }

    [TestMethod]
    public void Has_max_followers_and_waiting_for_leader_take_the_hosts_answer_for_each_member()
    {
        foreach (var condition in new[] { ScrCatalogue.Condition.HasMaxFollowers, ScrCatalogue.Condition.IsWaitingForLeader })
        {
            foreach (var answer in new[] { true, false })
            {
                var host = With(L(C(condition, (Attachee, 0)), Store(1), Store(2)));
                host.Full[Npc] = answer; host.Waiting[Npc] = answer;
                Assert.AreEqual(answer ? 1u : 2u, Stored(Run(host)), $"condition {condition} {answer}");
            }
            Assert.AreEqual(ScrStop.MissingObject, Run(With(L(C(condition, (Attachee, 0)), Store(1), Store(2)))).Stop, $"condition {condition} unknown");
        }
    }

    [TestMethod]
    public void Adjust_gold_takes_a_loss_the_gold_covers_and_later_lines_read_what_is_left()
    {
        var host = With(Do(Adjust(-300)), L(Gold(200), Store(1), Store(2)), Do(Adjust(-300)), Do(Adjust(0)), Do(Adjust(-200)), L(Gold(1), Store(3), C(0)));
        host.Gold[Pc] = 500;
        var requests = new List<(int, int)>();
        var run = ScrDispatcher.RunObject(new(7, Npc, Pc, null), host, new() { Admission = Set, ApplyStateAtAction = fragment =>
        {
            foreach (var request in fragment.States) { requests.Add(((int)request.Kind, request.Value)); host.Gold[request.Object!.Value] += request.Value; }
            return true;
        } });
        CollectionAssert.AreEqual(new[] { ((int)ScrStateKind.AdjustGold, -300), ((int)ScrStateKind.AdjustGold, -200) }, requests, "the uncovered loss and the zero ask nothing");
        Assert.AreEqual(1u, Stored(run), "200 are left after the first loss, none after the last");
        var least = With(Do(Adjust(int.MinValue)));
        least.Gold[Pc] = int.MaxValue;
        Assert.AreEqual(0, Requests(Run(least)).Length, "the largest loss is covered by no gold");
    }

    [TestMethod]
    public void Adjust_gold_the_host_does_not_apply_fails_its_line_and_zero_asks_nothing()
    {
        var host = With(Do(Adjust(100)));
        host.Gold[Pc] = 5; host.Refuses = true;
        Assert.IsTrue(Run(host).Unanswered());
        var zero = With(Do(Adjust(0)));
        zero.Refuses = true;
        Assert.IsFalse(Run(zero).Unanswered());
    }

    [TestMethod]
    public void The_set_before_lacks_the_commands_and_a_set_with_them_needs_a_host_that_answers()
    {
        foreach (var condition in ScrAdmissionSet.GoldFollowerConditions)
            Assert.IsTrue(ScrAdmissionSet.S67.Conditions.Contains(condition) && !ScrAdmissionSet.S66.Conditions.Contains(condition), $"condition {condition}");
        Assert.IsTrue(ScrAdmissionSet.S67.Actions.Contains(ScrCatalogue.Action.AdjustGold) && !ScrAdmissionSet.S66.Actions.Contains(ScrCatalogue.Action.AdjustGold));
        Assert.ThrowsExactly<ArgumentException>(() => ScrDispatcher.RunObject(new(7, Npc, Pc, null), new FakeHost(), new() { Admission = Set }));
    }
}
