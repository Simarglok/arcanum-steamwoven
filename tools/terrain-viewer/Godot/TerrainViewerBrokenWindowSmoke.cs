using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Locks;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-RENDER-5758 (ledger LK12, MA5) native observation (part of the stage "object-art", with --hero): every whole window within a few cells of one window of the shown map is broken through the session's damage, as a spell's area does it,
    /// and drawn from its busted ART at once and after the map's portals are built again (as a map change and a load do); a window whose busted file the install has not is drawn from art/badart.art. The windows are whole again afterwards.
    /// ARC_AREA_BROKEN_WINDOW_CAPTURE=PREFIX saves the view as PREFIX-before.png and PREFIX-after.png (never committed).
    /// </summary>
    private async Task RunAreaBrokenWindowStageAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || ExtraArt() is not { } art || _areaPortals is not { } bound || ObjectTargets() is not { } targets
            || _canvas is not { } canvas)
        { GD.Print("ARC-RENDER-5758 native-smoke broken-window SKIP (needs --hero, an area session, the portals and the module's content)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-5758 broken-window smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_BROKEN_WINDOW_SMOKE_FAILED");
        }
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_BROKEN_WINDOW_CAPTURE");
        var hudWas = _hud?.Visible ?? false;
        async Task Settle()
        {
            for (var i = 0; i < 3; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); SyncAreaInventory(); canvas.SetAreaMovingBodies(AreaMovingCommands()); }
        }
        async Task Shot(string name)
        {
            if (string.IsNullOrWhiteSpace(capture)) return;
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            Require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        await Settle();
        var map = new SessionMapId(area.Snapshot.RuntimeMap);
        var overlay = _areaOverlay ?? throw new InvalidOperationException("AREA_OVERLAY_REQUIRED");
        var windows = bound.All.Where(p => !p.Art.Door && p.ArtId is null && p.DataArt is { } own && (own & 0x200) == 0 && overlay.Bodies.ContainsKey(p.Key)
                && (session.QueryOpenable(bound.Openable(p), p.Baseline).Flags & LockRules.BustedBit) == 0 && targets.Target(session, p.Key) is { Object.Baseline: { Window: true, Invulnerable: false } })
            .OrderBy(p => p.Entity, StringComparer.Ordinal).ToArray();
        long Far(AreaPortal a, AreaPortal b) => Math.Max(Math.Abs(a.Cell.X - b.Cell.X), Math.Abs(a.Cell.Y - b.Cell.Y));
        AreaPortal[] Near(AreaPortal at) => [.. windows.Where(w => Far(at, w) <= 6)];
        // The window with the most neighbours, so one view shows several.
        if (windows.OrderByDescending(w => Near(w).Length).FirstOrDefault() is not { } middle)
        { GD.Print("ARC-RENDER-5758 native-smoke broken-window NONE (no whole window on the shown map)"); return; }
        var broken = Near(middle); var standIns = 0;
        var keys = broken.SelectMany(w => new[] { "lock.kind", "lock.flags", "lock.frame", "object.damage", "object.condition" }.Select(name => MapChangeKey.ForEntity(w.Entity, name))).ToArray();
        var before = keys.ToDictionary(key => key, key => session.QueryMapChange(map, key));
        void Drawn(string when)
        {
            standIns = 0;
            foreach (var window in broken)
            {
                var id = ObjectArtNumber.BustedPortal(window.DataArt!.Value)!.Value;
                var picture = art.LoadOrBadArt(id).Frame;
                Require(picture is not null, $"the busted picture 0x{id:X8} reads");
                Require(_portalBodies.TryGetValue(window.Key, out var body) && body.Frame == picture!.Key, $"{when}: the window {window.Entity} is drawn from its busted ART");
                if (picture!.Visual.Policy == AreaDataOwner.BadArtPolicy) standIns++;
            }
        }
        try
        {
            await WithAreaSmokeCameraHeld(async () =>
            {
                var tile = TerrainGeometry.Project(checked((int)(middle.Cell.X - area.Plan.Chart.OriginX)), checked((int)(middle.Cell.Y - area.Plan.Chart.OriginY)));
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y - 40d), WorldViewport, 1);
                await Settle();
                Require(broken.All(w => !_portalBodies.ContainsKey(w.Key)), "the whole windows are drawn from their T0 bodies");
                await Shot("before");
                foreach (var window in broken)
                {
                    var target = targets.Target(session, window.Key)!.Object!;
                    var hit = session.DamageObject(session.Version, target, session.QueryObject(target).HitPoints);
                    Require(hit.Hit?.Break == ObjectBreak.WindowBusted, $"the window {window.Entity} breaks ({hit.Failure})");
                }
                await Settle();
                Drawn("at once");
                await Shot("after");
                _areaPortalsStamp = null; BindAreaPortals();
                Require(!ReferenceEquals(_areaPortals, bound), "the portals are built again");
                await Settle();
                Drawn("after the portals were built again");
                return true;
            });
        }
        finally
        {
            session.ApplyChanges(session.Version, null, [.. keys.Select(key => new MapChangeEdit(map, key, before[key]))]);
            await Settle();
        }
        Require(broken.All(w => !_portalBodies.ContainsKey(w.Key)), "the windows are drawn whole again");
        GD.Print($"ARC-RENDER-5758 native-smoke broken-window PASS map={area.Snapshot.RuntimeMap} windows={broken.Length} stand-ins={standIns} middle={middle.Cell.X},{middle.Cell.Y}");
    }
}
