using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (stage "fallen-place", only when named, with --hero and --debug-mode, on a main-map window with a map exit: the Crash Site), with the AI host on as in play: creatures the host walked off their map data's
    // cells die where they stand, the hero uses the exit to another map and the exit back, and each body is drawn once, lying, on the cell it died on.
    // ARC_FALLEN_PLACE_CAPTURE (a path prefix) saves the view around the first body at the death and after the way back; the pictures stay local.
    private async Task RunAreaFallenPlaceSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"ARC-WORLD-6786 fallen-place smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_FALLEN_PLACE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _mapTransfers is null || _mapWindowCentre is null)
        { GD.Print($"ARC-WORLD-6786 native-smoke fallen-place NONE (needs --hero, an area session and a window of a map with exits)"); return; }
        var home = CurrentAreaMap;
        var capture = System.Environment.GetEnvironmentVariable("ARC_FALLEN_PLACE_CAPTURE");
        var (simulatedFocus, focused, testTime, aiBefore) = (_worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime, _aiForSmoke);
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        void Frames(int count) { for (var i = 0; i < count; i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); } }
        async Task Show(string name, CellCoord at)
        {
            if (capture is not { Length: > 0 }) return;
            var hudWas = _hud?.Visible ?? false;
            if (_hud is not null) _hud.Visible = false;
            var grid = (AreaGridSession)_worldActor.Session!;
            var hero = grid.Chart.ToWorld(grid.State.CommittedCell);
            var (du, dv) = (at.X - hero.X, at.Y - hero.Y);
            _camera!.ResetWorld(new(WorldAnchor.X + 40 * (dv - du), WorldAnchor.Y + 20 * (du + dv)), WorldViewport, 1);
            for (var i = 0; i < 3; i++) { _canvas!.SetAreaMovingBodies(AreaMovingCommands()); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            _camera.ResetWorld(WorldAnchor, WorldViewport, 1);
            Require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        try
        {
            // A stage before may leave the window an exit opened, which can be centred beside the hero's sector (take-return: the very window of the way back, which would hold the led creature's
            // cell): the window moves to the hero's own sector first, as at the start of the process.
            var grid = (AreaGridSession)_worldActor.Session!;
            var stands = grid.Chart.ToWorld(grid.State.CommittedCell);
            var own = new AreaSectorCoordinate(stands.X >> 6, stands.Y >> 6);
            if (_mapWindowCentre != own)
            {
                BeginMapStream(grid, stands, own);
                for (long until = 0; MapStreamInFlight && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            Require(_mapWindowCentre == own && !MapStreamInFlight, $"the window is centred on the hero's sector {own}: {_mapWindowCentre} {_mapStreamStatus}");
            // The placement starts the stage's clock.
            AreaSmokePlace(_mapTransfers.Map, ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
            _aiForSmoke = true;
            Require(AreaAiHostNow() is not null, "the AI host runs");
            Frames(100);
            var host = AreaAiHostNow()!;
            var known = _inventoryHost!.Map(home)!;
            // Every creature the AI walked off its first cell by itself, and one led two sectors to the east, past the window of the way out of the cave.
            var led = host.Scene.Npcs.Where(n => n.Origin.X >> 6 == _mapWindowCentre.Value.X && n.Origin.X < (_mapWindowCentre.Value.X + 1) * 64 - 4 && !session.QueryNpcDeadByLife(n.Entity) && NpcT0Body(n.Row.Key) is not null)
                .OrderByDescending(n => n.Origin.X).First();
            while (host.Tile(led.Entity) is { } at && at.X < (_mapWindowCentre.Value.X + 1) * 64 + 4) host.BeginCritterUntestedStep(led.Entity, new(at.X + 1, at.Y), true);
            var walked = host.Movers.All.Where(m => m.Cell != m.Origin).Select(m => m.Entity).ToArray();
            // The frame's sync of play, which a smoke's own frames leave out: the first one notes the deaths before, the next leaves the pools of the new ones.
            SyncAreaInventory();
            foreach (var entity in walked)
                Require(session.Kill(session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed)).Disposition == GameSessionDisposition.Changed, "it was killed: " + entity);
            Frames(100);
            SyncAreaInventory();
            var died = walked.ToDictionary(entity => entity, entity => AreaAiHostNow()!.Tile(entity)!.Value);
            // How many bodies the shown window draws: one whose first cell is outside it has no body art there (#6791).
            int Lie(string when)
            {
                var drawn = 0;
                foreach (var (entity, cell) in died)
                {
                    var row = known.Row(entity);
                    Require(AreaAiHostNow()?.Tile(entity) == cell, $"{when}: the AI host has {entity} on {cell}: {AreaAiHostNow()?.Tile(entity)}, {AreaAiHostNow()?.TraceOf(entity)?.Step}");
                    Require(LiveWorldCell(row) == (cell.X, cell.Y), $"{when}: the cell {entity} is searched and hovered on is {cell}: {LiveWorldCell(row)}");
                    var key = _inventoryHost!.Map(CurrentAreaMap)!.Row(entity).Key;
                    if (NpcT0Body(key) is null) continue;
                    var body = (_canvas!.AreaMovingDrawn ?? []).Where(c => c.Identity == key).ToArray();
                    Require(_fallenBodies.ContainsKey(key) && body.Length == 1 && (body[0].MapX, body[0].MapY) == (cell.X, cell.Y), $"{when}: {entity} is drawn once, lying, on {cell}: {string.Join(" ", body.Select(c => $"{c.MapX},{c.MapY}"))}");
                    drawn++;
                }
                return drawn;
            }
            var before = Lie("at the death");
            var pool = session.QueryBloodPools(new(home)).Any(p => p.Cell == died[led.Entity]);
            Require(pool, $"a pool of blood lies under the led creature {led.Entity} on {died[led.Entity]}: {string.Join(" ", session.QueryBloodPools(new(home)).Select(p => p.Cell))}");
            await Show("death", died[led.Entity]);
            if (await UseMapExitAsync(site => site.DestinationRuntime != home) is null) { GD.Print($"ARC-WORLD-6786 native-smoke fallen-place NONE (no usable exit to another map in the window)"); return; }
            Frames(5);
            Require(await UseMapExitAsync(site => site.DestinationRuntime == home) is not null && ReferenceEquals(_areaSession, session), "an exit leads back in the same session");
            Frames(5);
            var outside = !((AreaGridSession)_worldActor.Session!).Snapshot.IsAdmitted(new(died[led.Entity].X, died[led.Entity].Y));
            await Show("back", died[led.Entity]);
            await Show("back-first-cell", led.Origin);
            var after = Lie("after the way back");
            Require(outside && after > 0, $"the window of the way back leaves out the cell the led creature died on ({outside}) and draws the bodies it has art for ({after})");
            GD.Print($"ARC-WORLD-6786 native-smoke fallen-place PASS bodies={died.Count} drawn={before}/{after} led={led.Origin.X},{led.Origin.Y}->{died[led.Entity].X},{died[led.Entity].Y} outsideWindow={outside}");
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            _aiForSmoke = aiBefore; RetireAiHost(); _aiHostStamp = null;
        }
    }
}
