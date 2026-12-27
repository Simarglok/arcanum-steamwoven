using Arcanum.Simulation.Combat;

namespace Arcanum.Simulation.Skills;

/// <summary>What the Educator background teaches: a follower's training rises to one tier below its leader's, in the skills in which the leader is an expert or a master.</summary>
public static class EducatorRules
{
    /// <summary>The background's number in <c>rules\backgrnd.mes</c>.</summary>
    public const int Background = 51;

    /// <summary>
    /// The follower's stored skill value after the teaching. From the tier the follower has now (<paramref name="current"/>, a monstrous one's melee tier included) each next tier below
    /// <paramref name="teacher"/> is set through <see cref="SkillRules.SetTraining"/>, which refuses one whose minimum <paramref name="level"/> the follower does not reach. Nothing is lowered, except the stored melee tier of a monstrous follower, which no reader uses.
    /// Who teaches whom (a PC of this background, its direct followers) and when (after each training the PC's setter accepts and after its level rises) is the caller's.
    /// </summary>
    [OriginalFunction(0x4C2950, OriginalFunctionScope.Partial)]
    public static int Teach(Skill skill, SkillTraining teacher, SkillTraining current, int stored, int level)
    {
        if (teacher < SkillTraining.Expert) return stored;
        for (var tier = current + 1; tier < teacher; tier++)
            if (SkillRules.SetTraining(skill, stored, tier, level) is { Status: SkillChangeStatus.Changed } change) stored = change.Stored;
        return stored;
    }
}
