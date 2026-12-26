using Arcanum.Data.Objects;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation of ARC-RENDER-5857 (inside the critter-light stage, with its AI host and its light on): a critter the session creates from a prototype with a light of its own (27337, the one an installed script makes) has that
    // light in the canvas on the cell it stands on, keeps it when it is killed, and the light goes when the critter is destroyed. ARC_CREATED_LIGHT_CAPTURE (a path prefix) saves views; they stay local.
    private async Task CheckCreatedCritterLightSmokeAsync(AreaLocalLighting all, Action<bool, string> require)
    {
        const int LitPrototype = 27337;
        for (long until = 0; (ExtraArt() is null || _createdPrototypeRead is null || !InventoryActive || AreaEvents.NpcLights([]) is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || _canvas is not { } canvas || _readyArea is not { } area || _createdPrototypeRead is not { } read || _worldActor.Session is not AreaGridSession grid
            || CreatedObjectRows.Critter(read, LitPrototype, "oid:critter:1", CurrentAreaMap, 1, 1).Row is not { } row || ObjectLightReader.CritterPrimary(row) is not { } own)
        { GD.Print("ARC-RENDER-5857 native-smoke created-critter-light NONE (needs the inventory, a hero and a critter prototype with a light)"); return; }
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var hero = grid.State.CommittedCell;
        var cell = grid.Chart.ToWorld(AreaSmokeStandable(map, new(hero.X + 4, hero.Y), 3));
        var capture = System.Environment.GetEnvironmentVariable("ARC_CREATED_LIGHT_CAPTURE");
        var hudWas = _hud?.Visible ?? false;
        async Task Settle()
        {
            var tile = TerrainGeometry.Project(checked((int)(cell.X - all.Chart.OriginX)), checked((int)(cell.Y - all.Chart.OriginY)));
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 1);
            for (var i = 0; i < 6; i++)
            {
                AreaAiHostNow(); SyncAreaInventory(); canvas.SetAreaMovingBodies(AreaMovingCommands()); TickCarriedLight();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        int Lit() => canvas.AreaCarriedForSelfTest()?.CarriedPlacements.Count(p => (p.Light.X, p.Light.Y) == (cell.X, cell.Y) && p.Light.Color == own.Color) ?? 0;
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        SessionCreatedObject? made = null;
        try
        {
            await WithAreaSmokeCameraHeld(async () =>
            {
                await Settle();
                require(Lit() == 0, "no such light is on the cell before the critter is made");
                made = session.CreateObject(session.Version, SessionCreatedKind.Critter, LitPrototype, new(CurrentAreaMap), new(checked((int)cell.X), checked((int)cell.Y))).Object;
                require(made is not null, "the session created a critter with a light");
                await Settle();
                await Shot("alive");
                require(Lit() == 1, $"the created critter's light stands on its cell {cell}: {Lit()} lights");
                require(session.Kill(session.Version, SessionLifeTarget.Critter(made!.Entity, new LifeFacts(), default)).Outcome?.Events.HasFlag(LifeEvents.Died) == true, "the created critter was killed");
                await Settle();
                require(Lit() == 1, "a death leaves the light on the body");
                require(session.DestroyCreatedObject(session.Version, made.Entity).Disposition == GameSessionDisposition.Changed, "the critter is destroyed");
                made = null;
                await Settle();
                require(Lit() == 0, "the light goes with the destroyed critter");
                return true;
            });
            GD.Print($"ARC-RENDER-5857 native-smoke created-critter-light PASS prototype={LitPrototype} map={CurrentAreaMap} cell={cell}");
        }
        finally
        {
            if (made is not null) session.DestroyCreatedObject(session.Version, made.Entity);
            if (_hud is not null) _hud.Visible = hudWas;
        }
    }
}
