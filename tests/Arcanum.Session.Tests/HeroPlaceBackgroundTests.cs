using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// The backgrounds of the place (62 to 68) reach every reader of the hero's stats, and what the change of a maximum does to a wounded or tired hero in the two rule modes. A half-elf with every stat at 8:
/// strength 8, dexterity 9, willpower 8, maximum hit points 30, maximum fatigue 28.
/// </summary>
[TestClass]
public sealed class HeroPlaceBackgroundTests
{
    private static readonly SessionHeroGround Outdoors = new(0, OutdoorTile: true), Indoors = new(0);

    private static GameSessionOwner Owner(int background, int[]? stats = null, SessionHeroAdvancement? advancement = null)
    {
        var hero = HalfElf(stats ?? [8, 8, 8, 8, 8, 8, 8, 8, 0, 0]) with { Background = background };
        return GameSessionOwner.Create(Descriptor() with { Hero = advancement is null ? hero : hero with { Advancement = advancement } }).Owner!;
    }

    private static LifeStatus Life(GameSessionOwner owner) => owner.QueryHeroLife()!.Status;

    private static LifeOutcome Hit(GameSessionOwner owner, int hitPoints = 0, int fatigue = 0) =>
        owner.ApplyDamage(owner.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = hitPoints, Fatigue = fatigue }).Outcome!;

    [TestMethod]
    public void Background_66_counts_in_the_fight_and_in_the_maxima_outdoors()
    {
        using var owner = Owner(66, [8, 14, 8, 8, 8, 8, 8, 8, 0, 0]);
        owner.HeroGround = () => Indoors;
        var inside = owner.QueryHeroAttack()!;
        var insideDoll = owner.QueryHeroDollRatings(_ => true)!;
        Assert.AreEqual((8, -1), (inside.Combatant.Strength, inside.Combatant.DamageBonus));
        Assert.AreEqual((30, 28), (Life(owner).MaxHitPoints, Life(owner).MaxFatigue));

        owner.HeroGround = () => Outdoors;
        var outside = owner.QueryHeroAttack()!;
        Assert.AreEqual((10, 0), (outside.Combatant.Strength, outside.Combatant.DamageBonus));
        Assert.AreEqual(inside.Combatant.ArmorClass - 2, outside.Combatant.ArmorClass, "two points of dexterity");
        Assert.AreEqual(insideDoll.Detail!.ArmorClass - 2, owner.QueryHeroDollRatings(_ => true)!.Detail!.ArmorClass, "the doll shows what the attack reads");
        Assert.AreEqual((32, 26), (Life(owner).MaxHitPoints, Life(owner).MaxFatigue));
        Assert.AreEqual((32, 26), (Life(owner).HitPoints, Life(owner).Fatigue), "an unharmed hero is whole in every place");
    }

    [TestMethod]
    public void Background_66_caps_a_skill_by_the_key_stat_of_the_place()
    {
        using var owner = Owner(66, advancement: SessionHeroAdvancement.None with { BasicSkills = SessionHeroAdvancement.None.BasicSkills.SetItem((int)Skill.Melee, 5) });
        owner.HeroGround = () => Indoors;
        var inside = owner.QueryHeroSkills()![Skill.Melee].Level;
        owner.HeroGround = () => Outdoors;
        Assert.IsTrue(owner.QueryHeroSkills()![Skill.Melee].Level < inside, "dexterity 7 caps lower than 9");
    }

    [TestMethod]
    public void Background_66_changes_the_intelligence_of_a_dialog_and_of_a_degree()
    {
        var minimum = AutoLevelRules.DegreeMinimumIntelligence(2);
        using var owner = Owner(66, [8, 8, 8, 8, minimum - 1, 8, 8, 8, 0, 0], SessionHeroAdvancement.None with { TechDegrees = SessionHeroAdvancement.None.TechDegrees.SetItem(0, 2) });
        owner.HeroGround = () => Indoors;
        Assert.AreEqual(minimum + 1, owner.QueryHeroDialogFacts()!.Intelligence);
        Assert.AreEqual(2, owner.QueryHeroTechnology()!.Value[0].CountingDegree);
        owner.HeroGround = () => Outdoors;
        Assert.AreEqual(minimum - 3, owner.QueryHeroDialogFacts()!.Intelligence);
        Assert.IsTrue(owner.QueryHeroTechnology()!.Value[0].CountingDegree < 2);
    }

    [TestMethod]
    public void Background_66_changes_the_willpower_a_spell_is_bought_with()
    {
        var needed = AutoLevelRules.DefaultSpellWillpower[0];
        using var owner = Owner(66, [8, 8, 8, 8, 8, 8, needed, 8, 0, 0]);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.OpenHeroEditor().Disposition);
        owner.HeroGround = () => Outdoors;
        Assert.IsFalse(owner.QueryHeroPoint(AdvancementTrack.College, 0, spend: true)!.Changed, "willpower is two short");
        owner.HeroGround = () => Indoors;
        Assert.IsTrue(owner.QueryHeroPoint(AdvancementTrack.College, 0, spend: true)!.Changed);
    }

    [TestMethod]
    [DataRow(67), DataRow(68)]
    public void Water_and_darkness_do_what_the_open_air_does(int background)
    {
        using var owner = Owner(background);
        owner.HeroGround = () => Outdoors with { WaterTile = true };
        owner.HeroLight = () => 100;
        Assert.AreEqual((32, 26), (Life(owner).MaxHitPoints, Life(owner).MaxFatigue));
        owner.HeroGround = () => Outdoors;
        owner.HeroLight = () => 200;
        Assert.AreEqual((30, 28), (Life(owner).MaxHitPoints, Life(owner).MaxFatigue));
    }

    [TestMethod]
    public void The_light_may_ask_for_the_heros_own_lamp()
    {
        using var owner = Owner(68);
        var asked = 0;
        owner.HeroLight = () => { asked++; return owner.QueryHeroLight() == LightEmission.None && owner.QueryHeroLife() is not null ? 100 : 200; };
        Assert.AreEqual(10, owner.QueryHeroStats()!.GetEffective(CharacterStat.Strength));
        Assert.AreEqual(1, asked, "the lamp's own read of the stats asks no light");
        Assert.AreEqual(32, Life(owner).MaxHitPoints);
    }

    [TestMethod]
    public void In_Steamwoven_a_door_never_kills_and_never_heals()
    {
        using var owner = Owner(66);
        owner.HeroGround = () => Outdoors;
        Hit(owner, hitPoints: 31);
        for (var step = 0; step < 3; step++)
        {
            owner.HeroGround = () => Indoors;
            Assert.AreEqual((1, false), (Life(owner).HitPoints, Life(owner).IsDead), "the house alone takes him to -1; he keeps 1");
            owner.HeroGround = () => Outdoors;
            Assert.AreEqual(1, Life(owner).HitPoints, "nothing healed by walking in and out");
        }
        owner.HeroGround = () => Indoors;
        Assert.IsTrue(Hit(owner, hitPoints: 1).Events.HasFlag(LifeEvents.Died), "a hit that takes something kills him at 1");
        owner.HeroGround = () => Outdoors;
        Assert.IsTrue(Life(owner).IsDead, "the death holds in every place");
    }

    [TestMethod]
    public void In_Steamwoven_a_door_never_makes_him_faint_and_a_faint_holds_in_every_place()
    {
        using var owner = Owner(66);
        owner.HeroGround = () => Indoors;
        Hit(owner, fatigue: 27);
        owner.HeroGround = () => Outdoors;
        Assert.AreEqual((1, false), (Life(owner).Fatigue, Life(owner).IsUnconscious), "the open air alone takes him to -1");
        Assert.IsTrue(Hit(owner, fatigue: 1).Events.HasFlag(LifeEvents.LostConsciousness));
        owner.HeroGround = () => Indoors;
        Assert.IsTrue(Life(owner).IsUnconscious);
    }

    [TestMethod]
    public void In_the_Original_the_place_alone_takes_him_to_0_and_nothing_processes_it()
    {
        using var owner = Owner(66);
        owner.SelectRules(RuleMode.Original);
        owner.HeroGround = () => Outdoors;
        Hit(owner, hitPoints: 31);
        owner.HeroGround = () => Indoors;
        Assert.AreEqual((-1, true, true), (Life(owner).HitPoints, Life(owner).IsDead, Life(owner).DeadOnlyHere));
        Assert.IsNull(owner.QueryHeroLife()!.Record.DeathTimeMs);
        Assert.IsTrue(Hit(owner, hitPoints: 5).Events.HasFlag(LifeEvents.AlreadyDead), "the damage step returns early (0x4B4390)");
        owner.HeroGround = () => default;
        Assert.IsFalse(Life(owner).IsDead, "a place the host does not know yet kills nobody");
        owner.HeroGround = () => Outdoors;
        Assert.AreEqual((1, false, false), (Life(owner).HitPoints, Life(owner).IsDead, Life(owner).DeadOnlyHere));
        Hit(owner, hitPoints: 1);
        Assert.AreEqual((true, false), (Life(owner).IsDead, Life(owner).DeadOnlyHere), "a killed hero is dead everywhere");
    }

    [TestMethod]
    public void A_hero_without_such_a_background_pays_nothing_and_keeps_his_numbers()
    {
        using var owner = Owner(0);
        owner.HeroGround = () => Indoors;
        var inside = (Life(owner), owner.QueryHeroAttack()!.Combatant.ArmorClass);
        owner.HeroGround = () => Outdoors;
        Assert.AreEqual(inside, (Life(owner), owner.QueryHeroAttack()!.Combatant.ArmorClass));
    }
}
