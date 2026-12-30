using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{

    // Native observation (ARC-UI-1114, -1888, -3928: the combat HUD is drawn) with --hero, after the cast stage. The game state of the turn-based round (ARC-COMBAT-020, -022: the setting, the right
    // release, the round's subturns, the walk's and the attack's charges, the refusal, the end of the round and the fatigue recovery) is headless (QuestScenarioTurnBasedRealDataTests, ARC-DEV-4726),
    // but for the viewer's own attack-start charge, read once here (ARC-DEV-4800).
    // Here: Space and R start a round; on the hero's subturn the lamps show its points and the list marks the hero; the hover over the next cell previews the walk's cost in the drawn lamps; the art
    // panel and the end-turn button stand at their places (ARC_AREA_WINDOW_ART also checks the arts in that interface mode); with the bar hidden the compact gauge replaces the panel; the end-turn
    // button passes the turn. ARC_AREA_HUD_CAPTURE saves readbacks. The setting and combat mode are restored for the later stages.
    private async Task RunAreaTurnBasedSmokeAsync(TerrainLoadResult? mapMode = null)
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is null || _readyArea is null)
        { GD.Print("ARC-COMBAT-020 native-smoke turn-based SKIP (needs --hero, an area session and its combat host)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-020 turn-based smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_TURN_BASED_SMOKE_FAILED");
        }
        var map = mapMode is { Area: { } loaded, AreaStepSnapshot: { } mapSteps }
            ? new AreaMapRuntime(loaded.Snapshot, mapSteps, loaded.Plan.Chart) : _areaTransitions!.Current;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        var setting = _turnBasedSetting;
        var hudForSelfTest = _combatHudForSelfTest; var hudBarsForSelfTest = _gameBarForSelfTest;
        _worldFocusSimulationForSelfTest = true;
        _worldFocused = true; SelectSimulatedPadForSelfTest();
        try
        {
            if (HeroInCombatMode) ToggleCombatMode();
            _turnBasedSetting = false; _roundLog.Clear();
            // The placement restarts the smoke clock at whole units; the frames here count tenths.
            AreaSmokePlace(map, ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
            // The stage finds its own place: the start of the run (the shrine sector's, for one) can hem the hero in, and the walks below need a row of open tiles.
            var stood = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            // Nothing lies on it either: the coin the overlay click step drops there would join a pile an earlier stage left.
            var things = session.QueryMapInventory(new SessionMapId(map.RuntimeMap));
            var littered = (things?.Ground.Select(g => g.Cell) ?? []).Concat(things?.JunkPiles.Select(p => p.Cell) ?? []).ToHashSet();
            var place = NearestOpenRowStart(map, stood, 2, littered);
            Require(place is not null, $"no tile near {stood} has an open row of two tiles");
            if (place!.Value != stood) AreaSmokePlace(map, place.Value);
            GD.Print($"ARC-DEV-6343 turn-based place start={stood.X},{stood.Y} hero={place.Value.X},{place.Value.Y}");
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            void Press(Key key, bool pressed) => InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });
            void Tap(Key key) { Press(key, true); Press(key, false); }
            Vector2 Screen(CellCoord cell)
            {
                var center = AreaCellPicking.Center(cell);
                return _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)center.X, (float)center.Y);
            }
            // A round's event is on the session's real list, which only the frame step moves: a frame that finds it pending ticks the clock.
            var roundHostMs = 29_000_000L;
            void Frame()
            {
                _areaSmokeTime++;
                if (session.QueryRealStep(SessionRealStep.TurnBasedStep) is not null) TickAreaClock(roundHostMs += 50);
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .1, true, SimulationTime.At(_areaSmokeTime, 10));
            }
            void FramesUntil(Func<bool> done, int limit = 400) { for (var i = 0; i < limit && !done(); i++) Frame(); }
            bool HeroTurn() => session.QueryCombatRound() is { Actor.IsHero: true };
            SessionCombatRound Round() => session.QueryCombatRound() ?? throw new InvalidOperationException("ARC-COMBAT-020 smoke: no round");
            _areaSmokeTime *= 10; _worldTestTime = SimulationTime.At(_areaSmokeTime, 10);

            Tap(Key.Space);
            // ARC-UI-1114: the combat HUD (action-point lamps, turn-order list) is drawn while a round runs; this stage reads it.
            _combatHudForSelfTest = true;
            _combatHudFontForSelfTest = TextFonts()?.Text ?? AreaArtFontFaceProbes.SyntheticForSelfTest(); // the game's own font when it read
            // ARC-UI-1888: ARC_AREA_HUD_BARS=1 draws the interface bars of the game's art (the lamp panel then draws the game's own art over them; the readbacks make the graphics composite).
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_HUD_BARS") == "1") _gameBarForSelfTest = true;
            // ARC_AREA_HUD_CAPTURE=<ignored path prefix> saves readbacks of the HUD for the graphics composite (never committed).
            var hudCapture = System.Environment.GetEnvironmentVariable("ARC_AREA_HUD_CAPTURE");
            async Task HudShot(string name)
            {
                if (string.IsNullOrWhiteSpace(hudCapture)) return;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.SavePng($"{hudCapture}-{name}.png") == Error.Ok, "capture saved");
            }
            ActionPointLamp[] HudLamps() { RefreshCombatHud(); return _combatHud?.LampsForSelfTest() ?? throw new InvalidOperationException("ARC-UI-1114 smoke: the combat HUD is not drawn"); }
            Tap(Key.R);
            FramesUntil(HeroTurn, 20);
            Require(HeroInCombatMode && HeroTurn(), "R began a round that reached the hero: " + _combatModeNotice);
            var grant = Round().ActionPoints;
            // ARC-UI-1114 (CH2, CH4): on the hero's subturn the lamps show its points (no pending cost yet), the list marks the hero.
            var lit = Math.Min(grant, ActionPointRules.LampCount);
            var points = HudLamps();
            Require(points.Count(l => l == ActionPointLamp.Left) == lit && points.Count(l => l != ActionPointLamp.Off) == lit, $"ARC-UI-1114: {lit} lamps for {grant} points: " + string.Join(",", points));
            var rowTexts = _combatHud!.RowTextsForSelfTest();
            Require(!session.Rules.Interface.TurnOrderListHidden && _combatHud!.ListShownForSelfTest() && rowTexts.Count(t => t.StartsWith("> ", StringComparison.Ordinal)) == 1 && rowTexts.Contains("> Hero")
                && rowTexts[0] == $"Round {Round().Turn}", "ARC-UI-1114: the list marks the hero: " + string.Join("|", rowTexts));
            // The hover preview of a walk one cell away: the check stores 2 as the pending cost, so the lamps show the points left and the cost.
            HoverIndex();
            var stepAhead = Enum.GetValues<NeighborDirection>().Select(d => (Direction: d, Cell: RoutePlanner.Neighbor(((AreaGridSession)_worldActor.Session!).State.CommittedCell, d)))
                .First(n => new AreaRouteSource(map.Steps, map.Chart).Assess(((AreaGridSession)_worldActor.Session!).State.CommittedCell, n.Direction) == RouteStepVerdict.Open).Cell;
            // The pointer over the cell goes through the viewer's own hover (the hook of ShowAreaHover), not a direct call.
            HoverAtForSelfTest(Screen(stepAhead));
            Require(_hoverAction == AreaHoverAction.Walk, $"ARC-UI-1114: the hover over the next cell is a walk: {_hoverAction}");
            Require(ActionPointPending == TurnBasedRules.WalkStepCost, $"ARC-UI-1114: the walk preview stored {ActionPointPending}");
            var preview = HudLamps();
            // Worked by hand: grant points, cost 2 → grant − 2 green lamps, then 2 orange, the rest off (the 20-lamp cap aside).
            var greenLamps = Math.Min(grant - 2, ActionPointRules.LampCount); var orangeLamps = Math.Min(2, ActionPointRules.LampCount - greenLamps);
            Require(preview.Take(greenLamps).All(l => l == ActionPointLamp.Left) && preview.Skip(greenLamps).Take(orangeLamps).All(l => l == ActionPointLamp.Cost)
                && preview.Skip(greenLamps + orangeLamps).All(l => l == ActionPointLamp.Off), "ARC-UI-1114: lamps preview the walk's cost: " + string.Join(",", preview));
            // The drawn lamps, not only the computed ones: green first, then orange, inside the window.
            Require(_combatHud!.LampColorForSelfTest(0) == new Color(0f, 1f, 0f) && (orangeLamps == 0 || _combatHud!.LampColorForSelfTest(greenLamps) == new Color(1f, .5f, 0f)),
                "ARC-UI-1114: the drawn lamps' colours");
            var panelRect = _combatHud!.PlacementForSelfTest().Panel;
            Require(new Rect2(Vector2.Zero, GetViewport().GetVisibleRect().Size).Encloses(panelRect) && _combatHud!.FirstLampRectForSelfTest().Size.X > 0, $"ARC-UI-1114: the lamp panel is inside the window: {panelRect}");
            await HudShot("hero-preview");
            // ARC-UI-1888: the original's art panel (synthetic art here: an automated run does not read the game's): the panel, the lamps as the arts of their shares at the
            // table's places (a lit lamp only), the end-turn button, all in one scale; the plain controls hide.
            Texture2D Block(int width, int height, Color colour) { var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8); image.Fill(colour); return ImageTexture.CreateFromImage(image); }
            var realArt = AreaCombatLampLayout.ArtNumbers.All(number => _gameBarPanel?.ArtFrame(number) is not null);
            // ARC_AREA_HUD_ART=plain draws the plain controls (the "before" frame of the graphics composite) and checks none of the art panel.
            var plain = System.Environment.GetEnvironmentVariable("ARC_AREA_HUD_ART") == "plain";
            if (plain) _combatHudArtForSelfTest = _ => null;
            else if (!realArt) _combatHudArtForSelfTest = number => number switch
            {
                AreaCombatLampLayout.PanelArt => [Block(AreaCombatLampLayout.PanelWidth, AreaCombatLampLayout.PanelHeight, new Color(.2f, .2f, .22f))],
                AreaCombatLampLayout.EndTurnArt => [.. Enumerable.Range(0, 3).Select(i => Block(AreaCombatLampLayout.EndTurnWidth, AreaCombatLampLayout.EndTurnHeight, new Color(.1f * (i + 1), .5f, .2f)))],
                _ => [Block(AreaCombatLampLayout.LampWidth, AreaCombatLampLayout.LampHeight, Colors.White)],
            };
            _combatHudStamp = null; RefreshCombatHud();
            GD.Print($"ARC-UI-1888 lamp panel art {(plain ? "plain controls" : realArt ? "from the game" : "synthetic")}");
            if (plain) { Require(!_combatHud!.ArtShownForSelfTest() && !_combatHud!.EndTurnShownForSelfTest(), "ARC-UI-1888: no art, no art panel"); await HudShot("hero-preview-plain"); }
            else {
            Require(_combatHud!.ArtShownForSelfTest() && _combatHud!.EndTurnShownForSelfTest(), "ARC-UI-1888: the art panel is drawn");
            // A control's global rectangle holds its place and its drawn size in window pixels, so both take the scale of the original's screen: the strips' in the Steamwoven look, else the whole factor.
            var (_, scale) = OriginalScreenForSmoke();
            var origin = _combatHud!.PanelArtRectForSelfTest().Position;
            Require(_combatHud!.PanelArtRectForSelfTest().Size.IsEqualApprox(new Vector2(AreaCombatLampLayout.PanelWidth, AreaCombatLampLayout.PanelHeight) * scale), $"ARC-UI-1888: the panel keeps the original's size at the scale {scale}: {_combatHud!.PanelArtRectForSelfTest()}");
            var shareArt = _combatHud!.LampsForSelfTest()!.Select(l => AreaCombatLampLayout.LampArt(l) ?? -1).ToArray();
            for (var i = 0; i < ActionPointRules.LampCount; i++)
            {
                Require(_combatHud!.LampArtNumberForSelfTest(i) == shareArt[i], $"ARC-UI-1888: lamp {i} draws art {shareArt[i]}, drew {_combatHud!.LampArtNumberForSelfTest(i)}");
                if (shareArt[i] < 0) continue;
                var rect = _combatHud!.LampArtRectForSelfTest(i);
                Require(rect.Position.IsEqualApprox(origin + new Vector2(AreaCombatLampLayout.LampX[i], AreaCombatLampLayout.LampY) * scale)
                    && rect.Size.IsEqualApprox(new Vector2(AreaCombatLampLayout.LampWidth, AreaCombatLampLayout.LampHeight) * scale), $"ARC-UI-1888: lamp {i} at the table's place: {rect}");
            }
            var button = _combatHud!.EndTurnRectForSelfTest();
            Require(button.Position.IsEqualApprox(origin + new Vector2(AreaCombatLampLayout.EndTurnX, AreaCombatLampLayout.EndTurnY) * scale)
                && button.Size.IsEqualApprox(new Vector2(AreaCombatLampLayout.EndTurnWidth, AreaCombatLampLayout.EndTurnHeight) * scale) && _combatHud!.EndTurnFrameForSelfTest() == 0, $"ARC-UI-1888: the end-turn button at its place: {button}");
            await HudShot("hero-preview-art");
            // ARC-UI-1888, ARC-UI-1821: with ARC_AREA_WINDOW_ART=legacy|hd (and ARC_HD_PACK for hd; the `generated` mode is retired, ARC-UI-3143) the panel's arts are checked in that interface mode: in legacy and hd all five are
            // plain frames; the generated mode is retired (ARC-UI-3143), so all five stay the pack's or the Legacy frames (again in a 1600 x 1200 window).
            if (realArt && WindowArtSmokeRequested)
            {
                IReadOnlyList<int> checkedArts = AreaCombatLampLayout.ArtNumbers;
                await WindowArtSmokeAsync("combat-lamps", () => checkedArts.Select(number => _gameBarPanel!.ArtFrame(number)).OfType<HdInterfaceTexture>().ToArray(),
                    checkedArts, () => _combatHud!.ArtShownForSelfTest());
            }
            }
            HoverReleaseForSelfTest(); // the pointer leaves: the pending cost stays (an action that runs no check leaves it, CH4)
            Require(ActionPointPending == TurnBasedRules.WalkStepCost, $"ARC-UI-1114: the pending cost stays after the pointer leaves: {ActionPointPending}");
            // The "before" frame: the same scene without the HUD, as it was drawn before this change.
            _combatHudForSelfTest = false; RefreshCombatHud();
            await HudShot("before");
            _combatHudForSelfTest = true; RefreshCombatHud();
            // ARC-UI-3928 (CH3, IB12): F10 hides the bar: the compact gauge replaces the lamp panel with the points left and the pending
            // cost, takes the pointer on its drawn pixels, and the lamp panel returns with the bar.
            {
                // The bars are made first (an automated run draws them only when asked): the hidden bar's slots stand on their art.
                var bars = _gameBarForSelfTest; _gameBarForSelfTest = true; SyncGameBar();
                _interfaceWindows.Bar.Toggle(); SyncGameBar(); RefreshCombatHud();
                Require(_combatHud!.GaugeForSelfTest() is { } gauge && !_combatHud!.LampPanelShownForSelfTest() && !_combatHud!.EndTurnShownForSelfTest(), "ARC-UI-3928: the gauge replaces the lamp panel");
                var drawn = _combatHud!.GaugeForSelfTest()!._pixels!;
                var shares = ActionPointGaugeRules.Shares(Round().ActionPoints, ActionPointPending);
                int Count(ActionPointGaugePixel kind) => Enumerable.Range(0, ActionPointGaugeRules.Width).Count(x => drawn[5 * ActionPointGaugeRules.Width + x] == kind);
                // Worked by hand: a band of w pixels from an even column colours w / 2 of them.
                Require(shares.Cost > 0 && shares.Left > 0 && Count(ActionPointGaugePixel.Left) is var green && Math.Abs(green - shares.Left * 120 / 25 / 2) <= 1
                    && Count(ActionPointGaugePixel.Cost) > 0 && Count(ActionPointGaugePixel.Shortfall) == 0, $"ARC-UI-3928: the bands of {shares}: {Count(ActionPointGaugePixel.Left)} green");
                var (corner, unit) = OriginalScreenForSmoke();
                Vector2 At(float x, float y) => corner + new Vector2(x, y) * unit;
                Require(_combatHud!.GaugeCovers(At(ActionPointGaugeRules.X + 3.5f, ActionPointGaugeRules.Y + 5.5f)) && !_combatHud.GaugeCovers(At(ActionPointGaugeRules.X + 1.5f, ActionPointGaugeRules.Y + 5.5f)),
                    "ARC-UI-3928: the drawn pixels take the pointer, the ring does not");
                Require(_hiddenHotkeys is { Visible: true }, "ARC-UI-3928: the hidden bar's slots show in the round");
                await HudShot("hidden-gauge");
                _interfaceWindows.Bar.Toggle(); SyncGameBar(); RefreshCombatHud();
                Require(_combatHud.GaugeForSelfTest() is null && _combatHud.LampPanelShownForSelfTest() && _hiddenHotkeys is { Visible: false }, "ARC-UI-3928: the lamp panel returns with the bar");
                _gameBarForSelfTest = bars; SyncGameBar(); RefreshCombatHud();
            }

            // The end-turn button of the art panel (CT5) ends the subturn as E does.
            var turn = Round().Turn;
            if (plain) Tap(Key.E); else Require(EndTurnClickForSelfTest(), "ARC-UI-1888: the end-turn button is drawn");
            FramesUntil(() => HeroTurn() && Round().Turn > turn, 40);
            Require(Round().Turn == turn + 1 && HeroTurn(), $"the end-turn button passed the turn: round {Round().Turn}");
            // ARC-COMBAT-020 (CT2): the viewer's own attack start charges the attack. A headless test cannot see that call: it is the viewer's animation code (AP alone is read here, so no walk to the NPC).
            // A map with no living NPC (a wilderness sector, ARC-DEV-4818) has no one to start it on: CT2 is skipped there, and asserted wherever one lives.
            var npcs = session.QueryMapInventory(new SessionMapId(map.RuntimeMap))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead).ToArray();
            if (npcs.Length == 0) GD.Print($"ARC-COMBAT-020 native-smoke turn-based CT2 SKIP map={map.RuntimeMap} (no living NPC on this map)");
            else
            {
                var foe = npcs.Select(h => _combatHost.Target(session, h.Entity)).FirstOrDefault(t => t is { Dead: false, Build.Combat: not null });
                Require(foe is not null, "an NPC to start an attack on");
                var unpaid = Round().ActionPoints;
                _attack = new(foe!, foe!.Build.Combat!, null);
                var swing = HeroBeginAttack(_attack.Name);
                var paid = unpaid - Round().ActionPoints;
                CancelAreaAttack(null);
                Require(swing is not null && paid == TurnBasedRules.AttackCost(session.QueryHeroAttack()!.WeaponSpeed), $"the attack's start charged its action points: {paid} of {unpaid}");
                GD.Print($"ARC-COMBAT-020 native-smoke turn-based CT2 PASS map={map.RuntimeMap} charged={paid} of={unpaid}");
            }
            void RoundFrame() { Frame(); TickAreaClock(roundHostMs += 50); }
            void NextTurn()
            {
                var passed = Round().Turn;
                Tap(Key.E);
                FramesUntil(() => HeroTurn() && Round().Turn > passed && HeroIdleForRound(), 60);
                Require(HeroTurn() && Round().Turn > passed, "ARC-COMBAT-6690: the hero's next subturn came");
            }
            OverlayClickSmoke(session, Require, RoundFrame, NextTurn);
            WalkGivenUpSmoke(session, Require, RoundFrame, NextTurn);
            // ARC-COMBAT-5524 (0x42E9B0 with 0x4B8040): with Fast Turn Based the clicked tiles are covered with no step drawn, paid as steps; the view stays where it is, as on any walk ordered with the mouse (ARC-INPUT-6383). The timed walk is the control.
            var settings = _gameSettings; var rulesMode = session.Rules.Mode;
            var fastTiles = 0;
            try
            {
                foreach (var (mode, fast) in new[] { (RuleMode.Steamwoven, false), (RuleMode.Original, true), (RuleMode.Steamwoven, true) })
                {
                    var round = Round().Turn;
                    Tap(Key.E);
                    FramesUntil(() => HeroTurn() && Round().Turn > round && HeroIdleForRound(), 60);
                    session.SelectRules(mode);
                    _gameSettings = settings with { FastTurnBased = fast };
                    var grid = (AreaGridSession)_worldActor.Session!;
                    var from = grid.State.CommittedCell;
                    var source = RouteSourceFor(grid);
                    var tiles = Math.Min(6, (Round().ActionPoints - 1) / TurnBasedRules.WalkStepCost); // a spent turn would pass on
                    var row = Enum.GetValues<NeighborDirection>().Select(direction =>
                    {
                        var cells = new List<CellCoord>();
                        for (var at = from; cells.Count < tiles && source.Assess(at, direction) == RouteStepVerdict.Open; cells.Add(at)) at = RoutePlanner.Neighbor(at, direction);
                        return cells;
                    }).MaxBy(cells => cells.Count)!;
                    Require(row.Count >= 2, $"ARC-COMBAT-5524: an open row of two tiles from {from} with {Round().ActionPoints} points: "
                        + string.Join(" ", Enum.GetValues<NeighborDirection>().Select(d => $"{d}={source.Assess(from, d)}/{source.Assess(RoutePlanner.Neighbor(from, d), d)}")));
                    var goal = row[^1];
                    _camera!.ResetWorld(WorldAnchor, WorldViewport, 1); PublishWorldSelection();
                    var name = $"fast-walk-{(fast ? RuleModeNames.Name(mode) : "option-off")}";
                    await HudShot(name + "-1-start");
                    var before = Round().ActionPoints; var view = _camera.State;
                    Require(HeroRequests.Apply(new WalkRequest(goal, false)).Outcome == HeroRequestOutcome.Done, "ARC-COMBAT-5524: the walk started");
                    var drawn = 0; var shot = false;
                    // frames: the loop moves the test clock itself, one tenth a frame
                    for (var i = 0; i < 400 && (i < 4 || !HeroIdleForRound()); i++)
                    {
                        Frame();
                        TickAreaClock(roundHostMs += 50);
                        if (grid.State.Phase == MovementPhase.Settled) continue;
                        drawn++;
                        if (!shot && grid.State.CommittedCell != from) { shot = true; await HudShot(name + "-2-walking"); }
                    }
                    var cost = before - Round().ActionPoints;
                    GD.Print($"ARC-COMBAT-5524 fast-walk mode={mode} fast={fast} tiles={row.Count} reached={grid.State.CommittedCell == goal} drawn={drawn} cost={cost} view={view.X:0},{view.Y:0}->{_camera.State.X:0},{_camera.State.Y:0}");
                    Require(grid.State.CommittedCell == goal && cost == row.Count * TurnBasedRules.WalkStepCost, $"ARC-COMBAT-5524 {mode} fast={fast}: {from} -> {grid.State.CommittedCell} of {goal}, {cost} points");
                    Require(fast ? drawn == 0 : drawn > 0, $"ARC-COMBAT-5524 {mode} fast={fast}: {drawn} frames of a step");
                    var moved = Math.Abs(_camera.State.X - view.X) + Math.Abs(_camera.State.Y - view.Y) > 1;
                    Require(!moved, $"ARC-COMBAT-5524 {mode} fast={fast}: the view went along with a walk not ordered with the stick");
                    PublishWorldSelection();
                    await HudShot(name + "-3-end");
                    if (fast) fastTiles += row.Count;
                }
            }
            finally { _gameSettings = settings; session.SelectRules(rulesMode); }
            var refusedCasts = await RefusedCastLineSmokeAsync(session, Require, HudShot);
            Tap(Key.Space);
            RefreshCombatHud();
            Require(_combatHud is { } hiddenHud && !hiddenHud.ShownForSelfTest() && ActionPointPending == 0, "ARC-UI-1114: the HUD is hidden and the pending cost cleared once the round ends");
            GD.Print("ARC-COMBAT-020 native-smoke turn-based PASS " + System.Text.Json.JsonSerializer.Serialize(new { map.RuntimeMap, Grant = grant, Hud = "lamps+list+gauge", RefusedCasts = refusedCasts, FastTiles = fastTiles }));
        }
        finally
        {
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            _turnBasedSetting = setting;
            _combatHudForSelfTest = hudForSelfTest; _combatHudArtForSelfTest = null; _combatHudFontForSelfTest = null; _gameBarForSelfTest = hudBarsForSelfTest; RefreshCombatHud();
            if (HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
            PublishWorldSelection();
            _areaSmokeTime = (_areaSmokeTime + 9) / 10;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    // The tile nearest to `around` (itself first) from which `length` tiles in one direction are open there and back, so that the tile itself can be stood on; critters block, dead ones too (stricter than a walk). Null: none within 20 tiles.
    private CellCoord? NearestOpenRowStart(AreaMapRuntime map, CellCoord around, int length, IReadOnlySet<CellCoord> littered)
    {
        var area = (AreaGridSession)_worldActor.Session!;
        var steps = new AreaRouteSource(map.Steps, map.Chart, area.Occupancy, () => area.Portals?.Invoke(), () => false, knownTraps: area.KnownTraps);
        bool Row(CellCoord from, NeighborDirection direction)
        {
            for (var i = 0; i < length; i++)
            {
                var next = RoutePlanner.Neighbor(from, direction);
                if (!steps.Contains(from) || !steps.Contains(next) || steps.Assess(from, direction) != RouteStepVerdict.Open) return false;
                var back = Enum.GetValues<NeighborDirection>().First(d => RoutePlanner.Neighbor(next, d) == from);
                if (steps.Assess(next, back) != RouteStepVerdict.Open) return false;
                from = next;
            }
            return true;
        }
        return Enumerable.Range(-20, 41).SelectMany(x => Enumerable.Range(-20, 41).Select(y => new CellCoord(around.X + x, around.Y + y)))
            .OrderBy(cell => Math.Max(Math.Abs(cell.X - around.X), Math.Abs(cell.Y - around.Y)))
            .Where(cell => map.Chart.ToWorld(cell) is var at && !littered.Contains(new(checked((int)at.X), checked((int)at.Y))))
            .Where(cell => Enum.GetValues<NeighborDirection>().Any(direction => Row(cell, direction)))
            .Select(cell => (CellCoord?)cell).FirstOrDefault();
    }

    // ARC-MAGIC-5564 (SPM6): with its action points spent the hero's cast is refused; Steamwoven posts one line for each click of the pane, a hotkey and an item's spell, Original posts nothing. Runs last on the hero's subturn (its
    // points are gone after it). Returns the clicks checked; 0 without the spell data (an automated run without the game's texts).
    private async Task<int> RefusedCastLineSmokeAsync(GameSessionOwner session, Action<bool, string> require, Func<string, Task> shot)
    {
        if (SpellCasterNow() is null || SpellRecordsNow() is not { } records) { GD.Print("ARC-MAGIC-5564 native-smoke refused-cast SKIP (no spell data)"); return 0; }
        var spell = LearnSmokeSpell(session, records, DamagingSmokeSpell, require);
        require(spell is not null, "the hero knows a damaging spell");
        var number = spell!.Data.Number;
        ChargeHeroAction(session.QueryCombatRound()!.ActionPoints, "smoke: spend the points");
        require(session.QueryCombatRound() is { Actor.IsHero: true, ActionPoints: 0 }, $"the hero's subturn goes on without points: {session.QueryCombatRound()}");
        var rules = session.Rules.Mode;
        var clicks = 0;
        var paneShown = _spellPane?.Shown == true;
        if (!paneShown) InventoryKey(Key.M);
        try
        {
            require(_spellPane is { Shown: true } && _spellPane._shown.Any(c => c.Spell == number), "M shows the pane with the spell: " + _spellNotice);
            foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
            {
                session.SelectRules(mode);
                foreach (var (way, click) in new (string, Action)[]
                {
                    ("pane", () => _spellPane!.PressForSelfTest(number)),
                    ("hotkey", () => ActivateHotkey(Arcanum.Simulation.Hotkeys.HotkeyEntry.ForSpell(number), "smoke")),
                    ("item", () => ActivateSpell(number, "smoke:item")),
                })
                {
                    await FreeVoicesAsync(2);
                    ClearLevelMessages();
                    var sounds = _interfaceSoundsPlayed;
                    var casts = _spellCasts;
                    click();
                    var expected = AreaSpellCasting.ActionPointRefusal(session.Rules.Interface, spell);
                    require((expected is null) == (mode == RuleMode.Original), "the rule switch");
                    require(_spellCasts == casts && _spellTargeting is null, $"{mode} {way}: the cast was refused: {_spellNotice}");
                    require(_messageLog.Count == (expected is null ? 0 : 1) && (expected is null || _messageLog.Shown == expected), $"{mode} {way}: {_messageLog.Count} lines, shown {_messageLog.Shown}");
                    require(_audio is null || _interfaceSoundsPlayed == sounds + (expected is null ? 0 : 1), $"{mode} {way}: {_interfaceSoundsPlayed - sounds} sounds: {_cueNotice}{BusyVoices()}");
                    clicks++;
                }
                await shot("refused-cast-" + RuleModeNames.Name(mode));
            }
        }
        finally { session.SelectRules(rules); ClearLevelMessages(); if (!paneShown && _spellPane?.Shown == true) InventoryKey(Key.M); }
        GD.Print($"ARC-MAGIC-5564 native-smoke refused-cast PASS spell={number} clicks={clicks}");
        return clicks;
    }
}
