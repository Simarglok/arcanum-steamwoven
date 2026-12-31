using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The native stage "pad-covered" (only when named, with a hero, in the Crash Site cave): a foe whose whole picture lies behind the hero, behind a companion, and one whose whole picture lies behind the walls while the hero sees him, are targets of a
    /// simulated pad, in a round and without one: by the D-pad, by the marker on his cell, among the names and for a spell. The plate and the ring are drawn, and A attacks him.
    /// ARC_PAD_COVERED_CAPTURE=PREFIX (with a window) saves the pictures at 1280 x 800.
    /// </summary>
    private async Task RunPadCoveredStageAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("pad-covered smoke FAIL: " + why);
            throw new InvalidOperationException("PAD_COVERED_SMOKE_FAILED");
        }
        for (long until = 0; _areaSession?.QueryHero() is not null && !TalkMapActive && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession shown || _inventoryHost is null || _combatHost is not { } combat)
        { GD.Print($"native-smoke pad-covered NONE map={_readyMapName} (needs a hero and a whole map with its hosts)"); return; }
        var map = new AreaMapRuntime(area.Snapshot, shown.Snapshot, shown.Chart);
        var (focused, simulated, testTime, turnBased, ai, settings) = (_worldFocused, _worldFocusSimulationForSelfTest, _worldTestTime, _turnBasedSetting, _aiForSmoke, _gameSettings);
        var (bars, palette, suspended, window, rules) = (_gameBarForSelfTest, _hud?.Visible ?? false, SteamwovenHud.Suspended, GetWindow(), session.Rules);
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var hotkey = session.QueryHotkeys().Entries[0];
        var heroBefore = session.QueryHeroLife()!.Record.State;
        var capture = System.Environment.GetEnvironmentVariable("ARC_PAD_COVERED_CAPTURE");
        var (clock, hostMs, sized) = (9000.0, 51_000_000L, false);
        var (done, joined, held, lives) = (new List<string>(), new List<string>(), new List<string>(), new List<SessionLifeTarget>());
        var (world, turn) = (_pad._world, _pad.Turn);
        IViewerPadWorldPort port = this;
        string? shrunk = null;

        async Task Go(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                _areaSmokeTime++; clock += .05;
                TickAreaClock(hostMs += 50);
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        async Task Press(JoyButton button)
        {
            foreach (var down in new[] { true, false }) { GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId }); await Go(2); }
        }
        // frames: the clock of this stage steps with each frame, and what is waited for goes by that clock
        async Task<bool> Until(Func<bool> what, int frames) { for (var i = 0; i < frames && !what(); i++) await Go(1); return what(); }
        async Task Picture(string name)
        {
            if (string.IsNullOrEmpty(capture)) return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var path = System.IO.Path.GetFullPath($"{capture}-{name}.png");
            Require(image.SavePng(path) == Error.Ok, "saved " + path);
            GD.Print("pad-covered capture " + path);
        }
        async Task<Image> Drawn()
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        // The pixels at the ring that grew brighter in its colour: red to yellow, never blue, unlike all the pad draws itself; round the hero it is white.
        int Coloured(Image without, Image with, bool white)
        {
            if (_canvas!.AreaRingDrawnForSelfTest().Under is not { Destination: var at }) return 0;
            var box = (AreaDrawItem.RasterTransform(GetViewport()) * new Rect2(at.X, at.Y, at.Width, at.Height)).Intersection(GetViewport().GetVisibleRect());
            var count = 0;
            for (var y = (int)box.Position.Y; y < (int)box.End.Y; y++)
                for (var x = (int)box.Position.X; x < (int)box.End.X; x++)
                    if (with.GetPixel(x, y) is var a && without.GetPixel(x, y) is var b && Math.Max(a.R - b.R, a.G - b.G) is > .15f and var more && (white || a.B - b.B < more / 3)) count++;
            return count;
        }
        AreaDrawCommand? Body(AreaObjectKey key) => port.AreaMovingCommands()?.FirstOrDefault(body => body.Identity == key) ?? HoverIndex()!.Bodies.FirstOrDefault(body => body.Identity == key);
        // Every pixel of the body lies under the bodies that are given; each is asked where it would stand on the map's picture.
        bool Hidden(AreaDrawCommand body, IReadOnlyList<AreaDrawCommand> front)
        {
            var (at, any) = (body.Destination, false);
            for (var y = at.Y; y < at.Y + at.Height; y++)
                for (var x = at.X; x < at.X + at.Width; x++)
                {
                    if (AreaAlphaAt(body, AreaFrames(), Transform2D.Identity, x, y) == 0) continue;
                    any = true;
                    if (!front.Any(other => AreaAlphaAt(other, AreaFrames(), Transform2D.Identity, x, y) != 0)) return false;
                }
            return any;
        }
        AreaDrawCommand[] Before(AreaDrawCommand body, Func<AreaDrawCommand, bool> which)
        {
            var at = body.Destination;
            return [.. HoverIndex()!.Bodies.Where(other => port.AreaMovingCommands()?.Any(moved => moved.Identity == other.Identity) != true).Concat(port.AreaMovingCommands() ?? [])
                .Where(other => other.Identity is { } key && key != body.Identity && HoverIndex()!.Contains(key) && port.InPick(other) && which(other)
                    && other.Destination.X < at.X + at.Width && at.X < other.Destination.X + other.Destination.Width && other.Destination.Y < at.Y + at.Height && at.Y < other.Destination.Y + other.Destination.Height
                    && (other.MapY, other.MapX).CompareTo((body.MapY, body.MapX)) > 0)];
        }
        static AreaDrawCommand Moved(AreaDrawCommand body, int x, int y) => body with
        {
            MapX = x, MapY = y, Destination = new(body.Destination.X + 40 * (y - body.MapY - (x - body.MapX)), body.Destination.Y + 20 * (y - body.MapY + x - body.MapX), body.Destination.Width, body.Destination.Height),
        };
        bool Standable(CellCoord cell, out CellCoord chart)
        {
            chart = map.Chart.ToChart(new(cell.X, cell.Y));
            return map.Chart.Contains(chart) && map.Steps.IsAdmitted(new(cell.X, cell.Y));
        }
        void Hold(string npc)
        {
            session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Critter, 0x40, true, false);
            held.Add(npc);
        }
        void Look() { ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1); }
        // The hero himself is in plain sight there and can walk there.
        bool HeroShows()
        {
            if (port.HeroBody is not { } at || ActorCell() is not { } cell) return false;
            var front = HoverIndex()!.Bodies.Where(other => (other.MapY, other.MapX).CompareTo(((int)cell.Y, (int)cell.X)) > 0).ToArray();
            var free = 0;
            for (var i = 0; i < 100; i++)
                if (!front.Any(other => AreaAlphaAt(other, AreaFrames(), Transform2D.Identity, at.X + at.Width * (i % 10) / 10, at.Y + at.Height * (i / 10) / 10) != 0)) free++;
            return free >= 80;
        }
        CellCoord? Reached(CellCoord cell)
        {
            var chart = map.Chart.ToChart(new(cell.X, cell.Y));
            if (!map.Chart.Contains(chart)) return null;
            try { return AreaSmokeStandable(map, chart, 1); } catch (InvalidOperationException) { return null; }
        }
        string State(AreaObjectKey foe) => $"screen {_pad.Layers.Top.Layer.Id}, target {world.Target?.Name}, word '{world.Word}', hero {ActorCell()}, listed {world.Things.Count}, {world.WhyForSelfTest(foe)}, sees {port.HeroSees(foe)}, round {session.QueryCombatRound()?.Actor}";

        // The player sees the ring at him although nothing of him is seen.
        async Task RingSeen(string look, AreaObjectKey foe, Image without)
        {
            Require(PadRingFault(foe) is null, $"{look}: his ring: {PadRingFault(foe)}");
            using var with = await Drawn();
            var pixels = Coloured(without, with, foe == TerrainCanvas.ActorSentinel);
            GD.Print($"pad-covered {look}: {pixels} pixels of the ring are seen");
            // Measured at scale 1: the whole ring has 245 to 286 of them and that of the attack 401 to 430; without the lower part over what covers him 105 to 113 and 263 to 276.
            var least = (HeroInCombatMode ? 330 : 180) * Math.Pow(AreaDrawItem.RasterTransform(GetViewport()).Scale.X, 2);
            Require(pixels >= least, $"{look}: the whole ring is seen, {pixels} pixels in its colour, at least {least}");
            Require(_canvas!.AreaRing!.OverBodies, $"{look}: both parts of the ring lie over what covers him");
        }

        // The four ways to him, first without rounds and then in one.
        async Task Chosen(string what, (string Entity, SessionLifeTarget Life, AreaObjectKey Key) foe, Func<bool> covered)
        {
            // Out of combat mode the rings are others, and whether he is a target goes by the sight of the hero alone.
            await Go(8);
            await Press(JoyButton.B);
            using (var without = await Drawn())
            {
                // frames: each round is one press of the D-pad
                for (var i = 0; i < 12 && world.Target?.Key != foe.Key; i++) await Press(JoyButton.DpadRight);
                await Go(8);
                Require(!HeroInCombatMode && covered() && (world.Target?.Key == foe.Key) == (port.HeroSees(foe.Key) == true), $"{what}, in peace: he is the target when the hero sees him: {State(foe.Key)}");
                await Picture($"{what}-peace");
                if (world.Target?.Key == foe.Key) await RingSeen($"{what}, in peace", foe.Key, without);
            }
            foreach (var rounds in new[] { false, true })
            {
                var look = $"{what}, {(rounds ? "in a round" : "without rounds")}";
                _turnBasedSetting = rounds;
                if (rounds && HeroInCombatMode) ToggleCombatMode();
                AreaAiHostNow()!.HeroAttacked(foe.Entity);
                if (!HeroInCombatMode) ToggleCombatMode();
                Require(await Until(() => rounds ? turn.Acts && _pad.Layers.Top is PadTurnPage : _pad.Layers.Top is PadWorldPage && HeroInCombatMode, 1500), $"{look}: the pad may act: {State(foe.Key)}");
                await Go(8);
                Require(covered(), $"{look}: his whole picture is covered: {State(foe.Key)}");
                await Press(JoyButton.B);
                using var without = await Drawn();
                Require(world.Target is null, $"{look}: B dropped the target");
                // frames: each round is one press of the D-pad
                for (var i = 0; i < 12 && world.Target?.Key != foe.Key; i++) await Press(JoyButton.DpadRight);
                await Go(20);
                if (!rounds)
                {
                    // What the list costs a frame with somebody covered in it, and one question about the sight, which is asked four times a second.
                    double Median(Action what)
                    {
                        var times = new double[200];
                        for (var i = 0; i < times.Length; i++) { var start = System.Diagnostics.Stopwatch.GetTimestamp(); what(); times[i] = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
                        Array.Sort(times);
                        return Math.Round(times[times.Length / 2], 3);
                    }
                    GD.Print($"pad-covered {look}: near {Median(world.ReadNearForSelfTest)} ms, sight {Median(() => port.HeroSees(foe.Key))} ms");
                }
                await Picture($"{what}-{(rounds ? "round" : "real")}".Replace(' ', '-'));
                Require(world.Target?.Key == foe.Key && world.Word == new PadTargetWord("Attack", true), $"{look}: the D-pad finds him and A attacks: {State(foe.Key)}");
                await RingSeen(look, foe.Key, without);
                Require(_pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Text && mark.Text.Length > 0 && world.Target!.Name.StartsWith(mark.Text.TrimEnd('…'), StringComparison.Ordinal)),
                    $"{look}: his name is drawn");
                if (rounds)
                {
                    await Press(JoyButton.B);
                    var cell = port.Pick.LiveCell(HoverIndex()!.Row(foe.Key));
                    turn.Choice.Marker = (cell.X - 1, cell.Y);
                    turn.MoveMarker(NeighborDirection.XPlus);
                    await Go(2);
                    Require(world.Target?.Key == foe.Key, $"{look}: the marker on his cell means him: {State(foe.Key)}");
                }
                world.OpenNames();
                await Go(2);
                Require(world.Near?.Any(thing => thing.Key == foe.Key) == true, $"{look}: he is among the names: {State(foe.Key)}");
                await Press(JoyButton.B);
                await Press(JoyButton.X);
                Require(_pad.Layers.Top is PadChoicePage && _pad._choice.ThingsForSelfTest.Any(thing => thing.Key == foe.Key), $"{look}: a spell finds him: {State(foe.Key)}");
                await Press(JoyButton.B);
                Require(await Until(() => rounds ? turn.Acts && _pad.Layers.Top is PadTurnPage : _pad.Layers.Top is PadWorldPage, 40), $"{look}: back in the world: {State(foe.Key)}");
                if (!rounds) continue;
                // frames: each round is one press of the D-pad
                for (var i = 0; i < 12 && world.Target?.Key != foe.Key; i++) await Press(JoyButton.DpadRight);
                await Go(8);
                var points = session.QueryCombatRound()!.ActionPoints;
                await Press(JoyButton.A);
                if (_pad.Layers.Top is PadQuestionPage) await Press(JoyButton.DpadLeft);
                if (_pad.Layers.Top is PadQuestionPage) await Press(JoyButton.A);
                Require(await Until(() => session.QueryCombatRound() is not { } now || now.ActionPoints < points, 400), $"{look}: A goes at him for points: {State(foe.Key)}");
            }
            done.Add(what);
        }
        // Every pixel of the body lies under the hero's own picture, who is drawn after it.
        bool UnderHero(AreaObjectKey key)
        {
            if (Body(key) is not { } found || _readyActor is not { } hero || ActorCell() is not { } cell || (found.MapY, found.MapX).CompareTo(((int)cell.Y, (int)cell.X)) >= 0 || !_cache.TryGetActorHd(hero.TextureKey, out _, out var pixels)) return false;
            var (body, over, any) = (_canvas!.AreaPickedBody(found), hero.Destination, false);
            for (var y = body.Destination.Y; y < body.Destination.Y + body.Destination.Height; y++)
                for (var x = body.Destination.X; x < body.Destination.X + body.Destination.Width; x++)
                {
                    if (AreaAlphaAt(body, AreaFrames(), Transform2D.Identity, x, y) == 0) continue;
                    any = true;
                    var (column, row) = (hero.FlipX ? over.X + over.Width - 1 - x : x - over.X, y - over.Y);
                    if (column < 0 || row < 0 || column >= over.Width || row >= over.Height || pixels[(row * over.Width + column) * 4 + 3] == 0) return false;
                }
            return any;
        }
        void Grow()
        {
            if (shrunk is { } npc) session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Object, AreaBodyStyleRules.Shrunk, false, false);
            shrunk = null;
        }
        void Rest()
        {
            CancelAreaAttack(null); HeroRunsHost()?.LoseAll("SMOKE_PAD_COVERED");
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            _turnBasedSetting = false;
            foreach (var life in lives) session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            if (HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
        }
        try
        {
            ResetControllersForSelfTest();
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused, _turnBasedSetting, _aiForSmoke) = (() => clock, true, true, false, true);
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, AutoAttack = false, PadPreferences = PadLookForCaptures(PadPreferences.Default) }; ConfigureControllers();
            _gameBarForSelfTest = true;
            static int Whole(SimulationTime? time) => time is { } at ? (int)(at.Value.Numerator / at.Value.Denominator) : 0;
            void Clock()
            {
                _worldTestTime = null;
                _areaSmokeTime = 20 * (Math.Max(_areaSmokeTime / 20, Math.Max(Whole(WorldTime), Math.Max(Whole(_worldGridInput.Newest), Whole(_worldActor.Session?.State.Time)))) + 2);
                _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            }
            void Place(CellCoord chart) { AreaSmokePlace(map, chart); Clock(); Look(); }
            Clock();
            if (HeroInCombatMode) ToggleCombatMode();
            for (long until = 0; (_gameBarPanel is not { Visible: true } || _hoverNames is null || AreaAiHostNow() is null) && SmokeWaiting(ref until);) { await Go(1); AdoptHoverNames(); }
            Require(AreaAiHostNow() is not null, "the AI host is built");
            session.SelectRules(RuleMode.Steamwoven);
            session.AssignHotkey(session.Version, 0, HotkeyEntry.ForSpell(15));
            await Press(JoyButton.Misc1);
            if (!string.IsNullOrEmpty(capture))
            {
                sized = true;
                if (_hud is not null) _hud.Visible = false;
                await HdScreenAsync(_gameBarPanel!, Go, Require, new(1280, 800), HdScreen.Full, true);
            }
            var host = AreaAiHostNow()!;
            var rows = _inventoryHost.Maps.Single(m => m.RuntimeMap == map.RuntimeMap);
            // The smallest first: they are hidden the easiest.
            var people = session.QueryMapInventory(new(map.RuntimeMap))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free && host.Tile(h.Entity) is not null)
                .Select(h => (h.Entity, rows.Row(h.Entity).Key, combat.Build(session, map.RuntimeMap, h.Entity).Combat)).Where(h => h.Combat is not null && Body(h.Key) is not null)
                .Select(h => (h.Entity, Life: h.Combat!.Target, h.Key, Size: Body(h.Key)!.Destination is var at ? at.Width * at.Height : 0)).OrderBy(h => h.Size).ThenBy(h => h.Entity, StringComparer.Ordinal).ToArray();
            if (people.Length < 2) { GD.Print($"native-smoke pad-covered NONE map={_readyMapName} (needs two living creatures)"); return; }
            CalmNpcsForSmoke(session, people.Select(h => h.Entity));
            foreach (var one in people) { lives.Add(one.Life); Hold(one.Entity); }
            var foe = people[0];

            // ---- behind the walls: a cell where the walls alone cover him whole, and a cell the hero sees it from ----
            var walls = HoverIndex()!.Bodies.Where(body => HoverIndex()!.Row(body.Identity!.Value).Type == 0).ToArray();
            var (hidden, tried, seen) = (0, 0, 0);
            (CellCoord Foe, CellCoord Hero)? corner = null;
            foreach (var cell in walls.SelectMany(wall => Enumerable.Range(0, 16).Select(by => new CellCoord(wall.MapX - by % 4, wall.MapY - by / 4))).Distinct())
            {
                var there = Moved(Body(foe.Key)!, cell.X, cell.Y);
                if (!Hidden(there, Before(there, other => HoverIndex()!.Row(other.Identity!.Value).Type != AreaHoverIndex.NpcType))) continue;
                hidden++;
                if (!Standable(cell, out _)) continue;
                host.PlaceTeleported(foe.Entity, cell);
                if (host.Tile(foe.Entity) != cell) continue;
                if (Reached(cell) is null) continue;
                foreach (var (x, y) in new[] { (3, 0), (0, 3), (-3, 0), (0, -3), (3, 3), (-3, -3), (3, -3), (-3, 3), (5, 0), (0, 5), (-5, 0), (0, -5) })
                {
                    if (Reached(new(cell.X + x, cell.Y + y)) is not { } chart) continue;
                    tried++;
                    Place(chart);
                    if (AreaAiHostNow()!.SeeToward(AiSchedulerRules.Pc, foe.Entity).Excess != 0) continue;
                    seen++;
                    var body = Body(foe.Key)!;
                    if (!HeroShows() || !Hidden(body, Before(body, _ => true))) continue;
                    corner = (cell, chart);
                    break;
                }
                if (corner is not null) break;
            }
            GD.Print($"pad-covered wall: {walls.Length} walls, {hidden} cells behind them, {tried} places tried, {seen} with sight, foe {corner}, body {Body(foe.Key)!.Destination}");
            if (corner is not null) await Chosen("wall", (foe.Entity, foe.Life, foe.Key), () => Body(foe.Key) is { } body && Hidden(body, Before(body, _ => true)));
            Rest();

            // ---- behind a companion: the cave has only small creatures, so a big one is made and joins, and the foe stands on the cell above him ----
            var why = new List<string>();
            for (long until = 0; (ExtraArt() is null || _createdPrototypeRead is null) && SmokeWaiting(ref until);) await Go(1);
            Require(ExtraArt() is not null && _createdPrototypeRead is not null, "the prototypes are read");
            var (extra, read) = (ExtraArt()!, _createdPrototypeRead!);
            var big = _createdPrototypeNumbers.Select(number => (Number: number, ObjectSoundReader.ReadPrototype(read, number).Fields)).Where(kind => kind.Fields is { } fields && fields.Type == Arcanum.Data.Combat.CombatFieldReader.NpcType && fields.CurrentArt >> 28 is 2 or 12 && (fields.BlitFlags & AreaBodyStyleRules.AdditiveBlit) == 0)
                .DistinctBy(kind => kind.Fields!.CurrentArt).Take(60).Select(kind => (kind.Number, Art: AreaCreatedCritterArt.Load(kind.Fields!.CurrentArt, area.ArtSources, extra.MappedName)))
                .Where(kind => kind.Art is { Status: AreaCreatedCritterArtStatus.Ready, Pose: not null }).Where(kind => kind.Art.Pose!.Frame.Height >= 76).OrderByDescending(kind => kind.Art.Pose!.Frame.Width).Take(12).ToArray();
            // An open place with no wall in it near the one where he stood before, with the hero in plain sight beside it.
            var from = map.Chart.ToWorld(corner?.Hero ?? map.Chart.Spawn);
            CellCoord place = default;
            foreach (var cell in Enumerable.Range(0, 961).Select(i => new CellCoord((int)from.X + i % 31 - 15, (int)from.Y + i / 31 - 15)).OrderBy(cell => Math.Max(Math.Abs(cell.X - from.X), Math.Abs(cell.Y - from.Y))))
            {
                if (walls.Any(wall => Math.Max(Math.Abs(wall.MapX - cell.X), Math.Abs(wall.MapY - cell.Y)) <= 2) || !Enumerable.Range(0, 25).All(i => Standable(new(cell.X + i % 5 - 2, cell.Y + i / 5 - 2), out _)) || Reached(cell) is null) continue;
                Place(map.Chart.ToChart(new(cell.X + 2, cell.Y - 2)));
                if (!HeroShows()) continue;
                place = cell;
                break;
            }
            Require(place != default, "an open place");

            // ---- behind the hero himself: the foe on the cell above him, smaller by a spell where his own size shows beside the hero ----
            Place(map.Chart.ToChart(new(place.X, place.Y)));
            Require(AreaAiHostNow()!.PlaceTeleported(foe.Entity, new(place.X - 1, place.Y - 1)) is var above && AreaAiHostNow()!.Tile(foe.Entity) == new CellCoord(place.X - 1, place.Y - 1), "the foe stands above the hero: " + above);
            foreach (var fights in new[] { false, true })
            {
                var look = "hero, " + (fights ? "in combat mode" : "in peace");
                if (HeroInCombatMode != fights) ToggleCombatMode();
                await Go(20);
                foreach (var small in new[] { false, true })
                {
                    if (small) { session.WriteObjectFlag(session.Version, foe.Entity, SessionObjectFlagField.Object, AreaBodyStyleRules.Shrunk, true, false); shrunk = foe.Entity; }
                    foreach (var (x, y) in new[] { (1, 1), (0, 1), (1, 0), (-1, 0), (0, -1), (-1, 1), (1, -1), (-1, -1) })
                    {
                        if (UnderHero(foe.Key)) break;
                        HeroRequests.Apply(new FaceRequest(map.Chart.ToChart(new(place.X + x, place.Y + y))));
                        await Go(8);
                    }
                    if (UnderHero(foe.Key)) break;
                }
                Require(UnderHero(foe.Key), $"{look}: the hero covers his whole picture, {port.HeroBody} before {Body(foe.Key)?.Destination}: {State(foe.Key)}");
                await Press(JoyButton.B);
                using var without = await Drawn();
                // frames: each round is one press of the D-pad
                for (var i = 0; i < 12 && world.Target?.Key != foe.Key; i++) await Press(JoyButton.DpadRight);
                await Go(8);
                await Picture(look.Replace(", ", "-").Replace(' ', '-'));
                Require(world.Target?.Key == foe.Key && UnderHero(foe.Key), $"{look}: he is the target and still covered: {State(foe.Key)}");
                await RingSeen(look, foe.Key, without);
                var asked = new double[200];
                for (var i = 0; i < asked.Length; i++) { var start = System.Diagnostics.Stopwatch.GetTimestamp(); _canvas!.AreaBodyHidden(foe.Key); asked[i] = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
                Array.Sort(asked);
                GD.Print($"pad-covered {look}: hero {port.HeroBody} before {Body(foe.Key)?.Destination}, small {shrunk is not null}, asked in {Math.Round(asked[100], 4)} ms");
                // In view again the ring lies round him as the original draws it, but only after a moment.
                Require(AreaAiHostNow()!.PlaceTeleported(foe.Entity, new(place.X - 2, place.Y + 1)) is var beside && AreaAiHostNow()!.Tile(foe.Entity) == new CellCoord(place.X - 2, place.Y + 1), "the foe stands beside the hero: " + beside);
                await Go(3);
                Require(_canvas!.AreaRing is { OverBodies: true }, $"{look}: the ring stays up for a moment");
                Require(await Until(() => _canvas!.AreaRing is { OverBodies: false } ring && ring.Target == foe.Key, 40), $"{look}: and comes down when he stays in view: {State(foe.Key)}");
                AreaAiHostNow()!.PlaceTeleported(foe.Entity, new(place.X - 1, place.Y - 1));
                await Go(4);
            }
            Grow();
            Rest();
            done.Add("hero");

            // ---- the hero himself behind the walls, meant by a spell ----
            var self = false;
            foreach (var cell in walls.SelectMany(wall => Enumerable.Range(0, 16).Select(by => new CellCoord(wall.MapX - by % 4, wall.MapY - by / 4))).Distinct())
            {
                if (!Standable(cell, out _) || Reached(cell) is not { } chart) continue;
                Place(chart);
                await Go(1);
                if (!_canvas!.AreaBodyHidden(TerrainCanvas.ActorSentinel)) continue;
                await Go(4);
                using var without = await Drawn();
                await Press(JoyButton.X);
                await Go(8);
                GD.Print($"pad-covered myself: {cell}, aim {_pad._choice.AimForSelfTest.Thing?.Name}");
                if (_pad.MarkedTarget != TerrainCanvas.ActorSentinel) { await Press(JoyButton.B); break; }
                await Picture("myself");
                await RingSeen("myself", TerrainCanvas.ActorSentinel, without);
                self = true;
                await Press(JoyButton.B);
                break;
            }
            Require(self, "a cell behind the walls where a spell means the hero himself");
            done.Add("myself");
            foreach (var kind in big)
            {
                Place(map.Chart.ToChart(new(place.X + 2, place.Y - 2)));
                var made = session.CreateObject(session.Version, SessionCreatedKind.Critter, kind.Number, new(map.RuntimeMap), place).Object;
                Require(made is not null, "a critter is made");
                Hold(made!.Entity);
                await Go(4);
                Require(session.ForceJoinParty(session.Version, made.Entity).Disposition == GameSessionDisposition.Changed, "it joins");
                joined.Add(made.Entity);
                SyncCreatedCompanions(session);
                Require(AreaAiHostNow()!.PlaceTeleported(foe.Entity, new(place.X - 1, place.Y - 1)) is var moved && AreaAiHostNow()!.Tile(foe.Entity) == new CellCoord(place.X - 1, place.Y - 1), "the foe stands above him: " + moved);
                await Go(4);
                var friend = _areaCompanions!.Companions.Single(pet => pet.Entity == made.Entity).Key;
                bool Behind() => Body(foe.Key) is { } body && Hidden(body, Before(body, other => other.Identity == friend));
                why.Add($"{kind.Number}: {Body(friend)?.Destination} before {Body(foe.Key)?.Destination}");
                if (Behind()) { GD.Print("pad-covered companion: " + why[^1]); await Chosen("companion", (foe.Entity, foe.Life, foe.Key), Behind); Rest(); }
                session.LeaveParty(session.Version, made.Entity, new PartyLeave(Force: true)); SyncCreatedCompanions(session);
                Require(session.DestroyCreatedObject(session.Version, made.Entity).Disposition == GameSessionDisposition.Changed, "the critter is gone");
                joined.Clear(); held.Remove(made.Entity);
                await Go(4);
                if (done.Contains("companion")) break;
            }
            Require(corner is not null, "a cell behind the walls that the hero sees");
            Require(done.Contains("companion"), "a companion who covers the foe: " + string.Join("; ", why));
            GD.Print("native-smoke pad-covered PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Done = done }));
        }
        finally
        {
            Rest(); Grow();
            foreach (var npc in held) session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Critter, 0x40, false, false);
            foreach (var npc in joined) { session.LeaveParty(session.Version, npc, new PartyLeave(Force: true)); session.DestroyCreatedObject(session.Version, npc); }
            SyncCreatedCompanions(session);
            _turnBasedSetting = turnBased;
            if (hotkey.IsEmpty) session.ClearHotkey(session.Version, 0); else session.AssignHotkey(session.Version, 0, hotkey);
            session.SelectRules(rules);
            RestoreHeroForSmoke(session, heroBefore);
            _gameBarForSelfTest = bars;
            if (_hud is not null) _hud.Visible = palette;
            if (sized && _gameBarPanel is { } panel) await RestoreHdScreenAsync(panel, Go, settings, suspended, mode, aspect, content, factor);
            _pad.LeaveMap(windowMove: false);
            _aiForSmoke = ai; RetireAiHost(); _aiHostStamp = null;
            _gameSettings = settings; SyncInterfaceHd();
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); ResetControllersForSelfTest(); _worldFocusSimulationForSelfTest = simulated; _worldFocused = focused; RestoreWorldTestTime(testTime);
            SyncControllerPrompts(); // the pad's HUD goes now: the next stage may step its frames without one of the viewer's, and the HUD would hide the portraits there
            PublishWorldSelection();
        }
    }
}
