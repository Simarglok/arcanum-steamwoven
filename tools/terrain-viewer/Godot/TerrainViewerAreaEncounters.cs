using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-WORLD-1159 (E2-c): the viewer's half of the world journey's random encounters. It gives the pass world the module's encounter tables and the place of the roll (<see cref="EncounterSiteNow"/>: the start map, the hero in
/// no named area, the world-map marker while the party travels with the map open, else the hero's tile), and, after the pass, does what the original's hook does with a fired roll (0x5595B0): the open world map closes (a journey
/// ends in a landing where the marker stands, 0x560F40) and its opener is refused for 4,000 real milliseconds (0x560720, message 602), else an open rest window closes (0x57B450).
/// </summary>
public partial class TerrainViewerApp
{
    private (AreaWorldMapData Data, AreaEncounterHost Host)? _encounterHost;
    /// <summary>The real time the world map stays refused after an encounter (0x560720, the UI action 13 delay).</summary>
    internal const long WorldMapEncounterLockMs = AreaEncounterAftermath.WorldMapLockMs;

    /// <summary>The encounter host of the pass world: the tables of the loaded world-map data; null until it is loaded (no event is armed before).</summary>
    private AreaEncounterHost? EncounterHostNow()
    {
        // A native smoke run has no encounters but its own stage's: a roll would close the windows and end the journeys other stages observe, and the chain's draws would move the seeded stream they count on.
        if (_nativeSmoke && !_encountersForSmoke) return null;
        if (_worldMapData is not { Data: { } data }) return null;
        if (_encounterHost is not { } held || !ReferenceEquals(held.Data, data)) _encounterHost = held = (data, new AreaEncounterHost(data.Encounters, EncounterSiteNow));
        return held.Host;
    }

    /// <summary>The place the Random Encounters hook acts at, or null when it does nothing (0x5595B0): the decision is <see cref="AreaEncounterSites"/>'s, the viewer's live side is <see cref="ViewerEncounterLive"/>.</summary>
    private SessionEncounterSite? EncounterSiteNow() => AreaEncounterSites.At(new ViewerEncounterLive(this));

    /// <summary>After a pass: logs what the Random Encounters events did and acts on a fired one as the hook does (0x5595B0): <see cref="AreaEncounterAftermath"/>. The opener of the world map refuses while the lock runs.</summary>
    private void HandleEncounterNotices(long hostMs)
    {
        if (_areaSession is not { } session) return;
        var notices = session.TakeEncounterNotices();
        if (notices.Count == 0) return;
        _encounterAftermath.Handle(notices, hostMs, new ViewerEncounterLive(this), notice =>
            GD.Print($"ARC-WORLD-1159 encounter outcome={notice.Outcome} roll={notice.Roll} table={notice.Table} row={notice.Row} made={notice.Made.Count} lost={notice.Lost} rearmed={notice.Rearmed}"
                + (notice.Place is { } place ? $" at=({place.Location.X},{place.Location.Y}) rest={place.RestWindowOpen}" : "")));
    }

    // ARC-DEV-4448: the count of fired rolls, the last notice and the world map's lock after one are the aftermath record's (Arcanum.World).
    private readonly AreaEncounterAftermath _encounterAftermath = new();

    /// <summary>The viewer's live side of the encounter place and aftermath: its area session, the window's sectors, the world map panel, the rest window and the created-inventory queue.</summary>
    private sealed class ViewerEncounterLive(TerrainViewerApp app) : IEncounterSiteLive, IEncounterAftermathLive
    {
        public AreaWorldMapData? Data => app._worldMapData?.Data;
        public int? ShownMap => app._areaSession is null || app._readyArea is not { } area || app._worldActor.Session is not AreaGridSession ? null : area.Snapshot.RuntimeMap;
        public IReadOnlyList<Arcanum.Data.Area.AreaSectorRecord> Sectors => app._readyArea!.Snapshot.Sectors;
        public (long X, long Y) HeroTile => app.PcCell();
        public TravelLocation? Marker => app.WorldMapOpen && app._worldMap is { Travelling: true } map && app._worldMapData?.Data is { } data ? WorldTravelGeometry.Location(map.Position, data.Width) : null;
        public bool RestWindowOpen => app.SleepOpen;
        public SessionMapId Map => new(app.CurrentAreaMap);
        public Arcanum.Simulation.Items.IDropMap? DropMap => app.AreaDropMapNow();
        // 0x4D7110, as far as the shown window's terrain tells (a tile outside it cannot be judged and counts as free).
        public bool Blocked(CellCoord cell) => ((AreaGridSession)app._worldActor.Session!).Snapshot.Terrain(new(cell.X, cell.Y))?.Disposition == CardinalTraversalDisposition.Blocked;
        public bool WorldMapOpen => app.WorldMapOpen && app._worldMap is not null;
        public bool Travelling => app._worldMap is { Travelling: true };
        public void QueueCreatedInventory(string entity) => app.QueueCreatedInventory(entity);
        public void LandJourneyAtMarker() => app.LandWorldMap(app._worldMap!.Cancel(), "random encounter");
        public void CloseWorldMap() => app.EndWorldMap();
        public void CloseRestWindow() => app.EndSleep();
    }

    // The stage "encounters" turns the encounters on in a native smoke run (they are off for every other stage).
    private bool _encountersForSmoke;
    internal long WorldMapLockedUntilForSelfTest => _encounterAftermath.LockedUntilMs;
    internal int EncountersFiredForSelfTest => _encounterAftermath.Fired;
    internal SessionEncounterNotice? LastEncounterNoticeForSelfTest => _encounterAftermath.Last;
}
