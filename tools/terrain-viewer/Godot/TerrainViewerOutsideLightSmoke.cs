using Arcanum.Data.Terrain;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (stage "outside-light", only when named, with --hero and --debug-mode, on the main map): two creatures of the installed data that give light, one with a saved light and a wisp, stand in the ring of sectors
    // around the shown window and light nothing in it; walked into the window they have their light and their glow where they stand, once, also after a quick save and load.
    // ARC_OUTSIDE_LIGHT_CAPTURE (a path prefix) saves the view around each in the relit look at night; the pictures stay local.
    private async Task RunAreaOutsideLightSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-6805 outside-light smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_OUTSIDE_LIGHT_FAILED");
        }
        if (_areaSession is null || _areaSession.QueryHero() is null || _areaAmbient is null || _mapWindowCentre is null || !DebugMode)
        { GD.Print("ARC-RENDER-6805 native-smoke outside-light NONE (needs --hero, --debug-mode and a lit window of the main map)"); return; }
        for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
        Require(_worldMapData is { Status: AreaWorldMapDataStatus.Ready, Data: not null }, "world map data " + _worldMapData?.Status);
        var capture = System.Environment.GetEnvironmentVariable("ARC_OUTSIDE_LIGHT_CAPTURE");
        var (simulatedFocus, focused, testTime, aiBefore, library) = (_worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime, _aiForSmoke, _saveLibraryForSelfTest);
        var (mode, glows, hud) = (AreaRelight.DeveloperMode, WispGlowOn, _hud?.Visible ?? false);
        var saves = ViewerAutomatedStorage.TempFolder("arc-render-6805-");
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        async Task Land(long sectorX, long sectorY)
        {
            var session = _areaSession;
            LandWorldMap(new(checked((uint)(sectorX * 64 + 32)), checked((uint)(sectorY * 64 + 32))), "smoke", teleport: true);
            for (long until = 0; (_mapHandoff is not null || !ReferenceEquals(_areaSession, session)) && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(_mapHandoff is null && _mapWindowCentre is { } centre && (centre.X, centre.Y) == (sectorX, sectorY), $"the window opened around {sectorX},{sectorY}: {_mapWindowCentre}");
            await Ready();
        }
        async Task Ready()
        {
            _aiForSmoke = true;
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is not null, "the AI host runs");
            // Night, so that a light is seen and not lost in the day.
            for (var h = 0; h < 24 && _areaAmbient!.Clock.Hour != 23; h++) { _areaAmbient.AdvanceHours(1, AmbientSector()); LogAreaEvents(_areaAmbient); }
            _areaAmbient!.Enabled = true; PushAreaAmbient();
        }
        // The lights the view has on the creature: the canvas's carried ones that belong to it and the glows on its anchor.
        async Task<(int Carried, int Glows, bool Placed)> Lights(AreaAiNpc npc, CellCoord look, string? shot)
        {
            return await WithAreaSmokeCameraHeld(async () =>
            {
                var all = _readyArea!.Lighting!.Local!;
                (double X, double Y) Point(long x, long y, int offsetX, int offsetY)
                {
                    var tile = TerrainGeometry.Project(checked((int)(x - all.Chart.OriginX)), checked((int)(y - all.Chart.OriginY)));
                    return (tile.X + offsetX + 40d, tile.Y + offsetY + 20d);
                }
                var (lookX, lookY) = Point(look.X, look.Y, 0, 0);
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(lookX, lookY), WorldViewport, 1);
                if (_hud is not null) _hud.Visible = false;
                for (var i = 0; i < 6; i++) { SyncAreaInventory(); _canvas!.SetAreaMovingBodies(AreaMovingCommands()); TickCarriedLight(); _canvas.RefreshRelight(); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
                if (shot is not null && capture is { Length: > 0 })
                {
                    using var image = GetViewport().GetTexture().GetImage();
                    Require(image is not null && image.SavePng($"{capture}-{shot}.png") == Error.Ok, "the view was not saved: " + shot);
                }
                if (_hud is not null) _hud.Visible = hud;
                var host = AreaAiHostNow()!;
                var stand = host.Movers.StandOf(npc.Entity, host.NowMs) ?? (npc.Origin.X, npc.Origin.Y, npc.MapOffset.X, npc.MapOffset.Y);
                var key = _inventoryHost!.Map(CurrentAreaMap)!.Row(npc.Entity).Key;
                var carried = (_canvas!.AreaCarriedForSelfTest()?.CarriedPlacements ?? []).Where(p => p.Light.Owner == key).Select(p => p.Light).ToArray();
                var (x, y) = Point(stand.CellX, stand.CellY, stand.OffsetX, stand.OffsetY);
                var glow = AreaWispGlows.Of(npc.Row.PrototypeNumber);
                var lit = glow is null ? 0 : WispRelitLights().Count(l => Math.Abs(l.X - x) < 2 && Math.Abs(l.Y + glow.Lift - y) < 2);
                return (carried.Length, lit, carried.All(l => (l.X, l.Y, l.OffsetX, l.OffsetY) == stand));
            });
        }
        var seen = new List<string>();
        try
        {
            SetWispGlow(true); AreaRelight.SetMode(AreaRelight.Mode.NightAdd);
            // The one creature the map data stores switched off with a light (a generator's template), in its own window (its copies may stand beside it): its light burns in the Original rules alone (ledger R6816-1).
            var template = new CellCoord(75606, 93720);
            await Land(template.X >> 6, template.Y >> 6);
            var off = AreaAiHostNow()!.Scene.Npcs.Single(n => n.Row.PrototypeNumber == 27333 && n.Origin == template && !n.Entity.StartsWith(Arcanum.Session.SessionCreatedObject.CritterPrefix, StringComparison.Ordinal));
            Require(AreaAiHostNow()!.Gone(off.Entity), "the template is switched off");
            // The copies it made have lights of their own: they are taken away, so what is left on the ground is the template's.
            foreach (var copy in AreaAiHostNow()!.CreatedLit())
                Require(_areaSession!.DestroyCreatedObject(_areaSession.Version, copy.Entity).Disposition == Arcanum.Session.GameSessionDisposition.Changed, "a copy is taken away");
            foreach (var (rules, expected) in new[] { (Arcanum.Session.RuleMode.Original, 1), (Arcanum.Session.RuleMode.Steamwoven, 0) })
            {
                var chosen = _areaSession!.Rules.Mode;
                Require(_areaSession.SelectRules(rules) != Arcanum.Session.GameSessionDisposition.Rejected, "the rules are chosen: " + rules);
                var shone = await Lights(off, template, $"27333-{rules}");
                Require(_areaSession.SelectRules(chosen) != Arcanum.Session.GameSessionDisposition.Rejected, "the rules are put back");
                Require(shone.Carried == expected, $"{rules}: the light of the switched-off template: {shone}");
            }
            seen.Add("27333-off");
            foreach (var (prototype, home) in new[] { (27337, new CellCoord(75574, 93753)), (28473, new CellCoord(99272, 48516)) })
            {
                var wisp = AreaWispGlows.Of(prototype) is not null;
                await Land((home.X >> 6) - 2, home.Y >> 6);
                var npc = AreaAiHostNow()!.Scene.Npcs.Single(n => n.Row.PrototypeNumber == prototype && n.Origin == home);
                Require(npc.Row.Scope == Arcanum.Data.Area.AreaScope.Context, $"{prototype}: its first cell is outside the window");
                var edge = new CellCoord((home.X >> 6) * 64 - 8, home.Y);
                var none = await Lights(npc, edge, $"{prototype}-outside");
                Require((none.Carried, none.Glows) == (0, 0), $"{prototype}: one that stays outside lights nothing: {none}");
                async Task Shines(string when, string shot)
                {
                    var at = AreaAiHostNow()!.Tile(npc.Entity)!.Value;
                    var here = await Lights(npc, at, $"{prototype}-{shot}");
                    Require((here.Carried, here.Glows, here.Placed) == (wisp ? 0 : 1, wisp ? 1 : 0, true), $"{when}: {prototype} has one light where it stands ({at}): {here}");
                }
                var host = AreaAiHostNow()!;
                while (host.Tile(npc.Entity) is { } cell && cell.X > edge.X) host.BeginCritterUntestedStep(npc.Entity, new(cell.X - 1, cell.Y), true);
                host.Movers.Settle(host.NowMs + 60_000);
                await Shines("after it walked in", "in");
                _saveLibraryForSelfTest = new(saves);
                var before = _areaSession;
                QuickSave(); QuickLoad();
                for (long until = 0; (_mapHandoff is not null || ReferenceEquals(_areaSession, before)) && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_mapHandoff is null && !ReferenceEquals(_areaSession, before), "the quick load gave a new session: " + _quickSaveStatus);
                await Ready();
                await Shines("after a load", "loaded");
                seen.Add($"{prototype}@{edge.X},{edge.Y}");
            }
            GD.Print("ARC-RENDER-6805 native-smoke outside-light PASS " + string.Join(" ", seen));
        }
        finally
        {
            AreaRelight.SetMode(mode); SetWispGlow(glows); if (_hud is not null) _hud.Visible = hud;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            _aiForSmoke = aiBefore; RetireAiHost(); _aiHostStamp = null; _saveLibraryForSelfTest = library;
            PushAreaAmbient();
            try { System.IO.Directory.Delete(saves, recursive: true); } catch (System.IO.IOException) { }
        }
    }
}
