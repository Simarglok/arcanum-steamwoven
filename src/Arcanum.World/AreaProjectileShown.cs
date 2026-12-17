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
        if (companions?.Companions.FirstOrDefault(c => c.Speaker.Row.Key == row.Key) is { } companion)
        {
            var (x, y) = companions.WorldCell(companion.Speaker);
            return new(checked((int)x), checked((int)y));
        }
        if (row.Key == HeroRow.Key && hero() is { } cell) return cell;
        if (gone()) return null;
        if (row.Type is 15 or 16 && row.WorldX is not null && row.WorldY is not null) return npc(row);
        return row.WorldX is { } wx && row.WorldY is { } wy ? new(checked((int)wx), checked((int)wy)) : null;
    }
}
