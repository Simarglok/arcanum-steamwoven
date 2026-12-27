using Arcanum.Presentation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The second part of the vault smoke (stage "map"; ledger R5777-3 and R5777-4): an NPC of the shown map whose body jumps windows stands at the window the hero jumped, and is drawn through the whole step with the
    // frames of its own vault ART, on the near tile before the change of tile and on the far one after it. ARC_NPC_VAULT_CAPTURE (an absolute directory) keeps a PNG of six moments of the jump and of the walked step
    // that an NPC crossed a window with before; they stay local (derived from the player's art).
    private async Task RunNpcVaultSmokeAsync(CellCoord from, CellCoord to)
    {
        const string Name = "ARC-AI-5777 native-smoke npc-vault ";
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-AI-5777 npc-vault smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_NPC_VAULT_SMOKE_FAILED");
        }
        if (_areaSession is null || _canvas is null || _readyArea is not { } area) { GD.Print(Name + "NONE (no session)"); return; }
        _aiForSmoke = true;
        AreaAiHost? built = null;
        for (long until = 0; _areaSession?.QueryHero() is not null && (built = AreaAiHostNow()) is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (built is not { } host || !ReferenceEquals(host.Session, _areaSession)) { _aiForSmoke = false; GD.Print(Name + "NONE (no AI host: needs --hero)"); return; }
        var capture = OS.GetEnvironment("ARC_NPC_VAULT_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        AreaAiNpc? npc = null; AreaAiMover? before = null;
        try
        {
            npc = host.Scene.Npcs.Where(n => host.JumpsWindows(n.Entity) && !host.Gone(n.Entity) && NpcT0Body(n.Row.Key) is not null && VaultOf(n) is not null)
                .OrderBy(n => AiExecutorRules.Distance(n.Origin, from)).FirstOrDefault();
            if (npc is null) { GD.Print(Name + $"NONE map={_readyMapName} (no NPC here jumps windows)"); return; }
            before = host.Movers.Of(npc.Entity);
            var vault = VaultOf(npc)!;
            var timing = NpcBodyTiming(npc.Entity)!;
            int whole = vault.FramesPerGroup * timing.VaultFrameMs, shift = WindowJumpShift(timing);
            var facing = AreaCombatHost.Facing(from, to)!.Value;
            var drawnFrames = new HashSet<int>();
            await WithAreaSmokeCameraHeld(async () =>
            {
                var tile = Arcanum.Data.Terrain.TerrainGeometry.Project(checked((int)(from.X - area.Plan.Chart.OriginX)), checked((int)(from.Y - area.Plan.Chart.OriginY)));
                async Task<AreaDrawCommand> At(int ms, bool jumps, string? name)
                {
                    // The step began ms ago.
                    host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, from, facing);
                    if (jumps) host.Movers.Step(npc.Entity, npc.Row.Key, npc.Origin, to, host.NowMs - ms, whole, frameMs: timing.VaultFrameMs, shiftMs: shift);
                    else host.Movers.Step(npc.Entity, npc.Row.Key, npc.Origin, to, host.NowMs - ms, WalkMs(timing, facing), frameMs: timing.FrameMs(MovementGait.Walk));
                    _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 2);
                    _canvas.SetAreaMovingBodies(AreaMovingCommands());
                    var command = AiMoverCommands().FirstOrDefault(c => c.Identity == npc.Row.Key);
                    Require(command is not null, "no moving command");
                    if (name is null || capture.Length == 0) return command!;
                    if (_hud is not null) _hud.Visible = false;
                    for (var i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, name + ".png"));
                    return command!;
                }
                var keys = Enumerable.Range(0, vault.FramesPerGroup).ToDictionary(f => vault.Pose(DiagnosticGridActor.Octant(facing), f).Key, f => f);
                for (var ms = 0; ms < whole; ms += timing.VaultFrameMs)
                {
                    var command = await At(ms, true, null);
                    Require(keys.TryGetValue(command.Frame, out var frame), $"the body {ms} ms into the jump is drawn with {command.Frame}, no frame of its vault");
                    drawnFrames.Add(frame);
                    Require(host.Movers.Of(npc.Entity)!.CellAt(host.NowMs) == (ms >= shift ? to : from), $"the tile {ms} ms into the jump");
                }
                Require(drawnFrames.Count == vault.FramesPerGroup, $"only the frames {string.Join(",", drawnFrames.Order())} of the clip were drawn");
                var walked = WalkMs(timing, facing);
                for (var i = 0; i < 6; i++)
                {
                    await At(whole * i / 6 + 1, true, $"after-{i}");
                    if (capture.Length > 0) await At(walked * i / 6 + 1, false, $"before-{i}");
                }
                return true;
            });
            GD.Print(Name + $"PASS {_readyMapName} proto={npc.Row.PrototypeNumber} {from} -> {to} ms={whole} shift={shift} frames={string.Join(",", drawnFrames.Order())}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            if (npc is not null)
            {
                if (before is { } was) host.Movers.Restore(npc.Entity, npc.Row.Key, was.Origin, was.Cell, was.Facing, was.MapOffset, was.Rest == was.MapOffset);
                else host.Movers.Remove(npc.Entity);
            }
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }

        // The timing reads the body's move ARTs, which the drawing keeps.
        AreaBodyArt? VaultOf(AreaAiNpc of) => NpcBodyTiming(of.Entity) is not null && TryBodyVisual(NpcT0Body(of.Row.Key)!.Visual, out var visual)
            ? _bodyMoves.GetValueOrDefault((visual.Entry, visual.RequestedPalette))?.Vault : null;
        static int WindowJumpShift(GaitTiming timing) => (int)(timing.VaultEntry!.Value.Value.Numerator * 1000 / timing.VaultEntry.Value.Value.Denominator);
        static int WalkMs(GaitTiming timing, NeighborDirection facing) => (int)(timing.For(MovementGait.Walk, facing).Value.Numerator * 1000 / timing.For(MovementGait.Walk, facing).Value.Denominator);
    }
}
