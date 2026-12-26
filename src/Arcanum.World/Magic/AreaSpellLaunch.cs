using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>ARC-DEV-4420: the flight of a spell's missile as it leaves the caster's tile (0x4248A0, goal 28).</summary>
public sealed record AreaSpellFlight(CellCoord Start, CellCoord Destination, int Direction, uint Art, SpellMissileLeg Leg, int StepsPerTick, int PaceMs);

/// <summary>ARC-DEV-4420: the launch of a spell's missile (ARC-MAGIC-018, ARC-WORLD-105), for the viewer and the headless quest kit.</summary>
public static class AreaSpellLaunch
{
    /// <summary>The flight from <paramref name="start"/> to the target object's cell, or the target tile. <paramref name="fps"/> reads the faced art's rate (null: unread).</summary>
    public static AreaSpellFlight Plan(CellCoord start, string? targetObject, SpellLocation targetTile, Func<string, CellCoord?> cellOf, uint art, SpellEyeCandyEntry entry, Func<uint, int?> fps)
    {
        ArgumentNullException.ThrowIfNull(cellOf);
        ArgumentNullException.ThrowIfNull(fps);
        var destination = targetObject is { } target ? cellOf(target) ?? start : new CellCoord(unchecked((int)targetTile.X), unchecked((int)targetTile.Y));
        var direction = ProjectileRules.Direction(start, destination);
        var faced = ProjectileRules.FacedArt(art, direction) ?? art;
        return new(start, destination, direction, faced, SpellMissileRules.Leg(start, destination), SpellMissileRules.StepsPerTick(entry.ProjectileSpeed), SpellMissileRules.PaceMs(fps(faced)));
    }

    /// <summary>
    /// ARC-WORLD-105: an NPC's launch, which the AI host's casting goal made at its play's action frame (0x429C40, AC8). The missile flies when the cast host of <paramref name="session"/> still holds the
    /// run and the NPC has a cell and the spell art (<paramref name="fly"/>); else it is lost at once (MG44: its run freed unpaid). Returns false only for a lost one, with what the free answered.
    /// </summary>
    public static bool Npc(GameSessionOwner? session, AreaAiNotice notice, Func<string, CellCoord?> cellOf, Func<int, uint?> art, Action<SessionSpellCaster, CellCoord, SpellRun, uint> fly, out SessionSpellRunResult? freed)
    {
        ArgumentNullException.ThrowIfNull(notice);
        ArgumentNullException.ThrowIfNull(cellOf);
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(fly);
        freed = null;
        if (notice.Caster is not { } caster || !caster.MissileFlies(notice.Run)) return true;
        if (session is not null && ReferenceEquals(caster.Owner, session) && cellOf(notice.Npc) is { } start && art(notice.Spell) is { } missile && session.QuerySpellRuns()[notice.Run] is { } run)
        {
            fly(caster, start, run, missile);
            return true;
        }
        freed = caster.LoseMissile(notice.Run);
        return false;
    }
}
