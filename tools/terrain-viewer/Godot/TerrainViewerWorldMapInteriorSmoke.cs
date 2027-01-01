using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// Stage "worldmap-interior", only when named (ledger WM5, WM7, WM12): on a map that is not the start map W opens the world map around the location of the map's own
// area, where no journey starts, but a point of a kept route can be taken back (ARC-UI-6970); a map without an area refuses with message 605; and a Teleportation pick made there lands on the start map. It ends on the start map.
// ARC_WORLD_MAP_INTERIOR_CAPTURE=PREFIX (needs a window) saves PREFIX-map.png and PREFIX-continent.png.
public partial class ViewerToolsApp
{
    private async Task RunWorldMapInteriorSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-6348 native-smoke worldmap-interior FAIL " + why);
            throw new InvalidOperationException("ARC-UI-6348 world map off the start map: " + why);
        }
        if (_areaSession is not { } session) { GD.Print("ARC-UI-6348 native-smoke worldmap-interior NONE (no area session)"); return; }
        for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
        Require(_worldMapData is { Data: not null }, $"world map data {_worldMapData?.Status} {_worldMapData?.Detail}");
        var read = _worldMapData!;
        var data = read.Data!;
        var from = CurrentAreaMap;
        if (from == data.StartRuntime || data.MapAreas.GetValueOrDefault(from) is not (> 0 and var area)) { GD.Print($"ARC-UI-6348 native-smoke worldmap-interior NONE (map {from} is the start map or has no area)"); return; }
        for (long until = 0; _worldMapArtTask is { IsCompleted: false } && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var (simulatedFocus, focused) = (_worldFocusSimulationForSelfTest, _worldFocused);
        (_worldFocusSimulationForSelfTest, _worldFocused) = (true, true);
        try
        {
            InventoryKey(Key.W);
            Require(WorldMapOpen && _worldMap is not null, "W opened the world map: " + _worldMapStatus);
            var map = _worldMap!;
            var view = _worldMapPanel!.ArtView;
            var place = WorldTravelGeometry.Pixel(data.TravelAreas[area].Location, data.Width);
            Require(_worldMapPanel.ArtMode && view.Kind == AreaWorldMapKind.Map, $"the original look is up in the map view (kind {view.Kind})");
            Require(map.HasPosition && !map.Walkable && map.Position == place, $"the party is shown at the area {area}: {map.Position} for {place}");
            var rect = AreaWorldMapArtLayout.View;
            Require(view.Offset == AreaWorldMapArtLayout.CentreOn(place.X, place.Y, view.MaxOffset, view.PixelsPerUnit), $"the view is centred on the area: offset {view.Offset}");
            Require(!_worldMapPanel.TravelShownForSelfTest(), "there is no Travel button");
            view.LeftForSelfTest(new Vector2(rect.X + rect.Width / 2f + 30, rect.Y + rect.Height / 2f + 30), true);
            view.LeftForSelfTest(new Vector2(rect.X + rect.Width / 2f + 30, rect.Y + rect.Height / 2f + 30), false);
            Require(map.Waypoints.Count == 0, "a click sets no route point");
            InventoryKey(Key.Enter);
            Require(WorldMapOpen && !map.Travelling, "Enter starts no journey");
            await WorldMapInteriorShotAsync("map");
            Require(view.ToggleKind() && view.Kind == AreaWorldMapKind.Continent, "Z shows the continent view");
            await WorldMapInteriorShotAsync("continent");
            InventoryKey(Key.W);
            Require(!WorldMapOpen, "W closes the map");

            await KeptRoutePointsGoAsync(session, data, place, Require);

            // The same map with its row of the map list gone.
            _worldMapData = read with { Data = WithoutMapAreas(data) };
            await WorldMapRefusalAsync(605, () => InventoryKey(Key.W));
            Require(!WorldMapOpen, "a map without an area opens no map");
            _worldMapData = read;

            var target = await TeleportFromInteriorAsync(session, data, Require);
            GD.Print("ARC-UI-6348 native-smoke worldmap-interior PASS " + System.Text.Json.JsonSerializer.Serialize(new { From = from, Area = area, place.X, place.Y, Target = target }));
        }
        finally
        {
            _worldMapData = read;
            if (WorldMapOpen) EndWorldMap();
            (_worldFocusSimulationForSelfTest, _worldFocused) = (simulatedFocus, focused);
        }
    }

    /// <summary>The points of a route left on the start map go here too (WM98): by the right release in the map view, by Delete in the continent view.</summary>
    private async Task KeptRoutePointsGoAsync(GameSessionOwner session, AreaWorldMapData data, WorldMapPixel place, Action<bool, string> require)
    {
        // Points the walk can reach, near the middle of the view that opens here, from a place beside the area.
        (int X, int Y)[] around = [(-60, -40), (60, -40), (60, 40), (-60, 40), (0, -60), (0, 60), (-90, 0), (90, 0)];
        var left = around.Select(from =>
        {
            var map = new AreaWorldMap(data, session, WorldTravelGeometry.Location(new(place.X + from.X, place.Y + from.Y), data.Width));
            foreach (var (x, y) in around) if (map.Waypoints.Count < 3) map.AddWaypoint(new(place.X + x, place.Y + y));
            return map;
        }).MaxBy(map => map.Waypoints.Count)!;
        require(left.Waypoints.Count == 3, $"a route of three points was planned ({left.Waypoints.Count})");
        _keptWorldRoute.Leave(left);
        InventoryKey(Key.W);
        require(WorldMapOpen && _worldMap is { Walkable: false, Waypoints.Count: 3 }, "W shows the kept route");
        var view = _worldMapPanel!.ArtView;
        await WorldMapInteriorShotAsync("route");
        view.RightReleaseForSelfTest();
        require(_worldMap!.Waypoints.Count == 2, "a right release in the map view takes the last point back");
        await WorldMapInteriorShotAsync("route-shorter");
        require(view.ToggleKind() && view.Kind == AreaWorldMapKind.Continent, "Z shows the continent view over the route");
        InventoryKey(Key.Delete);
        require(_worldMap.Waypoints.Count == 1, "Delete in the continent view takes the next one back");
        InventoryKey(Key.W);
        InventoryKey(Key.W);
        require(WorldMapOpen && _worldMap is { Waypoints.Count: 1 } && _worldMap.Waypoints[0].Pixel == left.Waypoints[0].Pixel, "the next open shows the shortened route");
        InventoryKey(Key.Delete);
        InventoryKey(Key.Delete);
        require(_worldMap!.Waypoints.Count == 0, "the last point goes, and an empty list does nothing");
        InventoryKey(Key.W);
        require(!WorldMapOpen, "W closes the map after the route");
        GD.Print("ARC-UI-6970 native-smoke worldmap-interior-route PASS");
    }

    private static AreaWorldMapData WithoutMapAreas(AreaWorldMapData data) => new(data.StartMap, data.StartRuntime, data.Areas, data.Sectors, data.Width, data.PictureSize, data.Picture,
        data.AreaTownMaps, data.AntiTeleport, null, data.Encounters, data.RemoteTownSectors);

    /// <summary>The Teleportation spell cast off the start map: a pick of a known area lands there on the start map, not on the map the hero stands on.</summary>
    private async Task<int> TeleportFromInteriorAsync(GameSessionOwner session, AreaWorldMapData data, Action<bool, string> require)
    {
        var host = NewSpellTeleportHost();
        var target = Enumerable.Range(1, data.TravelAreas.Count - 1).First(a => data.TravelAreas[a].Location is { X: > 0, Y: > 0 } at
            && host.Allowed(SessionSpellCaster.Hero, new(unchecked((uint)at.X), unchecked((uint)at.Y)))
            && Math.Max(Math.Abs((long)(at.X & 63) - 32), Math.Abs((long)(at.Y & 63) - 32)) >= 8); // away from the middle of its sector
        require(session.DiscoverArea(session.Version, target).Disposition != GameSessionDisposition.Rejected, "the target area was made known");
        CastTeleportationForSmoke(require);
        require(TeleportPick(data.TravelAreas[target].Location) && !WorldMapOpen && _mapHandoff is not null, "the pick started the landing: " + _worldMapStatus);
        for (long until = 0; (_mapHandoff is not null || !ReferenceEquals(_areaSession, session)) && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(_mapHandoff is null && ReferenceEquals(_areaSession, session), "the start map loaded with the session carried");
        require(session.QueryActor().Map.RuntimeMap == data.StartRuntime && CurrentAreaMap == data.StartRuntime, $"the hero landed on the start map: {session.QueryActor().Map.RuntimeMap}");
        var (place, stands) = (data.TravelAreas[target].Location, session.QueryActor().Cell);
        require((stands.X, stands.Y) == ((int)place.X, (int)place.Y) && PcCell() == (place.X, place.Y), $"the hero stands on the area's own tile ({place.X},{place.Y}): {stands}, drawn at {PcCell()}");
        return target;
    }

    /// <summary>The hero's Teleportation spell, by the cast host: the world map opens in its teleport mode.</summary>
    private void CastTeleportationForSmoke(Action<bool, string> require)
    {
        var caster = SpellCasterNow() ?? throw new InvalidOperationException("ARC-UI-6348: no cast host");
        var hero = caster.RunObject(SessionSpellCaster.Hero) ?? throw new InvalidOperationException("ARC-UI-6348: no hero");
        var (x, y) = PcCell();
        var spot = new SpellLocation(checked((uint)x), checked((uint)y));
        for (var component = 0; component < 4; component++)
        {
            caster.Apply(new SpellRun(0, 4, SpellRunAction.Begin, hero, hero, spot, hero, spot, null, SpellRunFlags.Active), component, new(hero, spot));
            FlushSpellLog(null);
        }
        require(WorldMapOpen && _teleportMode is { Spell: 4 }, "the cast opened the world map in its teleport mode: " + _worldMapStatus);
    }

    private async Task WorldMapInteriorShotAsync(string name)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_WORLD_MAP_INTERIOR_CAPTURE") is { Length: > 0 } prefix) await CaptureWorldMapRefusalAsync($"{prefix}-{name}.png");
    }
}
