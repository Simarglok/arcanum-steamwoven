using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

/// <summary>When an Educator hero teaches: the host calls it after each training the hero's setter accepts and after the hero's level rose and its followers levelled.</summary>
public static class AreaEducator
{
    /// <summary>
    /// Teaches every direct follower of an Educator hero (<see cref="GameSessionOwner.TeachFollower"/>), in the order of the follower array, a dead one included, as the original has no death test here. A follower
    /// told to wait is not in the array and learns at the next lesson after it is back. One whose sheet <paramref name="npc"/> cannot read now is passed over. Returns the lessons that taught something.
    /// </summary>
    public static IReadOnlyList<SessionTeachingResult> Teach(GameSessionOwner session, Func<string, (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)?>? npc)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (npc is null || session.QueryHeroBackground() != EducatorRules.Background) return [];
        var taught = new List<SessionTeachingResult>();
        foreach (var follower in session.QueryParty().Followers)
            if (npc(follower.Entity) is { } input && session.TeachFollower(session.Version, input.Loaded, input.Modifiers) is { Disposition: GameSessionDisposition.Changed } lesson) taught.Add(lesson);
        return taught.AsReadOnly();
    }
}
