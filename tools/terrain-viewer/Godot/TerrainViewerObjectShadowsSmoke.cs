using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    internal const string ObjectShadowsCode = "ARC-RENDER-6237";

    // Stage "object-shadows" (only when named, with --hero, on a lit map; ledger R6237-1 to R6237-6): at noon the hero has the one round shadow at his feet, taken off the ground pixel by pixel; at night beside a lamp he has one more that
    // points away from it, under the Original rules the round one alone; it goes with him, and the view has none while he is concealed. ARC_OBJECT_SHADOWS_CAPTURE (a path prefix) saves views, which stay local: the crowd nearest to the start
    // at noon with each grey of ARC_OBJECT_SHADOWS_GREYS, at dusk and at night, without shadows, under both rule modes and beside the lamp.
    private async Task RunObjectShadowsSmokeAsync(TerrainLoadResult? mapMode)
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _worldActor.Session is not AreaGridSession || _canvas is not { } canvas || _areaAmbient is not { } driver || _readyArea is not { Lighting.Local: { } local })
        { GD.Print($"{ObjectShadowsCode} native-smoke object-shadows NONE map={_readyMapName} (needs a hero on a lit map)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{ObjectShadowsCode} object-shadows smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_OBJECT_SHADOWS_SMOKE_FAILED");
        }
        var capture = System.Environment.GetEnvironmentVariable("ARC_OBJECT_SHADOWS_CAPTURE");
        var (focusWas, focused, litWas, hudWas, rules, aiWas) = (_worldFocusSimulationForSelfTest, _worldFocused, driver.Enabled, _hud?.Visible ?? false, session.Rules, _aiForSmoke);
        var map = mapMode is { Area: { } loaded, AreaStepSnapshot: { } steps } ? new AreaMapRuntime(loaded.Snapshot, steps, loaded.Plan.Chart) : _areaTransitions!.Current;
        var home = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
        async Task Settle(int frames = 4)
        {
            for (var i = 0; i < frames; i++) { TickCarriedLight(); _shadows!.Sync(); PublishWorldSelection(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        }
        async Task Hour(int hour)
        {
            for (var i = 0; i < 24 && driver.Clock.Hour != hour; i++) { driver.AdvanceHours(1, AmbientSector()); LogAreaEvents(driver); }
            PushAreaAmbient(); await Settle();
        }
        async Task Stand(CellCoord cell) { AreaSmokePlace(map, cell); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1); await Settle(); }
        async Task<Image> View()
        {
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            using var image = await View();
            Require(image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        AreaShadowDraw[] Hero() => [.. canvas.AreaVisibleShadows.Where(s => s.Command.PartOwner == TerrainCanvas.ActorSentinel)];
        CellCoord? Standable(long worldX, long worldY, int radius)
        {
            try { return AreaSmokeStandable(map, map.Chart.ToChart(new(worldX, worldY)), radius); } catch (InvalidOperationException) { return null; }
        }
        try
        {
            _worldFocusSimulationForSelfTest = true; _worldFocused = true; driver.Enabled = true; _aiForSmoke = false;
            if (_hud is not null) _hud.Visible = false;
            session.SelectRules(RuleMode.Steamwoven);
            for (long until = 0; canvas.AreaShadows is null && SmokeWaiting(ref until);) await Settle(1);
            Require(canvas.AreaShadows is not null, "the shadows' pictures were read");
            await Hour(12); await Stand(home);

            // Noon: the round shadow at the feet, and what it takes off the ground.
            Require(Hero() is [{ } round], $"the hero has one shadow at noon, not {Hero().Length}");
            round = Hero()[0];
            var outdoor = local.TileChannel(round.Command.MapX, round.Command.MapY) == AreaAmbientChannel.Outdoor;
            var grey = AreaShadowRules.Shown(AreaShadowRules.Grey(AreaShadowRules.Brightness(outdoor ? driver.Effective.Outdoor : driver.Effective.Indoor)));
            Require(round.Grey == grey, $"its grey is {grey}, not {round.Grey}");
            var (taken, off) = await Taken(round);
            Require(taken > 100 && off * 20 < taken, $"the shadow is taken off the ground: {taken} pixels as counted, {off} otherwise");
            var others = canvas.AreaVisibleShadows.Select(s => s.Command.PartOwner).Distinct().Count() - 1;
            var standing = canvas.AreaVisibleCommands.Count(c => c is { Phase: 4, ArtClass: 2 or 12 or 13 });
            GD.Print($"{ObjectShadowsCode} object-shadows noon grey={round.Grey} pixels={taken} critters={others} standing={standing}");

            // Night beside a lamp.
            await Hour(0);
            var ambient = AreaShadowRules.Brightness(driver.Effective.Outdoor);
            var lamps = local.AtHour(0).Field.Source.Lights.Where(l => (l.Flags & (StationaryLightFlags.Off | StationaryLightFlags.Dark | StationaryLightFlags.NoShadow)) == 0
                && AreaShadowRules.Brightness(StationaryLightField.Tint(l, driver.Effective)) > ambient + 100).OrderBy(l => Math.Abs(l.X - map.Chart.ToWorld(home).X) + Math.Abs(l.Y - map.Chart.ToWorld(home).Y)).Take(40);
            var lit = 0; var away = 0;
            foreach (var lamp in lamps)
            {
                if (Standable(lamp.X + 2, lamp.Y, 2) is not { } cell) continue;
                await Stand(cell);
                var cast = Hero().Where(s => s.Frame.Parts != new AreaFrameKeyParts(ObjectShadowArt.CritterNumber, AreaShadowRules.RoundRotation, 0)).ToArray();
                if (cast.Length == 0) continue;
                lit = Hero().Length;
                // The picture's middle lies on the other side of the anchor than the brightest light near.
                foreach (var shadow in cast)
                {
                    var body = canvas.AreaVisibleCommands.Count; Require(body > 0, "a view");
                    var visual = shadow.Frame.Visual; var middle = new Vector2(visual.Width / 2f - visual.HotX, visual.Height / 2f - visual.HotY);
                    var tile = TerrainGeometry.Project(checked((int)(lamp.X - local.Chart.OriginX)), checked((int)(lamp.Y - local.Chart.OriginY)));
                    var to = new Vector2(tile.X + lamp.OffsetX + 40, tile.Y + lamp.OffsetY + 20) - new Vector2(shadow.Command.Destination.X + visual.HotX, shadow.Command.Destination.Y + visual.HotY);
                    if (middle.Dot(to) < 0) away++;
                }
                if (away == 0) continue;
                await Shot("lamp-steamwoven");
                session.SelectRules(RuleMode.Original); await Settle();
                Require(Hero() is [{ Frame.Parts.Rotation: AreaShadowRules.RoundRotation }], "under the Original rules the lamp casts none");
                await Shot("lamp-original");
                session.SelectRules(RuleMode.Steamwoven); await Settle();
                Require(Hero().Length == lit, "and it is there again under the Steamwoven rules");
                var settings = canvas.AreaShadows; canvas.AreaShadows = null; await Shot("lamp-before"); canvas.AreaShadows = settings;
                break;
            }
            Require(away > 0, "a lamp near the start casts a shadow of the hero away from itself");
            GD.Print($"{ObjectShadowsCode} object-shadows night shadows={lit} away={away}");
            if (capture is { Length: > 0 }) await Crowd();
            GD.Print($"{ObjectShadowsCode} native-smoke object-shadows PASS map={_readyMapName} pixels={taken} critters={others} night={lit}");
        }
        finally
        {
            _shadows.GreyPastTableForSelfTest = AreaShadowRules.GreyPastTable;
            session.SelectRules(rules); AreaSmokePlace(map, home);
            if (_hud is not null) _hud.Visible = hudWas;
            driver.Enabled = litWas; PushAreaAmbient(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            (_worldFocusSimulationForSelfTest, _worldFocused, _aiForSmoke) = (focusWas, focused, aiWas);
        }

        // How many pixels of the shadow's rectangle the draw changed as the formula says, and how many it changed otherwise (0x505EB0: the ground less picture times grey, never below 0).
        async Task<(int Taken, int Off)> Taken(AreaShadowDraw shadow)
        {
            var settings = canvas.AreaShadows; canvas.AreaShadows = null;
            using var before = await View(); canvas.AreaShadows = settings;
            using var after = await View();
            var transform = AreaDrawItem.RasterTransform(GetViewport()); var at = shadow.Command.Destination; int taken = 0, off = 0;
            for (var y = 0; y < at.Height; y++)
                for (var x = 0; x < at.Width; x++)
                {
                    var level = shadow.Frame.Rgba[(y * shadow.Frame.Visual.Width + x) * 4] * shadow.Grey / 255;
                    var pixel = (Vector2I)(transform * new Vector2(at.X + x + .5f, at.Y + y + .5f)).Floor();
                    if (level < 8 || pixel.X < 0 || pixel.Y < 0 || pixel.X >= before.GetWidth() || pixel.Y >= before.GetHeight()) continue;
                    var (was, now) = (before.GetPixelv(pixel), after.GetPixelv(pixel));
                    if (was == now) continue; // a body stands before it, or the ground is black
                    bool Near(float a, float b) => Math.Abs(Math.Max(0, a * 255 - level) - b * 255) <= 2.5f;
                    if (Near(was.R, now.R) && Near(was.G, now.G) && Near(was.B, now.B)) taken++; else off++;
                }
            return (taken, off);
        }

        // The views for the owner: the hero in the thickest crowd near the start.
        async Task Crowd()
        {
            var people = _readyArea!.Plan.Commands.Where(c => c is { Phase: 4, ArtClass: 2 or 12 or 13 }).ToArray();
            var centre = people.OrderByDescending(p => people.Count(q => Math.Abs(q.MapX - p.MapX) + Math.Abs(q.MapY - p.MapY) <= 14)).FirstOrDefault();
            if (centre is not null && Standable(centre.MapX + 1, centre.MapY + 1, 6) is { } cell) await Stand(cell);
            await Hour(12);
            var settings = canvas.AreaShadows; canvas.AreaShadows = null; await Shot("noon-before"); canvas.AreaShadows = settings;
            foreach (var value in (System.Environment.GetEnvironmentVariable("ARC_OBJECT_SHADOWS_GREYS") ?? "255").Split(','))
            {
                _shadows!.GreyPastTableForSelfTest = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                await Settle(); await Shot("noon-" + value);
            }
            _shadows!.GreyPastTableForSelfTest = AreaShadowRules.GreyPastTable;
            foreach (var hour in new[] { 18, 0, 6 }) { await Hour(hour); await Shot($"hour-{hour}"); }
        }
    }
}
