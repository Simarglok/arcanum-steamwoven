using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>ARC-SCRIPT-6335 (ledger R6335): what a dying or taking-damage script reads of an attacker that is not there. The programs have the shape of the installed ones; their numbers are invented.</summary>
[TestClass]
public sealed class ScrNullHandleTests
{
    private const byte Triggerer = 0, LocalVariable = 2;

    /// <summary>A host that knows game-wide quest states and must be asked nothing about an object: there is none.</summary>
    private sealed class NobodyHost(FakeHost inner) : ScrDelegatingQueries, IScrHost
    {
        public Dictionary<int, int> Quests { get; } = new();
        protected override IScrWorldService World => throw new AssertFailedException("the host is asked about an object that is not there");
        public override int GlobalQuestState(int quest) => Quests.GetValueOrDefault(quest);
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => inner.Slot(attachee, point);
        public ScrScriptLookup Script(int number) => inner.Script(number);
        public bool GlobalFlag(int index) => inner.GlobalFlag(index);
        public int StoryState() => inner.StoryState();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => inner.IsPc(critter);
    }

    private static ScrRunResult Dies(ScrProgram program, ScrRuleProfile rules, Action<NobodyHost>? arrange = null)
    {
        var inner = new FakeHost();
        inner.Attach(Npc, ScrPoint.Dying, 700, program);
        var host = new NobodyHost(inner);
        arrange?.Invoke(host);
        return ScrDispatcher.RunObject(new(ScrPoint.Dying, Npc, null, null), host, new() { Admission = ScrAdmissionSet.Latest, Rules = rules });
    }

    private static IEnumerable<object[]> Modes => [[true], [false]];
    private static ScrRuleProfile Rules(bool original) => original ? ScrRuleProfile.Original : ScrRuleProfile.Steamwoven;

    /// <summary>A guard on the missing attacker takes the side the original takes, and the death goes on (run default). 400 is the name of the wall the null handle reads.</summary>
    [TestMethod]
    [DynamicData(nameof(Modes))]
    public void A_guard_on_a_missing_attacker_is_answered_and_the_death_goes_on(bool original)
    {
        var program = Program(
            L(C(ScrCatalogue.Condition.HasItemNamed, (Triggerer, 0), N(6001)), C(100, N(1)), C(100, N(11))),
            L(C(ScrCatalogue.Condition.IsNamed, (Triggerer, 0), N(6002)), C(100, N(2)), C(100, N(12))),
            L(C(ScrCatalogue.Condition.IsNamed, (Triggerer, 0), N(400)), C(100, N(3)), C(100, N(13))),
            L(C(ScrCatalogue.Condition.IsWieldingItem, (Triggerer, 0), N(6003)), C(100, N(4)), C(100, N(14))),
            L(C(ScrCatalogue.Condition.HasReputation, (Triggerer, 0), N(31)), C(100, N(5)), C(100, N(15))),
            L(C(ScrCatalogue.Condition.PcQuestState, (Triggerer, 0), N(1003), N(2)), C(100, N(6)), C(100, N(16))),
            L(C(ScrCatalogue.Condition.PcQuestState, (Triggerer, 0), N(1004), N(0)), C(100, N(7)), C(100, N(17))),
            Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        var run = Dies(program, Rules(original), host => { host.Quests[1003] = 2; host.Quests[1004] = 2; });
        Assert.AreEqual((ScrOutcome.RunDefault, ScrStop.ReturnRunDefault), (run.Outcome, run.Stop));
        CollectionAssert.AreEqual(new[] { 3, 6, 11, 12, 14, 15, 17 }, run.Effects.GlobalFlags.Select(f => f.Index).Order().ToArray());
    }

    /// <summary>The missing attacker has no stats: 0 is stored over what the variable held, so the damage goes on.</summary>
    [TestMethod]
    [DynamicData(nameof(Modes))]
    public void A_stat_of_a_missing_attacker_is_0(bool original)
    {
        var program = Program(
            Do(C(ScrCatalogue.Action.Assign, (LocalVariable, 0), N(9))),
            Do(C(ScrCatalogue.Action.GetStat, N(5), (Triggerer, 0), (LocalVariable, 0))),
            L(C(ScrCatalogue.Condition.Equal, (LocalVariable, 0), N(0)), C(ScrCatalogue.Action.ReturnRunDefault), C(ScrCatalogue.Action.ReturnSkipDefault)));
        var run = Dies(program, Rules(original));
        Assert.AreEqual((ScrOutcome.RunDefault, 0), (run.Outcome, run.LineFailures.Count));
    }

    /// <summary>What the dying scripts ask for a missing attacker without reading it asks for nothing, and the run goes on.</summary>
    [TestMethod]
    public void A_quest_a_rumor_and_a_reputation_for_a_missing_attacker_ask_for_nothing()
    {
        var program = Program(
            Do(C(ScrCatalogue.Action.SetPcQuestState, (Triggerer, 0), N(1003), N(6))),
            Do(C(ScrCatalogue.Action.SetRumor, N(1004), (Triggerer, 0))),
            Do(C(ScrCatalogue.Action.AddReputation, (Triggerer, 0), N(1005))),
            Do(C(ScrCatalogue.Action.RunTo, (Triggerer, 0), N(100), N(100))),
            Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        var run = Dies(program, ScrRuleProfile.Steamwoven);
        Assert.AreEqual((ScrOutcome.RunDefault, 0, 0), (run.Outcome, run.Effects.States.Count, run.Effects.ObjectStates.Count));
    }
}
