using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The part of the stage "stick-walk" for the option Stick Walks (<see cref="StickCourse"/>): over free ground the hero goes where the stick points, without a stand and with one facing, and with the option off along one of eight
    /// directions. ARC_STICK_COURSE_CAPTURE=PREFIX saves each frame of 0.05 s as PREFIX-ANGLE-MODE-NNN.png.
    /// </summary>
    private async Task StickCourseAsync(Func<AreaGridSession> grid, Func<Vec2, Task> frame, Func<Task> rest, Action<bool, string> require)
    {
        const int steps = 12;
        var capture = System.Environment.GetEnvironmentVariable("ARC_STICK_COURSE_CAPTURE");
        var (settings, hud) = (_gameSettings, _hud?.Visible == true);
        static (double X, double Y) Seen(CellCoord from, CellCoord to) => ((to.Y - from.Y - (to.X - from.X)) * 40d, (to.X - from.X + to.Y - from.Y) * 20d);
        // The cells of the line from here, null where one of its steps is not free.
        static bool Open(AreaRouteSource source, CellCoord from, Vec2 stick, int count)
        {
            var course = new StickCourse();
            for (var i = 0; i < count; i++)
            {
                course.Aim(stick.X, stick.Y); course.Moved(from);
                var way = course.Next().Way;
                if (!HeldWay.Free(source, from, way)) return false;
                from = RoutePlanner.Neighbor(from, way);
            }
            return true;
        }
        try
        {
            if (capture is { Length: > 0 } && _hud is not null) _hud.Visible = false;
            foreach (var angle in new[] { 45, 10, 130, 240 })
            {
                var stick = new Vec2(Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180));
                var (source, straight) = (RouteSourceFor(grid()), DiagnosticGridActor.Resolve(stick)!.Value);
                bool Straight(CellCoord at) { for (var i = 0; i < steps + 2; i++) { if (!HeldWay.Free(source, at, straight)) return false; at = RoutePlanner.Neighbor(at, straight); } return true; }
                CellCoord? found = null;
                foreach (var cell in SmokeReachable(grid()).Order) if (Straight(cell) && Open(source, cell, stick, steps + 2)) { found = cell; break; }
                require(found is not null, $"free ground for a line of {angle} degrees");
                foreach (var line in new[] { false, true })
                {
                    _gameSettings = settings with { PadPreferences = settings.PadPreferences with { AnyAngle = line } }; ConfigureControllers();
                    AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, grid().Snapshot, grid().Chart), found!.Value); await rest();
                    var (from, cells, facings, stood) = (grid().State.CommittedCell, new List<CellCoord> { grid().State.CommittedCell }, new List<int>(), 0);
                    // frames: a dozen run steps take two to four seconds
                    for (var i = 0; i < 160 && cells.Count <= steps; i++)
                    {
                        await frame(stick);
                        if (grid().State.Phase != MovementPhase.Settled) facings.Add(_worldActor.State.Facing); else if (facings.Count > 0) stood++;
                        if (cells[^1] != grid().State.CommittedCell) cells.Add(grid().State.CommittedCell);
                        if (capture is not { Length: > 0 }) continue;
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        require(image.SavePng(System.IO.Path.GetFullPath($"{capture}-{angle}-{(line ? "any" : "eight")}-{i:D3}.png")) == Error.Ok, "a picture is saved");
                    }
                    var (x, y) = Seen(from, cells[^1]);
                    var off = Math.Abs(Math.IEEERemainder(Math.Atan2(y, x) * 180 / Math.PI - angle, 360));
                    var label = $"angle={angle} any={line} off={off:F1} stood={stood} facings={string.Join("/", facings.Distinct())} cells={string.Join(" ", cells.Select(c => $"{c.X - from.X},{c.Y - from.Y}"))}";
                    GD.Print("stick-walk course " + label);
                    require(cells.Count > steps && stood == 0 && facings.Distinct().Count() == 1, "he goes on without a stand and with one facing: " + label);
                    require(line ? off <= 5 : cells.Zip(cells.Skip(1)).All(step => RoutePlanner.Neighbor(step.First, straight) == step.Second), "the way: " + label);
                    await rest();
                    require(_worldActor.StandingFacing == facings[^1], $"he stands as he went, {_worldActor.StandingFacing}: {label}");
                }
            }
        }
        finally { if (_hud is not null) _hud.Visible = hud; _gameSettings = settings; ConfigureControllers(); }
        GD.Print("stick-walk course PASS");
    }
}
