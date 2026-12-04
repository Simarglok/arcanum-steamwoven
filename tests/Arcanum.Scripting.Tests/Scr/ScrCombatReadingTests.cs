using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>
/// ARC-SCRIPT-3528 (ledger MSC1–MSC8): the combat readings get weapon type (70), get scroll distance (90) and get armor coverage (111) of set S66. Programs, objects and answers are invented.
/// </summary>
[TestClass]
public sealed class ScrCombatReadingTests
{
    private const byte Attachee = 1, Extra = 12;
    private static readonly ScrObjectRef Sword = new(1, "kit:3"), Victim = new(1, "kit:4");

    private sealed class Host(FakeHost inner) : IScrHost, IScrItemArtQueries, IScrStatQueries
    {
        public Dictionary<ScrObjectRef, int> Weapons { get; } = new();
        public Dictionary<ScrObjectRef, int> Coverages { get; } = new();
        public int? Perception { get; set; }
        public bool NoPlayer { get; set; }
        public List<(ScrObjectRef, int)> StatAsked { get; } = [];

        public int? WeaponType(ScrObjectRef obj) => Weapons.TryGetValue(obj, out var value) ? value : null;
        public int? ArmorCoverage(ScrObjectRef item) => Coverages.TryGetValue(item, out var value) ? value : null;
        public int? EffectiveStat(ScrObjectRef obj, int stat) { StatAsked.Add((obj, stat)); return Perception; }
        public bool IsDumbByBackground(ScrObjectRef obj) => false;
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => inner.Slot(attachee, point);
        public ScrScriptLookup Script(int number) => inner.Script(number);
        public bool GlobalFlag(int index) => inner.GlobalFlag(index);
        public int StoryState() => inner.StoryState();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => inner.IsMonsterGenerator(attachee);
        public ScrDialogState DialogState(ScrObjectRef attachee) => inner.DialogState(attachee);
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => inner.CheckTrapBeforeUse(triggerer, attachee);
        public bool IsTrapObject(ScrObjectRef attachee) => inner.IsTrapObject(attachee);
        public ScrObjectRef? Player() => NoPlayer ? null : inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => inner.Leader(critter);
        public bool IsJilted(ScrObjectRef critter) => inner.IsJilted(critter);
        public bool IsPc(ScrObjectRef critter) => inner.IsPc(critter);
    }

    // The three commands alone over a small base, so the fake answers only what they ask.
    private static readonly ScrAdmissionSet Set = new("readings", ScrAdmissionSet.S5.Conditions,
        ScrAdmissionSet.S5.Actions.Concat(ScrAdmissionSet.ItemArtActions).Append(ScrCatalogue.Action.GetScrollDistance), ScrAdmissionSet.S5.ValueKinds, ScrAdmissionSet.S5.FocusKinds);

    private static Host With(Clause action, uint counters = 0)
    {
        var inner = new FakeHost();
        inner.Attach(Sword, 7, 700, Program(Do(action), Do(C(ScrCatalogue.Action.ReturnRunDefault))), counters: counters);
        return new Host(inner);
    }

    private static ScrRunResult Run(Host host, ScrObjectRef? extra) => ScrDispatcher.RunObject(new(7, Sword, Pc, extra), host, new() { Admission = Set });
    private static uint Stored(ScrRunResult run) => run.Effects.Writeback!.Slot.Counters & 0xFF;

    [TestMethod]
    public void Get_weapon_type_stores_the_answer_of_the_first_object_and_stops_without_one()
    {
        var host = With(C(ScrCatalogue.Action.GetWeaponType, (Extra, 0), (Counter, 0)));
        host.Weapons[Victim] = 7;
        Assert.AreEqual(7u, Stored(Run(host, Victim)));
        var unknown = Run(With(C(ScrCatalogue.Action.GetWeaponType, (Extra, 0), (Counter, 0))), Victim);
        Assert.AreEqual(ScrStop.NotModelled, unknown.Stop);
        var absent = Run(With(C(ScrCatalogue.Action.GetWeaponType, (Extra, 0), (Counter, 0))), null);
        Assert.AreEqual(ScrStop.MissingObject, absent.Stop);
    }

    [TestMethod]
    public void Get_armor_coverage_stores_minus_one_for_no_object()
    {
        var host = With(C(ScrCatalogue.Action.GetArmorCoverage, (Extra, 0), (Counter, 0)));
        host.Coverages[Victim] = 4;
        Assert.AreEqual(4u, Stored(Run(host, Victim)));
        Assert.AreEqual(0xFFu, Stored(Run(With(C(ScrCatalogue.Action.GetArmorCoverage, (Extra, 0), (Counter, 0))), null)), "MSC5: no object stores -1");
        Assert.AreEqual(ScrStop.NotModelled, Run(With(C(ScrCatalogue.Action.GetArmorCoverage, (Extra, 0), (Counter, 0))), Victim).Stop);
    }

    [TestMethod]
    public void Get_scroll_distance_stores_half_the_players_perception_plus_three_into_operand_zero()
    {
        foreach (var (perception, expected) in new[] { (8, 7u), (9, 7u), (20, 13u), (-3, 2u) })
        {
            var host = With(C(ScrCatalogue.Action.GetScrollDistance, (Counter, 0)));
            host.Perception = perception;
            Assert.AreEqual(expected, Stored(Run(host, Victim)), $"perception {perception}");
            CollectionAssert.AreEqual(new[] { (Pc, 5) }, host.StatAsked);
        }
        var none = With(C(ScrCatalogue.Action.GetScrollDistance, (Counter, 0)), counters: 9);
        none.NoPlayer = true;
        Assert.AreEqual(0u, Stored(Run(none, Victim)), "MSC2: no player stores 0");
        Assert.AreEqual(ScrStop.NotModelled, Run(With(C(ScrCatalogue.Action.GetScrollDistance, (Counter, 0))), Victim).Stop);
    }

    [TestMethod]
    public void The_stores_refuse_a_number_literal_and_the_set_before_refuses_the_commands()
    {
        foreach (var action in new[] { C(ScrCatalogue.Action.GetWeaponType, (Attachee, 0), N(5)), C(ScrCatalogue.Action.GetArmorCoverage, (Attachee, 0), N(5)), C(ScrCatalogue.Action.GetScrollDistance, N(5)) })
            Assert.AreEqual(ScrRefusalCode.WriteToNumber, ScrAdmission.Admit(Program(Do(action)), ScrAdmissionSet.S66).Refusal!.Code);
        foreach (var action in new[] { ScrCatalogue.Action.GetWeaponType, ScrCatalogue.Action.GetScrollDistance, ScrCatalogue.Action.GetArmorCoverage })
            Assert.IsTrue(ScrAdmissionSet.S66.Actions.Contains(action) && !ScrAdmissionSet.S65.Actions.Contains(action), $"action {action}");
    }

    [TestMethod]
    public void A_set_with_the_readings_needs_a_host_that_answers_them()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ScrDispatcher.RunObject(new(7, Sword, Pc, Victim), new FakeHost(), new() { Admission = Set }));
    }
}
