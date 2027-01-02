using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The part of the stage "stick-walk" for the body that glides (<see cref="HeroGlide"/>), on the installed map: let go anywhere in a tile he stops within 150 ms on the cell that counts, the body, the texts over it and the camera
    /// agree, and combat mode brings him to the middle within 150 ms. With the option off he stands in the middle. ARC_STICK_GLIDE_CAPTURE=PREFIX saves each frame of 0.05 s as PREFIX-ANGLE-MODE-NNNN.png and the way in PREFIX-way.csv.
    /// </summary>
    private async Task StickGlideAsync(Func<AreaGridSession> grid, Func<Vec2, Task> frame, Func<Task> rest, Action<bool, string> require)
    {
        const int within = 3;
        var capture = System.Environment.GetEnvironmentVariable("ARC_STICK_GLIDE_CAPTURE") is { Length: > 0 } path ? System.IO.Path.GetFullPath(path) : null;
        var (settings, hud, session) = (_gameSettings, _hud?.Visible == true, _areaSession!);
        var way = new List<string> { "angle,glides,frame,grid_x,grid_y,body_x,body_y" };
        try
        {
            if (capture is not null && _hud is not null) _hud.Visible = false;
            foreach (var angle in new[] { 20, 130, 240 })
            {
                var stick = new Vec2(Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180));
                var source = RouteSourceFor(grid());
                // Ground that is free round every cell of the way, so nothing makes him lean back.
                bool Open(CellCoord at)
                {
                    var course = new StickCourse();
                    for (var i = 0; i < 26; i++)
                    {
                        for (var beside = 0; beside < 8; beside++) if (!HeldWay.Free(source, at, (NeighborDirection)beside)) return false;
                        course.Aim(stick.X, stick.Y); course.Moved(at);
                        at = RoutePlanner.Neighbor(at, course.Next().Way);
                    }
                    return true;
                }
                CellCoord? found = null;
                foreach (var cell in SmokeReachable(grid()).Order) if (Open(cell)) { found = cell; break; }
                require(found is not null, $"free ground for a line of {angle} degrees");
                foreach (var glides in new[] { false, true })
                {
                    _gameSettings = settings with { PadPreferences = settings.PadPreferences with { AnyAngle = true, Glides = glides } }; ConfigureControllers();
                    AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, grid().Snapshot, grid().Chart), found!.Value); await rest();
                    var (number, off) = (0, 0d);
                    async Task Step(Vec2 push)
                    {
                        await frame(push);
                        var (foot, offset) = (_worldActor.FootAnchor, _worldActor.Glide.Offset);
                        way.Add(FormattableString.Invariant($"{angle},{(glides ? 1 : 0)},{number},{foot.X - offset.X:F2},{foot.Y - offset.Y:F2},{foot.X:F2},{foot.Y:F2}"));
                        if (capture is not null)
                        {
                            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                            using var image = GetViewport().GetTexture().GetImage();
                            require(image.SavePng($"{capture}-{angle}-{(glides ? "glides" : "cells")}-{number:D4}.png") == Error.Ok, "a picture is saved");
                        }
                        number++;
                    }
                    for (var push = 0; push < 4; push++)
                    {
                        for (var i = 0; i < 17 + push; i++) await Step(stick);
                        var counts = grid().State.CommittedCell;
                        for (var i = 0; i <= within; i++) await Step(default);
                        var stands = _worldActor.FootAnchor;
                        for (var i = 0; i < 12; i++) await Step(default);
                        var label = $"angle={angle} glides={glides} push={push} cell={grid().State.CommittedCell} off={_worldActor.Glide.Offset.X:F1},{_worldActor.Glide.Offset.Y:F1}";
                        GD.Print("stick-walk glide " + label);
                        require(grid().State.Phase == MovementPhase.Settled, "he stands: " + label);
                        off = Math.Max(off, _worldActor.Glide.Offset.Length);
                        if (!glides) { require(_worldActor.Glide.Offset == default, "in the middle: " + label); continue; }
                        // One frame more: the grid works a frame behind the stick.
                        require(stands == _worldActor.FootAnchor, "at rest after 150 ms: " + label);
                        require(counts == grid().State.CommittedCell, $"on the cell that counted, {counts}: " + label);
                        var (drawn, texts) = (_readyActorInput!, _worldActor.DrawnOffset(grid().State));
                        require((drawn.InstanceOffsetX, drawn.InstanceOffsetY) == (texts.X, texts.Y) && Math.Abs(texts.X - _worldActor.Glide.Offset.X) <= 1, "the body and its texts stand at one place: " + label);
                        require(session.QueryActor().Cell is var saved && grid().Chart.ToWorld(grid().State.CommittedCell) is var world && (saved.X, saved.Y) == (world.X, world.Y), "the session has the cell: " + label);
                    }
                    if (!glides) continue;
                    require(off > 5, $"he stood off the middle, {off:F1} points at most");
                    // frames: short pushes of the stage's own clock until he stands off the middle
                    for (var i = 0; i < 20 && _worldActor.Glide.Offset.Length < 3; i++) { for (var k = 0; k < 11 + i % 3; k++) await Step(stick); for (var k = 0; k < 5; k++) await Step(default); }
                    var (before, cell) = (_worldActor.Glide.Offset, grid().State.CommittedCell);
                    require(before.Length >= 3, "off the middle before the fight");
                    void Fight(bool on) => require(session.SetCombatMode(session.Version, SessionCombatant.Hero, on, SessionCombatModeContext.RealTime) is not null && HeroInCombatMode == on, $"combat mode {on}");
                    Fight(true);
                    try
                    {
                        for (var i = 0; i < within; i++) await Step(default);
                        require(_worldActor.Glide.Offset == default && grid().State.CommittedCell == cell, $"combat mode: in the middle of {cell} within 150 ms, from {before} to {_worldActor.Glide.Offset}");
                        for (var i = 0; i < 20; i++) { await Step(i < 10 ? stick : default); require(_worldActor.Glide.Offset == default, "in combat mode from middle to middle"); }
                    }
                    finally { Fight(false); }
                    await rest();
                }
            }
            if (capture is not null) System.IO.File.WriteAllLines(capture + "-way.csv", way);
        }
        finally { if (_hud is not null) _hud.Visible = hud; _gameSettings = settings; ConfigureControllers(); }
        GD.Print("stick-walk glide PASS");
    }
}
