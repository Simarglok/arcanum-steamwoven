using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-5731 native observation (inside the follower-home stage, before the stun): the companion carried to this map, whose list lies on its home map's seed, is handed a light item of the installed data and wields it
    // (the give and the AI gate's best-items wield): the canvas holds one light more, on the companion's body and not on its home cell. It walks with the companion after the hero without the carried light being bound again
    // (ARC-RENDER-3427), and goes when the hero takes the item back. ARC_VISITOR_LIGHT_CAPTURE (a path prefix) saves views; they stay local.
    private async Task CheckVisitorLightSmokeAsync(string entity, GameSessionOwner session, Action<bool, string> require)
    {
        if (_canvas is not { } canvas || _readyArea is not { Lighting: { Local: { } all, CarriedFrame: { } } } area || _areaAmbient is not { } driver || PrototypeItems() is null || _inventoryHost is null
            || _worldActor.Session is not AreaGridSession grid)
        { GD.Print("ARC-RENDER-5731 native-smoke visitor-light NONE (needs a lit map and the item prototypes)"); return; }
        var capture = System.Environment.GetEnvironmentVariable("ARC_VISITOR_LIGHT_CAPTURE");
        var (aiBefore, hudWas, litWas) = (_aiForSmoke, _hud?.Visible ?? false, driver.Enabled);
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var start = grid.State.CommittedCell;
        AreaCompanion Body() => _areaCompanions!.Companions.Single(c => c.Entity == entity);
        async Task Settle(int frames = 3)
        {
            for (var i = 0; i < frames; i++) { canvas.SetAreaMovingBodies(AreaMovingCommands()); TickCarriedLight(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        }
        // The camera stands on the companion, so its light is within reach of the view.
        async Task Look()
        {
            var cell = _areaCompanions!.WorldCell(Body().Speaker);
            var tile = TerrainGeometry.Project(checked((int)(cell.X - all.Chart.OriginX)), checked((int)(cell.Y - all.Chart.OriginY)));
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 1);
            await Settle();
        }
        // The carried lights drawn where everything on the companion's body is anchored.
        int OnBody()
        {
            var body = Body();
            var stand = _areaCompanions!.StandOf(body.Key, body.MapOffset);
            return canvas.AreaCarriedForSelfTest()?.CarriedPlacements.Count(p => (p.Light.X, p.Light.Y, p.Light.OffsetX, p.Light.OffsetY) == stand) ?? 0;
        }
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        try
        {
            driver.Enabled = true; PushAreaAmbient(); _aiForSmoke = true;
            for (long until = 0; (AreaAiHostNow() is null || AreaEvents.NpcLights([entity]) is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            require(AreaAiHostNow() is { } ai && ai.Scene.Npcs.All(npc => npc.Entity != entity), "the AI host is built and the shown map's scene does not list the visitor");
            string? given = null; var (before, prototype) = (0, 0);
            await WithAreaSmokeCameraHeld(async () =>
            {
                await Look();
                await Shot("no-item");
                before = OnBody();
                given = HandVisitorLamp(entity, session, require, item => prototype = item);
                await Settle();
                await Shot("lamp");
                require(OnBody() == before + 1, $"the lamp lights the visitor where it stands: {before} -> {OnBody()} lights on its body, size {AreaEvents.NpcLight(entity)}");
                var home = Body().Template.HomeWorld;
                require(canvas.AreaCarriedForSelfTest()!.CarriedPlacements.All(p => (p.Light.X, p.Light.Y) != (home.X, home.Y)), "no light stands on its home cell");

                return true;
            });

            // The hero stands farther off: the companion follows, its light with it, and the canvas keeps the source it has.
            var from = _areaCompanions!.WorldCell(Body().Speaker);
            CellCoord? far = null;
            foreach (var (dx, dy) in new[] { (9, 0), (-9, 0), (0, 9), (0, -9), (6, 0), (-6, 0), (0, 6), (0, -6) })
                try { if (AreaSmokeStandable(map, new CellCoord(start.X + dx, start.Y + dy), 3) is var cell && cell != start) { far = cell; break; } } catch (InvalidOperationException) { }
            require(far is not null, "a cell the hero can stand on farther off");
            AreaSmokePlace(map, far!.Value);
            await Settle();
            var bound = _carriedKey; var steps = 0; var last = _areaCompanions!.WorldCell(Body().Speaker);
            var (revisions, revision, reads) = (0, session.Version.Revision, AreaEvents.NpcLightReads);
            for (var frame = 0; frame < 60; frame++)
            {
                TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); ProcessAreaAi(); TickCarriedLight();
                if (session.Version.Revision != revision) { revisions++; revision = session.Version.Revision; }
                var now = _areaCompanions!.WorldCell(Body().Speaker);
                if (now == last) continue;
                last = now; steps++;
            }
            require(steps > 0, $"the companion walks after the hero from {from} (hero {grid.Chart.ToWorld(far.Value)}, {_areaCompanions?.Status()})");
            require(Equals(bound, _carriedKey), "the carried light is not bound again while it walks");
            reads = AreaEvents.NpcLightReads - reads;
            require(reads == 0, $"nobody's worn items are read for the light while it walks: {reads} reads over {revisions} revisions");
            await WithAreaSmokeCameraHeld(async () =>
            {
                await Look();
                require(OnBody() == before + 1, "the light went with the companion");
                await Shot("walked");

                var taken = session.TakeItemFromNpc(session.Version, entity, given!, _ => SessionInsertVerdict.Accepted, AreaEvents.ItemScriptHost, unwield: true, npcWearer: AreaEvents.NpcWieldScripts(session.QueryActor().Map, entity));
                require(taken.Failure == GameSessionFailure.None, "the hero takes the item back: " + taken.Failure);
                await Settle();
                require(OnBody() == before, "and the light goes with it");
                GD.Print($"ARC-RENDER-5731 native-smoke visitor-light PASS visitor={entity} map={CurrentAreaMap} home={Body().Template.Home.RuntimeMap} item={prototype} steps={steps} frames=60 revisions={revisions} reads={reads}");
                return true;
            });
        }
        finally
        {
            try { AreaSmokePlace(map, start); } catch (InvalidOperationException) { }
            if (_hud is not null) _hud.Visible = hudWas;
            driver.Enabled = litWas; PushAreaAmbient(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            _aiForSmoke = aiBefore; if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }

    /// <summary>A light item of the installed data, made for the hero, handed to the visitor and wielded by it (the give and the AI gate's best-items wield).</summary>
    private string HandVisitorLamp(string entity, GameSessionOwner session, Action<bool, string> require, Action<int>? prototype = null)
    {
        const uint LightFlags = 0x1E00;
        require(PrototypeItems() is not null, "the item prototypes are read");
        var prototypes = PrototypeItems()!;
        foreach (var number in Enumerable.Range(15000, 400).Concat(Enumerable.Range(8000, 400)))
        {
            if (prototypes.Fields(number)?.Item is not { } fields || ((uint)fields.Flags & LightFlags) == 0 || prototypes.Item(number) is not { } item) continue;
            var made = session.CreateItemForHero(session.Version, item.Kind, _ => SessionInsertVerdict.Accepted, AreaEvents.ItemScriptHost);
            if (made is not { Failure: GameSessionFailure.None, Item: { } light }) continue;
            if (session.GiveItemToNpc(session.Version, entity, light, _ => SessionInsertVerdict.Accepted, scripts: AreaEvents.ItemScriptHost).Failure != GameSessionFailure.None) continue;
            var wield = session.RewieldNpc(session.Version, entity, true, AreaEvents);
            if (session.QueryNpcWorn(entity)?.Worn.Any(worn => worn.Item == light) == true) { prototype?.Invoke(number); return light; }
            GD.Print($"ARC-RENDER-5731 light item {number} not worn: {wield.Disposition} {wield.Failure} light={AreaEvents.NpcLight(entity)?.ToString() ?? "-"}");
        }
        require(false, "a light item of the installed data that the visitor wears");
        return "";
    }

    // ARC-RENDER-5795 native observation (inside the visitor's stun and death check): the body of the companion that died here with a lamp in its hand lights the cell it lies on once the group no longer holds it, also when the
    // body is shown as new, and is dark once the lamp is looted. ARC_FALLEN_LIGHT_CAPTURE (a path prefix) saves views; they stay local.
    private async Task<CarriedLightSize> CheckFallenLightSmokeAsync(string entity, CellCoord at, CarriedLightSize? gone, string name, Action<bool, string> require)
    {
        if (_canvas is not { } canvas || _readyArea is not { Lighting: { Local: { } local, CarriedFrame: not null } } || _areaAmbient is not { } driver) { GD.Print("ARC-RENDER-5795 native-smoke fallen-light NONE (needs a lit map)"); return CarriedLightSize.None; }
        var (litWas, hudWas) = (driver.Enabled, _hud?.Visible ?? false);
        try
        {
            driver.Enabled = true; PushAreaAmbient();
            var tile = TerrainGeometry.Project(checked((int)(at.X - local.Chart.OriginX)), checked((int)(at.Y - local.Chart.OriginY)));
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 1);
            for (var i = 0; i < 3; i++) { canvas.SetAreaMovingBodies(AreaMovingCommands()); TickCarriedLight(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            var size = AreaEvents.NpcLight(entity) ?? CarriedLightSize.None;
            require(size != CarriedLightSize.None == gone is null, $"{name}: the light of what the body wears is {size}");
            // `gone`: the size of the lamp that was taken; none of its lights may be left on the cell.
            var color = CarriedLightRules.Color(gone ?? size);
            var there = canvas.AreaCarriedForSelfTest()?.CarriedPlacements.Count(p => (p.Light.X, p.Light.Y) == (at.X, at.Y) && p.Light.Color == color) ?? 0;
            require(there == (gone is null ? 1 : 0), $"{name}: {there} lights of the lamp on the cell {at} the body lies on");
            if (System.Environment.GetEnvironmentVariable("ARC_FALLEN_LIGHT_CAPTURE") is { Length: > 0 } capture)
            {
                if (_hud is not null) _hud.Visible = false;
                for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
            }
            GD.Print($"ARC-RENDER-5795 native-smoke fallen-light PASS {name} visitor={entity} map={CurrentAreaMap} cell={at} size={size}");
            return size;
        }
        finally { if (_hud is not null) _hud.Visible = hudWas; driver.Enabled = litWas; PushAreaAmbient(); }
    }
}
