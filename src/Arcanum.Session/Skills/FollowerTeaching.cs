using System.Collections.Immutable;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>One follower's lesson from an Educator hero: <see cref="Skills"/> are the skills whose training rose, <see cref="Record"/> the follower's advancement after it (null when refused).</summary>
public sealed record SessionTeachingResult(GameSessionDisposition Disposition, GameSessionFailure Failure, ImmutableArray<Skill> Skills, SessionNpcAdvancement? Record, GameSessionVersion Version);

/// <summary>The Educator hero's teaching of one follower (<see cref="EducatorRules"/>). What was learned is written into the follower's saved advancement record, so it stays when the follower leaves.</summary>
internal static class FollowerTeaching
{
    /// <param name="teacher">The hero's skills; null when the hero is no Educator or there is none.</param>
    internal static SessionTeachingResult Teach(SessionCore core, FollowerArrays followers, AdvancementDomain advancement, int maxRecords, SessionSkills? teacher,
        GameSessionVersion expected, SessionNpcAdvancement loaded, AdvancementModifiers modifiers)
    {
        SessionTeachingResult Reject(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, [], null, core.Version);
        if (!AdvancementDomain.Valid(loaded) || !AutoLevelRules.IsValid(modifiers)) return Reject(GameSessionFailure.InvalidAdvancement);
        if (!followers.Hero.Contains(loaded.Entity)) return Reject(GameSessionFailure.NotInParty);
        if (!core.IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        var record = advancement.SavedOver(loaded);
        var (basic, tech, learned) = (record.Sheet.BasicSkills, record.Sheet.TechSkills, ImmutableArray.CreateBuilder<Skill>());
        if (teacher is not null)
            foreach (var now in SessionSkills.Of(record.Sheet, modifiers).All)
            {
                var stored = EducatorRules.Teach(now.Skill, teacher[now.Skill].Training, now.Training, now.Stored, now.Level);
                if (stored == now.Stored) continue;
                learned.Add(now.Skill);
                var index = SkillRules.FamilyIndex(now.Skill);
                if (SkillRules.IsTech(now.Skill)) tech = tech.SetItem(index, stored);
                else basic = basic.SetItem(index, stored);
            }
        if (learned.Count == 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, [], record, core.Version);
        if (!advancement.Npcs.ContainsKey(record.Entity) && advancement.Npcs.Count >= maxRecords) return Reject(GameSessionFailure.BudgetExceeded);
        if (core.Revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        record = record with { Sheet = record.Sheet with { BasicSkills = basic, TechSkills = tech } };
        advancement.Advance(record);
        core.Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, learned.ToImmutable(), record, core.Version);
    }
}
