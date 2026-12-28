using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation of ARC-COMBAT-6228 (stage follow-town, after its follow smoke, whose companion followed the hero off its map data's cell): the companion dies on its home map. The AI host has the body on the cell it died on and it is
    // drawn there (ledger CW11, 0x45DA20 writes no location), at the death and with a host built anew, as after a load. The stage is the last of its window, so the death stays.
    // ARC_FALLEN_HOME_CAPTURE (a path prefix) saves the body as it was drawn before the repair, on its map data's cell, and as it is drawn now; they stay local.
    private async Task CheckFallenCompanionHomeSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-6228 fallen-home smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_FALLEN_HOME_SMOKE_FAILED");
        }
        if (_smokeCompanion is not { } entity || _areaSession is not { } session || _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == entity) is not { } companion)
        { GD.Print($"ARC-COMBAT-6228 native-smoke fallen-home NONE map={_readyMapName} (no companion joined)"); return; }
        var (template, key, capture) = (companion.Template, companion.Key, System.Environment.GetEnvironmentVariable("ARC_FALLEN_HOME_CAPTURE"));
        var at = _areaCompanions.WorldCell(companion.Speaker);
        var died = new Simulation.Movement.CellCoord(checked((int)at.X), checked((int)at.Y));
        Require(template.Home.RuntimeMap == CurrentAreaMap && died != template.HomeWorld, $"the companion stands on its home map off its map data's cell: {died}, map data {template.HomeWorld}");
        var (aiBefore, hudWas) = (_aiForSmoke, _hud?.Visible ?? false);
        async Task Show(string name)
        {
            if (capture is not { Length: > 0 }) return;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 3; i++) { _canvas!.SetAreaMovingBodies(AreaMovingCommands()); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            Require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        void LiesThere(string when)
        {
            var host = AreaAiHostNow();
            Require(host?.Tile(entity) == died, $"{when}: the AI host has the body on {died}: {host?.Tile(entity)}, {host?.TraceOf(entity)?.Step}");
            Require(LiveWorldCell(template.Speaker.Row) == (died.X, died.Y), $"{when}: the row's cell is {died}: {LiveWorldCell(template.Speaker.Row)}");
            // Every body is held in its last frame, as when the map is first shown.
            _lyingShows.Clear(); _lyingBaseline = null; _fallenStamp = null;
            SyncAreaCombatBodies();
            Require(_fallenBodies.ContainsKey(key), $"{when}: the body is drawn in a fallen pose");
            var drawn = AreaMovingCommands()?.Where(c => c.Identity == key).ToArray() ?? [];
            Require(drawn.Length == 1 && (drawn[0].MapX, drawn[0].MapY) == (died.X, died.Y), $"{when}: the body is drawn once, on {died}: {string.Join(" ", drawn.Select(c => $"{c.MapX},{c.MapY}"))}");
        }
        try
        {
            _aiForSmoke = true;
            Require(AreaAiHostNow() is { } led && led.RunCompanions.Contains(entity), "the AI host runs it as a companion before it dies");
            Require(session.Kill(session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed)).Disposition == GameSessionDisposition.Changed, "the companion was killed");
            SyncAreaCombatBodies();
            Require(_areaCompanions?.Companions.All(c => c.Entity != entity) == true, "the dead companion left the group");
            LiesThere("at the death");
            await Show("after");
            // Without its mover the host has the body where it was before the repair, on its map data's cell.
            AreaAiHostNow()!.Movers.Remove(entity);
            await Show("before");
            RetireAiHost(); _aiHostStamp = null;
            LiesThere("with a host built anew");
            // Raised there, it is a companion again (ARC-COMBAT-6497).
            CheckRaisedCompanionHomeSmoke(entity, died);
            await CheckRefusedRaiseSmokeAsync(entity);
            GD.Print($"ARC-COMBAT-6228 native-smoke fallen-home PASS entity={entity} map={CurrentAreaMap} died={died.X},{died.Y} mapCell={template.HomeWorld.X},{template.HomeWorld.Y}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            _aiForSmoke = aiBefore; RetireAiHost(); _aiHostStamp = null;
        }
    }
}
