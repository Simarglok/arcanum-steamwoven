using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaRoofs.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // Native observation (ARC-RENDER-022, map mode): next to a roof, outside it, the roof is drawn over the view; a click on
    // an opaque roof pixel over a pickable body picks nothing (checked when the view has one); standing on a tile whose
    // block band holds it fills that roof (it floods through the roof and is not drawn any more).
    private async Task RunAreaRoofSmokeAsync()
    {
        if (_areaRoofGrid is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession session)
        { GD.Print($"ARC-RENDER-022 native-smoke roofs NONE map={_readyMapName}"); return; }
        var map = new AreaMapRuntime(area.Snapshot, session.Snapshot, session.Chart);
        var routes = new AreaRouteSource(map.Steps, map.Chart);
        // From the spawn, the first reachable tile whose recalculation fills a roof, and the last reachable tile without a
        // roof met before it on the search.
        var start = session.State.CommittedCell;
        var seen = new HashSet<Arcanum.Simulation.Movement.CellCoord> { start }; var queue = new Queue<Arcanum.Simulation.Movement.CellCoord>([start]);
        Arcanum.Simulation.Movement.CellCoord? inside = null, outside = null;
        while (queue.TryDequeue(out var cell) && seen.Count < 60000)
        {
            var world = map.Chart.ToWorld(cell);
            if (_areaRoofGrid.Art(world.X, world.Y) is null) outside = cell;
            else
            {
                var probe = new AreaRoofGrid(area.Plan.Roofs.Select(roof => roof.Roof)); probe.Recalc(world.X, world.Y);
                if (probe.Revision > 0 && outside is not null && Math.Max(Math.Abs(cell.X - outside.Value.X), Math.Abs(cell.Y - outside.Value.Y)) <= 12) { inside = cell; break; }
            }
            foreach (var direction in Enum.GetValues<Arcanum.Simulation.Movement.NeighborDirection>())
            {
                var next = Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(cell, direction);
                if (seen.Contains(next) || !routes.Contains(next) || routes.Assess(cell, direction) != Arcanum.Simulation.Navigation.RouteStepVerdict.Open) continue;
                seen.Add(next); queue.Enqueue(next);
            }
        }
        if (inside is not { } under || outside is not { } open)
        { GD.Print($"ARC-RENDER-022 native-smoke roofs NO-REACHABLE-ROOF map={_readyMapName} searched={seen.Count}"); return; }
        _hud!.Visible = false;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        try
        {
            // An earlier stage may have walked the PC under a roof (ARC-COMBAT-006: the hero's combat-mode run, for one); a placement
            // is a fresh start, so the roofs start again from the map's stored state.
            AreaSmokePlace(map, open); ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            await RoofFrames();
            var drawnOutside = _canvas!.AreaVisibleRoofCount;
            using var before = GetViewport().GetTexture().GetImage();
            var transform = AreaDrawItem.RasterTransform(GetViewport());
            var roofCommands = _areaRoofDraws.Values.Where(d => !_areaRoofGrid.State(d.Roof).Fill).Select(d => d.Command).ToArray();
            // A roof pixel the hit test accepts, preferably one over a body the pick would find without the roof.
            Vector2? roofPixel = null, overBody = null;
            for (var y = 0; y < before.GetHeight() && overBody is null; y += 3)
            for (var x = 0; x < before.GetWidth() && overBody is null; x += 3)
            {
                var point = new Vector2(x + .5f, y + .5f);
                if (!roofCommands.Any(c => AreaAlphaAt(c, area.Frames, transform, x, y) != 0) || !AreaRoofHit(point)) continue;
                roofPixel ??= point;
                if (AreaObjectAtScreen(point, roofs: false) is not null) overBody = point;
            }
            if (drawnOutside == 0 || roofPixel is null) throw new InvalidOperationException($"AREA_ROOF_NOT_DRAWN drawn={drawnOutside}");
            if (overBody is { } pixel && AreaObjectAtScreen(pixel) is not null) throw new InvalidOperationException("AREA_ROOF_PICKED_THROUGH");
            var hiddenBefore = _areaRoofGrid.Records.Count(r => _areaRoofGrid.State(r).Fill);
            AreaSmokePlace(map, under); PublishWorldSelection();
            var hiddenInside = _areaRoofGrid.Records.Count(r => _areaRoofGrid.State(r).Fill);
            var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_ROOF_CAPTURE");
            if (!string.IsNullOrWhiteSpace(capture))
            {
                _camera.ResetWorld(WorldAnchor, WorldViewport, 1); await RoofFrames();
                using var hidden = GetViewport().GetTexture().GetImage();
                if (before.SavePng(capture + "-outside.png") != Error.Ok || hidden.SavePng(capture + "-inside.png") != Error.Ok)
                    throw new InvalidOperationException("AREA_ROOF_CAPTURE_FAILED");
            }
            if (hiddenInside <= hiddenBefore) throw new InvalidOperationException($"AREA_ROOF_NOT_FILLED before={hiddenBefore} inside={hiddenInside}");
            GD.Print("ARC-RENDER-022 native-smoke roofs PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Map = _readyMapName, Blocks = _areaRoofGrid.Count, Outside = map.Chart.ToWorld(open), Inside = map.Chart.ToWorld(under),
                DrawnOutside = drawnOutside, HiddenBefore = hiddenBefore, HiddenInside = hiddenInside, PickOverBody = overBody is not null,
                Parity = "NOT_VERIFIED" }));
        }
        finally
        {
            _hud.Visible = true; ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    private async Task RoofFrames()
    {
        for (var frame = 0; frame < 3; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
    }
}
