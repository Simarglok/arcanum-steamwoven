using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4448 (viewer rules S2e): the Random Encounters event and the world map's journey in the kit, headless. The event's host is the world's <see cref="AreaEncounterHost"/> over the tables the test gives, its place
/// is <see cref="AreaEncounterSites.At"/> (the viewer's own decision) and what a fired roll does to the windows is <see cref="AreaEncounterAftermath"/>, run after every frame as the viewer's frame pass runs it. The world
/// map is the world's <see cref="AreaWorldMap"/> (the same model the viewer's panel drives); the panel itself, the rest window's drawing and the landing's fade are not here: <see cref="RestWindowOpen"/> is the flag the
/// roll's place and the aftermath read, and a journey that ends in a landing leaves the landing in <see cref="Landing"/> for the test to open the destination window over the same session.
/// </summary>
public sealed partial class QuestWorld
{
    private AreaEncounterHost? _encounterHost;
    private AreaWorldMap? _openMap;
    private KeptWorldRoute _keptRoute = new();

    /// <summary>What a fired roll did to the windows and the count of the fired rolls (the viewer's own record).</summary>
    public AreaEncounterAftermath Aftermath { get; } = new();
    /// <summary>The made critters whose goods the frame would generate (RK16): the kit records the queue only.</summary>
    public List<string> QueuedInventories { get; } = [];
    /// <summary>The rest window is open (its drawing is the viewer's; the roll closes it).</summary>
    public bool RestWindowOpen { get; set; }
    /// <summary>The loaded world-map data (the start map, the areas and the module's encounter tables).</summary>
    public AreaWorldMapData WorldData => _worldMap.Data ?? throw new InvalidOperationException("QUEST_NO_WORLD_MAP " + _worldMap.Detail);
    /// <summary>The open world map (W), or null.</summary>
    public AreaWorldMap? WorldMap => _openMap;
    // The viewer's WorldMapTravelling: the hero is switched off while the journey runs, so the AI gate lets no NPC pass (R5757-6).
    private bool Travelling => _openMap is { Travelling: true };
    /// <summary>Where a journey ended because a roll fell (the marker), or null.</summary>
    public TravelLocation? Landing { get; private set; }
    /// <summary>The host time (real milliseconds) the kit's frames are at.</summary>
    public long HostMs => _hostMs;

    /// <summary>Gives the world the encounter tables: the event is armed from the next frame and rolls against them.</summary>
    public void EnableEncounters(EncounterTables tables) => _encounterHost = new AreaEncounterHost(tables, () => AreaEncounterSites.At(EncounterLive));

    /// <summary>The place of the roll now (what the event asks), or null when the hook does nothing.</summary>
    public SessionEncounterSite? EncounterSite() => AreaEncounterSites.At(EncounterLive);

    /// <summary>W: the world map opens at the hero's place (the viewer's opener without its panel).</summary>
    public AreaWorldMap OpenWorldMap()
    {
        CloseWorldMap();
        var data = WorldData;
        var stand = WorldMapStand.At(data, MapNumber, new(checked((uint)HeroCell.X), checked((uint)HeroCell.Y)), townSector: false, Session.Rules.Travel);
        _openMap = new AreaWorldMap(data, Session, stand?.Location, stand?.Walkable == true) { StopPartyAttacks = () => _ai?.StopPartyAttacks() };
        _keptRoute.TakeUp(_openMap);
        return _openMap;
    }

    /// <summary>The world map closes (a journey that ended leaves no travel step behind).</summary>
    public void CloseWorldMap()
    {
        if (_openMap is null) return;
        _openMap.Close();
        _keptRoute.Leave(_openMap);
        Session.CancelRealStep(SessionRealStep.WorldMapStep);
        _openMap = null;
    }

    /// <summary>One step of the open journey: the game time it takes is a jump of the session's clocks, as the viewer's journey does; the events it made due fire in the frame that follows.</summary>
    public AreaWorldMapStep JourneyStep()
    {
        var map = _openMap ?? throw new InvalidOperationException("QUEST_NO_OPEN_MAP");
        return map.Step(gameMs =>
        {
            var result = Session.JumpClocks(Session.QueryClockSnapshot().Token, gameMs);
            if (result.Disposition == Arcanum.Simulation.Clock.ClockMutationDisposition.Rejected) throw new InvalidOperationException("QUEST_CLOCK " + result.Failure);
        });
    }

    // The viewer's DiscoverWalkedTown: a town's sector the hero walks into or is loaded into makes its area known.
    private TownSectorDiscovery _townDiscovery = new();
    private void DiscoverWalkedTown() => _townDiscovery.Stand(Session, MapNumber, Area.Snapshot.Sectors, new(HeroCell.X, HeroCell.Y), _worldMap.Data);

    private QuestEncounterLive EncounterLive => new(this);

    private void AfterFrameEncounters()
    {
        DiscoverWalkedTown();
        // The viewer syncs its created critters every frame, with or without encounters.
        if (_encounterHost is not null) Aftermath.Handle(Session.TakeEncounterNotices(), _hostMs, EncounterLive);
        SyncCreatedCritters();
    }

    // The viewer's SyncCreatedCritters (ARC-DEV-359) for the kit: the critters the session made on the shown map are handed to the record resolver and the AI host when the session, the host or the revision moved.
    private AreaCreatedCritters? _created;
    private GameSessionOwner? _createdSession;
    private AreaAiHost? _createdHost;
    private long _createdRevision = -1;
    private ContentPrototypes? _createdPrototypes;

    // The reader of the session's created critters (the viewer's CreatedCrittersOf), made once per session.
    private AreaCreatedCritters CreatedReader()
    {
        _createdPrototypes ??= ContentPrototypes.Open(_stack);
        if (_created is not null && ReferenceEquals(_createdSession, Session)) return _created;
        _createdSession = Session; _createdRevision = -1;
        return _created = new AreaCreatedCritters(Session, _createdPrototypes.Read, (entity, map) => Inventory.Resolver.Resolve(entity, map) is { Status: RecordStatus.Found, Record: { } record } ? record.Row : null);
    }

    internal void SyncCreatedCritters()
    {
        if (_ai is not { } host) return;
        var created = CreatedReader();
        var revision = Session.Version.Revision;
        if (revision == _createdRevision && ReferenceEquals(_createdHost, host)) return;
        _createdRevision = revision; _createdHost = host;
        var map = new SessionMapId(MapNumber);
        Inventory.Resolver.SetCreated(created.Maps(map));
        var npcs = created.Npcs(map);
        host.SyncCreated(npcs);
        foreach (var npc in npcs) Talk.AdmitCreated(npc.Row, out _); // ARC-SCRIPT-4626: the viewer's AdmitCreatedSpeakers
    }

    private sealed class QuestEncounterLive(QuestWorld world) : IEncounterSiteLive, IEncounterAftermathLive
    {
        public AreaWorldMapData? Data => world._worldMap.Data;
        public int? ShownMap => world.MapNumber;
        public IReadOnlyList<AreaSectorRecord> Sectors => world.Area.Snapshot.Sectors;
        public (long X, long Y) HeroTile => (world.HeroCell.X, world.HeroCell.Y);
        public TravelLocation? Marker => world._openMap is { Travelling: true } map && world._worldMap.Data is { } data ? WorldTravelGeometry.Location(map.Position, data.Width) : null;
        public bool RestWindowOpen => world.RestWindowOpen;
        public IReadOnlyList<SessionResident>? ResidentsAt(CellCoord cell) => world.Session.QueryResidentsInCells(Map, cell, cell) is { Status: ResidencyStatus.Open } open ? open.Residents : null;
        public SessionMapId Map => new(world.MapNumber);
        public Arcanum.Simulation.Items.IDropMap? DropMap => world.DropMap();
        public bool? Blocked(CellCoord cell) => world.Steps.Terrain(new(cell.X, cell.Y)) is { } tile ? tile.Disposition == CardinalTraversalDisposition.Blocked : null;
        public bool WorldMapOpen => world._openMap is not null;
        public bool Travelling => world.Travelling;
        public void QueueCreatedInventory(string entity) => world.QueuedInventories.Add(entity);
        public void LandJourneyAtMarker() { world.Landing = world._openMap!.Cancel(); world.CloseWorldMap(); }
        public void CloseWorldMap() => world.CloseWorldMap();
        public void CloseRestWindow() => world.RestWindowOpen = false;
    }
}
