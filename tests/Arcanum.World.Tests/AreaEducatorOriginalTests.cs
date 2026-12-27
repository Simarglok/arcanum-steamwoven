using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in check on the installed original (DAT_ROOT): Virgil's own fields and effects learn from an Educator hero who is a master of every skill. Only tiers are printed, never original text.</summary>
[TestClass]
public sealed class AreaEducatorOriginalTests
{
    [TestMethod, TestCategory("RealData")]
    public void Virgil_learns_from_an_educator_what_his_skill_levels_allow()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) throw new AssertInconclusiveException("DAT_ROOT is required; this is not a synthetic pass.");
        string P(string relative) => Path.Combine(root, relative);
        var load = AreaStartingHero.Load(P("modules/Arcanum.dat"), AreaStartingHero.Premade[0]);
        Assert.AreEqual(AreaHeroStatus.Ready, load.Status, load.Detail);
        using var data = AreaOriginalValidator.OpenFiles(P("modules/Arcanum.dat"), P("arcanum1.dat"), P("arcanum2.dat"), P("modules/Arcanum/maps/qrmvs-420-1zjcnpgn"), P("data/proto"));
        var virgil = CombatFieldReader.ReadArea(data.LoadStrict()).Objects!.Single(o => o.Fields.Object.Prototype == 17102 && o.Fields.Npc?.AiData == 5).Fields;
        var input = AreaAdvancement.Npc("virgil", virgil, load.Effects!)!.Value;
        const int Master = 3 << 6;
        var hero = load.Definition! with { Background = EducatorRules.Background, Advancement = load.Definition.Advancement! with { BasicSkills = [.. Enumerable.Repeat(Master, 12)], TechSkills = [.. Enumerable.Repeat(Master, 4)] } };
        using var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, load with { Definition = hero }).Owner!;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, "virgil").Disposition);
        var before = session.QueryNpcSkills(input.Loaded, input.Modifiers);
        var lessons = AreaEducator.Teach(session, _ => input);
        var after = session.QueryNpcSkills(input.Loaded, input.Modifiers);
        foreach (var skill in after.All)
        {
            var reach = skill.Level >= SkillRules.MinimumLevel(SkillTraining.Expert) ? SkillTraining.Expert : skill.Level >= 1 ? SkillTraining.Apprentice : SkillTraining.None;
            Assert.AreEqual((SkillTraining)Math.Max((int)before[skill.Skill].Training, (int)reach), skill.Training, $"{skill.Skill} level {skill.Level}");
        }
        Assert.AreEqual(1, lessons.Count, "the installed Virgil has something to learn");
        Console.WriteLine(string.Join(", ", after.All.Select(s => $"{s.Skill} {s.Level}: {before[s.Skill].Training} -> {s.Training}")));
    }
}
