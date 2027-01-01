using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>The roll of a walker on an icy tile (<see cref="IceSlipRules"/>) with the session's facts and random numbers; the caller has asked the ground and starts the fall.</summary>
public static class AreaIceSlips
{
    /// <summary>The label of the roll in the session's random sequence.</summary>
    public const string RollLabel = "walk.IceSlip";

    /// <summary>Whether the hero slips; false without a hero.</summary>
    public static bool Hero(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var flags = session.QueryObjectFlags(SessionSpellCaster.Hero);
        return session.QueryHeroStats() is { } stats && IceSlipRules.Slips(flags.Spell(0), flags.Critter2(0), stats.GetEffective(CharacterStat.Dexterity), () => Roll(session));
    }

    /// <summary>Whether a companion or an NPC slips; <paramref name="build"/> is its combat values under its effects, <paramref name="storedFlags2"/> the critter flags 2 of its data.</summary>
    public static bool Npc(GameSessionOwner session, SessionCritterCombat build, uint storedFlags2)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(build);
        return session.QueryLife(build.Target).View?.Record.State is { } state && IceSlipRules.Slips(session.QuerySpellFlags(build),
            session.QueryObjectFlags(build.Target.Entity!).Critter2(unchecked((int)storedFlags2)), build.EffectiveStat(CharacterStat.Dexterity, state), () => Roll(session));
    }

    // A generator at its last draw gives no number: nobody slips.
    private static int Roll(GameSessionOwner session) => session.Roll(RollLabel, 1, IceSlipRules.RollMaximum).Roll?.Value ?? 0;
}
