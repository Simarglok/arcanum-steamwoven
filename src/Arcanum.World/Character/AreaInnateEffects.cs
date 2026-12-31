using Arcanum.Data.Characters;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// Gives a session the rules of the innate effects (race 64 to 74, the woman's 330), which the session does not save: the hero's resistances, maxima and age read them,
/// and a spell that changes a race or gender adds them (<see cref="GameSessionOwner.AttachInnateEffects"/>).
/// </summary>
public static class AreaInnateEffects
{
    /// <summary>Attaches the rules <paramref name="effects"/> knows; without a source, or when the session refuses them, none. False only when it refused them.</summary>
    public static bool Attach(GameSessionOwner session, Func<int, EffectRule?>? effects)
    {
        ArgumentNullException.ThrowIfNull(session);
        var numbers = Enumerable.Range(GameSessionOwner.RaceEffectBase, 11).Append(GameSessionOwner.FemaleEffectNumber);
        try
        {
            session.AttachInnateEffects(effects is null ? null : numbers.Select(effects).OfType<EffectRule>().Select(SessionEffectDefinition.FromRule).ToArray());
            return true;
        }
        catch (ArgumentException)
        {
            session.AttachInnateEffects(null);
            return false;
        }
    }
}
