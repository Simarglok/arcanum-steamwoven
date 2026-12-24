using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-5551 (part of stage "walked-offset", only when named; ledger WO9): an NPC stunned in the middle of a knockback's slide is drawn at the pixel offset of the slide's last sample, and on its tile's centre once
    // something writes 0, 0. ARC_WALKED_OFFSET_CAPTURE (an absolute directory) keeps two PNGs of it; they stay local (derived from the player's art).
    private async Task RunInterruptedPushSmokeAsync(TerrainLoadResult? mapMode)
    {
        const string Name = "ARC-RENDER-5551 native-smoke interrupted-push ";
        if (_areaSession?.QueryHero() is null || _canvas is null || _combatHost is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession)
        { GD.Print(Name + "NONE (needs --hero and an area session)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        AreaSmokePlace(mapMode is { Area: { } loaded, AreaStepSnapshot: { } steps } ? new AreaMapRuntime(loaded.Snapshot, steps, loaded.Plan.Chart) : _areaTransitions!.Current,
            ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        // A placement restarts the smoke clock in tenths of a second; the frames here are twentieths.
        _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
        void RestoreClock()
        {
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
        _aiForSmoke = true;
        AreaAiHost? built = null;
        for (long until = 0; _areaSession?.QueryHero() is not null && (built = AreaAiHostNow()) is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (built is not { } host || !ReferenceEquals(host.Session, _areaSession)) { _aiForSmoke = false; RestoreClock(); GD.Print(Name + "NONE (no AI host)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-5551 interrupted-push smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_INTERRUPTED_PUSH_SMOKE_FAILED");
        }
        var session = _areaSession!;
        var capture = OS.GetEnvironment("ARC_WALKED_OFFSET_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        AreaAiNpc? npc = null; AreaAiMover? before = null; SessionLifeTarget? target = null;
        try
        {
            for (var i = 0; i < 5; i++) { TechSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            var hero = HeroWorldCell() ?? new CellCoord(0, 0);
            var offset = (X: 0, Y: 0);
            foreach (var candidate in host.Scene.Npcs.Where(n => NpcT0Body(n.Row.Key) is not null && host.Tile(n.Entity) is not null).OrderBy(n => Arcanum.Simulation.Ai.AiExecutorRules.Distance(hero, host.Tile(n.Entity)!.Value)).Take(8))
            {
                if (_combatHost.Build(session, host.Scene.RuntimeMap, candidate.Entity).Combat?.Target is not { } life || session.QueryLife(life).View is not { Status.IsActive: true }) continue;
                npc = candidate; before = host.Movers.Of(npc.Entity); target = life;
                // Across the screen first: 80 pixels a tile and 40 a tick, so every second tick ends half way.
                foreach (var (dx, dy) in new[] { (-1, 1), (1, -1), (-1, 0), (1, 0), (0, -1), (0, 1) })
                {
                    var at = host.Tile(npc.Entity)!.Value;
                    // Four free tiles away from the source: a collision's own damage could knock the NPC out before the stun.
                    if (!Enumerable.Range(0, KnockbackRules.Distance).All(i => host.PushBlock(npc.Entity, new(at.X - i * dx, at.Y - i * dy), new(at.X - (i + 1) * dx, at.Y - (i + 1) * dy)) == KnockbackBlock.None)) continue;
                    if (!KnockbackHost().Start(npc.Entity, new CellCoord(at.X + dx, at.Y + dy))) continue;
                    // frames: a slide is at most eight ticks of 35 ms on the smoke clock, which each frame moves by 50 ms.
                    for (var i = 0; i < 40 && KnockbackHost().Owns(npc.Entity); i++)
                    {
                        if (KnockbackHost().Active.First(p => p.Target == npc.Entity) is { Path.Count: > 0, Flight: { } flight } && KnockbackRules.TileOffset(flight) is var sample && Math.Abs(sample.X) + Math.Abs(sample.Y) >= 20)
                        {
                            offset = sample;
                            session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = 1, Effects = CriticalHitEffects.Stun });
                            Require(session.QueryGoals().RunsOf(npc.Entity).Any(r => r.Bottom.Goal == Arcanum.Simulation.Goals.GoalType.AnimateStunned), "the hit started no stun");
                            break;
                        }
                        TechSmokeFrame();
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }
                    if (offset != (0, 0)) break;
                }
                if (offset != (0, 0)) break;
            }
            if (npc is null || offset == (0, 0)) { GD.Print(Name + $"NONE map={_readyMapName} (no NPC near the hero could be pushed half way)"); return; }
            for (var i = 0; i < 2; i++) { TechSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            Require(!KnockbackHost().Owns(npc.Entity) && host.Movers.Of(npc.Entity) is { } cut && cut.Rest == offset, $"the stunned NPC stands at {host.Movers.Of(npc.Entity)?.Rest}, not at the slide's sample {offset}");
            Require(session.QueryNpcOffset(npc.Entity) == offset, "the offset is not recorded");
            var cell = host.Tile(npc.Entity)!.Value;
            var tile = TerrainGeometry.Project(checked((int)(cell.X - area.Plan.Chart.OriginX)), checked((int)(cell.Y - area.Plan.Chart.OriginY)));
            async Task<AreaDrawCommand> Drawn(string name)
            {
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 2);
                _canvas.SetAreaMovingBodies(AreaMovingCommands());
                if (capture.Length > 0)
                {
                    if (_hud is not null) _hud.Visible = false;
                    for (var i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, "interrupted-push-" + name + ".png"));
                    if (_hud is not null) _hud.Visible = hudWas;
                }
                return AiMoverCommands().First(c => c.Identity == npc.Row.Key);
            }
            await WithAreaSmokeCameraHeld(async () =>
            {
                var after = await Drawn("offset");
                host.CentreOnTile(npc.Entity);
                var centre = await Drawn("centre");
                Require((after.Destination.X - centre.Destination.X, after.Destination.Y - centre.Destination.Y) == offset, $"the body is drawn at {after.Destination}, its centre at {centre.Destination}, not {offset} apart");
                Require(session.QueryNpcOffset(npc.Entity) is null or (0, 0), "the dropped offset is still recorded");
                return true;
            });
            GD.Print("ARC-RENDER-5551 native-smoke interrupted-push PASS " + $"{_readyMapName} proto={npc.Row.PrototypeNumber} offset={offset} cell={cell}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            KnockbackHost().LoseAll();
            if (target is { } hurt) session.Heal(session.Version, hurt, new LifeHeal { Full = true, Fatigue = 1000 });
            if (npc is not null)
            {
                if (before is { } was) host.Movers.Restore(npc.Entity, npc.Row.Key, was.Origin, was.Cell, was.Facing, was.MapOffset, rest: was.Rest);
                else host.Movers.Remove(npc.Entity);
                session.RecordNpcPlace(session.Version, new SessionMapId(host.Scene.RuntimeMap), npc.Entity, before?.Cell ?? npc.Origin, before?.Facing ?? npc.MapFacing, before?.Rest ?? npc.MapOffset);
            }
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            RestoreClock();
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }
    }

}
