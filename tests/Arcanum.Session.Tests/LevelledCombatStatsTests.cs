using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>ARC-COMBAT-5590 (one stat getter, 0x4B0490; the maxima 0x43D5A0 and 0x45D670; the level step 0x4A6CB0 writes no damage): a levelled follower fights and lives by the stats, points and level of its saved sheet. Invented numbers.</summary>
[TestClass]
public sealed class LevelledCombatStatsTests
{
    private const string Friend = "oid:friend";

    // The recruit: every stat 8, level 1, adjustment 2 and no points: 4 × 0 + 2 + 8 + 2 × (8 + 1) + 4 = 32 hit points, 30 fatigue.
    private static readonly SessionCritterCombat Recruit = SessionCritterCombat.From(Friend, AttackStateTests.Npc([8, 8, 8, 8, 8, 8, 8, 8, .. new int[9], 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0],
        critterFlags: 0, hpAdjustment: 2)).Combat!;

    // Bought: strength 14, dexterity 13, constitution 9, willpower 10, three hit points, two fatigue points, level 10.
    private static readonly AdvancementSheet Bought = new(CharacterRace.Human, false, [14, 13, 9, 8, 8, 8, 10, 8], 3, 0, 10, 0, [.. new int[12]], [.. new int[4]], [.. new int[16]], [.. new int[8]], 3, 2, 2, 0);
    private const int RecruitHitPoints = 32, RecruitFatigue = 30, BoughtHitPoints = 4 * 3 + 2 + 10 + 2 * (14 + 10) + 4, BoughtFatigue = 4 * 2 + 2 * (10 + 9) + 10 + 4;

    private static readonly SessionEffectDefinition Strong = new(120, [new(EffectAttributeKind.Stat, (int)CharacterStat.Strength, EffectChangeOperator.Add, 2)]);

    // The scheme write stores the record as given.
    private static void Level(GameSessionOwner owner, AdvancementSheet sheet) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetAutoLevelScheme(owner.Version, SessionSchemeTarget.ForNpc(new(Friend, sheet, 0)), 5).Disposition);

    private static LifeStatus Life(GameSessionOwner owner, SessionCritterCombat build) => owner.QueryLife(build.Target).View!.Status;

    [TestMethod]
    public void The_fight_reads_the_stats_the_sheet_shows()
    {
        using var owner = Create();
        Level(owner, Bought);
        var levelled = owner.Levelled(Recruit);
        for (var stat = CharacterStat.Strength; stat <= CharacterStat.TechPoints; stat++)
            Assert.AreEqual(AutoLevelRules.EffectiveStat(Bought, AdvancementModifiers.None, stat), levelled.EffectiveStat(stat, LifeState.Unharmed), stat.ToString());
        foreach (var stat in new[] { CharacterStat.CarryWeight, CharacterStat.DamageBonus, CharacterStat.AcAdjustment, CharacterStat.Speed, CharacterStat.HealRate, CharacterStat.PoisonRecovery, CharacterStat.MagickTechAptitude })
            Assert.AreEqual(AutoLevelRules.DerivedStat(Bought, AdvancementModifiers.None, stat), levelled.EffectiveStat(stat, LifeState.Unharmed), stat.ToString());

        var before = Recruit.AttackValues(Life(owner, Recruit), LifeState.Unharmed, CombatAnomalyProfile.Original);
        var after = levelled.AttackValues(Life(owner, Recruit), LifeState.Unharmed, CombatAnomalyProfile.Original);
        Assert.AreEqual((8, 14), (before.Combatant.Strength, after.Combatant.Strength), "the weapon's strength test");
        Assert.IsTrue(after.Combatant.DamageBonus > before.Combatant.DamageBonus, "the bought strength hits harder");
        Assert.IsTrue(after.Speed > before.Speed, "the bought dexterity is faster");
        Assert.IsTrue(after.Combatant.ArmorClass > before.Combatant.ArmorClass, "and harder to hit");
        Assert.AreSame(levelled, owner.Levelled(Recruit), "kept until the record changes");
    }

    [TestMethod]
    public void The_effect_list_lies_over_the_bought_stats_once()
    {
        using var owner = Create();
        Level(owner, Bought);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddNpcEffect(owner.Version, Recruit.Target, Strong, EffectCause.Spell).Disposition);
        Assert.AreEqual(16, owner.Levelled(Recruit).EffectiveStat(CharacterStat.Strength, LifeState.Unharmed));
        Assert.AreEqual(16, owner.Levelled(owner.Levelled(Recruit)).EffectiveStat(CharacterStat.Strength, LifeState.Unharmed));
        Assert.AreEqual(BoughtHitPoints + 4, Life(owner, Recruit).MaxHitPoints);
        Assert.AreEqual(BoughtHitPoints + 4, Life(owner, owner.Levelled(Recruit)).MaxHitPoints);
    }

    [TestMethod]
    public void The_maxima_count_the_points_and_the_level_once_whoever_asks()
    {
        using var owner = Create();
        Assert.AreEqual((RecruitHitPoints, RecruitFatigue), (Life(owner, Recruit).MaxHitPoints, Life(owner, Recruit).MaxFatigue));
        Level(owner, Bought);
        var levelled = owner.Levelled(Recruit);
        // The map data's facts, the levelled build's and those of the build laid again end the same.
        foreach (var build in new[] { Recruit, owner.WithNpcSheet(Recruit), levelled, owner.Levelled(levelled) })
            Assert.AreEqual((BoughtHitPoints, BoughtFatigue), (Life(owner, build).MaxHitPoints, Life(owner, build).MaxFatigue));
        Assert.AreEqual((BoughtHitPoints, BoughtFatigue, 10), (LifeRules.MaxHitPoints(levelled.Facts, 0), LifeRules.MaxFatigue(levelled.Facts), levelled.Facts.Level));

        // A changed record is read at once, and the stamp of the kept dead test moves with it.
        var stamp = owner.QueryNpcLifeStamp(Friend);
        Assert.AreEqual(stamp, owner.QueryNpcLifeStamp(Friend));
        Level2(owner);
        Assert.AreNotEqual(stamp, owner.QueryNpcLifeStamp(Friend));
        Assert.AreEqual(BoughtHitPoints + 2, Life(owner, Recruit).MaxHitPoints);

        static void Level2(GameSessionOwner owner) =>
            Assert.AreEqual(GameSessionDisposition.Changed, owner.WriteNpcAdvancementStat(owner.Version, new(1), Friend, 17, 11).Disposition);
    }

    /// <summary>A save holds damage, not current health, and a level step writes none: a full follower is full under the higher maxima, a hurt one keeps its damage, a dead one stays dead.</summary>
    [TestMethod]
    [DataRow(0, false)]
    [DataRow(12, false)]
    [DataRow(RecruitHitPoints + 5, true)]
    public void A_save_from_before_keeps_its_damage_under_the_higher_maxima(int damage, bool dead)
    {
        using var owner = Create();
        if (damage > 0)
            Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyDamage(owner.Version, Recruit.Target, new LifeDamage { HitPoints = damage }).Disposition);
        Assert.AreEqual(dead, Life(owner, Recruit).IsDead);
        Level(owner, Bought);
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var restored = Restore(Decode(text), RestoreOptions());
        // A dead one's body timer takes a new sequence number at a load, whatever its sheet.
        if (!dead) Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()), "the load changes no saved value");
        var life = Life(restored, Recruit);
        Assert.AreEqual((dead, BoughtHitPoints), (life.IsDead, life.MaxHitPoints));
        if (!dead) Assert.AreEqual(BoughtHitPoints - damage, life.HitPoints);
    }
}
