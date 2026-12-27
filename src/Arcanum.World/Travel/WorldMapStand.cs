using Arcanum.Simulation;
using Arcanum.Simulation.Travel;

namespace Arcanum.World;

/// <summary>Where the world map shows the party when it opens, and whether a journey may start there (ledger WM5, WM7). Only the start map outside a town map's sector is
/// walkable; anywhere else the map is a picture with the known areas and the party, and takes no waypoint.</summary>
public readonly record struct WorldMapStand(TravelLocation Location, bool Walkable)
{
    /// <summary>
    /// The stand of the shown map: the hero's own place on the start map, elsewhere the location of the map's area in the map list. Null where the map has no area, so the
    /// open is refused with message 605. The original refuses only a map without a row in the list, or with area -1; a row of area 0 (the Void's maps, installed) gives it area
    /// 0's empty location, which <see cref="TravelRuleProfile.MapWithoutAreaOpensWorldMap"/> keeps.
    /// </summary>
    [OriginalFunction(0x560FA0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x560EF0, OriginalFunctionScope.Partial)]
    public static WorldMapStand? At(AreaWorldMapData data, int runtimeMap, TravelLocation hero, bool townSector, TravelRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(rules);
        if (runtimeMap == data.StartRuntime) return new(hero, !townSector);
        if (!data.MapAreas.TryGetValue(runtimeMap, out var area) || area == -1 || (area == 0 && !rules.MapWithoutAreaOpensWorldMap)) return null;
        return AreaSpellTeleport.MapAreaLocation(data, runtimeMap) is { } location ? new(location, false) : null;
    }

    /// <summary>The picture's pixel of the party: the location's own, but 200 across or 180 down where a coordinate is 0 or above 99,999.</summary>
    [OriginalFunction(0x561430, OriginalFunctionScope.Full)]
    public static WorldMapPixel PartyPixel(TravelLocation location, long width)
    {
        var pixel = WorldTravelGeometry.Pixel(location, width);
        return new(pixel.X is 0 or > 99_999 ? 200 : pixel.X, pixel.Y is 0 or > 99_999 ? 180 : pixel.Y);
    }
}
