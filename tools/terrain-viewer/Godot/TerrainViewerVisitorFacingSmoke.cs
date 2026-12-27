using Arcanum.Data.Area;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation of the follower-home stage (ARC-RENDER-5871): the carried companion, turned another way than its map data draws it, is drawn in its own facing at once, by a group built again and after a quick save and load, before
    // it takes a step (the rotation of an object's art travels with it, 0x4D39A0); facing as its map data and unmoved it is its T0 frame. ARC_VISITOR_FACING_CAPTURE (a path prefix) saves views; they stay local.
    private async Task CheckVisitorFacingSmokeAsync(string entity, Action<bool, string> require)
    {
        if (_canvas is null || _readyArea is not { } area) { GD.Print("ARC-RENDER-5871 native-smoke visitor-facing NONE (no map)"); return; }
        var (aiBefore, focused, hudWas, library) = (_aiForSmoke, _worldFocused, _hud?.Visible ?? false, _saveLibraryForSelfTest);
        var capture = System.Environment.GetEnvironmentVariable("ARC_VISITOR_FACING_CAPTURE");
        var saves = System.IO.Directory.CreateTempSubdirectory("arc-render-5871-").FullName;
        // The quick save the transfer stage loads after this one stays as it is.
        _saveLibraryForSelfTest = new(saves);
        AreaCompanion Companion() => _areaCompanions!.Companions.Single(c => c.Entity == entity);
        AreaDrawCommand Body() => _canvas!.AreaVisibleCommands.Single(c => c.Identity == Companion().Key);
        AreaDrawCommand T0() => _areaCompanions!.Commands().Single(c => c.Identity == Companion().Key);
        async Task Show(string name, IReadOnlyList<AreaDrawCommand>? bodies)
        {
            _canvas!.SetAreaMovingBodies(bodies);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (capture is not { Length: > 0 }) return;
            var at = T0().Destination;
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(at.X + at.Width / 2d, at.Y + at.Height / 2d), WorldViewport, 2);
            if (_hud is not null) _hud.Visible = false;
            _canvas.SetActorVisibilityForReadback(false);
            // The moved view publishes the world's own bodies again; the asked ones are set over them.
            for (var i = 0; i < 3; i++) { _canvas.SetAreaMovingBodies(bodies); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            _canvas.SetActorVisibilityForReadback(true);
            require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        // The body on the canvas is frame 0 of the stand of its own art turned to `facing`.
        async Task Stands(NeighborDirection facing, string name)
        {
            await Show(name, AreaMovingCommands());
            var body = Body();
            var visual = TryBodyVisual(body.Visual, out var shown) ? shown : Companion().Template.Visuals[body.Visual];
            var wanted = _bodies.BodyMovesOf(area, visual).Stand?.Pose((int)facing, 0);
            require(Companion().Facing == facing && wanted is not null && body.Frame == wanted.Key && body.FlipX == wanted.FlipX,
                $"{name}: drawn facing {(int)facing}: companion {(int)Companion().Facing}, frame {body.Frame.Policy} group {body.Frame.Group} flip {body.FlipX}, wanted group {wanted?.Key.Group} flip {wanted?.FlipX}");
        }
        void Turn(NeighborDirection facing)
        {
            _areaCompanions!.FaceTo(entity, RoutePlanner.Neighbor(Companion().Grid.State.CommittedCell, facing));
            require(Companion().Facing == facing && RecordAreaCompanions("smoke"), $"the companion turned to {(int)facing} and is recorded");
        }
        try
        {
            // Without the AI host no fidget and no weapon in hand stand in for the plain stand, and the companion takes no step.
            _worldFocused = false; _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            // A step it is on ends first: only a settled companion turns.
            // frames: each iteration steps the synthetic world clock
            for (var i = 0; i < 100 && Companion().Grid.State.Phase != MovementPhase.Settled; i++) { TechSmokeFrame(); FlushSpellLog(null); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            require(Companion().Grid.State.Phase == MovementPhase.Settled, "the companion stands");
            var map = Companion().Template.MapFacing;
            var away = (NeighborDirection)(((int)map + 4) % 8);
            Turn(map); BindAreaCompanions();
            await Show("map-facing", AreaMovingCommands());
            require(!Companion().Cycle.Moved && Body().Frame == T0().Frame, "unmoved and facing as its map data it is its T0 frame");
            Turn(away);
            await Stands(away, "turned");
            BindAreaCompanions();
            require(!Companion().Cycle.Moved, "the group built again starts a new gait clock");
            await Show("before", _areaCompanions!.Commands());
            await Stands(away, "rebuilt");
            var session = _areaSession;
            QuickSave(); QuickLoad();
            require(_areaSession is { } loaded && !ReferenceEquals(loaded, session), "the quick load gave a new session: " + _quickSaveStatus);
            require(SpellCasterNow() is not null || _combatHost is null, "the loaded session has its cast host");
            require(!Companion().Cycle.Moved, "the loaded companion took no step");
            await Stands(away, "loaded");
            GD.Print($"ARC-RENDER-5871 native-smoke visitor-facing PASS visitor={entity} map={CurrentAreaMap} facing={(int)away} mapFacing={(int)map} frame={Body().Frame.Group}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            _saveLibraryForSelfTest = library; _aiForSmoke = aiBefore; _worldFocused = focused;
            try { System.IO.Directory.Delete(saves, recursive: true); } catch (System.IO.IOException) { }
        }
    }
}
