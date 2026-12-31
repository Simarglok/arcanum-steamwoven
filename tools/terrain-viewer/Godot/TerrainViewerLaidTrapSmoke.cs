using Arcanum.Data.Objects;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-TECHNOLOGY-5471 native observation (the last step of the stage "item-aim"): a script trap marker the hero laid is drawn, picked and named as a trap object with the trap's rings, takes damage, and goes off and is gone at 0 hit points.
// ARC_AREA_LAID_TRAP_CAPTURE=PATH.png saves the hovered frame to the caller's ignored path.
// ARC-TECHNOLOGY-5494: the timed bombs' markers (records 176 and 220) are drawn from their files' art. ARC_AREA_BOMB_MARKER_CAPTURE=PATH saves PATH.N.png for the files 4067 and 4069 and for 4047 and 4049, the files named before.
public partial class ViewerToolsApp
{
    private async Task<string> LaidTrapStepAsync(GameSessionOwner session, Func<string> giveDevice, CellCoord hero, Func<CellCoord, Vector2> screenOf, Action<bool, string> require)
    {
        var bars = _gameBarForSelfTest; var palette = _hud!.Visible;
        _gameBarForSelfTest = true; _hud.Visible = false;
        try { return await LaidTrapHoverAndBreakAsync(session, giveDevice, hero, screenOf, require); }
        finally { _gameBarForSelfTest = bars; _hud.Visible = palette; }
    }

    private async Task<string> LaidTrapHoverAndBreakAsync(GameSessionOwner session, Func<string> giveDevice, CellCoord hero, Func<CellCoord, Vector2> screenOf, Action<bool, string> require)
    {
        for (long until = 0; _gameBarPanel is not { Visible: true } && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(_gameBarPanel is { Visible: true } && !_messageLog.PaneMode, "the bars show in the message mode: " + _gameBarNotice);
        var map = new SessionMapId(CurrentAreaMap);
        // A tile near the hero with no object's picture around it, so the marker is seen whole.
        bool Clear(CellCoord at)
        {
            var middle = screenOf(at);
            // Inside the view and clear of the interface bars.
            if (!GetViewport().GetVisibleRect().Grow(-170).HasPoint(middle)) return false;
            for (var y = -60; y <= 60; y += 12) for (var x = -60; x <= 60; x += 12) if (AreaObjectAtScreen(middle + new Vector2(x, y)) is not null) return false;
            return true;
        }
        var near = Enumerable.Range(-5, 11).SelectMany(dx => Enumerable.Range(-5, 11).Select(dy => new CellCoord(hero.X + dx, hero.Y + dy))).Where(at => Math.Max(Math.Abs(at.X - hero.X), Math.Abs(at.Y - hero.Y)) >= 2).ToArray();
        var cell = near.Where(Clear).Cast<CellCoord?>().FirstOrDefault() ?? near[0];
        GD.Print($"ARC-TECHNOLOGY-5471 laid-trap cell={cell} hero={hero} screen={screenOf(cell)} clear={Clear(cell)}");
        var device = giveDevice();
        var placed = session.PlaceScriptTrapDevice(session.Version, device, map, cell, null, new(30001, 0, 0x0000_190F), 26021);
        require(placed.Disposition == GameSessionDisposition.Changed && placed.Marker is not null, $"the device was laid: {placed.Disposition} {placed.Failure}");
        var marker = placed.Marker!.Entity;
        for (long until = 0; _hoverNames is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptHoverNames(); }
        SyncAreaInventory();
        PublishWorldSelection();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var drawn = _groundOnly.SingleOrDefault(pair => pair.Value.Entity == marker);
        require(drawn.Value.Entity == marker && drawn.Value.Row.Type == CreatedObjectRows.TrapType, "the marker is drawn with a trap object's row");
        var index = HoverIndex()!;
        var name = index.Name(drawn.Key);
        require(!string.IsNullOrEmpty(name) && !name.StartsWith('['), $"the marker has its prototype's name: {name}");
        Vector2? point = null;
        var centre = screenOf(cell);
        for (var y = -40; y <= 40 && point is null; y += 2)
            for (var x = -40; x <= 40 && point is null; x += 2)
                if (AreaObjectAtScreen(centre + new Vector2(x, y), mask: 0) == drawn.Key) point = centre + new Vector2(x, y);
        require(point is not null, "a pixel of the marker is picked");
        HoverAtForSelfTest(point);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        require(HoverKeyForSelfTest == drawn.Key && _canvas!.AreaRing is { } ring && ring.Under is not null && ring.Over is not null, $"the marker is hovered with the trap's rings: at {point} key {HoverKeyForSelfTest} action {HoverActionForSelfTest} {_canvas!.AreaRing}");
        var window = HoverWindowForSelfTest;
        require(window is { Icon: null } && window.Title == name, $"the message window holds the trap's name: {window}");
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_LAID_TRAP_CAPTURE") is { Length: > 0 } capture)
        {
            using (var frame = GetViewport().GetTexture().GetImage()) require(frame.SavePng(capture) == Error.Ok, "the capture was saved");
            // The same frame as it was before the marker's prototype file was read: a marker of the basic number 26001, which names no file, is not drawn and nothing is hovered.
            HoverAtForSelfTest(null);
            session.DestroyCreatedObject(session.Version, marker);
            var spare = giveDevice();
            marker = session.PlaceScriptTrapDevice(session.Version, spare, map, cell, null, new(30001, 0, 0x0000_190F), 26001).Marker!.Entity;
            SyncAreaInventory();
            HoverAtForSelfTest(point);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (var frame = GetViewport().GetTexture().GetImage()) require(frame.SavePng(capture + ".before.png") == Error.Ok, "the before capture was saved");
            HoverAtForSelfTest(null);
            return name + " (captures only)";
        }
        HoverAtForSelfTest(null);
        var caster = SpellCasterNow()!;
        require(caster.ApplyScriptDamage(marker, 40, 0, unresistable: false).Applied, "damage reaches the marker");
        FlushSpellLog(null);
        require(session.QueryScriptTrapMarkers(map, cell).Count == 1, "a damaged marker stays");
        require(caster.ApplyScriptDamage(marker, 60, 0, unresistable: false).Applied, "damage reaches it again");
        FlushSpellLog(null);
        require(session.QueryCreatedObject(marker) is null && !_groundOnly.Values.Any(v => v.Entity == marker), "at 0 hit points the marker went off and is gone");
        await BombMarkersDrawnAsync(session, map, cell, require);
        return $"{name}";
    }

    private async Task BombMarkersDrawnAsync(GameSessionOwner session, SessionMapId map, CellCoord cell, Action<bool, string> require)
    {
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_BOMB_MARKER_CAPTURE");
        int[] files = [TrapDeviceRules.MarkerOf176, TrapDeviceRules.MarkerOf220];
        foreach (var file in string.IsNullOrEmpty(capture) ? files : [.. files, .. files.Select(file => file - AreaPrototypeItems.PrototypeOffset)])
        {
            var made = session.CreateObject(session.Version, SessionCreatedKind.Scenery, file, map, cell).Object;
            require(made is not null, $"a marker of file {file} was made");
            SyncAreaInventory();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            require(_groundOnly.Values.Any(shown => shown.Entity == made!.Entity), $"the bomb marker of file {file} is drawn");
            if (!string.IsNullOrEmpty(capture))
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var frame = GetViewport().GetTexture().GetImage();
                require(frame.SavePng($"{capture}.{file}.png") == Error.Ok, "the bomb capture was saved");
            }
            session.DestroyCreatedObject(session.Version, made!.Entity);
        }
        SyncAreaInventory();
    }
}
