using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4448 (viewer rules slice S2e): what the place of a Random Encounters roll needs from the side that shows the world, kept narrow (the viewer implements it over its area session and world map panel, the
/// headless quest kit over its world). It decides nothing: <see cref="AreaEncounterSites.At"/> does.
/// </summary>
public interface IEncounterSiteLive
{
    /// <summary>The loaded world-map data (the start map, the area table, the encounter tables); null until it is loaded.</summary>
    AreaWorldMapData? Data { get; }
    /// <summary>The runtime number of the shown map; null without an area session.</summary>
    int? ShownMap { get; }
    /// <summary>The shown window's sectors.</summary>
    IReadOnlyList<AreaSectorRecord> Sectors { get; }
    /// <summary>The hero's tile in session (world) cells.</summary>
    (long X, long Y) HeroTile { get; }
    /// <summary>The world-map marker while the party travels with the map open (0x566CC0), else null.</summary>
    TravelLocation? Marker { get; }
    /// <summary>Whether the rest window is open (it is part of the roll's place).</summary>
    bool RestWindowOpen { get; }
    /// <summary>The map the session knows the shown window as.</summary>
    SessionMapId Map { get; }
    /// <summary>The host's map for the blocked-tile search (0x4F4E40), or null.</summary>
    Arcanum.Simulation.Items.IDropMap? DropMap { get; }
    /// <summary>Whether a creature cannot stand on a tile (0x4D7110) as far as the shown window's terrain tells; a tile outside it counts as free.</summary>
    bool Blocked(CellCoord cell);
}

/// <summary>
/// ARC-WORLD-1159 / ARC-DEV-4448: the place the Random Encounters hook acts at, or null when it does nothing (0x5595B0): not the start map, or the hero in a named area (0x4CB6A0). The viewer's
/// <c>EncounterSiteNow</c> and the quest kit's host call this one decision.
/// </summary>
public static class AreaEncounterSites
{
    public static SessionEncounterSite? At(IEncounterSiteLive live)
    {
        if (live.Data is not { } data || live.ShownMap is not { } shown || shown != data.StartRuntime) return null;
        var hero = live.HeroTile;
        var heroCell = new CellCoord(checked((int)hero.X), checked((int)hero.Y));
        if ((AreaStartMapAreas.AreaAt(data, live.Sectors, heroCell) ?? 0) != 0) return null;
        // 0x566CC0: the world-map marker while the party travels with the map open, else the hero.
        var location = live.Marker ?? new TravelLocation(checked((uint)hero.X), checked((uint)hero.Y));
        var sector = WorldTravelGeometry.Sector(location);
        var word = new TerrainWord(data.Sectors.TerrainWordAt(sector.X, sector.Y));
        var outside = word.Value == TerrainWord.OutsideGrid;
        var place = new EncounterPlace(location, outside ? -1 : word.Base, outside ? -1 : word.Second, AreaStartMapAreas.InTownMapSector(data, live.Sectors, location), live.RestWindowOpen);
        return new(live.Map, place, heroCell) { DropMap = live.DropMap, Blocked = live.Blocked };
    }
}
