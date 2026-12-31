using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// What a map's load takes from the game it opens for: the session's data rules and the places it records of the NPCs that walked. The original has one object, which is on the tile it stands on whichever sector it was first
/// placed in (ledger R6804-1); a window of the main map is read from the map data, which knows only first cells, so the load is told who stands where.
/// </summary>
public static class AreaRecordedPlaces
{
    private const string EntityPrefix = "oid:";

    /// <summary>The arguments of a load that carries <paramref name="session"/>. Without one the default rules, and <paramref name="save"/>, the places of the save the scene is opened for (the main menu's load: its session comes
    /// once the scene is there); nothing of an earlier load stays.</summary>
    public static TerrainViewerArguments For(TerrainViewerArguments arguments, GameSessionOwner? session, IReadOnlyList<AreaObjectPlace>? save = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments with { DataRules = session?.Rules.Data, AreaMapPlaces = session is null ? save : Of(session) };
    }

    /// <summary>The recorded places of the NPCs of every map's data. One the party holds is left out: the companion group has it, with a body of its own.</summary>
    internal static IReadOnlyList<AreaObjectPlace> Of(GameSessionOwner session) =>
        Of(session.QueryNpcPlaces().Select(place => (place.Entity, place.Map, place.World)), entity => session.QueryCompanion(entity).Standing != CompanionStanding.Free);

    /// <summary>The same of a save that was read and not yet restored.</summary>
    internal static IReadOnlyList<AreaObjectPlace> Of(GameSessionSnapshot save)
    {
        var party = save.Party.FollowersWithDead.Concat(save.Party.Others).Where(one => one.Standing != CompanionStanding.Free).Select(one => one.Entity).ToHashSet(StringComparer.Ordinal);
        return Of(SessionNpcPlacement.Places(save.Objects.State).Select(place => (place.Entity, place.Map, place.World)), party.Contains);
    }

    /// <summary>Whether an NPC <paramref name="session"/> has in the sectors of the window <paramref name="shown"/> has no row there: the window was opened for another game, or before the NPC came. A load that would keep the window
    /// opens it again then. A map shown whole has the row of every NPC.</summary>
    public static bool Missing(AreaSnapshot shown, GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(shown); ArgumentNullException.ThrowIfNull(session);
        if (shown.Window is not { } window) return false;
        var sectors = window.Sectors.Select(sector => sector.Coordinate.Packed).ToHashSet();
        var here = Of(session).Where(place => place.RuntimeMap == shown.RuntimeMap && sectors.Contains(new AreaSectorCoordinate(place.X >> 6, place.Y >> 6).Packed)).Select(place => place.ObjectIdSha256).ToHashSet(StringComparer.Ordinal);
        if (here.Count > 0) here.ExceptWith(shown.Objects.Where(row => row.Type == AreaNpcRouteReader.NpcType).Select(row => row.Key.ObjectIdSha256));
        return here.Count > 0;
    }

    // A critter the session created has no map data to read.
    private static IReadOnlyList<AreaObjectPlace> Of(IEnumerable<(string Entity, SessionMapId Map, CellCoord World)> places, Func<string, bool> inParty) =>
        [.. places.Where(place => place.Entity.StartsWith(EntityPrefix, StringComparison.Ordinal) && !place.Entity.StartsWith(SessionCreatedObject.CritterPrefix, StringComparison.Ordinal) && !inParty(place.Entity))
            .Select(place => new AreaObjectPlace(place.Map.RuntimeMap, place.Entity[EntityPrefix.Length..], place.World.X, place.World.Y))];
}
