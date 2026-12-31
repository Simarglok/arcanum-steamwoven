using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>Which way a critter's body lies on a shown map: the way the critter faced when it fell. The original keeps it in the rotation of the object's art, which neither the fall nor the death writes; here it is where its place is.</summary>
public static class AreaBodyFacing
{
    /// <summary>
    /// The facing of <paramref name="entity"/> on <paramref name="map"/>: the AI host's while it runs that map for that session (<see cref="AreaAiHost.FacingOf(string)"/>), else the one the session recorded with its place there
    /// (the host's own record, or the placement of a companion, which a dead one away from home keeps). Null when neither knows it: it lies as its map data draws it.
    /// </summary>
    public static NeighborDirection? Of(AreaAiHost? host, GameSessionOwner session, int map, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entity);
        return host is not null && ReferenceEquals(host.Session, session) && host.Scene.RuntimeMap == map && host.FacingOf(entity) is { } now ? now : Recorded(session, map, entity);
    }

    internal static NeighborDirection? Recorded(GameSessionOwner session, int map, string entity)
    {
        var here = new SessionMapId(map);
        if (session.QueryNpcPlace(entity) is { } place && place.Map == here) return place.Facing;
        return session.QueryMapChange(here, AreaCompanionPlacement.Key(entity)) is { } value ? AreaCompanionPlacement.Decode(value)?.Facing : null;
    }
}
