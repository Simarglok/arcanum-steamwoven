using System.Collections.Immutable;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// An Educator hero teaches its followers (0x4C2950, ledger SR11). The hero is a master of melee and repair, an expert of dodge and an apprentice of heal; the follower's points are invented.
[TestClass]
public sealed class FollowerTeachingTests
{
    private const string Pupil = "pupil";

    private static int Stored(int points, SkillTraining training = SkillTraining.None) => points | (int)training << 6;

    private static GameSessionOwner Owner(int background = EducatorRules.Background, bool joined = true)
    {
        var basic = new int[12];
        basic[(int)Skill.Melee] = Stored(5, SkillTraining.Master);
        basic[(int)Skill.Dodge] = Stored(3, SkillTraining.Expert);
        basic[(int)Skill.Heal] = Stored(1, SkillTraining.Apprentice);
        var hero = HalfElf() with { Background = background, Advancement = SessionHeroAdvancement.None with { BasicSkills = [.. basic], TechSkills = [Stored(5, SkillTraining.Master), 0, 0, 0] } };
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = hero }).Owner!;
        if (joined) Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Pupil).Disposition);
        return owner;
    }

    // Every primary stat 20, so no key stat caps a level: four per point.
    private static SessionNpcAdvancement Follower(int melee, int dodge = 0, int heal = 0, int repair = 0, bool monstrous = false)
    {
        var basic = new int[12];
        (basic[(int)Skill.Melee], basic[(int)Skill.Dodge], basic[(int)Skill.Heal]) = (melee, dodge, heal);
        return new(Pupil, new(CharacterRace.Human, monstrous, [.. Enumerable.Repeat(20, 8)], 0, 0, 1, 0, [.. basic], [repair, 0, 0, 0], [.. new int[16]], [.. new int[8]], 0, 0, 0, 0), 0);
    }

    private static SkillTraining Training(GameSessionOwner owner, SessionNpcAdvancement loaded, Skill skill) => owner.QueryNpcSkills(loaded, AdvancementModifiers.None)[skill].Training;

    [TestMethod]
    public void AFollowerRisesToOneTierBelowTheHero()
    {
        using var owner = Owner();
        var pupil = Follower(melee: 3, dodge: 5, heal: 5, repair: Stored(5, SkillTraining.Apprentice));
        var before = owner.Version.Revision;
        var lesson = owner.TeachFollower(owner.Version, pupil, AdvancementModifiers.None);
        Assert.AreEqual(GameSessionDisposition.Changed, lesson.Disposition);
        CollectionAssert.AreEqual(new[] { Skill.Dodge, Skill.Melee, Skill.Repair }, lesson.Skills.ToArray());
        Assert.AreEqual((SkillTraining.Expert, SkillTraining.Apprentice, SkillTraining.Expert, SkillTraining.None),
            (Training(owner, pupil, Skill.Melee), Training(owner, pupil, Skill.Dodge), Training(owner, pupil, Skill.Repair), Training(owner, pupil, Skill.Heal)), "an apprentice teaches nothing");
        Assert.AreEqual(3, SkillRules.Points(lesson.Record!.Sheet.BasicSkills[(int)Skill.Melee]), "the points stay");
        Assert.AreEqual(before + 1, owner.Version.Revision);
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.TeachFollower(owner.Version, pupil, AdvancementModifiers.None).Disposition, "nothing is left to learn");
        Assert.AreEqual(before + 1, owner.Version.Revision);
    }

    [TestMethod]
    [DataRow(0, SkillTraining.None)]
    [DataRow(1, SkillTraining.Apprentice)]
    [DataRow(2, SkillTraining.Apprentice)]
    [DataRow(3, SkillTraining.Expert)]
    public void AFollowerLearnsOnlyWhatItsOwnSkillAllows(int points, SkillTraining expected)
    {
        using var owner = Owner();
        owner.TeachFollower(owner.Version, Follower(points), AdvancementModifiers.None);
        Assert.AreEqual(expected, Training(owner, Follower(points), Skill.Melee), "a tier needs the levels 1 and 9");
    }

    [TestMethod]
    public void TheEffectsNowCountForTheLevelAFollowerNeeds()
    {
        using var owner = Owner();
        var boosted = AdvancementModifiers.None with { BasicSkills = [new((int)Skill.Melee, StatModifierOperator.Add, 1)] };
        owner.TeachFollower(owner.Version, Follower(2), boosted);
        Assert.AreEqual(SkillTraining.Expert, Training(owner, Follower(2), Skill.Melee), "8 + 1 reaches 9");
    }

    [TestMethod]
    public void NothingIsLoweredAndAMonstrousFollowersMeleeTierStaysItsLevels()
    {
        using var owner = Owner();
        var master = Follower(Stored(5, SkillTraining.Master), dodge: Stored(5, SkillTraining.Expert));
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.TeachFollower(owner.Version, master, AdvancementModifiers.None).Disposition);
        // A monstrous follower's melee is level 20, so the setter writes both tiers; what it fights with still comes from its character level (none at level 1).
        var beast = owner.TeachFollower(owner.Version, Follower(0, monstrous: true), AdvancementModifiers.None);
        Assert.AreEqual(Stored(0, SkillTraining.Expert), beast.Record!.Sheet.BasicSkills[(int)Skill.Melee]);
        Assert.AreEqual(SkillTraining.None, Training(owner, Follower(0, monstrous: true), Skill.Melee));
    }

    [TestMethod]
    public void WhatWasLearnedStaysInTheSaveAndAfterTheFollowerLeaves()
    {
        using var owner = Owner();
        owner.TeachFollower(owner.Version, Follower(3), AdvancementModifiers.None);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(SkillTraining.Expert, Training(restored, Follower(3), Skill.Melee));
        Assert.AreEqual(GameSessionDisposition.Changed, restored.LeaveParty(restored.Version, Pupil, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual(SkillTraining.Expert, Training(restored, Follower(3), Skill.Melee));
        Assert.AreEqual(GameSessionFailure.NotInParty, restored.TeachFollower(restored.Version, Follower(3), AdvancementModifiers.None).Failure);
    }

    [TestMethod]
    public void OnlyAnEducatorTeachesAndOnlyItsOwnFollowers()
    {
        using var other = Owner(background: 50);
        Assert.AreEqual(GameSessionDisposition.NoChange, other.TeachFollower(other.Version, Follower(3), AdvancementModifiers.None).Disposition);
        Assert.IsNull(other.QueryNpcAdvancement(Pupil));
        using var alone = Owner(joined: false);
        Assert.AreEqual(GameSessionFailure.NotInParty, alone.TeachFollower(alone.Version, Follower(3), AdvancementModifiers.None).Failure);
        using var owner = Owner();
        Assert.AreEqual(GameSessionFailure.InvalidAdvancement, owner.TeachFollower(owner.Version, Follower(3) with { AutoLevelScheme = -1 }, AdvancementModifiers.None).Failure);
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.TeachFollower(new(owner.Identity, owner.Version.Revision - 1), Follower(3), AdvancementModifiers.None).Failure);
    }
}
