using Arcanum.Data.Terrain;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-4188 (part of stage "critter-light", only when named): an NPC the AI walks is lit where it stands now, not by the colour of its T0 cell. In daylight
    // the stage looks for an NPC and a cell within 14 cells whose light levels differ by at least 40 (a house floor or a shaded cell against open ground), stands the
    // mover's NPC there and compares the colour the canvas lights its body with against the body rule at that cell (a cached T0 colour fails). ARC_WALKED_TINT_CAPTURE
    // (an absolute directory) keeps two PNGs, the NPC at the dark cell and at the lit one, with the diagnostic text hidden; they stay local (derived from the player's art).
    private async Task RunWalkedNpcTintSmokeAsync()
    {
        if (_areaSession is null || _canvas is null || _areaAmbient is not { } driver || _readyArea is not { Lighting: { Local: { } all } lighting } area)
        { GD.Print("ARC-RENDER-4188 native-smoke walked-npc-tint NONE (needs a lit map)"); return; }
        _aiForSmoke = true;
        AreaAiHost? built = null;
        for (long until = 0; _areaSession?.QueryHero() is not null && (built = AreaAiHostNow()) is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (built is not { } host || !ReferenceEquals(host.Session, _areaSession))
        { _aiForSmoke = false; GD.Print("ARC-RENDER-4188 native-smoke walked-npc-tint NONE (no AI host: needs --hero)"); return; }
        var wasEnabled = driver.Enabled;
        var capture = OS.GetEnvironment("ARC_WALKED_TINT_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        var advanced = 0; // hours the ambient clock moved to reach daylight
        try
        {
            driver.Enabled = true;
            for (; advanced < 24 && Math.Max(driver.Effective.Outdoor.R, Math.Max(driver.Effective.Outdoor.G, driver.Effective.Outdoor.B)) < 200; advanced++)
            { driver.AdvanceHours(1, AmbientSector()); LogAreaEvents(driver); }
            PushAreaAmbient();
            var pair = driver.Effective;
            (AreaAiNpc Npc, CellCoord Dark, CellCoord Lit)? found = null;
            foreach (var npc in host.Scene.Npcs.Take(300))
            {
                if (NpcT0Body(npc.Row.Key) is not { } t0) continue;
                var origin = npc.Origin;
                if (!all.HasTile(t0.MapX, t0.MapY)) continue;
                var here = all.LightLevel(t0.MapX, t0.MapY, pair);
                for (var dx = -14; dx <= 14 && found is null; dx += 2)
                    for (var dy = -14; dy <= 14 && found is null; dy += 2)
                    {
                        long x = t0.MapX + dx, y = t0.MapY + dy;
                        if (!all.HasTile(x, y)) continue;
                        var there = all.LightLevel(x, y, pair);
                        // The NPC's T0 cell is the dark one; its target the lit one (the case of the report).
                        if (there - here >= 40) found = (npc, origin, new CellCoord(origin.X + dx, origin.Y + dy));
                    }
                if (found is not null) break;
            }
            if (found is not { } pick) { GD.Print("ARC-RENDER-4188 walked-npc-tint smoke FAIL: no NPC with a darker T0 cell than a cell near it"); throw new InvalidOperationException("AREA_WALKED_TINT_SMOKE_FAILED"); }
            var (target, home, away) = (pick.Npc, pick.Dark, pick.Lit);
            var before = host.Movers.Of(target.Entity);
            async Task<(AreaDrawCommand? Command, (Color Left, Color? Weight) Drawn)> StandAt(CellCoord cell, string name)
            {
                host.Movers.Restore(target.Entity, target.Row.Key, target.Origin, cell, host.Movers.FacingOf(target.Entity, NeighborDirection.XPlus));
                var tile = TerrainGeometry.Project(checked((int)(cell.X - all.Chart.OriginX)), checked((int)(cell.Y - all.Chart.OriginY)));
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 1);
                _canvas.SetAreaMovingBodies(AreaMovingCommands());
                for (var i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var command = AiMoverCommands().FirstOrDefault(c => c.Identity == target.Row.Key);
                if (capture.Length > 0 && _hud is not null)
                {
                    _hud.Visible = false;
                    for (var i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, "walked-tint-" + name + ".png"));
                    _hud.Visible = hudWas;
                }
                return (command, command is null ? default : _canvas.AreaBodyColorForSmoke(command));
            }
            await WithAreaSmokeCameraHeld(async () =>
            {
                var (_, _) = await StandAt(home, "dark");
                var (moved, drawn) = await StandAt(away, "lit");
                if (moved is null || !lighting.Channels.TryGetValue(moved.Visual, out var channel))
                { GD.Print("ARC-RENDER-4188 walked-npc-tint smoke FAIL: no moving command"); throw new InvalidOperationException("AREA_WALKED_TINT_SMOKE_FAILED"); }
                var carriedNow = _canvas._areaCarriedNow;
                var basis = LightsNow(all, driver) ?? all;
                var drawnLeft = drawn.Left;
                // The cached body colour of the map is sampled at the T0 cell: what the canvas drew before this change. The walked NPC must be lighter than it by day, and must be the body rule at the cell it stands on.
                var cachedLeft = all.View(area.Plan, lighting.Channels, pair).Bodies[moved.Visual].Left;
                static float Grey(float r, float g, float b) => 0.299f * r + 0.587f * g + 0.114f * b;
                var cachedGrey = Grey(cachedLeft.R / 255f, cachedLeft.G / 255f, cachedLeft.B / 255f);
                var drawnGrey = Grey(drawnLeft.R, drawnLeft.G, drawnLeft.B);
                var expected = (carriedNow ?? basis).Body(moved, channel, pair).Left;
                var close = Math.Abs(drawnLeft.R - expected.R / 255f) < 0.01f && Math.Abs(drawnLeft.G - expected.G / 255f) < 0.01f && Math.Abs(drawnLeft.B - expected.B / 255f) < 0.01f;
                // ARC-RENDER-2298: with carried lights in the view the relit weight is the body without them (carried-light-free), never missing.
                var weightPlain = basis.Body(moved, channel, pair).Left;
                var weightOk = carriedNow is null ? drawn.Weight is null
                    : drawn.Weight is { } w && Math.Abs(w.R - weightPlain.R / 255f) < 0.01f && Math.Abs(w.G - weightPlain.G / 255f) < 0.01f && Math.Abs(w.B - weightPlain.B / 255f) < 0.01f;
                GD.Print($"ARC-RENDER-4188 walked-npc-tint drawnGrey={drawnGrey:0.000} t0CachedGrey={cachedGrey:0.000} darkLevel={all.LightLevel(home.X, home.Y, pair)} litLevel={all.LightLevel(away.X, away.Y, pair)} carried={carriedNow is not null} weightOk={weightOk}");
                var timing = OS.GetEnvironment("ARC_WALKED_TINT_TIMING") == "1";
                string? fail = timing ? null : (!close ? "the walked NPC is not lit by the cell it stands on"
                    : drawnGrey < cachedGrey + 0.02f ? "the walked NPC is not lighter than its T0 cell's cached colour"
                    : !weightOk ? "the relit weight of a walked NPC is not the carried-light-free colour" : null);
                if (fail is not null) { GD.Print("ARC-RENDER-4188 walked-npc-tint smoke FAIL: " + fail); throw new InvalidOperationException("AREA_WALKED_TINT_SMOKE_FAILED"); }
                return true;
            });
            // ARC-RENDER-4188 (with ARC_WALKED_TINT_TIMING=1, in a --kind solo run): the cost of one rebuild of the view with a walking NPC, 1500 steps along a row of cells.
            if (OS.GetEnvironment("ARC_WALKED_TINT_TIMING") == "1")
            {
                var laps = new double[1500];
                for (var i = 0; i < laps.Length; i++)
                {
                    var cell = new CellCoord(away.X + (i % 10), away.Y);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    host.Movers.Restore(target.Entity, target.Row.Key, target.Origin, cell, host.Movers.FacingOf(target.Entity, NeighborDirection.XPlus));
                    _canvas.SetAreaMovingBodies(AreaMovingCommands());
                    if (AiMoverCommands().FirstOrDefault(c => c.Identity == target.Row.Key) is { } stepped) _canvas.AreaBodyColorForSmoke(stepped);
                    laps[i] = watch.Elapsed.TotalMilliseconds;
                    if (i % 25 == 24) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                Array.Sort(laps);
                GD.Print($"ARC-RENDER-4188 walked-npc-tint timing steps={laps.Length} meanMs={laps.Average():0.000} p50Ms={laps[laps.Length / 2]:0.000} p95Ms={laps[laps.Length * 95 / 100]:0.000}");
            }
            GD.Print("ARC-RENDER-4188 native-smoke walked-npc-tint PASS " + _readyMapName);
            if (before is { } was) host.Movers.Restore(target.Entity, target.Row.Key, was.Origin, was.Cell, was.Facing); else host.Movers.Clear();
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            // The ambient clock is not put back: there is no direct setter, and advancing the rest of the day would fire a day of hour events. The stage leaves it up to 23 hours ahead (as critter-light does), so it runs last in its stage.
            driver.Enabled = wasEnabled; PushAreaAmbient();
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }
    }
}
