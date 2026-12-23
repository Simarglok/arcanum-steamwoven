using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-WORLD-5458: the pace a critter walks at (ledger WP1 to WP6): its effective Speed with haste, overload and Tempus Fugit in it, the shrunk and the elemental body flags. Invented critters; the
// effects have the installed ones' shape (haste +100 %, overload -2 an entry).
[TestClass]
public sealed class WalkPacesTests
{
    private const int TempusFugit = 0x4000000, Shrunk = 0x80000, BodyOfFire = 0x10;
    private static readonly SessionEffectDefinition Haste = new(77, [new(EffectAttributeKind.Stat, 11, EffectChangeOperator.Percent, 100)]);
    private static readonly SessionEffectDefinition Overload = new(CarryRules.EffectNumber, [new(EffectAttributeKind.Stat, 11, EffectChangeOperator.Add, -2)]);

    private static GameSessionOwner Owner(int dexterity)
    {
        var result = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf([8, dexterity, 8, 8, 8, 8, 8, 8, 10, 0]), Experience = ExperienceStateTests.Rules() });
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        return result.Owner!;
    }

    private static int WalkMs(GameSessionOwner owner) => GaitTiming.HumanFixed.Paced(WalkPaces.Hero(owner)).FrameMs(MovementGait.Walk);

    private static void Flag(GameSessionOwner owner, string who, int flag, bool on = true) =>
        Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.WriteObjectFlag(owner.Version, who, SessionObjectFlagField.Spell, flag, on).Disposition);

    [TestMethod]
    public void The_hero_walks_at_its_speed_and_haste_doubles_it()
    {
        using var owner = Owner(8);
        var speed = WalkPaces.Hero(owner).Speed;
        Assert.AreEqual(owner.QueryHeroStats(owner.HeroStatContext())!.Value.Snapshot!.GetEffective(CharacterStat.Speed), speed);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroEffect(owner.Version, Haste, EffectCause.Spell).Disposition);
        Assert.AreEqual(speed * 2, WalkPaces.Hero(owner).Speed);
        Assert.AreEqual(GaitPace.Base, WalkPaces.Hero(null));
    }

    // Overload levels 0 to 6 of a hero of Speed 20: 0, 1, 2, 3, 4, 5 and 8 entries.
    [TestMethod]
    [DataRow(0, 20, 40)]
    [DataRow(1, 18, 41)]
    [DataRow(2, 16, 43)]
    [DataRow(3, 14, 43)]
    [DataRow(4, 12, 45)]
    [DataRow(5, 10, 47)]
    [DataRow(6, 4, 90)]
    public void Each_level_of_overload_slows_the_walk(int level, int speed, int frameMs)
    {
        using var owner = Owner(15);
        var plain = WalkPaces.Hero(owner).Speed;
        // To Speed 20 whatever the fixture's own is.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroEffect(owner.Version, new(150, [new(EffectAttributeKind.Stat, 11, EffectChangeOperator.Add, 20 - plain)]), EffectCause.Spell).Disposition);
        if (CarryRules.EffectEntries(level) is > 0 and var entries)
            Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroEffect(owner.Version, Overload, EffectCause.Item, entries).Disposition);
        Assert.AreEqual((speed, frameMs), (WalkPaces.Hero(owner).Speed, WalkMs(owner)));
    }

    [TestMethod]
    public void A_shrunk_hero_waits_twice_and_an_elemental_body_plays_the_arts_rate()
    {
        using var owner = Owner(15);
        var plain = WalkMs(owner);
        Flag(owner, SessionSpellCaster.Hero, Shrunk);
        Assert.AreEqual(plain * 2, WalkMs(owner));
        Flag(owner, SessionSpellCaster.Hero, Shrunk, on: false);
        Flag(owner, SessionSpellCaster.Hero, BodyOfFire);
        Assert.AreEqual(1000 / GaitTiming.HumanFixed.Walk.ArtFramesPerSecond, WalkMs(owner));
    }

    [TestMethod]
    public void An_npc_walks_at_its_own_speed_with_tempus_fugit_in_it()
    {
        using var owner = Owner(8);
        var wolf = SessionCritterCombat.From("oid:wolf", AttackStateTests.Npc(stats: AttackStateTests.Stats(dexterity: 15, constitution: 3))).Combat!;
        var life = owner.QueryLife(wolf.Target).View;
        Assert.IsNotNull(life);
        var plain = WalkPaces.Npc(owner, owner.WithNpcEffects(wolf));
        Assert.AreEqual(owner.WithNpcEffects(wolf).EffectiveStat(CharacterStat.Speed, life.Record.State), plain.Speed);
        Flag(owner, SessionSpellCaster.Hero, TempusFugit);
        Assert.AreEqual(plain.Speed - 10, WalkPaces.Npc(owner, owner.WithNpcEffects(wolf)).Speed);
        Flag(owner, "oid:wolf", Shrunk);
        Assert.IsTrue(WalkPaces.Npc(owner, owner.WithNpcEffects(wolf)).Shrunk);
        Assert.AreEqual(GaitPace.Base, WalkPaces.Npc(owner, combat: null, "oid:wolf"));
    }
}
