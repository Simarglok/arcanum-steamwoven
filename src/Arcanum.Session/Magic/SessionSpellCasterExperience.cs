using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

// ARC-DEV-295 (B39): the experience steps of the damage steps this host applies. The original runs them inside its damage function
// (0x4B4390, XP10) and the death notification (0x45DA20, XP9), so a spell's damage pays them like a weapon's: the pool share leaves the
// NPC's pool, the hero gets it when the damage source is the hero, and a kill pays a source the hero leads. A step with no source
// object (a map fire's burn, a script's damage) pays nothing.
public sealed partial class SessionSpellCaster
{
    private readonly List<SessionExperienceAward> _awards = [];

    /// <summary>
    /// The awards the damage steps of this host gave the hero since the last call, in order, for the host to show their level-up
    /// messages and to level the followers (as it does for a weapon's hit and kill awards); the list is emptied.
    /// </summary>
    public IReadOnlyList<SessionExperienceAward> TakeExperienceAwards()
    {
        var taken = _awards.ToArray();
        _awards.Clear();
        return taken;
    }

    // One applied life step on a victim: only for an NPC the map holds, and only with a source (the packet's +0x30: the run's other
    // object, else its parent; a trap's PC placer; a summoned fire's summoner).
    private void RecordDamageExperience(string victim, LifeOutcome outcome, int maxHitPoints, string? source, int run, bool deathStopped = false)
    {
        if (source is null || _map.Critter(victim)?.Combat is not { } npc) return;
        var by = source == Hero ? SessionCombatant.Hero : SessionCombatant.Critter(source);
        KeepDamageExperience(victim, _owner.RecordDamageExperience(_owner.Version, npc, outcome, maxHitPoints, by, deathStopped), run);
    }

    /// <summary>
    /// Queues and logs the awards of one damage step's experience call (<see cref="GameSessionOwner.RecordDamageExperience"/>) on <paramref name="victim"/> for the host (<see cref="TakeExperienceAwards"/>).
    /// ARC-MAGIC-5394: also the collision damage of a knockback, whose step the AI host applies (<paramref name="run"/> -1: no spell run applied it).
    /// </summary>
    public void KeepDamageExperience(string victim, SessionDamageExperience result, int run = -1)
    {
        ArgumentNullException.ThrowIfNull(victim);
        ArgumentNullException.ThrowIfNull(result);
        // A pool share already given stays queued and logged when the kill step is refused afterwards.
        foreach (var award in new[] { result.Hit, result.Kill })
        {
            if (award is null) continue;
            if (_awards.Count >= MaxPendingEntries) _awards.RemoveAt(0);
            _awards.Add(award);
        }
        if (result.Hit is not null || result.Kill is not null)
            _log.Add(new(SpellCastEventKind.ExperienceGiven, run, result.Hit?.Award ?? 0, victim, result.Kill?.Award ?? 0));
        if (result.Failure != GameSessionFailure.None) _log.Add(new(SpellCastEventKind.ExperienceNotSaved, run, (int)result.Failure, victim));
    }
}
