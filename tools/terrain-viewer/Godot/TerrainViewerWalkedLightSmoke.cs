using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-5680 (stage "walked-offset"; ledger WO13, WO14): a walking NPC beside a standing lamp keeps the light it was drawn with when it entered its tile, through the centre and up to the
    // next border, and is lit anew there; the hero's placement is held the same way. The NPC is stood at chosen moments of two steps. ARC_WALKED_LIGHT_CAPTURE (an absolute directory) keeps one
    // PNG a moment, and ARC_WALKED_LIGHT_NIGHT=1 moves the clock to a dark hour first; the pictures stay local (derived from the player's art).
    private async Task RunWalkedLightSmokeAsync()
    {
        const string Name = "ARC-RENDER-5680 native-smoke walked-light ";
        if (_areaSession is null || _canvas is null || _areaAmbient is not { } driver || _readyArea is not { Lighting: { Local: { } all } lighting })
        { GD.Print(Name + "NONE (needs a lit map)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-5680 walked-light smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_WALKED_LIGHT_SMOKE_FAILED");
        }
        _aiForSmoke = true;
        AreaAiHost? built = null;
        for (long until = 0; _areaSession?.QueryHero() is not null && (built = AreaAiHostNow()) is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (built is not { } host || !ReferenceEquals(host.Session, _areaSession))
        { _aiForSmoke = false; GD.Print(Name + "NONE (no AI host: needs --hero)"); return; }
        var capture = OS.GetEnvironment("ARC_WALKED_LIGHT_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        var wasEnabled = driver.Enabled;
        AreaAiMover? before = null;
        AreaAiNpc? npc = null;
        try
        {
            driver.Enabled = true;
            if (OS.GetEnvironment("ARC_WALKED_LIGHT_NIGHT") == "1")
                for (var hours = 0; hours < 24 && driver.Selection.Hour != 1; hours++) { driver.AdvanceHours(1, AmbientSector()); LogAreaEvents(driver); }
            PushAreaAmbient();
            var pair = driver.Effective;
            var lights = LightsNow(all, driver) ?? all;
            // The tile whose light at the edge a walk along +x enters at differs most from the one at its centre, under standing lamps alone, near an NPC.
            const int EdgeX = 20, EdgeY = -10;
            var best = 0; CellCoord tile = default;
            foreach (var one in host.Scene.Npcs.Where(n => NpcT0Body(n.Row.Key) is not null).Take(60))
                for (var dx = -8; dx <= 8; dx++)
                    for (var dy = -8; dy <= 8; dy++)
                    {
                        long x = one.Origin.X + dx, y = one.Origin.Y + dy;
                        if (!all.HasTile(x - 1, y) || !all.HasTile(x, y) || !all.HasTile(x + 1, y)) continue;
                        var spread = Math.Abs(LightLuminance.Gray(lights.Point(x, y, EdgeX, EdgeY, pair)) - LightLuminance.Gray(lights.Point(x, y, 0, 0, pair)));
                        if (spread <= best || all.Field.Animated.Count > 0 && all.LightsNear(x, y) != all.AtAnimation(5000).LightsNear(x, y)) continue;
                        best = spread; npc = one; tile = new CellCoord((int)x, (int)y);
                    }
            if (npc is null || best < 4) { npc = null; GD.Print(Name + $"NONE map={_readyMapName} (no tile near an NPC with a lamp's edge on it, spread {best})"); return; }
            before = host.Movers.Of(npc.Entity);
            var screen = TerrainGeometry.Project(checked((int)(tile.X - all.Chart.OriginX)), checked((int)(tile.Y - all.Chart.OriginY)));
            CellCoord previous = new(tile.X - 1, tile.Y), next = new(tile.X + 1, tile.Y);
            const int Slow = 100_000_000; // a step so slow that the body stands still for the pictures
            async Task<(AreaDrawCommand Command, Color Drawn)> StandAt(CellCoord from, CellCoord to, double share, string name)
            {
                host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, from, NeighborDirection.XPlus, npc.MapOffset);
                host.Movers.Step(npc.Entity, npc.Row.Key, npc.Origin, to, host.NowMs - (long)(Slow * share), Slow, mapOffset: npc.MapOffset);
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(screen.X + 40d, screen.Y + 20d), WorldViewport, 2);
                _canvas.SetAreaMovingBodies(AreaMovingCommands());
                if (capture.Length > 0 && _hud is not null) _hud.Visible = false;
                for (var i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var command = AiMoverCommands().FirstOrDefault(c => c.Identity == npc.Row.Key);
                Require(command is not null, "no moving command");
                var drawn = _canvas.AreaBodyColorForSmoke(command!).Left;
                if (capture.Length > 0)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, "walked-light-" + name + ".png"));
                }
                GD.Print($"ARC-RENDER-5680 walked-light {name} cell={command!.MapX},{command.MapY} step={command.StepOffsetX},{command.StepOffsetY} red={drawn.R:0.000} green={drawn.G:0.000} blue={drawn.B:0.000} samples={_canvas._areaHeldLight.Samples}");
                return (command, drawn);
            }
            await WithAreaSmokeCameraHeld(async () =>
            {
                Require(lighting.Channels.TryGetValue(NpcT0Body(npc.Row.Key)!.Visual, out var channel), "no ART channel");
                // What the body rule gives the command where it stands: the colour of a new sample.
                Color Rule(AreaDrawCommand command)
                {
                    var colour = (_canvas._areaCarriedNow ?? LightsNow(all, driver) ?? all).Body(command, channel, driver.Effective).Left;
                    return new Color(colour.R / 255f, colour.G / 255f, colour.B / 255f);
                }
                static bool Same(Color a, Color b) => Math.Abs(a.R - b.R) < 0.005f && Math.Abs(a.G - b.G) < 0.005f && Math.Abs(a.B - b.B) < 0.005f;
                var entry = await StandAt(previous, tile, 0.51, "1-entry");
                Require(Same(entry.Drawn, Rule(entry.Command)), "the body is not lit where it entered the tile");
                var differs = false;
                foreach (var (from, to, share, name) in new[] { (previous, tile, 0.75, "2-inside"), (previous, tile, 1.0, "3-centre"), (tile, next, 0.25, "4-leaving"), (tile, next, 0.49, "5-border") })
                {
                    var stood = await StandAt(from, to, share, name);
                    Require((stood.Command.MapX, stood.Command.MapY) == (entry.Command.MapX, entry.Command.MapY), name + ": another tile");
                    Require(Same(stood.Drawn, entry.Drawn), name + ": the light changed inside the tile");
                    differs |= !Same(Rule(stood.Command), entry.Drawn);
                }
                Require(differs, "no moment of the walk would be lit otherwise: nothing was tested");
                var left = await StandAt(tile, next, 0.51, "6-next");
                Require(left.Command.MapX != entry.Command.MapX && Same(left.Drawn, Rule(left.Command)), "the body is not lit anew on the next tile");
                // How often the light is taken anew over a whole step, tile centre to tile centre, asked for its colour 40 times: once, at the border (every ask was a sample before).
                const int Asks = 40;
                await StandAt(previous, tile, 0.01, "start");
                var taken = _canvas._areaHeldLight.Samples;
                for (var i = 1; i <= Asks; i++)
                {
                    host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, previous, NeighborDirection.XPlus, npc.MapOffset);
                    host.Movers.Step(npc.Entity, npc.Row.Key, npc.Origin, tile, host.NowMs - (long)(Slow * (0.01 + 0.98 * i / Asks)), Slow, mapOffset: npc.MapOffset);
                    _canvas.SetAreaMovingBodies(AreaMovingCommands());
                    _canvas.AreaBodyColorForSmoke(AiMoverCommands().First(c => c.Identity == npc.Row.Key));
                }
                taken = _canvas._areaHeldLight.Samples - taken;
                GD.Print($"ARC-RENDER-5680 walked-light one step: asks={Asks} samples={taken}");
                Require(taken == 1, $"{taken} samples in {Asks} asks of one step");
                // The hero's placement goes through the same rule.
                if (_canvas.AreaActorPlacementNow is { } placement)
                {
                    var stands = placement with { InstanceOffsetX = 20, InstanceOffsetY = -10 };
                    _canvas._areaHeldLight.Clear();
                    Require(_canvas.HeldLight(stands) == stands, "the hero is lit where it entered the tile");
                    Require(_canvas.HeldLight(stands with { InstanceOffsetX = 0, InstanceOffsetY = 0 }) == stands, "the hero's light changed inside the tile");
                    _canvas._areaHeldLight.Clear();
                }
                return true;
            });
            GD.Print("ARC-RENDER-5680 native-smoke walked-light PASS " + $"{_readyMapName} proto={npc.Row.PrototypeNumber} tile={tile.X},{tile.Y} spread={best}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            if (npc is not null)
            {
                if (before is { } was) host.Movers.Restore(npc.Entity, npc.Row.Key, was.Origin, was.Cell, was.Facing, was.MapOffset, was.Rest == was.MapOffset);
                else host.Movers.Remove(npc.Entity);
            }
            driver.Enabled = wasEnabled; PushAreaAmbient();
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }
    }
}
