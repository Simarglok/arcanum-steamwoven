using Arcanum.Simulation.Goals;
using Arcanum.Data.Terrain;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-5144 (stage "walked-offset", only when named; ledger WO1 to WO4): an NPC whose map data stands it off its tile's centre is drawn and lit on the centre once a walk of
    // it is over. Seven installed NPCs have such an offset (for example on "crematorium-lev 1"); on a map without one it prints NONE. ARC_WALKED_OFFSET_CAPTURE (an absolute directory) keeps
    // two PNGs, the body with the map's offset and without it; they stay local (derived from the player's art).
    private async Task RunWalkedNpcOffsetSmokeAsync()
    {
        const string Name = "ARC-RENDER-5144 native-smoke walked-offset ";
        if (_areaSession is null || _canvas is null || _areaAmbient is not { } driver || _readyArea is not { Lighting: { Local: { } all } lighting })
        { GD.Print(Name + "NONE (needs a lit map)"); return; }
        _aiForSmoke = true;
        AreaAiHost? built = null;
        for (long until = 0; _areaSession?.QueryHero() is not null && (built = AreaAiHostNow()) is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (built is not { } host || !ReferenceEquals(host.Session, _areaSession))
        { _aiForSmoke = false; GD.Print(Name + "NONE (no AI host: needs --hero)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-5144 walked-offset smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_WALKED_OFFSET_SMOKE_FAILED");
        }
        var capture = OS.GetEnvironment("ARC_WALKED_OFFSET_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        AreaAiMover? before = null;
        AreaAiNpc? npc = null;
        try
        {
            npc = host.Scene.Npcs.Where(n => n.MapOffset != (0, 0) && NpcT0Body(n.Row.Key) is not null).OrderByDescending(n => Math.Abs(n.MapOffset.X) + Math.Abs(n.MapOffset.Y)).FirstOrDefault();
            if (npc is null) { GD.Print(Name + $"NONE map={_readyMapName} (no NPC of this map has a pixel offset)"); return; }
            before = host.Movers.Of(npc.Entity);
            var tile = TerrainGeometry.Project(checked((int)(npc.Origin.X - all.Chart.OriginX)), checked((int)(npc.Origin.Y - all.Chart.OriginY)));
            async Task<(AreaDrawCommand Command, Color Drawn)> StandAt(bool keepOffset, string name)
            {
                host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, npc.Origin, before?.Facing ?? NeighborDirection.XPlus, npc.MapOffset, keepOffset);
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 2);
                _canvas._areaHeldLight.Clear(); // ARC-RENDER-5680: the stage's jump inside the tile is a new place, not a walk
                _canvas.SetAreaMovingBodies(AreaMovingCommands());
                for (var i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var command = AiMoverCommands().FirstOrDefault(c => c.Identity == npc.Row.Key);
                Require(command is not null, "no moving command");
                if (capture.Length > 0)
                {
                    if (_hud is not null) _hud.Visible = false;
                    for (var i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, "walked-offset-" + name + ".png"));
                    if (_hud is not null) _hud.Visible = hudWas;
                }
                return (command!, _canvas.AreaBodyColorForSmoke(command!).Left);
            }
            await WithAreaSmokeCameraHeld(async () =>
            {
                var (kept, _) = await StandAt(true, "map-offset");
                // ARC-RENDER-5384 (ledger WO7): the end of an action without a walk (a fidget) leaves the body where the walk's end does, and the session keeps it.
                host.RunEndNodes(new GoalRunEnd(new GoalRun(npc.Entity, default, new GoalFrame(GoalType.Fidget)), GoalEndKind.Interrupted, [GoalType.Fidget], 0));
                var acted = AiMoverCommands().First(c => c.Identity == npc.Row.Key);
                var (walked, drawn) = await StandAt(false, "walked");
                Require(acted.Destination == walked.Destination && (acted.StepOffsetX, acted.StepOffsetY) == (walked.StepOffsetX, walked.StepOffsetY), $"an action's end stands the body at {acted.Destination}, a walk's at {walked.Destination}");
                Require(_areaSession!.QueryNpcOffset(npc.Entity) == (0, 0), "the dropped offset is not recorded");
                var shift = (walked.Destination.X - kept.Destination.X, walked.Destination.Y - kept.Destination.Y);
                Require(shift == (-npc.MapOffset.X, -npc.MapOffset.Y), $"the walked body moved by {shift}, not by the offset {npc.MapOffset} taken back");
                Require(lighting.Channels.TryGetValue(walked.Visual, out var channel), "no ART channel");
                // The lights the canvas holds, sampled at the tile's centre with no offset: the body rule must give the same and the canvas must draw it.
                var lit = _canvas._areaCarriedNow ?? LightsNow(all, driver) ?? all;
                var rule = lit.Body(walked, channel, driver.Effective).Left;
                var centre = lit.Body(walked with { StepOffsetX = -npc.MapOffset.X, StepOffsetY = -npc.MapOffset.Y }, channel, driver.Effective).Left;
                Require(rule == centre, "the walked body is not lit at its tile's centre");
                Require(Math.Abs(drawn.R - rule.R / 255f) < 0.01f && Math.Abs(drawn.G - rule.G / 255f) < 0.01f && Math.Abs(drawn.B - rule.B / 255f) < 0.01f, "the canvas draws another colour than the body rule's");
                return true;
            });
            GD.Print("ARC-RENDER-5144 native-smoke walked-offset PASS " + $"{_readyMapName} proto={npc.Row.PrototypeNumber} offset={npc.MapOffset}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            if (npc is not null)
            {
                if (before is { } was) host.Movers.Restore(npc.Entity, npc.Row.Key, was.Origin, was.Cell, was.Facing, was.MapOffset, was.Rest == was.MapOffset);
                else host.Movers.Remove(npc.Entity);
                // The stage leaves the NPC's recorded offset as the map data's.
                if (_areaSession is { } session && session.QueryNpcPlace(npc.Entity) is { } place)
                    session.RecordNpcPlace(session.Version, place.Map, npc.Entity, place.World, place.Facing, before?.Rest ?? npc.MapOffset);
            }
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }
    }
}
