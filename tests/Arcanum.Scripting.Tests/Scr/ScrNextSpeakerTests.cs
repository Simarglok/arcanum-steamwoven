using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Clause = Arcanum.Scripting.Tests.Scr.ScrTestPrograms.Clause;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>Which loop looks for the next speaker of a talk. Synthetic programs in the shapes the installed scripts have; no original data.</summary>
[TestClass]
public sealed class ScrNextSpeakerTests
{
    private const byte Triggerer = 0, Attachee = 1, Everyone = 8, Looped = 10, Local = 2;
    private const int Name = 6409;

    private static (Clause, Clause, Clause) IfNamed(Clause then, Clause otherwise) => (C(ScrCatalogue.Condition.IsNamed, (Looped, 0), N(Name)), then, otherwise);
    private static Clause Point(int point = ScrPoint.Dialog, byte whom = Looped) => C(ScrCatalogue.Action.CallScriptEx, (whom, 0), N(point), N(42), (Attachee, 0));

    private static int? LookedFor(params (Clause, Clause, Clause)[] body) =>
        ScrNextSpeaker.LookedFor(Program([Do(C(ScrCatalogue.Action.LoopFor, (Everyone, 0))), .. body, Do(C(ScrCatalogue.Action.LoopEnd)), Do(Point())]), 0);

    [TestMethod]
    public void The_name_of_the_one_whose_dialog_point_or_script_the_loop_runs_is_looked_for()
    {
        Assert.AreEqual(Name, LookedFor(IfNamed(Point(), C(ScrCatalogue.Action.LoopEnd))), "in one line");
        Assert.AreEqual(Name, LookedFor(IfNamed(C(ScrCatalogue.Action.Assign, (Local, 0), N(1)), C(ScrCatalogue.Action.Goto, N(3))), Do(Point())), "a line later");
        Assert.AreEqual(Name, LookedFor(IfNamed(C(ScrCatalogue.Action.CallScript, N(1046), N(11), (Attachee, 0), (Looped, 0)), C(0))), "a script with them as the attachee");
        Assert.AreEqual(Name, LookedFor(IfNamed(C(ScrCatalogue.Action.DoNothing), C(ScrCatalogue.Action.LoopEnd)), Do(Point())), "the others leave the pass on the test's line");
    }

    [TestMethod]
    public void Any_other_loop_looks_for_nobody()
    {
        Assert.IsNull(LookedFor(IfNamed(C(ScrCatalogue.Action.Attack, (Looped, 0), (Attachee, 0)), C(0))), "a fight");
        Assert.IsNull(LookedFor(IfNamed(Point(ScrPoint.Use), C(0))), "another point");
        Assert.IsNull(LookedFor(IfNamed(Point(whom: Attachee), C(0))), "the speaker itself");
        Assert.IsNull(LookedFor(IfNamed(C(ScrCatalogue.Action.DoNothing), C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnSkipDefault)), Do(Point())), "a call behind the end of the run");
        Assert.IsNull(LookedFor(Do(Point())), "everybody, not one by name");
        Assert.IsNull(LookedFor((C(ScrCatalogue.Condition.IsNamed, (Attachee, 0), N(Name)), Point(), C(0))), "the name of another object");
        Assert.IsNull(LookedFor((C(ScrCatalogue.Condition.IsNamed, (Looped, 0), (Local, 0)), Point(), C(0))), "a name read from a variable");
        Assert.IsNull(ScrNextSpeaker.LookedFor(Program(Do(C(ScrCatalogue.Action.LoopFor, (Everyone, 0)))), 0), "a loop on the last line");
    }

    private static readonly ScrAdmissionSet Set = new("test-next-speaker", ScrAdmissionSet.S1.Conditions.Concat([ScrCatalogue.Condition.IsNamed]),
        ScrAdmissionSet.S1.Actions.Concat([ScrCatalogue.Action.LoopFor, ScrCatalogue.Action.LoopEnd, ScrCatalogue.Action.CallScriptEx, ScrCatalogue.Action.Dialog]), ScrAdmissionSet.S1.ValueKinds,
        [ScrFocusKind.Triggerer, ScrFocusKind.Attachee, ScrFocusKind.Player, ScrFocusKind.EveryoneInVicinity, ScrFocusKind.CurrentLoopedObject]);
    private static readonly ScrObjectRef Speaker = new(1, "npc.speaker"), Companion = new(1, "npc.companion"), Bystander = new(1, "npc.bystander");

    private sealed class Host(FakeHost inner) : IScrHost, IScrWorldQueries, IScrObjectQueries
    {
        public List<ScrObjectRef> Near { get; } = [Speaker, Bystander];
        public List<ScrObjectRef> Far { get; } = [Bystander, Companion];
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
        public int QuestState(ScrObjectRef obj, int quest) => 0;
        public bool HoldsItemNamed(ScrObjectRef obj, int name) => false;
        public int NameOf(ScrObjectRef obj) => obj == Companion ? Name : 0;
        public bool IsMindControlled(ScrObjectRef obj) => false;
        public int? WieldedItemName(ScrObjectRef obj, int location) => null;
        public bool HasReputation(ScrObjectRef obj, int reputation) => false;
        public int? ObjectType(ScrObjectRef obj) => null;
        public IReadOnlyList<ScrObjectRef> SceneryInVicinity(ScrObjectRef centre) => [];
        public IReadOnlyList<ScrObjectRef> CrittersInVicinity(ScrObjectRef centre) => Near;
        public IReadOnlyList<ScrObjectRef> FarSpeakers(ScrObjectRef centre) => Far;
        public int Random(int low, int high) => low;
        public (long X, long Y)? Location(ScrObjectRef obj) => null;
    }

    [TestMethod]
    [DataRow(true, true, false, true)]
    [DataRow(true, false, false, false)]
    [DataRow(false, true, false, false)]
    [DataRow(false, false, true, true)]
    public void The_word_reaches_a_far_companion_after_a_reply_in_steamwoven_only(bool steamwoven, bool afterReply, bool near, bool spoken)
    {
        var fake = new FakeHost();
        fake.Attach(Speaker, ScrPoint.Dialog, 1714, Program(Do(C(ScrCatalogue.Action.LoopFor, (Everyone, 0))),
            IfNamed(C(ScrCatalogue.Action.CallScriptEx, (Looped, 0), N(ScrPoint.Dialog), N(0), (Triggerer, 0)), C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnSkipDefault))));
        fake.Attach(Companion, ScrPoint.Dialog, 1715, Program(Do(C(ScrCatalogue.Action.Dialog, N(1))), Do(C(ScrCatalogue.Action.ReturnSkipDefault))));
        var host = new Host(fake);
        if (near) host.Near.Add(Companion);
        var run = ScrDispatcher.RunObject(new(ScrPoint.Dialog, Speaker, Pc, null), host,
            new() { Admission = Set, Rules = steamwoven ? ScrRuleProfile.Steamwoven : ScrRuleProfile.Original, AfterReply = afterReply });
        Assert.AreEqual(spoken ? Companion : (ScrObjectRef?)null, run.Effects.Dialog?.Npc, $"{run.Stop} {run.StopLine}");
    }
}
