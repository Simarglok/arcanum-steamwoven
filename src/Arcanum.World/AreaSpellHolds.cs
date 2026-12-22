using Arcanum.Session;
using Arcanum.Simulation.Combat;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-302 (MT13, GT145–GT153, D8), ARC-COMBAT-1943, ARC-DEV-4766: what the holds and body forms a spell writes on the hero refuse, and the start of a hold on any critter
/// (the walk runs, goal 3 at the bottom and goal 61 on top, are interrupted at level 6 through their own host); for the viewer and the headless quest kit.
/// </summary>
public sealed class AreaSpellHolds
{
    private readonly HashSet<SpellCastEvent> _taken = new(ReferenceEqualityComparer.Instance);

    /// <summary>A cast host log entry of a hold's start ends the critter's walk runs (the hero's through <paramref name="hero"/>, an NPC's through <paramref name="npc"/>), once per entry.</summary>
    public (string Critter, int Ended)? Take(SpellCastEvent entry, GameSessionOwner? session, Func<int> hero, Func<string, int> npc)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(npc);
        if (entry.Kind != SpellCastEventKind.HoldStarted || entry.Object is not { } critter || session is null) return null;
        if (_taken.Count >= 256) _taken.Clear();
        if (!_taken.Add(entry)) return null;
        return (critter, critter == SessionSpellCaster.Hero ? hero() : npc(critter));
    }

    /// <summary>ARC-DEV-302: the hero's holds now (the hero has no data flags, so they are what the spells wrote).</summary>
    public static (bool Entangled, bool Stoned, bool Paralysed) Hero(GameSessionOwner? session)
    {
        if (session is null) return default;
        var written = session.QueryObjectFlags(SessionSpellCaster.Hero);
        var spell = written.Spell(0);
        return ((spell & SessionSpellCaster.EntangledSpellFlag) != 0, (spell & SessionSpellCaster.StonedSpellFlag) != 0,
            (written.Critter(0) & SessionSpellCaster.ParalysedCritterFlag) != 0);
    }

    /// <summary>ARC-RES-2599: the action-point preview's early returns: the hero is stoned (spell flag 0x10000), paralysed (critter flag 0x40) or stunned (0x20, the stunned condition).</summary>
    public static bool HeroPreviewHeld(GameSessionOwner? session)
    {
        if (session is null) return false;
        var (_, stoned, paralysed) = Hero(session);
        return stoned || paralysed || session.QueryHeroLife() is { } life && life.Record.State.Conditions.HasFlag(LifeConditions.Stunned);
    }

    /// <summary>ARC-DEV-302 (GT148, D8): the hero's step start is refused: paralysed or stoned in both settings, entangled in Steamwoven.</summary>
    public static bool HeroStepsHeld(GameSessionOwner? session)
    {
        var (entangled, stoned, paralysed) = Hero(session);
        return stoned || paralysed || entangled && session?.Rules.Navigation.EntangledPcKeepsMoving != true;
    }

    /// <summary>ARC-DEV-302: the hero lives, is conscious, stands and is not stunned, and only a paralysis or stone keeps it from acting.</summary>
    public static bool HeroOnlyHeld(GameSessionOwner session, bool lyingDown)
    {
        ArgumentNullException.ThrowIfNull(session);
        return !lyingDown && session.QueryHeroLife() is { } life && !life.Status.IsDead && !life.Status.IsUnconscious
            && !life.Record.State.Conditions.HasFlag(LifeConditions.Stunned) && Hero(session) is var holds && (holds.Stoned || holds.Paralysed);
    }

    /// <summary>ARC-COMBAT-1943: the hero's Body of Air (spell flag 0x4) and polymorph (0x20000) flags the click rules read (what the spells wrote on the hero; false with no session).</summary>
    public static (bool BodyOfAir, bool Polymorphed) HeroForms(GameSessionOwner? session)
    {
        if (session is null) return default;
        var spell = session.QueryObjectFlags(SessionSpellCaster.Hero).Spell(0);
        return ((spell & SessionSpellCaster.BodyOfAirSpellFlag) != 0, (spell & SessionSpellCaster.PolymorphedSpellFlag) != 0);
    }
}
