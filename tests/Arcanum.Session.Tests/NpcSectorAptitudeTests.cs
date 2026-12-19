using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// ARC-WORLD-3975 (ledger AQ3, AQ5, XA1): the stat getter adds the aptitude adjustment of the sector a critter stands in to its aptitude (stat 16), an NPC's included. The viewer's answer
/// (<see cref="GameSessionOwner.NpcSectorAptitude"/>) reaches the NPC's combat values, the chooser and the item scripts' reads; invented numbers over the fixture NPC.
/// </summary>
[TestClass]
public sealed class NpcSectorAptitudeTests
{
    private const string Here = "oid:here", There = "oid:there";

    private static GameSessionOwner Owner() =>
        GameSessionOwner.Create(Descriptor() with { Hero = HalfElf([8, 15, 8, 8, 8, 8, 8, 8, 10, 0]), Experience = ExperienceStateTests.Rules() }).Owner!;

    private static SessionCritterCombat Npc(GameSessionOwner owner, string entity)
    {
        var build = SessionCritterCombat.From(entity, AttackStateTests.Npc(stats: AttackStateTests.Stats(dexterity: 15, constitution: 3)));
        Assert.AreEqual(SessionCritterCombatFailure.None, build.Failure);
        return owner.WithNpcEffects(build.Combat!);
    }

    private static int Aptitude(SessionCritterCombat npc) => npc.EffectiveStat(CharacterStat.MagickTechAptitude, LifeState.Unharmed);

    [TestMethod]
    public void An_npcs_aptitude_adds_the_adjustment_of_the_sector_it_stands_in()
    {
        using var owner = Owner();
        var plain = Aptitude(Npc(owner, Here));
        owner.NpcSectorAptitude = entity => entity == Here ? 12 : -7;
        Assert.AreEqual(plain + 12, Aptitude(Npc(owner, Here)));
        Assert.AreEqual(plain - 7, Aptitude(Npc(owner, There)), "another sector, another adjustment");
    }

    [TestMethod]
    public void Without_an_answer_the_adjustment_is_zero_and_it_stays_within_the_owners_bound()
    {
        using var owner = Owner();
        var plain = Aptitude(Npc(owner, Here));
        Assert.AreEqual(0, Npc(owner, Here).SectorAptitude);
        owner.NpcSectorAptitude = _ => 5000;
        var high = Aptitude(Npc(owner, Here));
        owner.NpcSectorAptitude = _ => 100;
        Assert.AreEqual(Aptitude(Npc(owner, Here)), high, "an adjustment past the bound is read at the bound");
        Assert.IsTrue(high >= plain);
    }

    [TestMethod]
    public void The_chooser_and_the_other_readers_of_the_combat_values_read_the_adjusted_aptitude()
    {
        using var owner = Owner();
        var plain = Npc(owner, Here);
        owner.NpcSectorAptitude = _ => 9;
        var adjusted = Npc(owner, Here);
        Assert.AreEqual(Math.Clamp(Aptitude(plain) + 9, EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude),
            adjusted.Chooser(LifeState.Unharmed).MagickTechAptitude);
    }

    [TestMethod]
    public void The_sector_alone_reaches_a_raw_build_without_its_effect_list()
    {
        using var owner = Owner();
        var raw = SessionCritterCombat.From(Here, AttackStateTests.Npc(stats: AttackStateTests.Stats(dexterity: 15, constitution: 3))).Combat!;
        var plain = Aptitude(raw);
        owner.NpcSectorAptitude = _ => 6;
        Assert.AreEqual(plain + 6, Aptitude(owner.WithNpcSector(raw)));
    }
}
