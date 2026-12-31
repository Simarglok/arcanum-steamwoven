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
    // It lies in the facing it fell with, drawn from the group and mirrored as that facing asks, each time the bodies are looked at.
    // Two creatures whose first cells are outside the window of the way back are led into it; one lives and hunts the hero. They are drawn, picked and lit there after the way back, after a quick save and load, and after the window moved to
    // hold their first cells and back again. So is a dead one from beyond the sectors next to those windows.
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
        var (simulatedFocus, focused, testTime, aiBefore, library, streams) = (_worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime, _aiForSmoke, _saveLibraryForSelfTest, _mapStreamSmokeActive);
        var saves = ViewerAutomatedStorage.TempFolder("arc-render-6791-");
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        void Frames(int count) { for (var i = 0; i < count; i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); } }
        void Look(CellCoord at)
        {
            var grid = (AreaGridSession)_worldActor.Session!;
            var hero = grid.Chart.ToWorld(grid.State.CommittedCell);
            var (du, dv) = (at.X - hero.X, at.Y - hero.Y);
            _camera!.ResetWorld(new(WorldAnchor.X + 40 * (dv - du), WorldAnchor.Y + 20 * (du + dv)), WorldViewport, 1);
        }
        async Task Show(string name, CellCoord at)
        {
            if (capture is not { Length: > 0 }) return;
            var hudWas = _hud?.Visible ?? false;
            if (_hud is not null) _hud.Visible = false;
            Look(at);
            for (var i = 0; i < 40; i++) { _canvas!.SetAreaMovingBodies(AreaMovingCommands()); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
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
            // The way back opens the window of the exit's sector; the stage starts one to the east of it, wherever an earlier stage left the window.
            var exit = _mapTransfers.Triggers.Where(k => _mapTransfers.Site(k) is { } site && site.DestinationRuntime != home && _mapTransfers.Refusal(site) is null).Select(k => _readyArea!.Snapshot.Objects.Single(o => o.Key == k)).FirstOrDefault();
            if (exit is null) { GD.Print($"ARC-WORLD-6786 native-smoke fallen-place NONE (no usable exit to another map in the window)"); return; }
            GD.Print($"ARC-WORLD-6786 fallen-place start window={_mapWindowCentre.Value.X} exit={exit.WorldX},{exit.WorldY}");
            if (_mapWindowCentre.Value.X == exit.WorldX >> 6) await Moved("the start", (exit.WorldX!.Value >> 6) + 1);
            _aiForSmoke = true;
            Require(AreaAiHostNow() is not null, "the AI host runs");
            Frames(100);
            var host = AreaAiHostNow()!;
            GameSessionSaveSlot early = new(System.IO.Path.Combine(saves, "early.json"));
            Require(early.Write(session.Capture()).Saved, "the game before the fights is saved");
            // One from three sectors to the south, seen from a window one to the south, comes as far as the sector next to the start's: no window from here on holds its first cell or the sectors next to it, so only the recorded place
            // brings it there. It is killed with the rest.
            var (startX, startY) = (_mapWindowCentre.Value.X, _mapWindowCentre.Value.Y);
            await Moved("the window to the south", startX, startY + 1);
            var stranger = host.Scene.Npcs.Where(n => n.Origin.Y >> 6 == startY + 3 && Math.Abs((n.Origin.X >> 6) - startX) <= 1 && !session.QueryNpcDeadByLife(n.Entity)).OrderBy(n => n.Origin.Y).ThenBy(n => n.Entity, StringComparer.Ordinal).FirstOrDefault();
            Require(stranger is not null, "a living creature stands three sectors to the south");
            while (host.Tile(stranger!.Entity) is { } at && at.Y >= (startY + 2) * 64 - 8) host.BeginCritterUntestedStep(stranger.Entity, new(at.X, at.Y - 1), true);
            await Moved("the start again", startX, startY);
            // It goes on to the nearest ground the hero can reach, so that the body lies in the open.
            var open = (AreaGridSession)_worldActor.Session!; var came = host.Tile(stranger.Entity)!.Value;
            var ground = SmokeReachable(open).Order.Select(c => open.Chart.ToWorld(c)).Where(w => w.Y <= came.Y).OrderBy(w => Math.Max(Math.Abs(w.X - came.X), Math.Abs(w.Y - came.Y))).First();
            while (host.Tile(stranger.Entity) is { } at && (at.X != ground.X || at.Y != ground.Y))
                host.BeginCritterUntestedStep(stranger.Entity, new(at.X + Math.Sign(ground.X - at.X), at.Y + Math.Sign(ground.Y - at.Y)), true);
            // Every creature the AI walked off its first cell by itself, and one led two sectors to the east, past the window of the way out of the cave.
            var led = host.Scene.Npcs.Where(n => n.Origin.X >> 6 == _mapWindowCentre.Value.X && n.Origin.X < (_mapWindowCentre.Value.X + 1) * 64 - 4 && !session.QueryNpcDeadByLife(n.Entity) && NpcT0Body(n.Row.Key) is not null)
                .OrderByDescending(n => n.Origin.X).First();
            while (host.Tile(led.Entity) is { } at && at.X < (_mapWindowCentre.Value.X + 1) * 64 + 4) host.BeginCritterUntestedStep(led.Entity, new(at.X + 1, at.Y), true);
            // Two from the sector at the east edge come a sector to the west: the window of the way back holds the cells they go to, not their first ones. The nearest lives, the other is killed with the rest.
            var guests = host.Scene.Npcs.Where(n => n.Origin.X >> 6 == _mapWindowCentre.Value.X + 1 && n.Entity != led.Entity && !session.QueryNpcDeadByLife(n.Entity) && NpcT0Body(n.Row.Key) is not null).OrderBy(n => n.Origin.X).Take(2).ToArray();
            Require(guests.Length == 2, "two living creatures stand in the sector at the east edge");
            foreach (var one in guests)
                while (host.Tile(one.Entity) is { } at && at.X >= (_mapWindowCentre.Value.X + 1) * 64 - 4) host.BeginCritterUntestedStep(one.Entity, new(at.X - 1, at.Y), true);
            var guest = guests[0];
            // The one that lives hunts the hero: a creature at peace is on its own place again when he comes back (ledger R6844-2), one that hunts stays where it is (R6844-3).
            Require(session.SetDangerState(session.Version, new SessionDangerRequest
            {
                Entity = guests[0].Entity, State = Arcanum.Simulation.Ai.DangerState.CombatFocus, Target = SessionCombatant.Hero,
                Reaction = new SessionDangerReaction(new(50, Arcanum.Simulation.Character.CharacterRace.Human, false, false), new(Arcanum.Simulation.Character.CharacterRace.Human, 0, 0, [], [], [], false), 0),
            }).Failure == GameSessionFailure.None, "the living creature hunts the hero");
            var walked = host.Movers.All.Where(m => m.Cell != m.Origin && m.Entity != guest.Entity).Select(m => m.Entity).ToArray();
            // The frame's sync of play, which a smoke's own frames leave out: the first one notes the deaths before, the next leaves the pools of the new ones.
            SyncAreaInventory();
            foreach (var entity in walked)
                Require(session.Kill(session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed)).Disposition == GameSessionDisposition.Changed, "it was killed: " + entity);
            Frames(100);
            SyncAreaInventory();
            var died = walked.ToDictionary(entity => entity, entity => AreaAiHostNow()!.Tile(entity)!.Value);
            var faced = walked.ToDictionary(entity => entity, entity => AreaAiHostNow()!.FacingOf(entity)!.Value);
            var turned = walked.Count(entity => host.Scene.Npcs.Single(n => n.Entity == entity).MapFacing != faced[entity]);
            Require(turned > 0, "a creature fell in another facing than its map data's");
            // The bodies the shown window draws, and which of them have their first cell outside it: every creature that lies in its sectors is drawn, wherever it was first placed.
            (int Drawn, int FromOutside) Lie(string when)
            {
                var (drawn, outer) = (0, 0);
                foreach (var (entity, cell) in died)
                {
                    var row = _inventoryHost!.Map(CurrentAreaMap)!.Row(entity);
                    Require(AreaAiHostNow()?.Tile(entity) == cell, $"{when}: the AI host has {entity} on {cell}: {AreaAiHostNow()?.Tile(entity)}, {AreaAiHostNow()?.TraceOf(entity)?.Step}");
                    Require(LiveWorldCell(row) == (cell.X, cell.Y), $"{when}: the cell {entity} is searched and hovered on is {cell}: {LiveWorldCell(row)}");
                    if (!InWindow(cell)) continue;
                    var body = Drawn(row.Key);
                    Require(_fallenBodies.ContainsKey(row.Key) && body.Length == 1 && (body[0].MapX, body[0].MapY) == (cell.X, cell.Y), $"{when}: {entity} is drawn once, lying, on {cell}: {string.Join(" ", body.Select(c => $"{c.MapX},{c.MapY}"))}");
                    Require(AreaBodyFacing.Of(AreaAiHostNow(), session, CurrentAreaMap, entity) == faced[entity] && TryBodyVisual(body[0].Visual, out var visual), $"{when}: {entity} fell facing {faced[entity]}: {AreaAiHostNow()?.FacingOf(entity)}");
                    TryBodyVisual(body[0].Visual, out visual);
                    var lying = ReadFallenPose(_readyArea!, visual, _lyingShows[(CurrentAreaMap, entity)].Load.Pose!.Animation, faced[entity]).Frames.Single(f => f.Key.Frame == body[0].Frame.Frame);
                    var wanted = AreaFallenPoses.Place(NpcT0Body(row.Key)!, row, visual, lying);
                    Require((body[0].Frame, body[0].FlipX) == (wanted.Frame, wanted.FlipX), $"{when}: {entity} is drawn facing {faced[entity]}: group {body[0].Frame.Group} flip {body[0].FlipX}, wanted {wanted.Frame.Group} {wanted.FlipX}");
                    drawn++;
                    if (FromOutside(row)) outer++;
                }
                return (drawn, outer);
            }
            bool InWindow(CellCoord cell) => ((AreaGridSession)_worldActor.Session!).Snapshot.IsAdmitted(new(cell.X, cell.Y));
            bool FromOutside(Arcanum.Data.Area.AreaObjectRecord row) => _areaOverlay!.Bodies.ContainsKey(row.Key) is false;
            AreaDrawCommand[] Drawn(Arcanum.Data.Area.AreaObjectKey key) => [.. (_canvas!.AreaMovingDrawn ?? []).Where(c => c.Identity == key)];
            void Lives(string when, bool fromOutside)
            {
                var row = _inventoryHost!.Map(CurrentAreaMap)!.Row(guest.Entity);
                var body = Drawn(row.Key);
                var at = AreaAiHostNow()?.Tile(guest.Entity);
                Require(FromOutside(row) == fromOutside, $"{when}: the first cell {row.WorldX},{row.WorldY} of {guest.Entity} is outside the window: {FromOutside(row)}");
                Require(!session.QueryNpcDeadByLife(guest.Entity) && !_fallenBodies.ContainsKey(row.Key) && body.Length == 1 && at is { } cell && InWindow(cell) && Math.Max(Math.Abs(body[0].MapX - cell.X), Math.Abs(body[0].MapY - cell.Y)) <= 1,
                    $"{when}: {guest.Entity} is drawn once, alive, near {at}: {string.Join(" ", body.Select(c => $"{c.MapX},{c.MapY}"))}");
            }
            // The pointer over an opaque pixel of the body names it, and a dead one is what a press there searches.
            async Task Picked(string when, string entity)
            {
                var row = _inventoryHost!.Map(CurrentAreaMap)!.Row(entity);
                var hudWas = _hud?.Visible ?? false;
                if (_hud is not null) _hud.Visible = false;
                Look(AreaAiHostNow()!.Tile(entity)!.Value);
                for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _canvas!.SetAreaMovingBodies(AreaMovingCommands());
                var command = Drawn(row.Key).Single();
                var transform = AreaDrawItem.RasterTransform(GetViewport()); var size = GetViewport().GetVisibleRect().Size;
                bool found = false, opaque = false, full = false;
                for (var y = 0; y < (int)size.Y && !found; y += 2)
                    for (var x = 0; x < (int)size.X && !found; x += 2)
                        if (AreaAlphaAt(command, AreaFrames(), transform, x, y) != 0) { opaque = true; found = AreaObjectAtScreen(new(x + .5f, y + .5f), mask: 0) == row.Key; full = found && AreaObjectAtScreen(new(x + .5f, y + .5f)) == row.Key; }
                if (_hud is not null) _hud.Visible = hudWas;
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                Require(opaque && found && full, $"{when}: the pointer finds {entity}: opaque={opaque} picture={found} full={full}");
                Require(HoverIndex()!.Name(row.Key) is { Length: > 0 }, $"{when}: {entity} is named");
                if (session.QueryNpcDeadByLife(entity)) Require(PressedInventoryTarget(row.Key) is { } target && target.Entity == entity, $"{when}: a press on {entity} searches it");
            }
            async Task Moved(string when, long sectorX, long? toY = null)
            {
                var grid = (AreaGridSession)_worldActor.Session!; var moves = _mapWindowMoves; var centre = _mapWindowCentre!.Value; var sectorY = toY ?? centre.Y;
                var far = SmokeReachable(grid).Order.Where(c => grid.Chart.ToWorld(c) is var w && w.X >> 6 == sectorX && w.Y >> 6 == sectorY && Beyond(centre, w) >= StreamMargin + 1).Select(c => (CellCoord?)c).FirstOrDefault();
                Require(far is not null, $"{when}: a cell of sector {sectorX},{sectorY} is reachable from {grid.Chart.ToWorld(grid.State.CommittedCell)}");
                AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, grid.Snapshot, grid.Chart), far!.Value);
                _mapStreamSmokeActive = true;
                AreaSmokeFrame();
                for (long until = 0; MapStreamInFlight && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _mapStreamSmokeActive = streams;
                Require(_mapWindowMoves == moves + 1 && _mapWindowCentre!.Value.X == sectorX && _mapWindowCentre.Value.Y == sectorY, $"{when}: the window moved to sector {sectorX},{sectorY}: {_mapWindowCentre} {_mapStreamStatus}");
                Frames(5);
            }
            async Task LoadedGame(string when, GameSessionSaveSlot slot)
            {
                Require(LoadGame(slot, "Smoke load "), $"{when} loads: {_quickSaveStatus}");
                if (_mapHandoff is not null) await (_lastLoad ?? Task.CompletedTask);
                Require(_mapHandoff is null && !ReferenceEquals(_areaSession, session), $"{when} is there: {_quickSaveStatus}");
                session = _areaSession!;
                Frames(5);
            }
            var before = Lie("at the death");
            var pool = session.QueryBloodPools(new(home)).Any(p => p.Cell == died[led.Entity]);
            Require(pool, $"a pool of blood lies under the led creature {led.Entity} on {died[led.Entity]}: {string.Join(" ", session.QueryBloodPools(new(home)).Select(p => p.Cell))}");
            await Show("death", died[led.Entity]);
            // A creature a script made there (28464, the snapping twig's) is led west too: it outlives the way out of the map and is on its own place when he comes back (ledger R6846-1, R6846-3).
            var made = session.CreateCritterNear(session.Version, 28464, new(home), new(guest.Origin.X + 4, guest.Origin.Y), AreaDropMapNow()!).Object;
            Require(made is not null, "a script's creature is made");
            SyncCreatedCritters(session, AreaAiHostNow()!);
            while (AreaAiHostNow()!.Tile(made!.Entity) is { } at && at.X >= (_mapWindowCentre!.Value.X + 1) * 64 - 4) AreaAiHostNow()!.BeginCritterUntestedStep(made.Entity, new(at.X - 1, at.Y), true);
            if (await UseMapExitAsync(site => site.DestinationRuntime != home) is null) { GD.Print($"ARC-WORLD-6786 native-smoke fallen-place NONE (no usable exit to another map in the window)"); return; }
            Frames(5);
            Require(await UseMapExitAsync(site => site.DestinationRuntime == home) is not null && ReferenceEquals(_areaSession, session), "an exit leads back in the same session");
            Frames(5);
            Require(session.QueryCreatedObject(made.Entity) is not null && session.QueryNpcPlace(made.Entity)?.World == made.Cell, $"the script's creature is on its place {made.Cell} after the way back: {session.QueryNpcPlace(made.Entity)?.World} {AreaAiHostNow()?.TraceOf(made.Entity)?.Route}");
            // It would join the fights of the rest of the stage.
            Require(session.DestroyCreatedObject(session.Version, made.Entity).Disposition == GameSessionDisposition.Changed, "it is taken out of the stage");
            Frames(1);
            var outside = !((AreaGridSession)_worldActor.Session!).Snapshot.IsAdmitted(new(died[led.Entity].X, died[led.Entity].Y));
            await Show("back", died[led.Entity]);
            await Show("back-first-cell", led.Origin);
            await Show("back-guest", AreaAiHostNow()!.Tile(guest.Entity)!.Value);
            var fallen = guests[1].Entity;
            await Show("back-outside", died[fallen]);
            await Show("back-stranger", died[stranger.Entity]);
            var after = Lie("after the way back");
            Require(outside && after.FromOutside > 0, $"the window of the way back leaves out the cell the led creature died on ({outside}) and draws a dead one whose first cell is outside it ({after})");
            Lives("after the way back", fromOutside: true);
            await Picked("after the way back", fallen);
            await Picked("after the way back", guest.Entity);
            await Picked("after the way back", stranger.Entity);
            _saveLibraryForSelfTest = new(saves);
            QuickSave(); QuickLoad();
            Require(_areaSession is { } loaded && !ReferenceEquals(loaded, session), "the quick load gave a new session: " + _quickSaveStatus);
            session = _areaSession!;
            Frames(5);
            Require(Lie("after a load") == after, "a load draws the same bodies");
            Lives("after a load", fromOutside: true);
            await Picked("after a load", fallen);
            await Picked("after a load", stranger.Entity);
            var west = _mapWindowCentre!.Value.X;
            await Moved("the window to the east", west + 1);
            var east = Lie("after the window moved to the east");
            Lives("after the window moved to the east", fromOutside: false);
            await Moved("the window to the west", west);
            Require(Lie("after the window moved back") == after, "the window moved back draws the same bodies");
            Lives("after the window moved back", fromOutside: true);
            // A load that finds the save's cell in the shown window keeps that window, unless a creature of the save stands in it that the window knows nothing of: a game from before the fights is played here, then the one with them comes back.
            GameSessionSaveSlot far = new(System.IO.Path.Combine(saves, "far.json"));
            QuickSave();
            Require(far.Write(_areaSession!.Capture()).Saved, "the game with the far creature is saved");
            await LoadedGame("the game from before", early);
            if (_mapWindowCentre!.Value.X == west) await Moved("the game from before, to the east", west + 1);
            await Moved("the game from before, back", west, startY);
            Require(!_inventoryHost!.Map(home)!.TryGetRow(stranger.Entity, out _), "the window of the game from before knows nothing of the far creature");
            await LoadedGame("the game with the far creature", far);
            Require(Lie("after a load over another game") == after, "the load over another game draws the same bodies");
            await Picked("after a load over another game", stranger.Entity);
            GD.Print($"ARC-WORLD-6786 native-smoke fallen-place PASS bodies={died.Count} turned={turned} drawn={before.Drawn}/{after.Drawn}/{east.Drawn} fromOutside={before.FromOutside}/{after.FromOutside}/{east.FromOutside} led={led.Origin.X},{led.Origin.Y}->{died[led.Entity].X},{died[led.Entity].Y} stranger={stranger.Origin.X},{stranger.Origin.Y}->{died[stranger.Entity].X},{died[stranger.Entity].Y} outsideWindow={outside}");
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            _aiForSmoke = aiBefore; RetireAiHost(); _aiHostStamp = null;
            _saveLibraryForSelfTest = library; _mapStreamSmokeActive = streams;
            try { System.IO.Directory.Delete(saves, recursive: true); } catch (System.IO.IOException) { }
        }
    }
}
