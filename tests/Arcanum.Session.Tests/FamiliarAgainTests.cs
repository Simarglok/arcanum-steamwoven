using Arcanum.Data.Magic;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionSpellRecordsTests;
using static Arcanum.Session.Tests.SessionSpellSummonCritterTests;

namespace Arcanum.Session.Tests;

/// <summary>
/// The mark of a caster who has a familiar (ledger XR7, XR10, R6887-10): the spell sets it with the creature's own NPC flag, refuses itself while it stands, and every removal of the familiar from its leader takes it off.
/// The records are invented in the shape of the installed one (FamiliarRecordRealDataTests casts that).
/// </summary>
[TestClass]
public sealed class FamiliarAgainTests
{
    private const int Spell = 74;
    private const string Hero = SessionSpellCaster.Hero;
    private const int Mark = SessionSpellCaster.FamiliarSpellFlag, Own = SessionSpellCaster.FamiliarNpcFlag;
    private const ulong Tile = 0x8000UL << 32, Empty = 0x40000UL << 32, Summoned = 0x4000UL << 32, Self = 0x1;

    // The installed shape: the Summon of list 3, the mark on the caster, mind control and the NPC flag on the creature; no duration, no upkeep, no END line.
    private static SessionSpellRecord Familiar() => SessionSpellRecords.Translate(Record(number: Spell, components:
        [Line(SpellAction.Begin, SpellComponentType.Summon, Tile | Empty, data: new SummonData(0, 0, 0, SummonLists.Familiar)),
         Line(SpellAction.Begin, SpellComponentType.ObjFlag, apply: Self, data: new ObjectFlagData(SessionSpellCaster.SpellFlagsField, Mark, true)),
         Line(SpellAction.Begin, SpellComponentType.ObjFlag, apply: Summoned, data: new ObjectFlagData(SessionSpellCaster.SpellFlagsField, SessionSpellCaster.MindControlledSpellFlag, true)),
         Line(SpellAction.Begin, SpellComponentType.ObjFlag, apply: Summoned, data: new ObjectFlagData(SessionSpellCaster.NpcFlagsField, Own, true))])
        with { Cost = 0, MaintainCost = 0, MaintainPeriod = 0, Range = 99, DurationSeconds = 0, DurationStat = -1, DurationTriggerCount = 0, ResistStat = -1, NoStack = 0, NoResist = true,
            DisallowedCasterSpellFlags = Mark, DisallowedTargetSpellFlags = 0, DisallowedTargetCritterFlags = 0, LinesPresent = [true, false, false, false, false],
            Areas = [new(Tile, 0, 0, 0, -1), new(0, 0, 0, 0, -1), new(0, 0, 0, 0, -1), new(0, 0, 0, 0, -1), new(0, 0, 0, 0, -1)] });

    private static SessionSpellRunResult Start(GameSessionOwner owner, SessionSpellCaster caster, SessionSpellRecord record, string by)
    {
        var parent = caster.Facts(by)! with { Intelligence = 20 };
        return owner.StartSpellRun(owner.Version, new(new(Spell, parent, parent, null, new(8, 5)), Free: true), record.Run, caster.InvocationWorld(), owner.SpellRolls);
    }

    // Casts and answers the creature.
    private static string CastBy(GameSessionOwner owner, SessionSpellCaster caster, SessionSpellRecord record, string by)
    {
        var started = Start(owner, caster, record, by);
        Assert.AreEqual(GameSessionDisposition.Changed, started.Disposition, $"{started.Failure} {started.Creation?.Check}");
        Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Begin, started.Creation!.Run!.Id)).Disposition);
        var made = Made(owner)[^1].Entity;
        Assert.AreEqual(Own, owner.QueryObjectFlags(made).NpcSet, "the creature's own flag: " + Trail(caster));
        Assert.IsTrue(Marked(owner, by), "the caster's mark: " + Trail(caster));
        Assert.AreEqual(by, owner.QueryLeader(made), "the creature follows its caster");
        return made;
    }

    private static bool Marked(GameSessionOwner owner, string who) => (owner.QueryObjectFlags(who).SpellSet & Mark) != 0;

    // An ordinary follower of `leader`, a summoned creature of another spell.
    private static string Follower(GameSessionOwner owner, string leader)
    {
        var made = owner.CreateSummonedCritter(owner.Version, 28488, SessionFixtures.Exterior, new(6, 5), leader, null).Object!.Entity;
        Changed(owner.ForceJoinLeader(owner.Version, made, leader).Disposition);
        return made;
    }

    private static string Caster(GameSessionOwner owner, bool npc) =>
        npc ? owner.CreateSummonedCritter(owner.Version, 28488, SessionFixtures.Exterior, new(5, 6), null, null).Object!.Entity : Hero;

    private static void Changed(GameSessionDisposition disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    private static void Kill(GameSessionOwner owner, string critter) =>
        Changed(owner.ApplyDamage(owner.Version, SessionLifeTarget.Critter(critter, new LifeFacts(), default), new LifeDamage { HitPoints = 1000 }).Disposition);

    private static void Lose(GameSessionOwner owner, string critter, string how)
    {
        switch (how)
        {
            case "death": Kill(owner, critter); break;
            case "destroy": Changed(owner.DestroyCreatedObject(owner.Version, critter).Disposition); break;
            case "forced leave": Changed(owner.LeaveParty(owner.Version, critter, new(Force: true)).Disposition); break;
            case "unforced leave": Changed(owner.LeaveParty(owner.Version, critter, new(Force: false)).Disposition); break;
            case "wait": Changed(owner.WaitParty(owner.Version, critter).Disposition); break;
            case "another leader":
                var other = Caster(owner, npc: true);
                Changed(owner.ForceJoinLeader(owner.Version, critter, other).Disposition);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(how));
        }
    }

    [TestMethod]
    [DataRow("death", false), DataRow("destroy", false), DataRow("forced leave", false), DataRow("unforced leave", false), DataRow("wait", false), DataRow("another leader", false)]
    [DataRow("death", true), DataRow("destroy", true), DataRow("forced leave", true), DataRow("unforced leave", true), DataRow("wait", true), DataRow("another leader", true)]
    public void A_caster_is_refused_while_the_familiar_follows_and_casts_again_once_it_is_lost(string how, bool npc)
    {
        var (owner, caster, _, record) = Setup(Familiar());
        using var _ = owner;
        var by = Caster(owner, npc);
        var before = owner.QueryObjectFlags(by);
        var first = CastBy(owner, caster, record, by);
        Assert.AreEqual(SpellInvocationRefusal.ForbiddenFlags, Start(owner, caster, record, by).Creation?.Check?.Refusal, "one familiar at a time");
        Lose(owner, first, how);
        Assert.AreEqual(before, owner.QueryObjectFlags(by), "the mark is off and leaves no trace on the caster");
        Assert.AreNotEqual(first, CastBy(owner, caster, record, by), "the second familiar");
    }

    [TestMethod]
    [DataRow("death"), DataRow("destroy"), DataRow("forced leave"), DataRow("wait")]
    public void The_loss_of_another_follower_leaves_the_mark(string how)
    {
        var (owner, caster, _, record) = Setup(Familiar());
        using var _ = owner;
        CastBy(owner, caster, record, Hero);
        Lose(owner, Follower(owner, Hero), how);
        Assert.IsTrue(Marked(owner, Hero));
    }

    [TestMethod]
    [DataRow(false), DataRow(true)]
    public void An_unwait_is_no_leave_and_a_second_join_is_one(bool npc)
    {
        var (owner, caster, _, record) = Setup(Familiar());
        using var _ = owner;
        var by = Caster(owner, npc);
        var first = CastBy(owner, caster, record, by);
        Lose(owner, first, "wait");
        var second = CastBy(owner, caster, record, by);
        // The first one is called back: 0x4AA8C0 clears its leader before the join, so nothing is left and the mark of the second stands.
        Changed(owner.UnwaitParty(owner.Version, first, PartyStateTests.Facts(), force: true).Disposition);
        Assert.IsTrue(Marked(owner, by));
        // A join of one that follows leaves its leader first (0x45DE90 → 0x45DFC0). The removal asks for no other familiar, so it takes the mark though both follow on.
        Changed(owner.ForceJoinLeader(owner.Version, second, by).Disposition);
        Assert.IsFalse(Marked(owner, by));
    }

    [TestMethod]
    public void A_save_with_the_mark_and_no_familiar_is_mended_and_a_familiar_without_its_flag_gets_it()
    {
        var (owner, caster, _, record) = Setup(Familiar());
        using var _ = owner;
        var familiar = CastBy(owner, caster, record, Hero);
        var whole = owner.Capture();
        using (var same = SessionFixtures.Restore(whole))
            CollectionAssert.AreEqual(whole.Spells.ObjectFlags.ToArray(), same.QueryAllObjectFlags().ToArray(), "a save of today is left as it is");

        // As the game saved it before: the creature follows and has no flag of its own.
        Write(owner, familiar, SessionObjectFlagField.Npc, Own, false);
        var old = owner.Capture();
        using var restored = SessionFixtures.Restore(old);
        Assert.AreEqual(Own, restored.QueryObjectFlags(familiar).NpcSet);
        Assert.IsTrue(Marked(restored, Hero), "it follows still");
        Kill(restored, familiar);
        Assert.IsFalse(Marked(restored, Hero), "and its death counts");

        // As the game saved it after a loss: the mark stands for good.
        foreach (var how in new[] { "death", "destroy", "forced leave", "wait" })
        {
            using var lost = SessionFixtures.Restore(old);
            Lose(lost, familiar, how);
            Write(lost, Hero, SessionObjectFlagField.Spell, Mark, true);
            if (how != "destroy") Write(lost, familiar, SessionObjectFlagField.Npc, Own, false);
            using var mended = SessionFixtures.Restore(lost.Capture());
            Assert.IsFalse(Marked(mended, Hero), how);
        }
    }

    private static void Write(GameSessionOwner owner, string who, SessionObjectFlagField field, int mask, bool on) =>
        Changed(owner.WriteObjectFlag(owner.Version, who, field, mask, on, dataHas: false).Disposition);

    [TestMethod]
    public void The_list_of_the_familiars_shares_no_prototype_with_another_list()
    {
        var others = Enumerable.Range(0, SummonLists.Count).Where(list => list != SummonLists.Familiar).SelectMany(SummonLists.EntriesOf).Select(e => e.Prototype).ToHashSet();
        Assert.IsFalse(SummonLists.EntriesOf(SummonLists.Familiar).Any(e => others.Contains(e.Prototype)));
    }
}
