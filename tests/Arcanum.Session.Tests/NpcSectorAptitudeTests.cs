using Arcanum.Data.Combat;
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

    // ARC-WORLD-5002: a magical armour (complexity 100) whose magic normal resistance grows with the wearer's aptitude (power = (complexity + aptitude) / 2).
    private static CombatFields MagicMail() => new(CombatFieldOrigin.AreaObject, new CombatObjectFields(7, 5000, 0, 0, 0, 0, 0, 10, 0, 0, 4, [0, 0, 0, 0, 0], 0),
        new CombatItemFields(0, 1, 1, 0, 100, 0, (int)EquipmentSlot.Armor, [10000, 10000, 10000, 10000, 10000], 0, 0, CombatItemArt.ItemArtType << 28 | (uint)ArmorCoverage.Torso << 14, 0),
        null, null, new CombatArmorFields(CombatArmorFlags.SizeSmall | CombatArmorFlags.SizeMedium | CombatArmorFlags.SizeLarge, 0, 0, [0, 0, 0, 0, 0], [60, 0, 0, 0, 0], 0, 0, 0), null, null, null);

    private static SessionCritterCombat Mailed(GameSessionOwner owner)
    {
        var build = SessionCritterCombat.From(Here, AttackStateTests.Npc(stats: AttackStateTests.Stats(dexterity: 15, constitution: 3), critterFlags: 0), [MagicMail()]);
        Assert.AreEqual(SessionCritterCombatFailure.None, build.Failure);
        return owner.WithNpcEffects(build.Combat!);
    }

    [TestMethod]
    public void The_worn_equipments_resistances_and_the_kill_log_aptitude_add_the_sector_adjustment()
    {
        using var owner = Owner();
        var plain = Mailed(owner);
        owner.NpcSectorAptitude = _ => 40;
        var adjusted = Mailed(owner);
        var aptitude = Aptitude(plain);
        Assert.AreEqual(aptitude, plain.KillFacts.Aptitude);
        Assert.AreEqual(aptitude + 40, adjusted.KillFacts.Aptitude, "the kill log records the aptitude of the stats and the sector (the effect list's own aptitude changes are not in it)");
        Assert.IsTrue(adjusted.Facts.NormalResistance > plain.Facts.NormalResistance, "a stronger aptitude makes the armour's magic resistance count for more");
        Assert.IsTrue(adjusted.Facts.NormalResistanceBase > plain.Facts.NormalResistanceBase, "the poison tick's base follows");
        // The sector read at use: back in a zero-adjustment sector the values are the build's again.
        owner.NpcSectorAptitude = _ => 0;
        var back = Mailed(owner);
        Assert.AreEqual((plain.Facts.NormalResistance, plain.Facts.NormalResistanceBase, plain.KillFacts), (back.Facts.NormalResistance, back.Facts.NormalResistanceBase, back.KillFacts));
        owner.NpcSectorAptitude = _ => -40;
        Assert.IsTrue(Mailed(owner).Facts.NormalResistance < plain.Facts.NormalResistance);
    }

    [TestMethod]
    public void The_sector_values_are_kept_and_the_clamp_does_not_depend_on_the_sector()
    {
        using var owner = Owner();
        var raw = SessionCritterCombat.From(Here, AttackStateTests.Npc(stats: AttackStateTests.Stats(dexterity: 15, constitution: 3), critterFlags: 0, resistances: [90, 0, 0, 0, 0]), [MagicMail()]).Combat!;
        owner.NpcSectorAptitude = _ => 40;
        Assert.AreSame(owner.WithNpcSector(raw), owner.WithNpcSector(raw), "the same sector asked again for the same build answers the same object: no query, no evaluation, no allocation");
        var plainResistance = raw.Facts.NormalResistance;
        // A written monstrous bit (the clamp's source) lays over the build after the sector, so a person and a monster clamp the same in every sector.
        var sectorFirst = owner.WithNpcSector(raw);
        Assert.AreEqual(plainResistance, raw.Facts.NormalResistance, "the build's own facts stay untouched");
        Assert.IsTrue(sectorFirst.Facts.NormalResistance <= 95, "a person's normal resistance stays clamped in a sector with an adjustment");
        Assert.AreEqual(raw.Facts.NormalResistanceUnclamped, sectorFirst.Facts.NormalResistanceUnclamped);
        var written = sectorFirst.WithWrittenMonstrousBits(0x8);
        Assert.AreEqual(sectorFirst.Facts.NormalResistance, written.Facts.NormalResistance, "the held clamp stays when a monstrous bit is written later");
    }
}
