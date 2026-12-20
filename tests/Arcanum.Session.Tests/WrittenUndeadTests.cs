using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// ARC-MAGIC-1323 (ledger VC24, VC26, VCG7; exe 0x45D800 and 0x45F730): the critter flag 0x4 (undead) that Create Undead writes lies over the map data's flags in the readers of the life row: the undead trait
/// (combatant conditions, life rules) and the monstrous test, including a flag written after the row was built. Entities and values are invented.
/// </summary>
[TestClass]
public sealed class WrittenUndeadTests
{
    private const int Flag = 0x4;
    private const string Wolf = "oid:wolf";

    private static GameSessionOwner Owner()
    {
        var result = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf([8, 15, 8, 8, 8, 8, 8, 8, 10, 0]), Experience = ExperienceStateTests.Rules() });
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        return result.Owner!;
    }

    private static SessionCritterCombat Build(uint critterFlags)
    {
        var build = SessionCritterCombat.From(Wolf, AttackStateTests.Npc(stats: AttackStateTests.Stats(dexterity: 15, constitution: 3), critterFlags: critterFlags));
        Assert.AreEqual(SessionCritterCombatFailure.None, build.Failure);
        return build.Combat!;
    }

    private static void Write(GameSessionOwner owner, bool on, bool dataHas) =>
        Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.WriteObjectFlag(owner.Version, Wolf, SessionObjectFlagField.Critter, Flag, on, dataHas).Disposition);

    private static void WriteBit(GameSessionOwner owner, int bit, bool on) =>
        Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.WriteObjectFlag(owner.Version, Wolf, SessionObjectFlagField.Critter, bit, on, dataHas: false).Disposition);

    private static bool Undead(GameSessionOwner owner, SessionCritterCombat built)
    {
        var npc = owner.WithNpcEffects(built);
        var conditions = npc.Combatant(LifeRules.Evaluate(npc.Loaded, npc.Facts), npc.Loaded, owner.Rules.Combat).Conditions.HasFlag(CombatantConditions.Undead);
        Assert.AreEqual(conditions, npc.Facts.Traits.HasFlag(LifeTraits.Undead));
        return conditions;
    }

    [TestMethod]
    public void A_written_undead_bit_reaches_the_combatant_and_the_monstrous_test_after_the_row_was_built()
    {
        using var owner = Owner();
        var built = Build(0);
        Assert.IsFalse(Undead(owner, built));
        Assert.IsFalse(owner.WithNpcEffects(built).Monstrous);
        Write(owner, true, dataHas: false);
        Assert.IsTrue(Undead(owner, built), "the same row, the flag written later");
        Assert.IsTrue(owner.WithNpcEffects(built).Monstrous);
        Write(owner, false, dataHas: false);
        Assert.IsFalse(Undead(owner, built), "written off again");
        Assert.IsFalse(owner.WithNpcEffects(built).Monstrous);
    }

    [TestMethod]
    public void A_written_clear_removes_the_datas_undead_bit_but_keeps_other_monstrous_bits()
    {
        using var owner = Owner();
        var data = Build(Flag);
        Assert.IsTrue(Undead(owner, data));
        Write(owner, false, dataHas: true);
        Assert.IsFalse(Undead(owner, data), "the data's undead bit cleared by the session");
        Assert.IsFalse(owner.WithNpcEffects(data).Monstrous);
        var animalUndead = Build(Flag | 0x8);
        Assert.IsFalse(Undead(owner, animalUndead));
        Assert.IsTrue(owner.WithNpcEffects(animalUndead).Monstrous, "animal 0x8 still makes it monstrous");
    }

    [TestMethod]
    public void The_datas_undead_bit_still_reads_when_the_session_wrote_nothing()
    {
        using var owner = Owner();
        Assert.IsTrue(Undead(owner, Build(Flag)));
        Assert.IsTrue(owner.WithNpcEffects(Build(Flag)).Monstrous);
    }

    [TestMethod]
    public void The_session_life_row_reads_the_written_undead_bit_for_the_unconscious_test()
    {
        using var owner = Owner();
        var target = owner.WithNpcEffects(Build(0)).Target;
        bool Unconscious() => owner.QueryLife(target).View!.Status.IsUnconscious;
        Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.ApplyDamage(owner.Version, target, new LifeDamage { Fatigue = 100000 }).Disposition);
        Assert.IsTrue(Unconscious(), "a living critter with its fatigue used up");
        Write(owner, true, dataHas: false);
        Assert.IsFalse(Unconscious(), "made undead after the row was built: never unconscious (0x45D800)");
        Write(owner, false, dataHas: false);
        Assert.IsTrue(Unconscious());
    }

    /// <summary>ARC-MAGIC-5047 (0x45F730, 0x43D6D0): a flag written over data that is not monstrous flips the clamp of the normal resistance a poison tick meets, with or without an effect list.</summary>
    [TestMethod]
    public void The_normal_resistance_clamp_of_the_life_row_follows_the_written_undead_bit()
    {
        using var owner = Owner();
        var wolf = SessionLifeTarget.Critter(Wolf, new LifeFacts { NormalResistance = 95, NormalResistanceBase = 120 }, new LifeState(0, 0, 550, LifeConditions.None, 0), []);
        int Tick()
        {
            var before = owner.QueryLife(wolf).View!.Status.HitPoints;
            Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.PoisonDamageTick(owner.Version, wolf).Disposition);
            return before - owner.QueryLife(wolf).View!.Status.HitPoints;
        }
        var living = Tick();
        Assert.AreEqual(1, living, "a living critter: the sum 120 is cut at 95, 3 - 2");
        WriteBit(owner, 0x8, true);
        Assert.AreEqual(0, Tick(), "a written animal bit (monstrous; an undead refuses poison altogether): the sum 120 is not cut, 3 - 3");
        WriteBit(owner, 0x8, false);
        Assert.AreEqual(living, Tick(), "written off again: clamped again");
    }

    /// <summary>ARC-MAGIC-5047: the effect list the session holds is laid once over the rebuilt resistance: base 60 plus a resistnormal change of 50 is 110, cut to 95 for a person, not cut once a monstrous bit is written.</summary>
    [TestMethod]
    public void The_written_monstrous_bit_flips_the_clamp_under_a_held_effect_list_and_applies_it_once()
    {
        using var owner = Owner();
        var wolf = SessionLifeTarget.Critter(Wolf, new LifeFacts { NormalResistance = 60, NormalResistanceBase = 60 }, new LifeState(0, 0, 550, LifeConditions.None, 0), []);
        var armoured = new SessionEffectDefinition(160, [new(EffectAttributeKind.Resistance, 0, EffectChangeOperator.Add, 50)]);
        Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.AddNpcEffect(owner.Version, wolf, armoured, EffectCause.Spell).Disposition);
        int Tick()
        {
            var before = owner.QueryLife(wolf).View!.Status.HitPoints;
            Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.PoisonDamageTick(owner.Version, wolf).Disposition);
            return before - owner.QueryLife(wolf).View!.Status.HitPoints;
        }
        Assert.AreEqual(1, Tick(), "110 cut at 95: 3 - 2");
        WriteBit(owner, 0x8, true);
        Assert.AreEqual(0, Tick(), "110 not cut: 3 - 3 (the 50 laid once, not twice)");
        Assert.AreEqual(0, Tick(), "asked again: the same");
        WriteBit(owner, 0x8, false);
        Assert.AreEqual(1, Tick());
    }
}
