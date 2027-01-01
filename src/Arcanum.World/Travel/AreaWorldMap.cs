using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Arcanum.Simulation.Travel;
using Arcanum.Simulation;

namespace Arcanum.World;

public enum AreaWorldMapDataStatus { Ready, ModuleOutsideGameRoot, MountFailed, StackFailed, NoStartMap, TerrainFailed, TypesFailed, AreasFailed }

/// <summary>
/// The world-map data of the module the area was read from (ARC-UI-048): the area table (ARC-WORLD-056), the start map (the
/// map list's runtime map 1, the map the world map is keyed to) with its travel sectors, and a picture of the map drawn from
/// its terrain grid, one picture pixel per <see cref="AreaWorldMap.PictureScale"/> × <see cref="AreaWorldMap.PictureScale"/>
/// world-map pixels. The picture is the project's: the original's world-map art is not drawn.
/// </summary>
public sealed class AreaWorldMapData
{
    public AreaWorldMapData(string startMap, int startRuntime, WorldAreaTable areas, WorldTravelSectors sectors, long width, int pictureSize, byte[] picture,
        IReadOnlyDictionary<TravelSector, int>? areaTownMaps = null, AntiTeleportZones? antiTeleport = null, IReadOnlyDictionary<int, int>? mapAreas = null,
        EncounterTables? encounters = null, IReadOnlySet<TravelSector>? remoteTownSectors = null)
    {
        ArgumentNullException.ThrowIfNull(startMap);
        ArgumentNullException.ThrowIfNull(areas);
        ArgumentNullException.ThrowIfNull(sectors);
        ArgumentNullException.ThrowIfNull(picture);
        if (width <= 0 || pictureSize <= 0 || picture.Length != checked(pictureSize * pictureSize * 4)) throw new ArgumentOutOfRangeException(nameof(picture));
        StartMap = startMap; StartRuntime = startRuntime; Areas = areas; Sectors = sectors; Width = width; PictureSize = pictureSize; Picture = picture;
        TravelAreas = Array.AsReadOnly(areas.Areas.Select(a => new TravelArea(new(a.Location.X, a.Location.Y), a.Radius)).ToArray());
        AreaTownMaps = areaTownMaps ?? new Dictionary<TravelSector, int>();
        RemoteTownSectors = remoteTownSectors ?? new HashSet<TravelSector>();
        AntiTeleport = antiTeleport;
        MapAreas = mapAreas ?? new Dictionary<int, int>();
        Encounters = encounters ?? EncounterTables.Disabled("none given");
    }

    /// <summary>ARC-WORLD-1159 (E2-c, ledger PO13): the random encounter tables of <c>rules/wmap_rnd.mes</c> (the content stack's winner); Disabled when the file is missing or the original's loader would refuse it.</summary>
    public EncounterTables Encounters { get; }

    /// <summary>ARC-MAGIC-038 (ledger TP1): the anti-teleport module (<c>Rules\AntiTeleport.mes</c>, 0x4BD9E0); null when the module has no such file (the original then allows every teleport).</summary>
    public AntiTeleportZones? AntiTeleport { get; }

    /// <summary>ARC-MAGIC-038: the area of each runtime map from the map list (0x40FFE0); a map without a row has none (0).</summary>
    public IReadOnlyDictionary<int, int> MapAreas { get; }

    /// <summary>ARC-DEV-178 (ledger GA3): the town map of the sector each area's location lies in (the sector's metadata field 0x4640; 0 for a
    /// sector without its own file), for the area at a location (<see cref="WorldTravelGeometry.AreaAt"/>). Keyed by sector.</summary>
    public IReadOnlyDictionary<TravelSector, int> AreaTownMaps { get; }

    /// <summary>Non-anchor sectors with a nonzero town map, for encounter suppression only.</summary>
    public IReadOnlySet<TravelSector> RemoteTownSectors { get; }

    /// <summary>The start map's folder name and runtime number.</summary>
    public string StartMap { get; }
    public int StartRuntime { get; }
    public WorldAreaTable Areas { get; }
    public IReadOnlyList<TravelArea> TravelAreas { get; }
    public WorldTravelSectors Sectors { get; }
    /// <summary>The start map's width in sectors (the original's W).</summary>
    public long Width { get; }
    /// <summary>The picture's side in pixels and its RGBA bytes, row by row.</summary>
    public int PictureSize { get; }
    public byte[] Picture { get; }

    /// <summary>The blocked tiles of the start map, for a tile the shown window does not hold; null when the data was not read from a game folder.</summary>
    public AreaStartMapTiles? Tiles { get; init; }

    public bool Passes(TravelSector sector) => Sectors.Passes(sector.X, sector.Y);
}

public sealed record AreaWorldMapDataLoad(AreaWorldMapDataStatus Status, AreaWorldMapData? Data, string Detail);

/// <summary>Why a waypoint, a journey or a debug teleport was refused: none, the journey is running, no waypoints, too many, no route
/// (the original's message 601), a pixel off the map, a view that takes no journey (<see cref="AreaWorldMap.Walkable"/>),
/// an area without a location on the map, or (ARC-MAGIC-059) the hero's running actions that the travel start check could not interrupt.</summary>
public enum AreaWorldMapRefusal { None, Travelling, NoWaypoints, TooMany, NoRoute, OffMap, NotWalkable, NoLocation, ActionsRefused }

/// <summary>What deleting a waypoint did (ARC-UI-085, ledger WM98): nothing to delete, one removed, one removed during travel (the travel is left and
/// <see cref="AreaWorldMapRemoval.Landing"/> is where the PC lands), or the removal refused because the following segments have no route (Steamwoven).</summary>
public enum AreaWorldMapRemoved { Nothing, Removed, RemovedAndLeftTravel, NoRoute }

public readonly record struct AreaWorldMapRemoval(AreaWorldMapRemoved Result, TravelLocation? Landing);

/// <summary>What one travel step did to the session: the step, the game time applied, and the area it made known (0 for none).</summary>
public sealed record AreaWorldMapStep(TravelStepResult Step, long GameMs, int Discovered);

/// <summary>
/// ARC-UI-048: the viewer's world-map journey over the rules of ARC-WORLD-056, Godot-free. It holds one
/// <see cref="WorldJourney"/> from the PC's location on the start map, adds waypoints at a picture pixel or an area, and runs
/// the travel step the host calls every <see cref="WorldJourney.StepRealMs"/>: the step's game time goes to the host's clock,
/// a discovered area becomes known in the session and is not kept as the session's last discovered area (ledger WT3). The
/// rules setting is the session's (<see cref="GameRules.Travel"/>). The journey itself is not saved (as the original's lives
/// in its interface).
/// </summary>
public sealed class AreaWorldMap
{
    /// <summary>World-map pixels per picture pixel on each axis: a 2000-pixel map draws as 500 × 500.</summary>
    public const int PictureScale = 4;
    /// <summary>The longest map side the picture admits (project policy; the installed start map is 2000).</summary>
    public const long MaxWidth = 4096;

    private readonly AreaWorldMapData _data;
    private readonly GameSessionOwner _session;
    private WorldJourney _journey;

    /// <summary>A view with the party at <paramref name="start"/> (<see cref="WorldMapStand"/>), which plans journeys when <paramref name="walkable"/>. Without a
    /// <paramref name="start"/> (debug mode on a map without an area) it has no position and only teleports.</summary>
    public AreaWorldMap(AreaWorldMapData data, GameSessionOwner session, TravelLocation? start, bool walkable = true)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        (HasPosition, Walkable) = (start is not null, start is not null && walkable);
        _journey = new(new WorldRoute(), data.TravelAreas, data.Width, WorldMapStand.PartyPixel(start ?? default, data.Width));
    }

    /// <summary>The view shows the party (at <see cref="Position"/>).</summary>
    public bool HasPosition { get; }

    /// <summary>The view takes waypoints and starts journeys: the PC stands on the start map outside a town map's sector (0x560EF0, ledger WM5). The teleport
    /// mode's view passes true on every map, so that a click reaches its pick; its host starts no journey.</summary>
    public bool Walkable { get; }

    public AreaWorldMapData Data => _data;
    /// <summary>The session the journey writes to.</summary>
    public GameSessionOwner Session => _session;
    public WorldMapPixel Position => _journey.Pixel;
    public IReadOnlyList<TravelWaypoint> Waypoints => _journey.Waypoints;
    public bool Travelling { get; private set; }
    /// <summary>The selected waypoint (0x5C9AD8, ledger WM103), -1 for none: a press that hits one or adds one selects it; a journey clears it.</summary>
    public int Selected { get; private set; } = -1;
    /// <summary>The landing location of a finished journey, or null.</summary>
    public TravelLocation? Landing { get; private set; }
    /// <summary>Steps taken and game hours applied by the running or last journey.</summary>
    public int Steps { get; private set; }
    public long GameMs { get; private set; }
    /// <summary>
    /// ARC-MAGIC-059 (ledger WT9, UE6): the host's travel start check (0x565140). It interrupts the hero's running actions at level 3
    /// (0x424070) and, when none refuses, ends the spells the hero maintains (0x457450) and answers true; false when a run refused
    /// (an attempted cast of priority 4 or 5). It runs when the journey starts (entering the travel state, 0x5615D0) and before each
    /// later segment (0x564C20); a refusal at the start keeps the PC where it is, and a refusal between segments drops the remaining
    /// waypoints and lands. Unset (no host): the journey is not checked.
    /// </summary>
    public Func<bool>? TravelCheck { get; set; }
    /// <summary>
    /// The host's stop of the hero's followers when a journey is entered (0x4AA4A0 for the PC, called by 0x5615D0 after the check and the hiding of the party): each stops its fight and
    /// gets NO_ATTACK (<see cref="AreaAiHost.StopPartyAttacks"/>). Every end of the journey lifts it here (<see cref="EndTravel"/>). Unset (no host): no fight is stopped.
    /// </summary>
    public Action? StopPartyAttacks { get; set; }
    private TravelRuleProfile Rules => _session.Rules.Travel;

    /// <summary>
    /// ARC-SCRIPT-1164 (ledger WO5, 0x4207D0, 0x420900, 0x4209C0): whether a route may enter the sector: the map data's rule (<see cref="AreaWorldMapData.Passes"/>) and the start map's blocked-sector list as the session holds it now
    /// (a script's toggle sector blocked, 106, adds a sector to it; the installed module ships none).
    /// </summary>
    public bool Passes(TravelSector sector) => _data.Passes(sector) && !_session.QuerySectorBlocked(new SessionMapId(_data.StartRuntime), sector.X, sector.Y);

    /// <summary>The world-map pixel at the centre of a picture pixel.</summary>
    public static WorldMapPixel PixelOf(int pictureX, int pictureY) => new(pictureX * (long)PictureScale + PictureScale / 2, pictureY * (long)PictureScale + PictureScale / 2);

    /// <summary>Adds a waypoint at a world-map pixel (the original's click, WT5): a known area within 320 tiles takes its place.</summary>
    public AreaWorldMapRefusal AddWaypoint(WorldMapPixel pixel)
    {
        if (!Walkable) return AreaWorldMapRefusal.NotWalkable;
        if (Travelling) return AreaWorldMapRefusal.Travelling;
        if (pixel.X < 1 || pixel.X > _data.Width || pixel.Y < 0 || pixel.Y >= _data.Width) return AreaWorldMapRefusal.OffMap;
        Landing = null;
        var refusal = _journey.AddWaypoint(pixel, _session.IsAreaKnown, Passes, Rules);
        if (refusal == TravelWaypointRefusal.None) Selected = _journey.Waypoints.Count - 1;
        return refusal switch
        {
            TravelWaypointRefusal.None => AreaWorldMapRefusal.None,
            TravelWaypointRefusal.TooMany => AreaWorldMapRefusal.TooMany,
            _ => AreaWorldMapRefusal.NoRoute,
        };
    }

    /// <summary>The route with waypoints still ahead, for the next open to take up; null without one.</summary>
    internal WorldJourney? RouteAhead => _journey.Waypoints.Count > 0 ? _journey : null;

    /// <summary>
    /// Takes up a route an earlier open left. A map that starts a journey plans it anew from its place unless <see cref="TravelRuleProfile.ReopenedRouteKeepsSteps"/>; one that only
    /// shows it leaves the steps alone. False when it has no route from here: the map then opens without waypoints.
    /// </summary>
    internal bool TakeUp(WorldJourney left)
    {
        if (left.TakenUpAt(_journey.Pixel, Walkable && !Rules.ReopenedRouteKeepsSteps, Passes, Rules) is not { } journey) return false;
        _journey = journey;
        return true;
    }

    /// <summary>Clears the waypoint selection (WM103: entering another tool state does; ARC-UI-110: the note quill of the map and continent views). The list keeps its waypoints.</summary>
    public void Deselect() => Selected = -1;

    /// <summary>Selects a waypoint (a press that hits it, WM101); false outside the list.</summary>
    public bool Select(int index)
    {
        if (index < 0 || index >= _journey.Waypoints.Count || Travelling) return false;
        Selected = index;
        return true;
    }

    /// <summary>The left release that ends a drag (WM100): the selected waypoint takes the snap of a known area within 320 tiles.
    /// The drag itself never moves a waypoint (WM99: the original's move is an empty function). True when the waypoint changed.</summary>
    public bool ReleaseSelected() => !Travelling && _journey.SnapWaypoint(Selected, _session.IsAreaKnown);

    /// <summary>
    /// A right release or <c>Delete</c> (0x5618B0, ledger WM98): the selected waypoint goes, or the last when none is selected; the
    /// selection then stays in range. During a journey the selection is empty, so the last goes, and the journey is left (landing as
    /// <see cref="Cancel"/>). Whether the following segments keep the deleted waypoint's steps is the travel setting's
    /// <see cref="TravelRuleProfile.DeletedWaypointKeepsSteps"/> (WM97).
    /// A map that is not <see cref="Walkable"/> removes one too, and plans nothing from its place, which is not where the journey goes on: the next open that can start one plans the way (<see cref="TakeUp"/>).
    /// </summary>
    [OriginalFunction(0x5618B0, OriginalFunctionScope.Partial)]
    public AreaWorldMapRemoval RemoveWaypoint()
    {
        var count = _journey.Waypoints.Count;
        if (count == 0) return new(AreaWorldMapRemoved.Nothing, null);
        var index = Travelling || Selected < 0 ? count - 1 : Selected;
        if (_journey.RemoveWaypoint(index, Passes, Walkable ? Rules : Rules with { DeletedWaypointKeepsSteps = true }) != TravelWaypointRefusal.None) return new(AreaWorldMapRemoved.NoRoute, null);
        Selected = Math.Min(index, _journey.Waypoints.Count - 1);
        if (!Travelling) return new(AreaWorldMapRemoved.Removed, null);
        Selected = -1;
        return new(AreaWorldMapRemoved.RemovedAndLeftTravel, Cancel());
    }

    /// <summary>Adds a waypoint at an area's pixel (a diagnostic shortcut for the click on it).</summary>
    public AreaWorldMapRefusal AddArea(int area)
    {
        if (area < 1 || area >= _data.TravelAreas.Count) throw new ArgumentOutOfRangeException(nameof(area));
        return AddWaypoint(WorldTravelGeometry.Pixel(_data.TravelAreas[area].Location, _data.Width));
    }

    /// <summary>
    /// ARC-DEV-050, debug mode only (the host never offers it otherwise): the start-map location to teleport the PC to for an area,
    /// known or not, at once. The view and the session are not changed: the host lands there as a journey's landing does, with no
    /// game time and no discovered area. Refused during a journey and for an area that has no location on the map.
    /// </summary>
    public AreaWorldMapRefusal Teleport(int area, out TravelLocation landing)
    {
        if (area < 1 || area >= _data.TravelAreas.Count) throw new ArgumentOutOfRangeException(nameof(area));
        landing = _data.TravelAreas[area].Location;
        if (Travelling) return AreaWorldMapRefusal.Travelling;
        if (landing == default || landing.X >= _data.Width * 64 || landing.Y >= _data.Width * 64) return AreaWorldMapRefusal.NoLocation;
        Landing = null;
        return AreaWorldMapRefusal.None;
    }

    /// <summary>Drops every waypoint (only before the journey starts).</summary>
    public bool Clear()
    {
        if (Travelling || _journey.Waypoints.Count == 0) return false;
        _journey = new(new WorldRoute(), _data.TravelAreas, _data.Width, _journey.Pixel);
        Selected = -1;
        return true;
    }

    public AreaWorldMapRefusal Start()
    {
        if (!Walkable) return AreaWorldMapRefusal.NotWalkable;
        if (Travelling) return AreaWorldMapRefusal.Travelling;
        if (_journey.Waypoints.Count == 0) return AreaWorldMapRefusal.NoWaypoints;
        // The click clears the selected waypoint before entering the travel state (0x5C9AD8), then the state needs the start check (0x5615D0 → 0x565140); a refusal leaves the rest as it was.
        Selected = -1;
        if (TravelCheck?.Invoke() == false) return AreaWorldMapRefusal.ActionsRefused;
        Travelling = true; Landing = null; Steps = 0; GameMs = 0; Selected = -1;
        StopPartyAttacks?.Invoke();
        return AreaWorldMapRefusal.None;
    }

    /// <summary>
    /// One travel step: the journey moves, <paramref name="advance"/> applies the game time (the host's clock and event passes),
    /// the area there becomes known and leaves the last discovered record (<see cref="TownSectorDiscovery.Discover"/>), and a finished journey sets
    /// <see cref="Landing"/>. While a fired encounter waits for the host (<see cref="GameSessionOwner.QueryEncounterAwaitsHost"/>) nothing moves: one long
    /// frame holds several steps, and the host closes the map only after it, so the party stays where the roll fell (ARC-DEV-3736).
    /// A host that never takes the encounter notices (<c>TakeEncounterNotices</c>) leaves the hold on for good: its journey stops for good, so the host must take them every frame.
    /// </summary>
    public AreaWorldMapStep Step(Action<long> advance)
    {
        ArgumentNullException.ThrowIfNull(advance);
        if (!Travelling) throw new InvalidOperationException("AREA_WORLD_MAP_NOT_TRAVELLING");
        if (_session.QueryEncounterAwaitsHost()) return new(new(_journey.Pixel, WorldTravelGeometry.Location(_journey.Pixel, _data.Width), 0, 0, false, null), 0, 0);
        var step = _journey.Step(_session.IsAreaKnown, Rules, TravelCheck);
        Steps++;
        if (step.GameMs > 0) { advance(step.GameMs); GameMs = checked(GameMs + step.GameMs); }
        var discovered = TownSectorDiscovery.Discover(_session, _data.TravelAreas, step.Location);
        if (step.Landing is { } landing) { EndTravel(); Landing = landing; }
        return new(step, step.GameMs, discovered);
    }

    /// <summary>The player stops a running journey (WT12, the setting's cancel landing) and returns the landing. The waypoints ahead stay, as in the original.</summary>
    public TravelLocation Cancel()
    {
        var landing = _journey.Cancel(Rules);
        EndTravel(); Landing = landing; Selected = -1;
        return landing;
    }

    /// <summary>Where the party is while the open map has it on the way (0x566CC0), or null: the marker during the journey, and the landing of a journey that has arrived
    /// until the host lands it. A Steamwoven arrival takes hours, so a random encounter can fall in that gap (ARC-WORLD-6994).</summary>
    public TravelLocation? PartyOnTheWay => Travelling ? WorldTravelGeometry.Location(_journey.Pixel, _data.Width) : Landing;

    /// <summary>A random encounter stops the journey (0x5595B0): the landing is <see cref="PartyOnTheWay"/>, where the creatures were made, in both rule modes. A journey that has
    /// arrived keeps its landing. The waypoints ahead stay.</summary>
    public TravelLocation StopForEncounter()
    {
        if (!Travelling) return Landing ?? throw new InvalidOperationException("AREA_WORLD_MAP_NOT_TRAVELLING");
        var landing = _journey.StopForEncounter(Rules);
        EndTravel(); Landing = landing; Selected = -1;
        return landing;
    }

    /// <summary>A release of the Travel button during a journey stops it as <see cref="Cancel"/> does (WM89); null without a journey, when the button starts one.</summary>
    public TravelLocation? StopByTravelButton() => Travelling ? Cancel() : null;

    /// <summary>A release of one of the two view buttons during a journey: under <see cref="TravelRuleProfile.ViewButtonsEndJourney"/> it stops the journey as
    /// <see cref="Cancel"/> does, whichever view is shown (WM63); null when the journey goes on or none runs.</summary>
    public TravelLocation? StopByViewButton() => Travelling && Rules.ViewButtonsEndJourney ? Cancel() : null;

    /// <summary>The window closes (0x560F40): a journey still running, which a teleport out of it leaves without a landing of its own, ends for the followers too. Nothing without a journey.</summary>
    public void Close()
    {
        if (Travelling) EndTravel();
    }

    // Every end of the travel state (0x5615D0 leaving state 2, 0x560F40) lets the followers attack again (0x4AA580), before the landing: after an encounter they fight at once.
    private void EndTravel()
    {
        Travelling = false;
        _session.AllowAttacking(_session.Version, SessionCombatant.Hero);
    }

    /// <summary>The route still ahead as world-map pixels, from the map position through every waypoint's remaining steps (for
    /// drawing); during a journey the first segment starts at the step the journey has reached.</summary>
    public IReadOnlyList<WorldMapPixel> RoutePixels()
    {
        var pixels = new List<WorldMapPixel> { _journey.Pixel };
        var sector = WorldTravelGeometry.Sector(WorldTravelGeometry.Location(_journey.Pixel, _data.Width));
        var first = true;
        foreach (var waypoint in _journey.Waypoints)
        {
            var from = first ? Math.Max(waypoint.Start, _journey.CurrentStep) : waypoint.Start;
            first = false;
            for (var i = from; i < waypoint.Start + waypoint.Steps - 1; i++)
            {
                var direction = _journey.Route.Step(i);
                if (direction is < 0 or > 7) break;
                sector = _journey.Onward(sector, direction);
                pixels.Add(WorldTravelGeometry.Pixel(WorldTravelGeometry.Centre(sector), _data.Width));
            }
            pixels.Add(WorldTravelGeometry.Pixel(waypoint.End, _data.Width));
            sector = WorldTravelGeometry.Sector(waypoint.End);
        }
        return pixels;
    }

    /// <summary>The steps the waypoints hold, and about the game hours they take under the setting (the original's segment end
    /// takes none, A3, one per waypoint still to be reached; a last step that ends short of a sector, at a snapped area, takes 1 ms instead of an hour).</summary>
    public (int Steps, long Hours) Estimate()
    {
        // The journey walks the route buffer from its current position to the last waypoint's end, which under the original's deletion (WM97) includes the steps of waypoints deleted on the way.
        var steps = _journey.Waypoints.Count == 0 ? 0 : _journey.Waypoints[^1].Start + _journey.Waypoints[^1].Steps - _journey.CurrentStep;
        return (steps, Rules.SegmentEndAddsNoTime ? steps - _journey.Waypoints.Count : steps);
    }

    /// <summary>Loads the world-map data through the game folder's content stack (<see cref="AreaContentRoot.Discover"/>).</summary>
    public static AreaWorldMapDataLoad LoadData(string modulePath, CancellationToken token = default)
    {
        var found = AreaContentRoot.Discover(modulePath);
        if (found.Status != AreaContentRootStatus.Ready)
            return new(found.Status == AreaContentRootStatus.MountFailed ? AreaWorldMapDataStatus.MountFailed : AreaWorldMapDataStatus.ModuleOutsideGameRoot, null, found.Detail);
        var opened = ContentStack.OpenShared(found.Plan!);
        if (opened.Status != ContentStackStatus.Ready) return new(AreaWorldMapDataStatus.StackFailed, null, opened.Status.ToString());
        using var stack = opened.Stack!;
        var catalog = WorldCatalog.Open(stack);
        if (MapList.Read(stack).ByRuntime(1) is not { } entry || catalog.Find(entry.Name) is not { Properties: { } properties } map)
            return new(AreaWorldMapDataStatus.NoStartMap, null, "no runtime map 1 with properties");
        var width = properties.WidthTiles / 64;
        if (width <= 0 || width > MaxWidth || properties.HeightTiles != properties.WidthTiles)
            return new(AreaWorldMapDataStatus.NoStartMap, null, $"start map {width} sectors wide, not square or beyond {MaxWidth}");
        token.ThrowIfCancellationRequested();
        var terrain = catalog.ReadTerrain(map);
        if (terrain.Grid is not { } grid) return new(AreaWorldMapDataStatus.TerrainFailed, null, terrain.Issue?.Code.ToString() ?? "no grid");
        var types = TerrainTypeTable.Open(stack);
        if (types.Table is not { } table) return new(AreaWorldMapDataStatus.TypesFailed, null, types.Status.ToString());
        var areas = WorldAreaTable.Open(stack);
        if (areas.Table is not { } area) return new(AreaWorldMapDataStatus.AreasFailed, null, areas.Detail);
        token.ThrowIfCancellationRequested();
        var sectors = new WorldTravelSectors(map, grid, table);
        var size = checked((int)((width + PictureScale - 1) / PictureScale));
        var picture = Draw(width, size, grid, table, sectors);
        var (townMaps, remoteTowns) = ReadAreaTownMaps(catalog, map, area, token);
        var list = MapList.Read(stack);
        var mapAreas = list.Entries.ToDictionary(e => e.Runtime, e => e.Area);
        // A missing file switches the module off; one the grammar does not admit is refused and read as off too (project policy: the detail names it).
        var antiTeleport = AntiTeleportTable.Open(stack).Table is { } zones
            ? new AntiTeleportZones(zones.Regions.Select(r => new AntiTeleportZone(new(r.X, r.Y), r.Radius)).ToArray(), zones.DisabledMaps) : null;
        return new(AreaWorldMapDataStatus.Ready, new(map.Name, entry.Runtime, area, sectors, width, size, picture, townMaps, antiTeleport, mapAreas, ReadEncounterTables(stack), remoteTowns) { Tiles = AreaStartMapTiles.Over(found.Plan!, map.Name) },
            $"map {map.Name}, {width} sectors, areas {area.Areas.Count}");
    }

    /// <summary>ARC-WORLD-1159: the module's <c>rules/wmap_rnd.mes</c> as the content stack's winner (the module's patch archive over its main one); a missing or refused file leaves the encounters off, as the original's loader does.</summary>
    internal static EncounterTables ReadEncounterTables(ContentStack stack)
    {
        const string path = "rules/wmap_rnd.mes";
        if (ContentPhase.Candidate(stack, path, ContentLoadPhase.ModuleLoaded) is not { } candidate) return EncounterTables.Disabled(path + " missing");
        var read = stack.Read(candidate);
        if (read.Status != ContentReadStatus.Read) return EncounterTables.Disabled($"{path} {read.Status}");
        var parsed = Arcanum.Data.Messages.MesFile.Parse(read.Bytes, new());
        if (parsed.Status != Arcanum.Data.Messages.MesParseStatus.Parsed) return EncounterTables.Disabled($"{path} {parsed.Status} line {parsed.Line}");
        return EncounterTables.Parse(parsed.File!.Messages.Select(m => (m.Number, System.Text.Encoding.Latin1.GetString(m.Bytes.Span))).ToArray());
    }

    // Read each authored start-map sector once while the stack is open. Generated wilderness and refused
    // sectors contribute zero. Only anchors need the actual ID (including known zeros) for the hero area gate.
    private static (Dictionary<TravelSector, int> Anchors, HashSet<TravelSector> Remote) ReadAreaTownMaps(
        WorldCatalog catalog, WorldMap map, WorldAreaTable areas, CancellationToken token)
    {
        var anchors = new Dictionary<TravelSector, int>();
        foreach (var area in areas.Areas)
            anchors.TryAdd(WorldTravelGeometry.Sector(new(area.Location.X, area.Location.Y)), 0);

        var remote = new HashSet<TravelSector>();
        foreach (var coordinate in map.SectorFiles)
        {
            token.ThrowIfCancellationRequested();
            if (catalog.ReadSector(map, coordinate).Sector?.MetadataAndSound is not { Count: > 0 } metadata || metadata[0] == 0) continue;
            var sector = new TravelSector(coordinate.X, coordinate.Y);
            if (anchors.ContainsKey(sector)) anchors[sector] = metadata[0];
            else remote.Add(sector);
        }
        return (anchors, remote);
    }

    /// <summary>The picture: each pixel shows the terrain type of the sector at its centre, darker where travel is blocked, with
    /// the sectors that have their own file brightened.</summary>
    internal static byte[] Draw(long width, int size, WorldTerrainGrid grid, TerrainTypeTable types, WorldTravelSectors sectors)
    {
        var rgba = new byte[checked(size * size * 4)];
        var colours = types.Types.Select(t => Colour(t.Name)).ToArray();
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var pixel = PixelOf(x, y);
                var sector = WorldTravelGeometry.Sector(WorldTravelGeometry.Location(pixel, width));
                var (r, g, b) = (8, 8, 16);
                if (sector.X >= 0 && sector.Y >= 0 && sector.X < grid.Header.WidthSectors && sector.Y < grid.Header.HeightSectors)
                {
                    var word = new TerrainWord(grid[(int)sector.X, (int)sector.Y]);
                    if (word.Value != TerrainWord.OutsideGrid && word.Base < colours.Length) (r, g, b) = colours[word.Base];
                    if (!sectors.Passes(sector.X, sector.Y)) (r, g, b) = (r * 3 / 5, g * 3 / 5, b * 3 / 5);
                    else if (sectors.TerrainBlocked(sector.X, sector.Y)) (r, g) = (Math.Min(255, r + 70), Math.Min(255, g + 60));
                }
                var at = (y * size + x) * 4;
                rgba[at] = (byte)r; rgba[at + 1] = (byte)g; rgba[at + 2] = (byte)b; rgba[at + 3] = 255;
            }
        return rgba;
    }

    // A diagnostic colour by the type's folder name (the project's choice, not the original's map art).
    private static (int R, int G, int B) Colour(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("water")) return (40, 80, 160);
        if (n.Contains("mountain")) return n.Contains("snow") ? (200, 200, 210) : n.Contains("desert") ? (160, 130, 90) : (120, 110, 100);
        if (n.Contains("snow")) return (225, 230, 235);
        if (n.Contains("desert") || n.Contains("scorched")) return (205, 180, 120);
        if (n.Contains("swamp")) return (95, 110, 70);
        if (n.Contains("void")) return (110, 90, 120);
        if (n.Contains("jungle") || n.Contains("forest")) return (50, 110, 55);
        if (n.Contains("deforested")) return (130, 120, 80);
        return (110, 150, 80);
    }
}
