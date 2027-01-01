using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Travel;

namespace Arcanum.World;

/// <summary>
/// The area a walk into a town makes known (ledger WT3): when the hero comes to stand in another sector, on another map or in a loaded session, and
/// that sector has a town map, the area whose radius covers the sector's first tile (not its middle, which a journey asks with) becomes known.
/// Off the start map only under <see cref="TravelRuleProfile.SectorOfAnyMapDiscoversArea"/>. The host asks every frame; a sector is looked up once per entry. Godot-free, caller-serialized; holds no session alive.
/// </summary>
public sealed class TownSectorDiscovery
{
    private (ObjectMark Session, int Map, TravelSector Sector)? _entered;

    /// <summary>
    /// The hero stands at <paramref name="hero"/> on <paramref name="map"/>: returns the area the entry of its sector made known, 0 for none. The entry waits (and is asked
    /// again at the next call) while <paramref name="data"/> is not read yet or the shown window does not hold the hero's sector.
    /// </summary>
    [OriginalFunction(0x564F60, OriginalFunctionScope.Partial)]
    public int Stand(GameSessionOwner session, int map, IReadOnlyList<AreaSectorRecord> shownSectors, TravelLocation hero, AreaWorldMapData? data)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(shownSectors);
        var here = (ObjectMark.Of(session), map, WorldTravelGeometry.Sector(hero));
        if (_entered == here || data is null || TownMap(shownSectors, here.Item3) is not { } townMap) return 0;
        _entered = here;
        return townMap == 0 || map != data.StartRuntime && !session.Rules.Travel.SectorOfAnyMapDiscoversArea ? 0 : Discover(session, data.TravelAreas, FirstTile(here.Item3));
    }

    /// <summary>A sector's first tile: 64 times its two coordinates.</summary>
    [OriginalFunction(0x4CFC90, OriginalFunctionScope.Full)]
    public static TravelLocation FirstTile(TravelSector sector) => new(checked(64 * sector.X), checked(64 * sector.Y));

    /// <summary>The area whose radius covers <paramref name="location"/> becomes known and is not kept as the last discovered one; a record that names another area stays when this one
    /// was known before. Returns the area when it was unknown, else 0.</summary>
    [OriginalFunction(0x564A70, OriginalFunctionScope.Partial)]
    public static int Discover(GameSessionOwner session, IReadOnlyList<TravelArea> areas, TravelLocation location)
    {
        ArgumentNullException.ThrowIfNull(session);
        var area = WorldTravelGeometry.AreaInRadius(areas, location, arrival: false, session.Rules.Travel);
        if (area <= 0) return 0;
        var made = session.DiscoverArea(session.Version, area).Disposition == GameSessionDisposition.Changed;
        if (session.QueryLastDiscoveredArea() == area) session.ClearLastDiscoveredArea(session.Version);
        return made ? area : 0;
    }

    /// <summary>The town-map number of a sector among the shown ones: 0 for one without its own file or without a town map, null for one the window does not hold.</summary>
    public static int? TownMap(IReadOnlyList<AreaSectorRecord> shownSectors, TravelSector sector)
    {
        ArgumentNullException.ThrowIfNull(shownSectors);
        foreach (var record in shownSectors)
            if (record.Coordinate.X == sector.X && record.Coordinate.Y == sector.Y) return record.Present ? Math.Max(0, record.Townmap ?? 0) : 0;
        return null;
    }
}
