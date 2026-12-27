using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>ARC-DEV-4747 (viewer rules slice S4, from the viewer's projectile host): which projectile host a shown session has, and where a row a flight asks about stands now.</summary>
public sealed partial class AreaProjectileFlights
{
    /// <summary>
    /// The projectile host of <paramref name="session"/>: <paramref name="current"/> while it is that session's, else a new one. A replaced session's host (a reload, a carried session) gives its projectiles up first,
    /// and a restored session's projectiles in flight join the new host before their runs step (ARC-DEV-288).
    /// </summary>
    public AreaProjectileHost HostFor(AreaProjectileHost? current, GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (current is not null && ReferenceEquals(current.Session, session)) return current;
        current?.LoseAll("the session changed");
        var host = new AreaProjectileHost(session, this);
        Adopt(host);
        return host;
    }

    /// <summary>ARC-DEV-288: whether a session with no projectile host yet needs one before its runs step: the shown map is the session's (so the launches' rows resolve) and something flies.</summary>
    public static bool HoldsRestoredFlights(GameSessionOwner session, int shownMap)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.QueryActor().Map.RuntimeMap == shownMap && session.QueryProjectiles().Count > 0;
    }

    /// <summary>ARC-MAGIC-5714: whether a script or the session switched the critter off (object flag 0x2) or destroyed it (0x1), or it left the shown map. One test for a companion, a map NPC and a created critter.</summary>
    public enum CritterPresence { Here, Off, Destroyed, Away }

    /// <summary>
    /// The presence of the critter <paramref name="row"/>: its state is kept by its home map (a created critter's by the shown one, <paramref name="map"/>), so a companion from another map is told too. Only an NPC that is no
    /// companion of the group can be away: its home map records where it went. The hero is always here.
    /// </summary>
    public static CritterPresence PresenceOf(GameSessionOwner session, int map, bool companion, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(row);
        if (row.Key == HeroRow.Key) return CritterPresence.Here;
        var entity = AreaUseScriptHost.EntityId(row);
        var home = row.Key.SourceSha256 == Arcanum.Data.Objects.CreatedObjectRows.Source ? map : row.Key.RuntimeMap;
        // A script's teleport moved it (as AreaObjectTargets.IsGone reads it); it is away whatever else holds, since the original's copy here took the other map's coordinates.
        // One of another map is here only while its home map says so (ARC-COMBAT-5823).
        if (!companion && (session.QueryMapChange(new(home), AreaCompanionPlacement.MapKey(entity)) is { } at and >= 1 ? at : home) != map) return CritterPresence.Away;
        if (AreaUseScriptHost.Destroyed(session, home, entity)) return CritterPresence.Destroyed;
        if (AreaUseScriptHost.NpcOff(session, home, entity, AreaLineOfFire.Flags(row, AreaLineOfFire.ObjectFlagsSlot))) return CritterPresence.Off;
        return CritterPresence.Here;
    }

    /// <summary>Whether <paramref name="row"/> is gone from the shown map: a critter by <see cref="PresenceOf"/>, any other object by <see cref="AreaObjectTargets.IsGone"/>.</summary>
    public static bool GoneNow(GameSessionOwner session, int map, AreaObjectTargets? targets, bool companion, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Type is 15 or 16 ? PresenceOf(session, map, companion, row) != CritterPresence.Here : targets?.IsGone(session, row.Key) == true;
    }

    /// <summary>
    /// Where a row stands now: a companion at its live cell, the hero at <paramref name="hero"/>'s, an NPC at <paramref name="npc"/>'s, anything else at its map cell; null when it is gone (destroyed, switched off;
    /// a dead NPC still lies where it fell).
    /// </summary>
    public static CellCoord? LiveCellOf(AreaObjectRecord row, AreaCompanionGroup? companions, Func<CellCoord?> hero, Func<bool> gone, Func<AreaObjectRecord, CellCoord> npc)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(gone);
        ArgumentNullException.ThrowIfNull(npc);
        if (row.Key == HeroRow.Key && hero() is { } cell) return cell;
        if (gone()) return null;
        if (companions?.Companions.FirstOrDefault(c => c.Speaker.Row.Key == row.Key) is { } companion)
        {
            var (x, y) = companions.WorldCell(companion.Speaker);
            return new(checked((int)x), checked((int)y));
        }
        if (row.Type is 15 or 16 && row.WorldX is not null && row.WorldY is not null) return npc(row);
        return row.WorldX is { } wx && row.WorldY is { } wy ? new(checked((int)wx), checked((int)wy)) : null;
    }
}
