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
        { GD.Print($"ARC-RENDER-6237 native-smoke object-shadows NONE map={_readyMapName} (needs a hero on a lit map)"); return; }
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
        async Task Off(bool off) { _shadows!.OffForSelfTest = off; await Settle(2); }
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

            // Noon: the round shadow at the feet, and what it takes off the ground where nothing stands before it (a tree does at some starts).
            // Under the Original rules, as in a cave a fire near the start would cast one more by day too.
            session.SelectRules(RuleMode.Original);
            int taken = 0, off = 0; var round = default(AreaShadowDraw); var from = map.Chart.ToWorld(home);
            foreach (var (dx, dy) in new[] { (0, 0), (8, 0), (0, 8), (-8, 0), (0, -8), (10, 10), (-10, -10), (14, 0), (0, 14) })
            {
                if (Standable(from.X + dx, from.Y + dy, 3) is not { } open) continue;
                await Stand(open);
                Require(Hero().Length == 1, $"the hero has one shadow at noon, not {Hero().Length}");
                round = Hero()[0];
                var outdoor = local.TileChannel(round.Command.MapX, round.Command.MapY) == AreaAmbientChannel.Outdoor;
                var grey = AreaShadowRules.Shown(AreaShadowRules.Grey(AreaShadowRules.Brightness(outdoor ? driver.Effective.Outdoor : driver.Effective.Indoor)));
                Require(round.Grey == grey, $"its grey is {grey}, not {round.Grey}");
                (taken, off) = await Taken(round);
                Require(off * 20 <= taken + 40, $"the shadow is taken off the ground: {taken} pixels as counted, {off} otherwise");
                if (taken > 300) break;
            }
            Require(taken > 300, $"the shadow is seen on the ground: {taken} pixels");
            var others = canvas.AreaVisibleShadows.Select(s => s.Command.PartOwner).Distinct().Count() - 1;
            var standing = canvas.AreaVisibleCommands.Count(c => c is { Phase: 4, ArtClass: 2 or 12 or 13 });
            GD.Print($"{ObjectShadowsCode} object-shadows noon grey={round.Grey} pixels={taken} critters={others} standing={standing}");

            // Under the Steamwoven rules the same shadow takes a part of the ground, so it is black nowhere the ground is not.
            session.SelectRules(RuleMode.Steamwoven); await Settle();
            round = Hero().First(s => s.Frame.Parts.Rotation == AreaShadowRules.RoundRotation);
            Require(round.Command.Multiply && round.Grey == AreaShadowRules.PartTaken, $"it takes the part {AreaShadowRules.PartTaken}, not {round.Grey}");
            var (part, otherwise) = await Taken(round);
            Require(part > 300 && otherwise * 20 <= part + 40, $"the shadow takes a part of the ground: {part} pixels as counted, {otherwise} otherwise");
            GD.Print($"{ObjectShadowsCode} object-shadows part strength={round.Grey} pixels={part}");

            // It goes with the walking hero, and a concealed one keeps it under the Original rules alone.
            session.SelectRules(RuleMode.Steamwoven);
            await Walk();
            await Settle();
            Require(Hero().Length > 0, "he has it again when he stands");
            // He hides after he was seen, so under the Original rules the shadow he had stays.
            session.SelectRules(RuleMode.Original); await Settle();
            PaletteProwlToggle();
            Require(session.IsConcealed(SessionCombatant.Hero), "the hero is concealed");
            await Settle(); Require(Hero().Length == 1, "a concealed hero keeps it under the Original rules");
            session.SelectRules(RuleMode.Steamwoven); await Settle(); Require(Hero().Length == 0, "a concealed hero has none under the Steamwoven rules");
            PaletteProwlToggle(); Require(!session.IsConcealed(SessionCombatant.Hero), "the hero is seen again");

            // Night beside a lamp.
            session.SelectRules(RuleMode.Steamwoven);
            await Hour(0);
            var ambient = AreaShadowRules.Brightness(driver.Effective.Outdoor);
            var lamps = local.AtHour(0).Field.Source.Lights.Where(l => (l.Flags & (StationaryLightFlags.Off | StationaryLightFlags.Dark | StationaryLightFlags.NoShadow)) == 0
                && AreaShadowRules.Brightness(StationaryLightField.Tint(l, driver.Effective)) > ambient + 100).OrderBy(l => Math.Abs(l.X - map.Chart.ToWorld(home).X) + Math.Abs(l.Y - map.Chart.ToWorld(home).Y)).Take(40);
            var lit = 0; var away = 0;
            foreach (var lamp in lamps)
            {
              if (away > 0) break;
              foreach (var (dx, dy) in new[] { (3, 0), (0, 3), (3, 3), (-3, 0), (0, -3) })
              {
                if (Standable(lamp.X + dx, lamp.Y + dy, 1) is not { } cell) continue;
                await Stand(cell);
                var cast = Hero().Where(s => s.Frame.Parts != new AreaFrameKeyParts(ObjectShadowArt.CritterNumber, AreaShadowRules.RoundRotation, 0)).ToArray();
                if (cast.Length == 0) continue;
                // Seen: no wall, roof or tree before it. The other shadows and the hero lie over some of its pixels.
                if ((await Taken(cast[0])).Taken < 60) continue;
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
                await Off(true); await Shot("lamp-before"); await Off(false);
                break;
              }
            }
            Require(away > 0, "a lamp near the start casts a shadow of the hero away from itself");
            GD.Print($"{ObjectShadowsCode} object-shadows night shadows={lit} away={away}");
            if (capture is { Length: > 0 }) await Crowd();
            await WindowMoves();
            GD.Print($"ARC-RENDER-6237 native-smoke object-shadows PASS map={_readyMapName} pixels={taken} critters={others} night={lit}");
        }
        finally
        {
            (_shadows.GreyPastTableForSelfTest, _shadows.OffForSelfTest) = (AreaShadowRules.GreyPastTable, false);
            session.SelectRules(rules); AreaSmokePlace(map, home);
            if (_hud is not null) _hud.Visible = hudWas;
            driver.Enabled = litWas; PushAreaAmbient(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            (_worldFocusSimulationForSelfTest, _worldFocused, _aiForSmoke) = (focusWas, focused, aiWas);
        }

        // How many pixels of the shadow's rectangle the draw changed as the formula says, and how many it changed otherwise (0x505EB0: the ground less picture times grey, never below 0; or, under the Steamwoven rules, the part of it that is left).
        async Task<(int Taken, int Off)> Taken(AreaShadowDraw shadow)
        {
            await Off(true);
            Require(canvas.AreaVisibleShadows.Count == 0, "none is drawn when they are off"); using var before = await View(); await Off(false);
            using var after = await View();
            var transform = AreaDrawItem.RasterTransform(GetViewport()); var at = shadow.Command.Destination; int taken = 0, off = 0;
            for (var y = 0; y < at.Height; y++)
                for (var x = 0; x < at.Width; x++)
                {
                    var picture = shadow.Frame.Rgba[(y * shadow.Frame.Visual.Width + x) * 4];
                    var level = picture * shadow.Grey / 255;
                    var kept = 1 - (1 - MathF.Pow(1 - picture / 255f, 3)) * shadow.Grey / 255;
                    var pixel = (Vector2I)(transform * new Vector2(at.X + x + .5f, at.Y + y + .5f)).Floor();
                    if (level < 8 || pixel.X < 0 || pixel.Y < 0 || pixel.X >= before.GetWidth() || pixel.Y >= before.GetHeight()) continue;
                    var (was, now) = (before.GetPixelv(pixel), after.GetPixelv(pixel));
                    if (was == now) continue; // a body stands before it, or the ground is black
                    bool Near(float a, float b) => Math.Abs((shadow.Command.Multiply ? a * 255 * kept : Math.Max(0, a * 255 - level)) - b * 255) <= 2.5f;
                    if (Near(was.R, now.R) && Near(was.G, now.G) && Near(was.B, now.B)) taken++; else off++;
                }
            return (taken, off);
        }

        // The map's window moves on by a sector and back while the hero is hidden: under the Original rules he keeps the shadow he had. The last check, since the scene is another one after it.
        async Task WindowMoves()
        {
            if (_mapWindowCentre is not { } centre) return;
            await Stand(home);
            session.SelectRules(RuleMode.Original); await Settle();
            PaletteProwlToggle(); await Settle();
            var grey = Hero().Single().Grey;
            // One sector on; the client brings the window back to the hero's own by itself, else the stage does.
            var scene = _readyArea; var moves = 0;
            foreach (var next in new[] { new Arcanum.Data.Area.AreaSectorCoordinate(centre.X + 1, centre.Y), centre })
            {
                var grid = (AreaGridSession)_worldActor.Session!;
                if (_mapWindowCentre != next) BeginMapStream(grid, grid.Chart.ToWorld(grid.State.CommittedCell), next);
                for (long until = 0; MapStreamInFlight && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!ReferenceEquals(scene, _readyArea)) { moves++; scene = _readyArea; }
                map = _mapTransfers!.Map; _camera!.ResetWorld(WorldAnchor, WorldViewport, 1); await Settle();
                Require(session.IsConcealed(SessionCombatant.Hero) && Hero().Length == 1 && Hero()[0].Grey == grey, $"the hidden hero keeps his shadow when the window moves: {Hero().Length} {_mapStreamStatus}");
            }
            Require(moves > 0 && _mapWindowCentre == centre && !MapStreamInFlight, $"the window moved and came back to {centre}: {moves} {_mapWindowCentre} {_mapStreamStatus}");
            PaletteProwlToggle();
            GD.Print($"{ObjectShadowsCode} object-shadows window-moves={moves}");
        }

        // Some cells of a walk: at each picture the round shadow lies under the hero's body, away from where it began.
        async Task Walk()
        {
            var start = ((AreaGridSession)_worldActor.Session!).State.CommittedCell; var (began, under) = Lies(); long clock = 31_000_000L;
            // Where the round shadow lies, and how far that is from the point the hero's body stands on.
            ((int X, int Y) At, (long X, long Y) Off) Lies()
            {
                var shadow = Hero().First(s => s.Frame.Parts.Rotation == AreaShadowRules.RoundRotation).Command.Destination; var body = canvas.AreaActorPlacementNow!;
                var tile = TerrainGeometry.Project(checked((int)body.MapX!), checked((int)body.MapY!));
                return ((shadow.X, shadow.Y), (shadow.X - tile.X - (body.InstanceOffsetX ?? 0), shadow.Y - tile.Y - (body.InstanceOffsetY ?? 0)));
            }
            bool Walks() => HeroRunsHost()?.WalkRun is not null;
            void Stop() { HeroRunsHost()?.Interrupt(Arcanum.Simulation.Goals.GoalInterruptRules.OrdinaryActions, "SMOKE_NEXT_TARGET"); StopWorldRoute("SMOKE_NEXT_TARGET"); for (var f = 0; f < 10; f++) AreaSmokeFrame(); }
            async Task Step() { TickAreaClock(clock += 60); AreaSmokeFrame(); PublishWorldSelection(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            var seen = 0;
            foreach (var (dx, dy) in new[] { (6, 0), (0, 6), (-6, 0), (0, -6), (5, 5), (-5, -5), (5, -5), (-5, 5) })
            {
                AreaSmokePlace(map, start); TickAreaClock(clock += 60);
                HeroRequests.Apply(new WalkRequest(new CellCoord(start.X + dx, start.Y + dy), Ctrl: false));
                // frames: each iteration steps the synthetic world clock
                for (var f = 0; f < 60 && Walks() && seen < 3; f++)
                {
                    await Step();
                    if (f % 6 != 5 || !Walks() || ((AreaGridSession)_worldActor.Session!).State.CommittedCell == start) continue;
                    var (at, off) = Lies();
                    Require(at != began && Math.Abs(off.X - under.X) <= 1 && Math.Abs(off.Y - under.Y) <= 1, $"the shadow at {at} goes with the hero: {off} from his feet, {under} when he stood");
                    await Shot($"walk-{seen++}");
                }
                Stop();
                if (seen > 0) break;
            }
            Require(seen > 0, "the hero walked");
            GD.Print($"{ObjectShadowsCode} object-shadows walk seen={seen}");
        }

        // The views for the owner: the hero in the thickest crowd near the start.
        async Task Crowd()
        {
            await Hour(12);
            var people = _readyArea!.Plan.Commands.Where(c => c is { Phase: 4, ArtClass: 2 } && local.TileChannel(c.MapX, c.MapY) == AreaAmbientChannel.Outdoor).ToArray();
            if (people.Length == 0) people = [.. _readyArea.Plan.Commands.Where(c => c is { Phase: 4, ArtClass: 2 or 12 or 13 })];
            foreach (var one in people.OrderByDescending(p => people.Count(q => Math.Abs(q.MapX - p.MapX) + Math.Abs(q.MapY - p.MapY) <= 14)).Take(12))
            {
                if (Standable(one.MapX + 2, one.MapY + 2, 3) is not { } cell) continue;
                await Stand(cell);
                if ((await Taken(Hero()[0])).Taken > 300) break;
            }
            await Off(true); await Shot("noon-before"); await Off(false);
            await Shot("noon-steamwoven"); session.SelectRules(RuleMode.Original);
            foreach (var value in (System.Environment.GetEnvironmentVariable("ARC_OBJECT_SHADOWS_GREYS") ?? "255").Split(','))
            {
                _shadows!.GreyPastTableForSelfTest = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                await Settle(); await Shot("noon-" + value);
            }
            _shadows!.GreyPastTableForSelfTest = AreaShadowRules.GreyPastTable; session.SelectRules(RuleMode.Steamwoven);
            foreach (var hour in new[] { 18, 6, 0 }) { await Hour(hour); await Shot($"hour-{hour}"); }
            // The thickest crowd of the window, seen from afar, at night.
            await Hour(0);
            var all = _readyArea.Plan.Commands.Where(c => c is { Phase: 4, ArtClass: 2 or 12 or 13 }).ToArray();
            if (all.MaxBy(p => all.Count(q => Math.Abs(q.MapX - p.MapX) + Math.Abs(q.MapY - p.MapY) <= 30)) is { } middle && Standable(middle.MapX, middle.MapY, 8) is { } among) AreaSmokePlace(map, among);
            _camera!.ResetWorld(WorldAnchor, WorldViewport, .5); await Settle(); await Shot("crowd-night");
            // What the shadows cost: the median time of a whole rebuild of this view, the three kinds in turn so that a slow spell hits all.
            var kinds = new[] { "none", "round", "lights" }; var times = kinds.ToDictionary(k => k, _ => new List<double>()); var counts = new Dictionary<string, int>();
            for (var turn = 0; turn < 12; turn++)
                foreach (var kind in kinds)
                {
                    session.SelectRules(kind == "round" ? RuleMode.Original : RuleMode.Steamwoven); await Off(kind == "none");
                    for (var i = 0; i < 25; i++)
                    {
                        canvas.InvalidateAreaView();
                        var start = System.Diagnostics.Stopwatch.GetTimestamp(); canvas.RebuildAreaView();
                        times[kind].Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                    }
                    counts[kind] = canvas.AreaVisibleShadows.Count;
                }
            session.SelectRules(RuleMode.Steamwoven); await Off(false);
            string Median(string kind) => times[kind].Order().ElementAt(times[kind].Count / 2).ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            GD.Print($"{ObjectShadowsCode} object-shadows cost critters={canvas.AreaVisibleShadows.Select(s => s.Command.PartOwner).Distinct().Count()} commands={canvas.AreaVisibleCommands.Count} " + string.Join(" ", kinds.Select(k => $"{k}={Median(k)}ms/{counts[k]}")));
        }
    }
}
