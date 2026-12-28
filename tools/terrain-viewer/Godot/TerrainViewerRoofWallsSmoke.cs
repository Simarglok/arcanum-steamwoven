using Arcanum.Data.Area;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// Native observation (stage "roof-walls", only when named, map mode on the town sector 1409,1314): a wall the wall check made see-through under a faded roof is not drawn (0x43B390, ledger R6486-1). Of
// the cells the hero can walk to, the one that leaves the most walls in view out is taken (or the world cell ARC_ROOF_WALLS_AT=X,Y names). The picture with the rule and the one without it must differ, and
// the walls be drawn in the second only. ARC_ROOF_WALLS_CAPTURE=PREFIX saves both (PREFIX-after.png with the rule, PREFIX-before.png without).
public partial class ViewerToolsApp
{
    private async Task RunRoofWallsSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-6486 roof-walls smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_ROOF_WALLS_FAILED");
        }
        if (_readyArea is not { } area || _canvas is null || _worldActor.Session is not AreaGridSession session || area.Plan.Roofs.Count == 0)
        { GD.Print($"ARC-RENDER-6486 native-smoke roof-walls NONE map={_readyMapName}"); return; }
        var map = new AreaMapRuntime(area.Snapshot, session.Snapshot, session.Chart);
        AreaRoofGrid Roofs() => new(area.Plan.Roofs.Select(roof => roof.Roof));
        IReadOnlySet<AreaObjectKey> LeftOut(AreaRoofGrid grid, AreaWallCheck check, AreaRoofWalls walls, CellCoord cell)
        {
            var at = map.Chart.ToWorld(cell);
            check.Reset(); grid.Recalc(at.X, at.Y); walls.Follow(check.Recalculate(at.X, at.Y));
            var left = walls.LeftOut; grid.FillOff(at.X, at.Y);
            return left;
        }
        var probeGrid = Roofs(); var probeCheck = new AreaWallCheck(area.Walls); var probe = new AreaRoofWalls(probeGrid, area.Walls);
        CellCoord best = default; var most = 0; var searched = 0;
        if (System.Environment.GetEnvironmentVariable("ARC_ROOF_WALLS_AT") is { Length: > 0 } named)
        {
            var parts = named.Split(',').Select(part => long.Parse(part, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var chartCell = map.Chart.ToChart(new(parts[0], parts[1])); best = new(checked((int)chartCell.X), checked((int)chartCell.Y));
            most = LeftOut(probeGrid, probeCheck, probe, best).Count;
        }
        else
        {
            var routes = new AreaRouteSource(map.Steps, map.Chart);
            var start = session.State.CommittedCell; var seen = new HashSet<CellCoord> { start }; var queue = new Queue<CellCoord>([start]);
            while (queue.TryDequeue(out var cell) && searched < 6000)
            {
                searched++;
                if (LeftOut(probeGrid, probeCheck, probe, cell).Count is var count && count > most) (best, most) = (cell, count);
                foreach (var direction in Enum.GetValues<NeighborDirection>())
                {
                    var next = RoutePlanner.Neighbor(cell, direction);
                    if (!seen.Contains(next) && routes.Contains(next) && routes.Assess(cell, direction) == RouteStepVerdict.Open) { seen.Add(next); queue.Enqueue(next); }
                }
            }
        }
        Require(most > 0, $"no cell leaves a wall out (searched {searched})");
        var hud = _hud!.Visible; var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _hud.Visible = false; _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        EnsurePromptStrip(); var strip = _promptLayer!; var stripShown = strip.Visible; strip.Visible = false;
        try
        {
            AreaSmokePlace(map, best); ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            using var after = await SettledWallFrame();
            var left = _areaRoofWalls!.LeftOut;
            Require(left.Count > 0, "the viewer leaves no wall out where the rule does");
            int Drawn() => _canvas.AreaVisibleCommands.Count(command => command.Identity is { } key && left.Contains(key));
            var drawnAfter = Drawn();
            _canvas.SetAreaWallsLeftOut(null);
            using var before = await SettledWallFrame();
            var drawnBefore = Drawn();
            _canvas.SetAreaWallsLeftOut(left);
            byte[] a = after.GetData(), b = before.GetData(); var stride = a.Length / (after.GetWidth() * after.GetHeight()); var changed = 0;
            Require(a.Length == b.Length, "the two captures have one size");
            for (var at = 0; at < a.Length; at += stride) if (!a.AsSpan(at, stride).SequenceEqual(b.AsSpan(at, stride))) changed++;
            if (System.Environment.GetEnvironmentVariable("ARC_ROOF_WALLS_CAPTURE") is { Length: > 0 } capture)
                Require(after.SavePng(capture + "-after.png") == Error.Ok && before.SavePng(capture + "-before.png") == Error.Ok, "the captures are saved");
            Require(drawnAfter == 0 && drawnBefore > 0 && changed > 0, $"walls left out {left.Count}, drawn with the rule {drawnAfter}, without it {drawnBefore}, changed pixels {changed}");
            GD.Print("ARC-RENDER-6486 native-smoke roof-walls PASS " + System.Text.Json.JsonSerializer.Serialize(new
            { Map = _readyMapName, Cell = map.Chart.ToWorld(best), LeftOut = left.Count, DrawnWithoutTheRule = drawnBefore, ChangedPixels = changed, Searched = searched }));
        }
        finally
        {
            _hud.Visible = hud; strip.Visible = stripShown; ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime); ResetAreaRoofs();
        }
    }
}
