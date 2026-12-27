using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Data.Terrain;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Stage "wading" (only when named, with --hero, on a map window with sinkable tiles; ledger R6282-1 to R6282-4): the hero walks from dry ground into the water and out again and an NPC is stood on both: in every frame the body is 15 pixels lower with
    // its lowest 15 rows see-through on a sinkable tile and plain on another, his eye candy stands at the body's anchor, and the flag of walking on water lifts all of it. ARC_WADING_CAPTURE (an absolute directory) keeps PNGs, which stay local.
    private async Task RunWadingSmokeAsync(TerrainLoadResult? mapMode)
    {
        const string Name = "ARC-WORLD-6282 native-smoke wading ";
        const int BloodIndex = 9;
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || !InventoryActive) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _canvas is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession || !InventoryActive
            || ((IBodiesPort)this).TileNames is not { } names)
        { GD.Print(Name + "NONE (needs --hero, an area session, the inventory and the tile names)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-WORLD-6282 wading smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_WADING_SMOKE_FAILED");
        }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        var capture = OS.GetEnvironment("ARC_WADING_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        AreaAiNpc? npc = null; AreaAiMover? before = null; SessionNpcPlace? placeWas = null; AreaAiHost? host = null;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; _aiForSmoke = true; SelectSimulatedPadForSelfTest();
        try
        {
            var map = mapMode is { Area: { } loaded, AreaStepSnapshot: { } steps } ? new AreaMapRuntime(loaded.Snapshot, steps, loaded.Plan.Chart) : _areaTransitions!.Current;
            var home = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            bool Wet(CellCoord chart) => AreaHeroGround.WorldCell(map.Chart, chart) is { } cell && AreaHeroGround.Sinkable(area.Snapshot, cell, names) == true;
            AreaDrawCommand? Hero() => _canvas!.GetChildren().OfType<AreaDrawItem>().FirstOrDefault(i => i.Visible && i.Actor is not null)?.Command;
            void Sunk(AreaDrawCommand? body, bool wet, string who)
            {
                Require(body?.Hot is not null, $"{who} is drawn");
                Require((body!.Sunk, body.WadeRows) == (wet, wet ? AreaScenePlan.WadingRows : 0), $"{who} is drawn sunk={body.Sunk} rows={body.WadeRows} on a tile with water={wet}");
            }
            async Task Picture(string name)
            {
                if (capture.Length == 0) return;
                if (_hud is not null) _hud.Visible = false;
                for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, $"wading-{name}.png"));
            }
            // The dry tiles with open water beside them that a walker can stand on, both of them, nearest first.
            bool Stands(CellCoord c) => map.Chart.Contains(c) && AreaMapCensus.Stands(map.Steps, map.Chart.ToWorld(c));
            var shores = area.Snapshot.Terrain.Where(t => names.IsWater(t.RawArt)).Select(t => map.Chart.ToChart(new AreaStepCell(t.WorldX, t.WorldY))).Where(Stands)
                .SelectMany(w => new[] { new CellCoord(w.X + 1, w.Y), new(w.X - 1, w.Y), new(w.X, w.Y + 1), new(w.X, w.Y - 1) }).Distinct().Where(c => !Wet(c) && Stands(c))
                .OrderBy(c => Math.Abs(c.X - home.X) + Math.Abs(c.Y - home.Y)).ToArray();
            if (shores.Length == 0) { GD.Print(Name + $"NONE map={_readyMapName} (no shore in this window)"); return; }
            void Frame(Vec2 stick) { _areaSmokeTime++; SpellSmokeTick(); WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(stick) }, .05, true, SimulationTime.At(_areaSmokeTime, 20)); }
            int sinks = 0, rises = 0, walks = 0; CellCoord shore = default, water = default;
            var sticks = new Vec2[] { new(1, 0), new(0, 1), new(-1, 0), new(0, -1), new(1, 1), new(-1, 1), new(-1, -1), new(1, -1) };
            var opposite = new Dictionary<Vec2, Vec2>();
            foreach (var stick in sticks) opposite[stick] = new(-stick.X, -stick.Y);
            // One step with the stick, the body compared with the tile in every frame of it; the hero's cell after it.
            async Task<CellCoord> Walk(Vec2 stick)
            {
                var grid = (AreaGridSession)_worldActor.Session!;
                Frame(default);
                // frames: the stick is held for at most four frames of the stage's own clock
                for (var i = 0; i < 4 && grid.State.Phase == MovementPhase.Settled; i++) { Frame(stick); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                // frames: the frames of one step on the stage's own clock (three seconds)
                for (var i = 0; i < 60 && grid.State.Phase != MovementPhase.Settled; i++)
                {
                    Frame(default); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    Sunk(Hero(), Wet(grid.State.CommittedCell), "the walking hero"); walks++;
                }
                return grid.State.CommittedCell;
            }
            foreach (var candidate in shores.Take(10))
            {
                try { AreaSmokePlace(map, candidate); } catch (InvalidOperationException) { continue; }
                // A placement restarts the smoke clock in tenths of a second; the frames here are twentieths.
                _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
                for (var i = 0; i < 5; i++) { Frame(default); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                foreach (var stick in sticks)
                {
                    if (!Wet(((AreaGridSession)_worldActor.Session!).State.CommittedCell) && Wet(await Walk(stick)))
                    {
                        water = ((AreaGridSession)_worldActor.Session!).State.CommittedCell; sinks++;
                        _camera!.ResetWorld(WorldAnchor, WorldViewport, 3); await Picture("hero-water");
                        if (!Wet(shore = await Walk(opposite[stick]))) { rises++; _camera!.ResetWorld(WorldAnchor, WorldViewport, 3); await Picture("hero-shore"); }
                        break;
                    }
                    if (((AreaGridSession)_worldActor.Session!).State.CommittedCell != candidate) await Walk(opposite[stick]);
                }
                if (sinks > 0 && rises > 0) break;
            }
            Require(sinks > 0 && rises > 0, $"the hero walked into the water and out of it ({sinks} and {rises}; {shores.Length} shores, {walks} frames)");
            Require(session.QueryObjectFlags(SessionSpellCaster.Hero).IsEmpty, "nothing is kept of the wading on dry ground");

            // In the water again: his eye candy, and walking on water.
            AreaSmokePlace(map, water);
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            for (long until = 0; SpellCasterNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var entry = EyeCandyEntryRef.Make(EyeCandyList.Anim, BloodIndex) ?? throw new InvalidOperationException("AREA_WADING_EYE_CANDY_ENTRY");
            async Task Anchored(bool wet, string name)
            {
                Require(EyeCandyHostNow()?.Play(SessionSpellCaster.Hero, entry, 0, -1) == true, "the blood plays");
                AreaDrawCommand[] parts = [];
                // frames: the overlay run begins at the next step of the stage's own clock
                for (var i = 0; i < 40 && parts.Length == 0; i++)
                {
                    Frame(default); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    var labels = (ShownEyeCandyHost?.Shown() ?? []).Where(o => o.Owner == SessionSpellCaster.Hero).Select(o => $"r{o.Handle.Slot}.{o.Handle.RunId}:").ToArray();
                    parts = [.. _eyeCandyBodies.Where(b => labels.Any(l => b.Key.ObjectIdSha256.StartsWith(l, StringComparison.Ordinal))).Select(b => b.Value)];
                }
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                var body = Hero();
                Sunk(body, wet, "the hero " + name);
                Require(parts.Length > 0 && parts.All(p => Math.Abs(p.Destination.Y + p.Hot!.Value.Y - body!.Destination.Y - body.Hot!.Value.Y) <= 1), $"{name}: the eye candy stands at the body's anchor");
                ShownEyeCandyHost?.Remove(SessionSpellCaster.Hero, entry, -1, true);
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 3); await Picture("hero-" + name);
            }
            await Anchored(true, "in-water");
            void WalksOnWater(string who, bool on) => Require(session.WriteObjectFlag(session.Version, who, SessionObjectFlagField.Object, unchecked((int)AreaOverlayPartRules.WalksOnWater), on, false).Disposition == GameSessionDisposition.Changed, "the flag of walking on water is written");
            WalksOnWater(SessionSpellCaster.Hero, true); SyncAreaBodyStyles();
            await Anchored(false, "on-water");
            WalksOnWater(SessionSpellCaster.Hero, false); SyncAreaBodyStyles();
            await Anchored(true, "in-water-again");

            // An NPC the AI host holds, stood on the shore and in the water by its mover.
            for (long until = 0; (host = AreaAiHostNow()) is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            npc = host?.Scene.Npcs.FirstOrDefault(n => NpcT0Body(n.Row.Key) is { ArtClass: 2 or 12 or 13, Additive: false, Multiply: false } && !session.QueryNpcDead(n.Entity) && !IsAreaCompanion(n.Row.Key));
            if (npc is not null)
            {
                before = host!.Movers.Of(npc.Entity); placeWas = session.QueryNpcPlace(npc.Entity);
                foreach (var (cell, wet) in new[] { (shore, false), (water, true), (shore, false) })
                {
                    var world = AreaHeroGround.WorldCell(map.Chart, cell)!.Value;
                    host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, world, NeighborDirection.XPlus);
                    _canvas.SetAreaMovingBodies(AreaMovingCommands());
                    _camera!.ResetWorld(WorldAnchor, WorldViewport, 3);
                    for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    var body = _canvas.AreaVisibleCommands.FirstOrDefault(c => c.Identity == npc.Row.Key);
                    Sunk(body, wet, "the NPC " + npc.Entity);
                    var tile = TerrainGeometry.Project(cell.X, cell.Y);
                    Require(body!.Destination.Y + body.Hot!.Value.Y == tile.Y + 20 + (wet ? AreaOverlayPartRules.WadingShift : 0), $"the NPC's anchor is at {body.Destination.Y + body.Hot.Value.Y}, its tile's at {tile.Y + 20}");
                    await Picture(wet ? "npc-water" : "npc-shore");
                }
            }
            GD.Print("ARC-WORLD-6282 native-smoke wading PASS " + $"{_readyMapName} hero={shore.X},{shore.Y}->{water.X},{water.Y} frames={walks} npc={(npc is null ? "none" : npc.Row.PrototypeNumber.ToString())}");
        }
        finally
        {
            if (npc is not null && host is not null)
            {
                if (before is { } was) host.Movers.Restore(npc.Entity, npc.Row.Key, was.Origin, was.Cell, was.Facing, was.MapOffset, was.Rest == was.MapOffset); else host.Movers.Remove(npc.Entity);
                Require(session.QueryNpcPlace(npc.Entity) == placeWas, "the stage recorded no place of the NPC");
            }
            if (_hud is not null) _hud.Visible = hudWas;
            _eyeCandyHost?.LoseAll(); ClearEyeCandy("the smoke stage ended");
            HeroRunsHost()?.LoseAll("SMOKE_WADING_END");
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
        }
    }
}
