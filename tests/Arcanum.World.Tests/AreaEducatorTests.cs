using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>When an Educator hero teaches (0x4C2950, ledger SR11): with a training a dialog gives it and with a new level. Joining alone teaches nothing.</summary>
[TestClass]
public sealed class AreaEducatorTests
{
    private const string Pupil = "pupil", Waiting = "waiting";

    private static GameSessionOwner Session(SkillTraining melee, int runtimeMap = 1, int background = EducatorRules.Background)
    {
        var basic = new int[12];
        basic[(int)Skill.Melee] = 5 | (int)melee << 6;
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 20, 8, 8, 8, 8, 8, 8, 0, 0], 1, 0, 0, null, null, 385, [],
            Advancement: SessionHeroAdvancement.None with { BasicSkills = [.. basic] }, Background: background);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic") { AutoLevel = AreaAdvancementTests.Rules() };
        var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), runtimeMap, load).Owner!;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Pupil).Disposition);
        return session;
    }

    // Melee 3 points: level 12 under dexterity 20. Scheme 0 buys nothing.
    private static (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)? Sheet(string entity)
    {
        var basic = new int[12];
        basic[(int)Skill.Melee] = 3;
        return (new(entity, new(CharacterRace.Human, false, [.. Enumerable.Repeat(20, 8)], 0, 0, 1, 0, [.. basic], [.. new int[4]], [.. new int[16]], [.. new int[8]], 0, 0, 0, 0), 0), AdvancementModifiers.None);
    }

    private static SkillTraining Melee(GameSessionOwner session, string entity = Pupil) => session.QueryNpcSkills(Sheet(entity)!.Value.Loaded, AdvancementModifiers.None)[Skill.Melee].Training;

    [TestMethod]
    [DataRow(EducatorRules.Background, SkillTraining.Expert)]
    [DataRow(0, SkillTraining.None)]
    public void ANewLevelOfTheHeroTeachesItsFollowers(int background, SkillTraining expected)
    {
        using var session = Session(SkillTraining.Master, background: background);
        Assert.AreEqual(SkillTraining.None, Melee(session), "joining teaches nothing");
        AreaAdvancement.LevelFollowers(session, new(2100, 0, 0, null), Sheet, _ => new(false, null));
        Assert.AreEqual(SkillTraining.None, Melee(session), "an award without a level teaches nothing");
        AreaAdvancement.LevelFollowers(session, new(2100, 1, 1, new(1, 2)), Sheet, _ => new(false, null));
        Assert.AreEqual(expected, Melee(session));
        Assert.AreEqual(2, session.QueryNpcAdvancement(Pupil)!.Sheet.Level, "the follower's own level step stands");
    }

    [TestMethod]
    public void ADeadPupilLearnsNothingUntilItIsRaised()
    {
        using var session = Session(SkillTraining.Master);
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(Pupil, new LifeFacts(), default)).Disposition);
        Assert.AreEqual(0, AreaEducator.Teach(session, Sheet).Count);
        var loaded = Sheet(Pupil)!.Value;
        Assert.AreEqual(GameSessionFailure.NotInParty, session.TeachFollower(session.Version, loaded.Loaded, loaded.Modifiers).Failure);
        Assert.AreEqual(SkillTraining.None, Melee(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.Heal(session.Version, SessionLifeTarget.Critter(Pupil, new LifeFacts(), default), new LifeHeal { Full = true, Resurrect = true }).Disposition);
        Assert.AreEqual(1, AreaEducator.Teach(session, Sheet).Count);
        Assert.AreEqual(SkillTraining.Expert, Melee(session));
    }

    [TestMethod]
    [DataRow("TR 2 3", SkillTraining.Expert)]
    [DataRow("TR 2 2", SkillTraining.Apprentice)]
    [DataRow("TR 0 1", SkillTraining.None)]
    public void ATrainingTheDialogGivesTheHeroTeachesItsFollowersAtOnce(string action, SkillTraining expected)
    {
        var session = Session(SkillTraining.Expert, runtimeMap: 1);
        using var f = AreaReactionConversationTests.Fixture.Create("{1}{Hello.}{}{}{}{}{" + action + "}{2}{Bye.}{}{1}{}{0}{}", shared: session, npcSheet: Sheet);
        Assert.AreEqual(AreaConversationStartStatus.Started, f.Host.Begin(f.Speaker).Status);
        Assert.AreEqual(expected, Melee(session));
        Assert.AreEqual(expected != SkillTraining.None, session.QueryNpcAdvancement(Pupil) is not null);
    }
}
