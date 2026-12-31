using Arcanum.Data.Area;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// What a map's load takes from the game it opens for: the session's data rules and the places it records of the NPCs that walked. The original has one object, which is on the tile it stands on whichever sector it was first
/// placed in (ledger R6804-1); a window of the main map is read from the map data, which knows only first cells, so the load is told who stands where.
/// </summary>
public static class AreaRecordedPlaces
{
    private const string EntityPrefix = "oid:";

    /// <summary>The arguments of a load that carries <paramref name="session"/>; without one the default rules and no places, so nothing of an earlier load stays.</summary>
    public static TerrainViewerArguments For(TerrainViewerArguments arguments, GameSessionOwner? session)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments with { DataRules = session?.Rules.Data, AreaMapPlaces = session is null ? null : Of(session) };
    }

    /// <summary>The recorded places of the NPCs of every map's data. One the party holds is left out: the companion group has it, with a body of its own.</summary>
    internal static IReadOnlyList<AreaObjectPlace> Of(GameSessionOwner session) =>
        [.. session.QueryNpcPlaces().Where(place => place.Entity.StartsWith(EntityPrefix, StringComparison.Ordinal) && session.QueryCompanion(place.Entity).Standing == CompanionStanding.Free)
            .Select(place => new AreaObjectPlace(place.Map.RuntimeMap, place.Entity[EntityPrefix.Length..], place.World.X, place.World.Y))];
}
