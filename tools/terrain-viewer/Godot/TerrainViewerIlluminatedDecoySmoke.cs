using Arcanum.Data.Lighting;
using Arcanum.Data.Objects;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Part of the stage "created-critter": the Illuminated Decoy in the client, at a night hour. As the hero's companion it is drawn with one carried light on its body, which walks with it and is not bound again at a step,
    // and which is gone with it. The throw, the limit, the save, the map change and the fight are QuestScenarioIlluminatedDecoyRealDataTests'. ARC_AREA_LIT_DECOY_CAPTURE=PREFIX saves PREFIX-item|decoy|walked.png.
    private async Task IlluminatedDecoyShinesAsync(GameSessionOwner session, CellCoord hero, Func<Task> settle, Action<bool, string> require)
    {
        if (_canvas is not { } canvas || _areaAmbient is not { } driver || _readyArea is not { Lighting: { Local: { } all, CarriedFrame: not null } } area || _worldActor.Session is not AreaGridSession grid) { GD.Print("illuminated-decoy NONE (needs a lit map)"); return; }
        var map = new SessionMapId(CurrentAreaMap);
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_LIT_DECOY_CAPTURE") is { Length: > 0 } prefix ? prefix : null;
        var (litWas, hudWas, aiWas) = (driver.Enabled, _hud?.Visible ?? false, _aiForSmoke);
        var at = new CellCoord(hero.X + 3, hero.Y);
        var runtime = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var start = grid.State.CommittedCell;
        string? decoy = null;
        // The hero is stood elsewhere, which the safety gate allows only to a focused window.
        var (simulatedFocus, focused, testTime) = (_worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime);
        void Stand(CellCoord cell)
        {
            _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
            AreaSmokePlace(runtime, cell);
        }
        try
        {
            driver.Enabled = true; _aiForSmoke = true;
            for (var hours = 0; hours < 24 && Math.Max(driver.Effective.Outdoor.R, Math.Max(driver.Effective.Outdoor.G, driver.Effective.Outdoor.B)) > 140; hours++) { driver.AdvanceHours(1, AmbientSector()); LogAreaEvents(driver); }
            PushAreaAmbient();
            await WithAreaSmokeCameraHeld(async () =>
            {
                var item = session.CreateGroundItem(session.Version, PrototypeItems()!.Item(OwnPrototypes.IlluminatedDecoyItem)!.Kind, map, at, AreaDropMapNow()!, DropOwner.PcSide).Item;
                require(item is not null, "the item lies on the ground");
                await Look(at);
                await Capture("item");
                require(session.DestroyLyingItem(session.Version, item!).Disposition == GameSessionDisposition.Changed, "the item is gone");

                decoy = session.CreateObject(session.Version, SessionCreatedKind.Critter, OwnPrototypes.IlluminatedDecoy, map, at).Object!.Entity;
                require(session.ForceJoinParty(session.Version, decoy).Disposition == GameSessionDisposition.Changed, "it follows the hero");
                SyncCreatedCompanions(session);
                await settle();
                await Look(at);
                require(AreaMovingCommands()?.Any(c => c.Identity == Body().Key) == true, "it is drawn as a companion");
                require(OnBody() == 1, $"one carried light on its body: {OnBody()}");
                await Capture("decoy");

                CellCoord? far = null;
                foreach (var (dx, dy) in new[] { (-6, 0), (0, 9), (0, -9), (-9, 0), (12, 0), (-4, 6), (-4, -6) })
                    try { if (AreaSmokeStandable(runtime, new CellCoord(start.X + dx, start.Y + dy), 3) is var cell && grid.Chart.ToWorld(cell) is var there && Math.Max(Math.Abs(there.X - at.X), Math.Abs(there.Y - at.Y)) >= 6) { far = cell; break; } } catch (InvalidOperationException) { }
                require(far is not null, "a cell the hero can stand on six or more from it (it follows beyond four)");
                // The creatures' part of what binds the canvas's light source: the glow of an effect elsewhere on the map comes and goes by itself.
                var (bound, binds) = (_carriedKey?.Npcs, 0);
                Stand(far!.Value);
                for (var frame = 0; frame < 60; frame++)
                {
                    TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); ProcessAreaAi(); TickCarriedLight();
                    if (_carriedKey?.Npcs != bound) binds++;
                }
                var (x, y) = _areaCompanions!.WorldCell(Body().Speaker);
                var stands = new CellCoord(checked((int)x), checked((int)y));
                require(stands != at, $"it walks after the hero, who stands at {grid.Chart.ToWorld(far.Value)}: {stands} ai={AreaAiHostNow() is not null} {_areaCompanions?.Status()}");
                require(bound is not null && binds == 0, $"its light is not bound again while it walks: {binds}");
                await Look(stands);
                require(OnBody() == 1, $"the light went with it: {OnBody()}");
                await Capture("walked");
                GD.Print($"illuminated-decoy PASS entity={decoy} from={at} to={stands}");

                AreaCompanion Body() => _areaCompanions!.Companions.Single(c => c.Entity == decoy);

                // The lights drawn where everything on its body is anchored.
                int OnBody()
                {
                    var body = Body();
                    var stand = _areaCompanions!.StandOf(body.Key, body.MapOffset);
                    var color = CarriedLightRules.Color(CarriedLightSize.ExtraLarge);
                    return canvas.AreaCarriedForSelfTest()?.CarriedPlacements.Count(p => p.Light.Color == color && (p.Light.X, p.Light.Y, p.Light.OffsetX, p.Light.OffsetY) == stand) ?? 0;
                }
                return true;
            });
        }
        finally
        {
            try { Stand(start); } catch (InvalidOperationException) { }
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            if (decoy is not null && session.QueryCreatedObject(decoy) is not null) session.DestroyCreatedObject(session.Version, decoy);
            if (_hud is not null) _hud.Visible = hudWas;
            _aiForSmoke = aiWas; driver.Enabled = litWas; PushAreaAmbient(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            await settle();
        }

        async Task Look(CellCoord cell)
        {
            var tile = TerrainGeometry.Project(checked((int)(cell.X - all.Chart.OriginX)), checked((int)(cell.Y - all.Chart.OriginY)));
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 1);
            for (var i = 0; i < 4; i++) { canvas.SetAreaMovingBodies(AreaMovingCommands()); TickCarriedLight(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        }

        async Task Capture(string name)
        {
            if (capture is null) return;
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            require(image.SavePng($"{capture}-{name}.png") == Error.Ok, "the capture was saved: " + name);
        }
    }
}
