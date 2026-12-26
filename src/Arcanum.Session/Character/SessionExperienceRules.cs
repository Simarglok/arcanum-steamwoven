using System.Collections.ObjectModel;
using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Settings;

namespace Arcanum.Session;

/// <summary>
/// The experience data a session awards with (ARC-WORLD-030), built by the host from the data tables (Data
/// <c>ExperienceTables</c>): the level thresholds, the quest experience of each experience level (<c>rules\xp_quest.mes</c>;
/// a level without an entry gives 0) and each quest's experience level (<c>rules\gamequest.mes</c>; a quest without an entry
/// is level 1). Data, not state: never saved.
/// </summary>
public sealed class SessionExperienceRules
{
    private readonly ReadOnlyDictionary<int, int> _questExperience;
    private readonly ReadOnlyDictionary<int, int> _questLevels;
    private readonly ReadOnlyDictionary<int, int> _questAlignments;

    private SessionExperienceRules(ExperienceTable levels, Dictionary<int, int> questExperience, Dictionary<int, int> questLevels, Dictionary<int, int> questAlignments)
    {
        Levels = levels;
        _questExperience = new(questExperience);
        _questLevels = new(questLevels);
        _questAlignments = new(questAlignments);
    }

    public ExperienceTable Levels { get; }

    /// <summary>The rules, or null when a table is missing, a quest experience value is beyond
    /// <see cref="SessionExperienceLimits.MaxAward"/> or a quest level is listed for a number outside 1000..1999.</summary>
    public static SessionExperienceRules? Create(ExperienceTable? levels, IReadOnlyDictionary<int, int>? questExperience,
        IReadOnlyDictionary<int, int>? questLevels, IReadOnlyDictionary<int, int>? questAlignments = null)
    {
        if (levels is null || questExperience is null || questLevels is null) return null;
        var experience = questExperience.ToDictionary(pair => pair.Key, pair => pair.Value);
        var quests = questLevels.ToDictionary(pair => pair.Key, pair => pair.Value);
        if (experience.Values.Any(value => Math.Abs((long)value) > SessionExperienceLimits.MaxAward) ||
            quests.Keys.Any(quest => !SessionStoryLimits.IsQuest(quest))) return null;
        var alignments = (questAlignments ?? new Dictionary<int, int>()).ToDictionary(pair => pair.Key, pair => pair.Value);
        if (alignments.Keys.Any(quest => !SessionStoryLimits.IsQuest(quest)) || alignments.Values.Any(value => Math.Abs((long)value) > SessionExperienceLimits.MaxAward)) return null;
        return new(levels, experience, quests, alignments);
    }

    /// <summary>The experience of a quest experience level (0x4C53C0): its table value, 0 without an entry.</summary>
    [OriginalFunction(0x4C53C0, OriginalFunctionScope.Full)]
    public int QuestExperience(int experienceLevel) => _questExperience.GetValueOrDefault(experienceLevel);

    /// <summary>The experience of a quest experience level under the player's options, still at most <see cref="SessionExperienceLimits.MaxAward"/>.</summary>
    [AppliesRuleOption(nameof(RuleOptions.QuestExperience), nameof(QuestExperience))]
    public int TunedQuestExperience(int experienceLevel, RuleOptions options) =>
        Math.Clamp(ExperienceRules.TunedQuestAward(QuestExperience(experienceLevel), options), -SessionExperienceLimits.MaxAward, SessionExperienceLimits.MaxAward);

    /// <summary>ARC-SCRIPT-2956: the alignment change a quest's completion gives the PC (the second number of its <c>rules\gamequest.mes</c> entry), 0 without an entry.</summary>
    public int QuestAlignment(int quest) => _questAlignments.GetValueOrDefault(quest);

    /// <summary>A quest's experience level: its <c>rules\gamequest.mes</c> value, 1 without an entry.</summary>
    public int QuestLevel(int quest) => _questLevels.GetValueOrDefault(quest, 1);
}
