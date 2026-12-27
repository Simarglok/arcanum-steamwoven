using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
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
            using var text = WithTextClockHeld();
            async Task<AreaDrawCommand> Drawn(string name)
            {
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 1);
                _canvas.SetAreaMovingBodies(AreaMovingCommands());
                // ARC-UI-5699: the damage text stands over the body, off its tile's centre too.
                var shown = AiMoverCommands().First(c => c.Identity == npc.Row.Key); var hot = shown.Hot ?? (0, 0);
                var off = TextOffBody(npc.Entity, shown.Destination.X + hot.X, shown.Destination.Y + hot.Y);
                Require(off is null, off ?? "");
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

    // ARC-RENDER-5593 (part of stage "walked-offset"): the hero stunned in the middle of a knockback's slide is drawn, ordered and lit at the slide's last sample while the camera's anchor stays on its tile, and the stun's end
    // puts it back on the centre. ARC_WALKED_OFFSET_CAPTURE keeps two PNGs of it (local only).
    private async Task RunInterruptedHeroPushSmokeAsync(TerrainLoadResult? mapMode)
    {
        const string Name = "ARC-RENDER-5593 native-smoke interrupted-hero-push ";
        if (_areaSession?.QueryHero() is null || _canvas is null || _worldActor.Session is not AreaGridSession)
        { GD.Print(Name + "NONE (needs --hero and an area session)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-5593 interrupted-hero-push smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_INTERRUPTED_HERO_PUSH_SMOKE_FAILED");
        }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        AreaSmokePlace(mapMode is { Area: { } loaded, AreaStepSnapshot: { } steps } ? new AreaMapRuntime(loaded.Snapshot, steps, loaded.Plan.Chart) : _areaTransitions!.Current,
            ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
        _aiForSmoke = true;
        AreaAiHost? host = null;
        for (long until = 0; _areaSession?.QueryHero() is not null && (host = AreaAiHostNow()) is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var session = _areaSession!;
        var capture = OS.GetEnvironment("ARC_WALKED_OFFSET_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        var pc = Arcanum.Simulation.Ai.AiSchedulerRules.Pc;
        CellCoord? start = null;
        async Task Frame() { TechSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        GamepadLab.Core.Vec2? view = null; // the pictures of a walk keep the view of its start
        async Task Shot(string name)
        {
            if (capture.Length == 0) return;
            await WithAreaSmokeCameraHeld(async () =>
            {
                _camera!.ResetWorld(view ?? WorldAnchor, WorldViewport, 1);
                if (_hud is not null) _hud.Visible = false;
                for (var i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, "interrupted-hero-push-" + name + ".png"));
                if (_hud is not null) _hud.Visible = hudWas;
                return true;
            });
        }
        try
        {
            if (host is null || !ReferenceEquals(host.Session, session) || !host.CanBePushed(pc)) { GD.Print(Name + "NONE (no AI host)"); return; }
            for (var i = 0; i < 5; i++) await Frame();
            var offset = (X: 0, Y: 0); var tried = "";
            // The hero can stand hemmed in: the nearest open tile with free tiles in a row across the screen takes it (80 pixels a tile and 40 a tick, so every second tick ends half way; along the other sides the ticks
            // end near the centres). Two free tiles are enough, since the stun cuts the slide before the third.
            var stood = host.Tile(pc)!.Value; start = stood;
            bool Free(CellCoord at, int dx, int dy, int steps) => Enumerable.Range(0, steps).All(i => host.PushBlock(pc, new(at.X - i * dx, at.Y - i * dy), new(at.X - (i + 1) * dx, at.Y - (i + 1) * dy)) == KnockbackBlock.None);
            foreach (var (at, dx, dy) in new[] { (-1, 1), (1, -1) }.SelectMany(d => Enumerable.Range(-20, 41).SelectMany(x => Enumerable.Range(-20, 41).Select(y => (Cell: new CellCoord(stood.X + x, stood.Y + y), d.Item1, d.Item2))))
                .Where(p => host.OnMap(p.Cell) && Free(p.Cell, p.Item2, p.Item3, 2)).OrderBy(p => Arcanum.Simulation.Ai.AiExecutorRules.Distance(stood, p.Cell)).Take(4).ToArray())
            {
                if (at != host.Tile(pc) && !host.Scene.HeroPush!.Slide(at)) { tried += $" {at} not reached"; continue; }
                if (!KnockbackHost().Start(pc, new CellCoord(at.X + dx, at.Y + dy))) { tried += $" ({dx},{dy}) refused"; continue; }
                tried += $" ({dx},{dy}) started";
                // frames: a slide is at most eight ticks of 35 ms on the smoke clock, which each frame moves by 50 ms.
                for (var i = 0; i < 40 && KnockbackHost().Owns(pc); i++)
                {
                    if (KnockbackHost().Active.First(p => p.Target == pc) is { Path.Count: > 0, Flight: { } flight } && KnockbackRules.TileOffset(flight) is var sample && Math.Abs(sample.X) + Math.Abs(sample.Y) >= 20)
                    {
                        offset = sample;
                        session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 1, Effects = CriticalHitEffects.Stun });
                        Require(session.QueryGoals().RunsOf(pc).Any(r => r.Bottom.Goal == Arcanum.Simulation.Goals.GoalType.AnimateStunned), "the hit started no stun");
                        break;
                    }
                    await Frame();
                }
                if (offset != (0, 0)) break;
                tried += $" reached {host.Tile(pc)} from {at}";
            }
            if (offset == (0, 0)) { GD.Print(Name + $"NONE map={_readyMapName} (the hero could not be pushed half way:{tried})"); return; }
            await Frame();
            Require(!KnockbackHost().Owns(pc) && _worldActor.Rest == offset, $"the stunned hero stands at {_worldActor.Rest}, not at the slide's sample {offset}");
            var cell = HeroWorldCell();
            var (drawn, anchor) = (_readyActor!, WorldAnchor);
            Require((_readyActorInput!.InstanceOffsetX, _readyActorInput.InstanceOffsetY) == (offset.X, offset.Y), "the light and the order read another offset than the body's");
            // ARC-UI-5699: the damage text stands over the body, off its tile's centre too.
            using var text = WithTextClockHeld();
            await Frame();
            var off = TextOffBody(HeroFloater, _readyActor!.AnchorX, _readyActor.AnchorY);
            Require(off is null, off ?? "");
            await Shot("offset");
            var frames = 0;
            // frames: the stun plays its frames out on the smoke clock, which each frame moves by 50 ms.
            for (; frames < 400 && session.QueryGoals().RunsOf(pc).Any(r => r.Bottom.Goal == Arcanum.Simulation.Goals.GoalType.AnimateStunned); frames++)
            {
                Require(_worldActor.Rest == offset, "the offset was dropped while the stun plays");
                // The bandits around the hero strike through the whole stun: a dead one would neither end it nor walk.
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { HitPoints = 1000 });
                await Frame();
            }
            await Frame();
            Require(_worldActor.Rest == (0, 0) && HeroWorldCell() == cell, $"after the stun the hero stands at {_worldActor.Rest} on {HeroWorldCell()}");
            Require((drawn.AnchorX - _readyActor!.AnchorX, drawn.AnchorY - _readyActor.AnchorY) == ((long)offset.X, (long)offset.Y), $"the body was drawn at {drawn.AnchorX},{drawn.AnchorY}, its centre is {_readyActor.AnchorX},{_readyActor.AnchorY}");
            Require(anchor.X == WorldAnchor.X && anchor.Y == WorldAnchor.Y, "the camera's anchor followed the offset");
            await Shot("centre");
            // ARC-WORLD-5698 (ledger WO6): the next walk of a hero off the centre steps first onto the tile it faces; from the centre it goes straight to the goal. The nearest tile with free tiles ahead and to a goal beside the facing takes the hero.
            var facing = (NeighborDirection)_worldActor.State.Facing;
            var forced = "none";
            bool Open(CellCoord from, CellCoord to) => host.OnMap(to) && host.PushBlock(pc, from, to) == KnockbackBlock.None;
            CellCoord? goal = null; CellCoord here = default, ahead = default;
            foreach (var tile in Enumerable.Range(-20, 41).SelectMany(x => Enumerable.Range(-20, 41).Select(y => new CellCoord(cell!.Value.X + x, cell.Value.Y + y))).Where(host.OnMap)
                .OrderBy(t => Arcanum.Simulation.Ai.AiExecutorRules.Distance(cell!.Value, t)))
            {
                ahead = RoutePlanner.Neighbor(tile, facing);
                if (!Open(tile, ahead)) continue;
                foreach (var turn in new[] { 2, 6, 3, 5, 4 })
                {
                    var way = (NeighborDirection)(((int)facing + turn) % 8);
                    var cells = new CellCoord[3]; var at = tile;
                    for (var i = 0; i < 3; i++) cells[i] = at = RoutePlanner.Neighbor(at, way);
                    if (Open(tile, cells[0]) && Open(cells[0], cells[1]) && Open(cells[1], cells[2])) { goal = cells[2]; break; }
                }
                if (goal is null) continue;
                here = tile;
                if (host.Scene.HeroPush!.Jump(here, facing)) break;
                goal = null;
            }
            if (goal is { } to)
            {
                // The bandits near the hero would cut the two walks short: no AI while they go, and a whole hero.
                _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
                StopWorldRoute("smoke: the push's walks");
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                await Frame();
                Require(HeroWorldCell() == here && _worldActor.Rest == (0, 0), "the hero is not on the walks' first tile");
                view = WorldAnchor;
                async Task<CellCoord?> FirstTile(string name)
                {
                    Require(HeroRequests.Apply(new WalkRequest(((AreaGridSession)_worldActor.Session!).Chart.ToChart(new(to.X, to.Y)), Ctrl: false)).Outcome != HeroRequestOutcome.Ignored, "the walk was not taken");
                    // frames: a step takes a fraction of a second on the smoke clock.
                    for (var i = 0; i < 80 && HeroWorldCell() == here; i++) await Frame();
                    var first = HeroWorldCell();
                    await Shot(name);
                    // frames: the three tiles are walked on the smoke clock, which each frame moves by 50 ms.
                    for (var i = 0; i < 200 && HeroWorldCell() != to; i++) await Frame();
                    Require(HeroWorldCell() == to, $"the walk ({name}) stopped at {HeroWorldCell()}, not at {to}");
                    // frames: the run ends a few frames of the smoke clock after the last tile.
                    for (var i = 0; i < 40 && session.QueryGoals().RunsOf(pc).Any(); i++) await Frame();
                    return first;
                }
                var plain = await FirstTile("walk-from-centre");
                Require(host.Scene.HeroPush!.Jump(here, facing), "the hero could not be put back");
                await Frame();
                _worldActor.LeaveOffCentre(offset);
                var first = await FirstTile("walk-forced");
                Require(plain != ahead && first == ahead, $"the first tiles are {plain} from the centre and {first} off it, the tile ahead is {ahead}");
                Require(_worldActor.Rest == (0, 0), "the walk's end left the offset");
                forced = $"{ahead} plain={plain}";
            }
            // ARC-WORLD-5697 (ledger WO10): a save holds the offset, and its load brings it back over a running game whose hero stands elsewhere.
            if (AiHostForPushSmoke() is { } saver && saver.Scene.HeroPush!.Slide(cell!.Value)) await RunHeroOffsetSaveAsync(offset, cell.Value, Shot, Frame, Require);
            else Require(false, "the hero could not be put on the save's tile");
            GD.Print("ARC-RENDER-5593 native-smoke interrupted-hero-push PASS " + $"{_readyMapName} offset={offset} cell={cell} stunFrames={frames} forced={forced}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            KnockbackHost().LoseAll();
            if (start is { } back && host?.Tile(pc) != back) host?.Scene.HeroPush?.Slide(back);
            _worldActor.Centre();
            _areaSession!.Heal(_areaSession.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 }); // a load of the save replaced the session
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
        }
    }

    private async Task RunHeroOffsetSaveAsync((int X, int Y) offset, CellCoord cell, Func<string, Task> shot, Func<Task> frame, Action<bool, string> require)
    {
        var directory = System.IO.Directory.CreateTempSubdirectory("arc-world-5697-").FullName;
        var library = _saveLibraryForSelfTest;
        _saveLibraryForSelfTest = new(directory);
        try
        {
            _worldActor.Centre(); _worldActor.LeaveOffCentre(offset);
            var facing = _worldActor.State.Facing;
            await frame();
            require(_worldActor.Rest == offset && HeroWorldCell() == cell, $"the hero to save stands at {_worldActor.Rest} on {HeroWorldCell()}");
            var drawn = _readyActor!;
            await shot("before-save");
            var name = SaveGame(null, "ARC-WORLD-5697", null, "Smoke ");
            require(name is not null, "the save was refused: " + _quickSaveStatus);
            // The game runs on with the hero on another tile's centre.
            _worldActor.Centre();
            var away = Enumerable.Range(-3, 7).SelectMany(x => Enumerable.Range(-3, 7).Select(y => new CellCoord(cell.X + x, cell.Y + y))).FirstOrDefault(t => t != cell && AiHostForPushSmoke()!.OnMap(t) && AiHostForPushSmoke()!.Scene.HeroPush!.Slide(t));
            await frame();
            require(HeroWorldCell() is { } now && now != cell && now == away, $"the running game's hero did not leave the tile: {HeroWorldCell()}");
            var replaced = _areaSession;
            require(LoadGame(SaveLibrary.Slot(name!), "Smoke "), "the load was refused: " + _quickSaveStatus);
            require(!ReferenceEquals(replaced, _areaSession) && HeroWorldCell() == cell && _worldActor.State.Facing == facing && _worldActor.Rest == offset, $"after the load the hero stands at {_worldActor.Rest} on {HeroWorldCell()}, saved {offset} on {cell}");
            await frame();
            require(_worldActor.Rest == offset && (_readyActorInput!.InstanceOffsetX, _readyActorInput.InstanceOffsetY) == (offset.X, offset.Y), "the loaded hero is drawn at another offset");
            require((drawn.AnchorX, drawn.AnchorY) == (_readyActor!.AnchorX, _readyActor.AnchorY), $"the body was drawn at {drawn.AnchorX},{drawn.AnchorY}, after the load at {_readyActor.AnchorX},{_readyActor.AnchorY}");
            await shot("after-load");
            _worldActor.Centre();
            await frame();
            await shot("after-load-centre"); // where a load without the field stands it
            GD.Print($"ARC-WORLD-5697 native-smoke hero-offset-save PASS {_readyMapName} offset={offset} cell={cell} away={away}");
        }
        finally
        {
            _saveLibraryForSelfTest = library;
            System.IO.Directory.Delete(directory, recursive: true);
        }
    }

    // The AI host was retired for the walks above: this one is built for the shown session.
    private AreaAiHost? AiHostForPushSmoke() { _aiForSmoke = true; return AreaAiHostNow(); }
}
