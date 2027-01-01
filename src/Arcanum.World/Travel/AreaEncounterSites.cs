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
    /// <summary>The world-map marker while the party is on the way with the map open (0x566CC0, <see cref="AreaWorldMap.PartyOnTheWay"/>), else null.</summary>
    TravelLocation? Marker { get; }
    /// <summary>Whether the rest window is open (it is part of the roll's place).</summary>
    bool RestWindowOpen { get; }
    /// <summary>The objects the session's residency has on a tile of the shown map now, in the window or outside it (<see cref="GameSessionOwner.QueryResidentsInCells"/>); null while no residency of the map is open.</summary>
    IReadOnlyList<SessionResident>? ResidentsAt(CellCoord cell);
    /// <summary>The map the session knows the shown window as.</summary>
    SessionMapId Map { get; }
    /// <summary>The host's map for the blocked-tile search (0x4F4E40), or null.</summary>
    Arcanum.Simulation.Items.IDropMap? DropMap { get; }
    /// <summary>Whether a creature cannot stand on a tile (0x4D7110) by the shown window's terrain; null for a tile the window does not hold.</summary>
    bool? Blocked(CellCoord cell);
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
        // 0x4D7110 locks the sector of any tile: the window answers for its own, the start map's files for the rest (a journey's marker is mostly far outside the window).
        bool Blocked(CellCoord cell) => live.Blocked(cell) ?? data.Tiles?.Blocked(cell) ?? false;
        var drops = live.DropMap;
        // 0x4407C0 reads the object index of a sector that is not loaded: the window's map answers for its own tiles, the session's residency for the rest (the window's map when none is open).
        bool Critter(CellCoord cell) => live.Blocked(cell) is null && live.ResidentsAt(cell) is { } residents ? residents.Any(ListedCritter) : drops?.HasCritter(cell) == true;
        // The party lands on the marker, so its tile counts as taken: the search then ends beside it, as it does beside the hero.
        var rollCell = new CellCoord(checked((int)location.X), checked((int)location.Y));
        return new(live.Map, place, heroCell)
        {
            DropMap = drops, Blocked = Blocked, Critter = Critter,
            RollDropMap = live.Marker is null ? null : new AreaOpenGroundMap(Blocked, cell => cell == rollCell || Critter(cell)),
        };
    }

    // The original's list at a tile skips destroyed and switched-off objects and takes a dead critter (0x4407C0, mask 0x18000).
    private static bool ListedCritter(SessionResident resident) => resident is { Kind: SessionResidentKind.Pc or SessionResidentKind.Npc, Excluded: false };
}
