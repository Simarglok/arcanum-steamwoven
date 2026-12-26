using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-5458 (0x42EE90, ledger WP1 to WP5): the pace a critter walks, runs and sneaks at now, for the hero, a companion and an NPC alike: its effective Speed with everything the stat getter
/// adds (effects such as haste, slowing and overload, crippled legs, Tempus Fugit), the shrunk flag and the elemental body flags. Asked once per tile step, when the step is admitted; the step under way
/// keeps its pace. No answer (no hero, an NPC whose sheet does not read) is the middle rate.
/// </summary>
public static class WalkPaces
{
    /// <summary>The spell flags of Body of Air, Earth, Fire and Water: under any of them the walk plays its ART's own rate.</summary>
    public const int ElementalBodySpellFlags = 0x3C;

    public static GaitPace Hero(GameSessionOwner? session)
    {
        if (session?.QueryHeroLife() is not { } life) return GaitPace.Base;
        var state = life.Record.State;
        return session.QueryHeroStats(session.HeroStatContext(state.PoisonLevel, state.Conditions.HasFlag(LifeConditions.CrippledLegsBoth)))?.Snapshot is { } stats
            ? Of(stats.GetEffective(CharacterStat.Speed), session.QueryObjectFlags(SessionSpellCaster.Hero).Spell(0)) : GaitPace.Base;
    }

    public static GaitPace Npc(GameSessionOwner? session, AreaCombatHost? combat, string entity) =>
        session is null || combat?.Build(session, entity).Combat is not { } build ? GaitPace.Base : Npc(session, session.Levelled(build));

    /// <param name="build">The NPC's combat values under its effects (<see cref="GameSessionOwner.Levelled"/>, the build the AI host reads, so one kept build serves both).</param>
    public static GaitPace Npc(GameSessionOwner session, SessionCritterCombat build)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(build);
        return session.QueryLife(build.Target).View?.Record.State is { } state
            ? Of(build.EffectiveStat(CharacterStat.Speed, state), session.QuerySpellFlags(build)) : GaitPace.Base;
    }

    private static GaitPace Of(int speed, int spellFlags) =>
        new(speed, (spellFlags & SessionSpellCaster.ShrunkSpellFlag) != 0, (spellFlags & ElementalBodySpellFlags) != 0);
}
