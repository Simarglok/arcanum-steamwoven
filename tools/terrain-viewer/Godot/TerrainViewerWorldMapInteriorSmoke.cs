using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// Stage "worldmap-interior", only when named (ledger WM5, WM7, WM12): on a map that is not the start map W opens the world map around the location of the map's own
// area, where nothing but looking is possible; a map without an area refuses with message 605; and a Teleportation pick made there lands on the start map. It ends on the start map.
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
