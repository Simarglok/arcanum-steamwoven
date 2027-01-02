using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private static void PadTurnRequire(bool value, string why)
    {
        if (value) return;
        GD.Print("pad-turn smoke FAIL: " + why);
        throw new InvalidOperationException("PAD_TURN_SMOKE_FAILED");
    }

    /// <summary>
    /// The native stage "pad-turn" (only when named, with a hero, on a map with a monstrous NPC): a whole turn-based fight with a simulated pad, in both rule modes, normal and fast. The marker goes by cells and the hero to it for the
    /// points that were told, a way that is too long ends on the last cell they pay for and the turn goes on, the D-pad chooses the foe and the part of the body, A strikes, LB held ends the turn, in another's turn A does nothing,
    /// and the foe falls. After them a fight without rounds (<see cref="PadFightWithoutRoundsAsync"/>). ARC_PAD_TURN_CAPTURE=PREFIX (with a window) saves the pictures of the sizes of the handhelds; ARC_PAD_TURN_HD=0 draws them without HD, ARC_PAD_LOOK=150-tv at a size of the text and with the margin of a television.
    /// </summary>
    private async Task RunPadTurnStageAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && !TalkMapActive && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession shown || _inventoryHost is null || _combatHost is not { } combat)
        { GD.Print($"native-smoke pad-turn NONE map={_readyMapName} (needs a hero and a whole map with its hosts)"); return; }
        var map = new AreaMapRuntime(area.Snapshot, shown.Snapshot, shown.Chart);
        var (focused, simulated, testTime, turnBased, ai, settings) = (_worldFocused, _worldFocusSimulationForSelfTest, _worldTestTime, _turnBasedSetting, _aiForSmoke, _gameSettings);
        var (bars, palette, suspended, window, rules) = (_gameBarForSelfTest, _hud?.Visible ?? false, SteamwovenHud.Suspended, GetWindow(), session.Rules);
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var hotkeys = session.QueryHotkeys().Entries.ToArray();
        var heroBefore = session.QueryHeroLife()!.Record.State;
        var capture = System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_CAPTURE");
        var (clock, hostMs, sized) = (9000.0, 41_000_000L, false); const int pad = SimulatedPadId;
        var (done, lives) = (new List<string>(), new HashSet<SessionLifeTarget>());
        var turn = _pad.Turn;
        var used = new Dictionary<(string Look, HeroClickGoal Goal), string>();
        (string Entity, SessionLifeTarget Life, AreaObjectKey Key) last = default;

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
        async Task Button(JoyButton button, bool down) { GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = pad }); await Go(2); }
        async Task Press(JoyButton button) { await Button(button, true); await Button(button, false); }
        async Task Push(float x, float y)
        {
            foreach (var (to, high) in new[] { (x, y), (0f, 0f) })
            {
                GetViewport().PushInput(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = to, Device = pad });
                GetViewport().PushInput(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = high, Device = pad });
                await Go(2);
            }
        }
        async Task Picture(string name)
        {
            if (string.IsNullOrEmpty(capture)) return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var path = System.IO.Path.GetFullPath($"{capture}-{name}.png");
            PadTurnRequire(image.SavePng(path) == Error.Ok, "saved " + path);
            GD.Print("pad-turn capture " + path);
        }
        SessionCombatRound? Round() => session.QueryCombatRound();
        PadBox[] Plates() => [.. _pad.Layers.Top.Elements().Where(element => element.Id is "name" or "word" or "look").Select(element => element.Box)];
        static bool Meet(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
        bool Mine() => turn.Acts && turn.View is not null && _pad.Layers.Top is PadTurnPage;
        string Texts() => _pad.Canvas is { Visible: true } canvas ? string.Join(" | ", canvas.Marks.Where(mark => mark.Kind == PadMarkKind.Text).Select(mark => mark.Text)) : "";
        string State() => $"screen {_pad.Layers.Top.Layer.Id}, actor {Round()?.Actor}, points {Round()?.ActionPoints}, held {HeroHolds()}, runs {string.Join(" ", session.QueryGoals().RunsOf(SessionSpellCaster.Hero).Select(run => run.Bottom.Goal))}, idle {HeroCombat.HeroIdle}, hero {ActorCell()}, plan {turn.Choice.True}, target {turn.View?.Target.Name}, marker {turn.Choice.Marker}, "
            + $"word '{turn.View?.Word.Text}', texts {Texts()}, notice {_turnBasedNotice}";
        // frames: the clock of this stage steps with each frame, and what is waited for goes by that clock or by the frames themselves
        async Task<bool> Until(Func<bool> what, int frames) { for (var i = 0; i < frames && !what(); i++) await Go(1); return what(); }
        async Task MyTurn(string look) => PadTurnRequire(await Until(() => Mine() || Round() is null, 1500), $"{look}: the turn comes to the hero: {State()}");
        // LB held for a second ends the turn while points are left; let go before, it does nothing. Without points a press ends it.
        async Task End(string look)
        {
            await Go(8);
            // The game may have ended the fight meanwhile, and the turn with it: it begins again.
            if (Round() is null) { if (!HeroInCombatMode) ToggleCombatMode(); await MyTurn(look); await Go(8); }
            PadTurnRequire(Round() is not null, $"{look}: a turn to end: {State()}");
            var (starts, points) = (session.QueryCombatSubturnStarts(), Round()!.ActionPoints);
            if (points > 0)
            {
                PadTurnRequire(Texts().Contains("Hold: End turn", StringComparison.Ordinal), $"{look}: the prompt says that LB is held: {State()}");
                // A frame of this stage is a twentieth of a second.
                await Button(JoyButton.LeftShoulder, true); await Go(10);
                PadTurnRequire(_pad.Layers.Filled(PadTurnPage.EndRow) is > .4 and < .9, $"{look}: the sign fills: {_pad.Layers.Filled(PadTurnPage.EndRow)}");
                await Picture(look.Replace(' ', '-').ToLowerInvariant() + "-6-hold");
                await Button(JoyButton.LeftShoulder, false); await Go(24);
                PadTurnRequire(session.QueryCombatSubturnStarts() == starts && Round()!.ActionPoints == points && _pad.Layers.Top is PadTurnPage && _pad.Layers.Filled(PadTurnPage.EndRow) == 0, $"{look}: LB let go early does nothing: {State()}");
                await Button(JoyButton.LeftShoulder, true); await Go(20); await Button(JoyButton.LeftShoulder, false);
            }
            else await Press(JoyButton.LeftShoulder);
            PadTurnRequire(await Until(() => Round() is null || session.QueryCombatSubturnStarts() != starts, 40), $"{look}: LB ended the turn: {State()}");
        }
        try
        {
            ResetControllersForSelfTest();
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused, _turnBasedSetting, _aiForSmoke) = (() => clock, true, true, true, true);
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadLookForCaptures(PadPreferences.Default) }; ConfigureControllers();
            _gameBarForSelfTest = true;
            // Alone the stage begins under the live clock, which no frame may fall behind, nor behind what the world has seen of it (a slow start leaves many seconds there).
            static int Whole(SimulationTime? time) => time is { } at ? (int)(at.Value.Numerator / at.Value.Denominator) : 0;
            int Seen() => Math.Max(Whole(WorldTime), Math.Max(Whole(_worldGridInput.Newest), Whole(_worldActor.Session?.State.Time))) + 2;
            _areaSmokeTime = Math.Max(_areaSmokeTime, Seen());
            _worldTestTime = null; // a test time that was left stands before the live clock, which went on
            _areaSmokeTime = 20 * Math.Max(_areaSmokeTime, Seen()); _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            if (HeroInCombatMode) ToggleCombatMode();
            for (long until = 0; (_gameBarPanel is not { Visible: true } || _hoverNames is null || AreaAiHostNow() is null) && SmokeWaiting(ref until);) { await Go(1); AdoptHoverNames(); }
            PadTurnRequire(AreaAiHostNow() is not null, "the AI host is built");
            ForgetNpcPlacesForSmoke(session, map.RuntimeMap);
            await Press(JoyButton.Misc1);
            if (!string.IsNullOrEmpty(capture))
            {
                sized = true;
                if (_hud is not null) _hud.Visible = false;
                var size = System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_SIZE")?.Split('x').Select(int.Parse).ToArray() ?? [1280, 800];
                await HdScreenAsync(_gameBarPanel!, Go, PadTurnRequire, new(size[0], size[1]), HdScreen.Full, true);
                if (System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_TEXT") == "150") { _gameSettings = _gameSettings with { PadPreferences = _gameSettings.PadPreferences with { TextSize = Arcanum.Input.PadTextSize.Largest } }; ConfigureControllers(); await Go(4); }
                // With the pad the game keeps the whole window without HD too.
                if (System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_HD") == "0") { _gameSettings = _gameSettings with { HdInterface = false }; SyncInterfaceHd(); await Go(4); }
            }
            session.AssignHotkey(session.Version, 0, HotkeyEntry.ForSpell(15)); session.AssignHotkey(session.Version, 1, HotkeyEntry.ForSkill(SkillBarButton.Prowling));
            foreach (var (by, fast) in new[] { (RuleMode.Steamwoven, false), (RuleMode.Original, true), (RuleMode.Original, false), (RuleMode.Steamwoven, true) })
            {
                var look = $"{by} {(fast ? "fast" : "normal")}";
                PadTurnRequire(session.SelectRules(by) != GameSessionDisposition.Rejected, $"the rules {by} are chosen");
                _gameSettings = _gameSettings with { FastTurnBased = fast };
                RestoreHeroForSmoke(session, heroBefore);
                foreach (var life in lives) session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                RetireAiHost(); _aiHostStamp = null;
                ForgetNpcPlacesForSmoke(session, map.RuntimeMap);
                for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await Go(1);
                var host = AreaAiHostNow()!;
                var beasts = session.QueryMapInventory(new(map.RuntimeMap))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
                    .Select(h => (h.Entity, Row: _inventoryHost.Maps.Single(m => m.RuntimeMap == map.RuntimeMap).Row(h.Entity), combat.Build(session, map.RuntimeMap, h.Entity).Combat))
                    .Where(h => h.Combat is { Monstrous: true } && h.Row.Scope == AreaScope.Core).OrderBy(h => h.Combat!.Facts.Level).ThenBy(h => LifeRules.MaxHitPoints(h.Combat!.Facts, 0)).ThenBy(h => h.Entity, StringComparer.Ordinal).Take(24).ToArray();
                // The one of the lowest level that the hero sees from some cells away.
                (string Entity, SessionLifeTarget Life, AreaObjectKey Key)? found = null;
                foreach (var holder in beasts)
                {
                    if (host.Tile(holder.Entity) is not { } live || !host.Active(holder.Entity)) continue;
                    var at = map.Chart.ToChart(new(live.X, live.Y));
                    foreach (var (dx, dy) in new[] { (5, 0), (-5, 0), (0, 5), (0, -5), (4, 4), (-4, -4) })
                    {
                        if (!map.Chart.Contains(new(at.X + dx, at.Y + dy))) continue;
                        CellCoord cell;
                        try { cell = AreaSmokeStandable(map, new(at.X + dx, at.Y + dy), 1); } catch (InvalidOperationException) { continue; }
                        if (Math.Max(Math.Abs(cell.X - at.X), Math.Abs(cell.Y - at.Y)) is < 4 or > 6) continue;
                        AreaSmokePlace(map, cell);
                        if (host.SeeToward(AiSchedulerRules.Pc, holder.Entity).Excess == 0) { found = (holder.Entity, holder.Combat!.Target, holder.Row.Key); break; }
                    }
                    if (found is not null) break;
                }
                PadTurnRequire(found is not null, $"{look}: a foe to fight");
                var foe = last = found!.Value;
                lives.Add(foe.Life);
                // He fights alone. The bodies of the others lie there to be searched.
                foreach (var other in beasts.Where(other => other.Entity != foe.Entity && host.Tile(other.Entity) is not null))
                {
                    lives.Add(other.Combat!.Target);
                    session.ApplyDamage(session.Version, other.Combat.Target, new LifeDamage { HitPoints = 1000 });
                }
                // A critical miss of the last fight may have left his weapon there: with the thing below it would become a pile.
                foreach (var lies in session.QueryPlacedItems().Where(placed => placed.Map == new SessionMapId(map.RuntimeMap) && placed.Cell == session.QueryActor().Cell).ToArray())
                {
                    PadTurnRequire(session.PickUpItem(session.Version, lies.Entity, _ => SessionInsertVerdict.Accepted).Disposition == GameSessionDisposition.Changed, $"{look}: the hero takes back {lies.Entity}");
                    GD.Print($"pad-turn {look}: the hero takes back {lies.Entity}");
                }
                // Whether the map has a thing to take in view goes by the size of the view, so one of the hero's own lies at his feet.
                var own = TechSmokeGive(await TechSmokeDataAsync(), 15100);
                PadTurnRequire(_inventoryHost.GridMoveItem(session, own, _areaKitGridMove) is { } facts
                    && session.DropHeroItem(session.Version, own, facts, _inventoryHost.ItemScripts(session), ItemTriggersNow()) is { Disposition: GameSessionDisposition.Changed, DeclinedBy: null }, $"{look}: the hero drops a thing");
                SyncAreaInventory();
                ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                await Go(4);
                // A spell he keeps up goes with him into the fight; the cast takes no points here.
                if (Round() is null) await PadActiveCastAsync(look, PadTurnRequire, Go, () => Go(1));
                // Under the Steamwoven rules a foe in sight may have begun the round himself.
                if (Round() is null)
                {
                    PadTurnRequire(_pad.Layers.Top is PadWorldPage, $"{look}: before the fight the world: {State()}");
                    host.HeroAttacked(foe.Entity);
                    if (!HeroInCombatMode) ToggleCombatMode();
                }
                await MyTurn(look);
                PadTurnRequire(Round() is not null, $"{look}: a round runs: {State()}");
                if (session.QueryMaintainBar().Slots.Any(slot => slot.State == Arcanum.Simulation.Magic.MaintainSlotState.Shown))
                {
                    await Go(10); await Picture(look.Replace(' ', '-').ToLowerInvariant() + "-0-active");
                    var unspent = Round()!.ActionPoints;
                    await PadActiveAsync(look, PadTurnRequire, Go, () => Go(1), Button, all: false);
                    PadTurnRequire(Mine() && Round()!.ActionPoints == unspent, $"{look}: to end a spell takes no points: {State()}");
                    done.Add(look + " active spells");
                }
                // The order of the turns: by rule mode.
                PadTurnRequire(_pad.Hud.Elements.Any(element => element.Id == "order 1") == (by == RuleMode.Steamwoven), $"{look}: the order of the turns: {PadHudTexts}");
                // The reach grows over some frames and holds.
                PadTurnRequire(await Until(() => turn.ReachForSelfTest >= 0, 400) && turn.ReachForSelfTest > 1, $"{look}: the reach is shaded, {turn.ReachForSelfTest} cells: {State()}");
                var shaded = turn.ReachForSelfTest;

                // The marker, cell by cell, and the walk to it for what was told.
                await Go(8);
                var (hero, points, starts) = (ActorCell()!.Value, Round()!.ActionPoints, session.QueryCombatSubturnStarts());
                // What was meant in the world is meant still.
                if (turn.View is { AtHero: false }) await Press(JoyButton.B);
                foreach (var (x, y) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
                {
                    await Push(x, y);
                    if (turn.Choice is { Marker: not null, True.Order: PadTurnOrder.Walk }) break;
                    await Press(JoyButton.B);
                    PadTurnRequire(turn.Choice.Marker is null && turn.View is { AtHero: true }, $"{look}: B brings the marker back: {State()}");
                }
                PadTurnRequire(turn.Choice is { Marker: { } first, True: { Order: PadTurnOrder.Walk, Walked: 1 } } && Math.Max(Math.Abs(first.X - hero.X), Math.Abs(first.Y - hero.Y)) == 1, $"{look}: the marker stands one cell away: {State()}");
                if (!fast) await PadFightMarksAsync(look, Go, Picture, !string.IsNullOrEmpty(capture) && by == RuleMode.Steamwoven);
                if (!fast && by == RuleMode.Steamwoven) await PadFightOrderAsync(look, Go, async seconds => { clock += seconds - .05; await Go(1); clock -= .05; await Go(1); }, Picture, !string.IsNullOrEmpty(capture));
                if (!fast) await PadFightTargetsAsync(look, session, Go, Press, Picture, !string.IsNullOrEmpty(capture) && by == RuleMode.Steamwoven);
                // For the pictures of the marks alone the rest of the fight is left out, and the stage does not pass.
                if (System.Environment.GetEnvironmentVariable("ARC_PAD_TURN_MARKS_ONLY") == "1") { GD.Print("pad-turn: the marks alone were asked for"); return; }
                await Picture($"{by}-{(fast ? "fast" : "normal")}-1-marker".ToLowerInvariant());
                var (goal, left) = (turn.Choice.Marker!.Value, turn.Choice.True!.Left);
                if (fast)
                {
                    // The same with a finger: the first one moves the marker, the second does it.
                    await Press(JoyButton.B); await Go(8);
                    var place = _pad._world.GroundBox(goal);
                    PadTurnRequire(_pad._world.CellAt(place.CentreX, place.CentreY) == goal && !_pad.Hud.Elements.Any(element => Meet(element.Box, new(place.CentreX - 1, place.CentreY - 1, 2, 2))), $"{look}: a finger can reach {goal}");
                    await PadFingerAsync(place.CentreX, place.CentreY, Go, () => PadTurnRequire(turn.Choice.Marker is null, $"{look}: nothing acts while the finger is down"));
                    PadTurnRequire(turn.Choice.Marker == goal && ActorCell() == hero && Mine(), $"{look}: the first finger moves the marker to {goal}: {State()}");
                    await Go(8);
                    await PadFingerAsync(place.CentreX, place.CentreY, Go);
                }
                else await Press(JoyButton.A);
                PadTurnRequire(await Until(() => Mine() && ActorCell() == goal, 200) && Round()!.ActionPoints == left && left < points && session.QueryCombatSubturnStarts() == starts, $"{look}: he went to {goal} and has {left} points: {State()}");

                // Whatever A would do something with has a plan, else it could not be ordered.
                var planned = 0;
                foreach (var thing in _pad._world.Things.ToArray())
                {
                    if (ActorCell() is not { } from) break;
                    _pad._world.Choose(thing, from);
                    await Go(2);
                    if (_pad._world.Meant is not { } meant || !_pad._world.Word.Acts) continue;
                    planned++;
                    PadTurnRequire(turn.Choice.True is not null, $"{look}: {thing.Name} {meant.Answer} has a plan: {State()}");
                }
                GD.Print($"pad-turn {look}: {planned} things in view with a plan");
                // What lies and stands around is taken, opened and searched for the points that were told.
                foreach (var thing in _pad._world.Things.Where(thing => thing.Dead || thing.Kind != PadNearKind.Person).ToArray())
                {
                    if (!Mine() || used.Keys.Count(use => use.Look == look) >= 2 || ActorCell() is not { } from) break;
                    _pad._world.Choose(thing, from);
                    await Go(8);
                    // What is too far for this turn is tried from the cell beside it, where the hero is set.
                    if (_pad._world.Meant is { Answer.Goal: var far } && !used.ContainsKey((look, far)) && turn.Choice.True is { Order: PadTurnOrder.Nearer })
                    {
                        // Set down far from the foe the hero would leave the fight, and the round would end under the stage.
                        if (host.Tile(foe.Entity) is not { } stays || Math.Max(Math.Abs(stays.X - thing.Cell.X), Math.Abs(stays.Y - thing.Cell.Y)) > 10) continue;
                        CellCoord beside;
                        try { beside = AreaSmokeStandable(map, map.Chart.ToChart(new(thing.Cell.X, thing.Cell.Y)), 1); } catch (InvalidOperationException) { continue; }
                        AreaSmokePlace(map, beside);
                        await Go(8);
                        _pad._world.Choose(thing, ActorCell()!.Value);
                        await Go(8);
                    }
                    if (_pad._world.Meant is not { } meant) continue;
                    var (answer, plan, what) = (meant.Answer, turn.Choice.True, $"{thing.Name}: {meant.Answer.Goal} '{turn.View?.Word.Text}'");
                    GD.Print($"pad-turn {look} thing {what} {plan?.Order} {plan?.WayCost}+{plan?.BlowCost} of {plan?.Points}");
                    if (answer.Goal is not (HeroClickGoal.Pickup or HeroClickGoal.UseContainer or HeroClickGoal.UseObject) || plan is not { Order: PadTurnOrder.Act, ExertsAt: null } || used.ContainsKey((look, answer.Goal))) continue;
                    var count = session.QueryCombatSubturnStarts();
                    await Press(JoyButton.A);
                    PadTurnRequire(await Until(() => Round()!.ActionPoints == plan.Left && HeroCombat.HeroIdle, 400) && session.QueryCombatSubturnStarts() == count, $"{look}: {what} takes {plan.WayCost + plan.BlowCost} points: {State()}");
                    await Go(10);
                    used[(look, answer.Goal)] = thing.Name;
                    if (_pad.Layers.Top is not PadTurnPage) await Picture($"{by}-{(fast ? "fast" : "normal")}-5-{answer.Goal}".ToLowerInvariant());
                    // frames: one press of B for each window that is open, not a wait
                    for (var i = 0; i < 6 && _pad.Layers.Top is not PadTurnPage; i++) { await Press(JoyButton.B); await Go(10); }
                    PadTurnRequire(_pad.Layers.Top is PadTurnPage, $"{look}: after {what} the turn goes on: {State()}");
                }
                if (Mine()) await Press(JoyButton.B);
                await MyTurn(look);
                await End(look);
                // In a fast round his turn is over at once.
                if (!fast)
                {
                    PadTurnRequire(Round() is { Actor.IsHero: false }, $"{look}: the foe has the turn: {State()}");
                    var stands = ActorCell();
                    await Press(JoyButton.A); await Push(1, 0); await Press(JoyButton.LeftShoulder);
                    PadTurnRequire(ActorCell() == stands && _pad.Layers.Top is PadTurnPage && turn.Choice.Marker is null, $"{look}: in the turn of another the pad gives no order: {State()}");
                    await Picture($"{by}-{(fast ? "fast" : "normal")}-4-other".ToLowerInvariant());
                }

                // The whole fight: the D-pad to the foe, A as long as it does something, LB; at the end he falls.
                await Go(8);
                var (turns, blows, nearer, faced) = (0, 0, 0, 0);
                bool Fell() => session.QueryLife(foe.Life).View?.Status is { IsDead: true };
                // frames: each round is one turn of the hero, and a fight without an end must end the stage
                for (; Round() is not null && !Fell() && turns < 30; turns++)
                {
                    await MyTurn(look);
                    if (Round() is null) break;
                    session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                    // Long fights are cut: after some turns the foe has one hit point.
                    if (turns >= 4 && session.QueryLife(foe.Life).View?.Status is { HitPoints: > 1 } status) session.ApplyDamage(session.Version, foe.Life, new LifeDamage { HitPoints = status.HitPoints - 1 });
                    await Go(8);
                    // frames: each round is one order of the pad
                    for (var orders = 0; orders < 12 && Mine() && !Fell(); orders++)
                    {
                        if (turn.View!.AtHero)
                        {
                            await Press(JoyButton.DpadRight);
                            await Go(12);
                            // The view went to him: he stands whole in it, and his plate beside the HUD, unless the map ends there.
                            if (turn.View is { AtHero: false, Target.Body: var body } && !_camera!.BoundLimited)
                            {
                                var plates = Plates();
                                PadTurnRequire(body.X >= 0 && body.Y >= 0 && body.Right <= PadPicture.Width && body.Bottom <= PadPicture.Height && !plates.Any(plate => _pad.Hud.Elements.Any(element => Meet(plate, element.Box))),
                                    $"{look}: the chosen foe {body} and his plate {string.Join(" ", plates)} stand free: {State()}");
                            }
                        }
                        if (turn.View is not { Word.Acts: true } view) break;
                        var (plan, fatigue, count) = (turn.Choice.True, session.QueryHeroLife()!.Status.Fatigue, session.QueryCombatSubturnStarts());
                        if (blows == 0 && view.Attacks)
                        {
                            await Press(JoyButton.DpadUp); await Press(JoyButton.DpadUp);
                            PadTurnRequire(turn.Choice.Part == HitLocation.Head && Texts().Contains("head", StringComparison.Ordinal), $"{look}: the blow is aimed at the head: {State()}");
                            await Picture($"{by}-{(fast ? "fast" : "normal")}-2-foe".ToLowerInvariant());
                            await Press(JoyButton.DpadDown); await Press(JoyButton.DpadDown);
                            plan = turn.Choice.True;
                        }
                        if (plan is { Order: PadTurnOrder.Nearer }) { nearer++; await Picture($"{by}-{(fast ? "fast" : "normal")}-3-nearer".ToLowerInvariant()); }
                        if (plan is { Order: PadTurnOrder.Act }) blows++;
                        await Go(8);
                        var stood = (Round()?.ActionPoints, count);
                        var strikes = plan is { Order: PadTurnOrder.Act } && host.Tile(foe.Entity) is not null;
                        if (strikes) _worldActor.TurnInPlace((Arcanum.Simulation.Combat.LineOfFireRules.Rotation(HeroWorldCell()!.Value, host.Tile(foe.Entity)!.Value) + 4) % 8);
                        await Press(JoyButton.A);
                        PadTurnRequire(await Until(() => Round() is null || Mine() || Round() is { Actor.IsHero: false }, 600), $"{look}: the order ends: {State()}");
                        PadTurnRequire(Round() is not { Actor.IsHero: true } || (Round()!.ActionPoints, session.QueryCombatSubturnStarts()) != stood, $"{look}: an order that was offered is carried out: {plan}, {State()}");
                        // While it is still his turn the foe has not moved: he looks at him, not back to where he looked before the blow.
                        if (strikes && Mine() && !Fell() && _worldActor.DownPose is null)
                        {
                            await Go(2);
                            var toward = Arcanum.Simulation.Combat.LineOfFireRules.Rotation(HeroWorldCell()!.Value, host.Tile(foe.Entity)!.Value);
                            if (faced == 0) await Picture($"{by}-{(fast ? "fast" : "normal")}-9-after-the-blow".ToLowerInvariant());
                            PadTurnRequire(_worldActor.State.Facing == toward && (int)session.QueryActor().Facing == toward, $"{look}: after the blow he faces {_worldActor.State.Facing} (stored {session.QueryActor().Facing}), the foe is at {toward}: {State()}");
                            faced++;
                        }
                        // A walk that was only to go nearer takes neither the turn nor fatigue for points; with the last point the game ends the turn itself.
                        if (plan is { Order: PadTurnOrder.Nearer } && view.Takes < plan.Points)
                            PadTurnRequire(session.QueryCombatSubturnStarts() == count && session.QueryHeroLife()!.Status.Fatigue >= fatigue - 3, $"{look}: the turn goes on after a way that was too long: {plan}, {State()}");
                        await Go(8);
                    }
                    if (Mine() && !Fell()) await End(look);
                }
                PadTurnRequire(Fell() && blows > 0, $"{look}: the foe fell after {turns} turns and {blows} blows: {State()}");
                GD.Print($"pad-turn {look}: faced the foe after {faced} of {blows} blows");
                await Go(10);
                PadTurnRequire(turn.View is null or { AtHero: true }, $"{look}: nobody else is meant after he fell: {State()}");
                if (Round() is { Actor.IsHero: true, ActionPoints: < 5 }) await End(look);
                await MyTurn(look);
                if (Round() is null) { ToggleCombatMode(); await MyTurn(look); }
                // A slot works in the round: the skill at once, the spell through the choice of its target and for its points.
                await Go(8);
                var prowls = HeroConcealed;
                await Press(JoyButton.Y);
                PadTurnRequire(HeroConcealed != prowls && _pad.Layers.Top is PadTurnPage, $"{look}: slot 2 makes him prowl: {State()}");
                await Press(JoyButton.Y);
                await Go(4);
                var (casts, before) = (_spellCasts, Round()!.ActionPoints);
                await Press(JoyButton.X);
                PadTurnRequire(_pad.Layers.Top is PadChoicePage && _spellCasts == casts, $"{look}: slot 1 asks for the target of the spell: {State()}");
                await Go(8); await Press(JoyButton.X); await Press(JoyButton.B);
                PadTurnRequire(await Until(() => Mine() && _spellCasts == casts + 1, 300) && Round()!.ActionPoints < before, $"{look}: the spell is cast for points, {before} before: {State()}");
                // A thing of the bag is thrown for the points that were told, and not at all without them.
                if (Round() is null) { if (!HeroInCombatMode) ToggleCombatMode(); await MyTurn(look); }
                var bomb = PadThrownThing(await TechSmokeDataAsync(), PadTurnRequire);
                async Task FromBag()
                {
                    OpenInventory();
                    PadTurnRequire(await Until(() => _pad.Layers.Top is PadBagPage, 60), $"{look}: the bag in the round: {State()}");
                    _pad.Layers.SetFocus("bag " + bomb);
                    await Go(4);
                }
                var cost = session.QueryHeroThrowCost();
                PadTurnRequire(cost == (by == RuleMode.Steamwoven ? 2 : 0), $"{look}: a throw takes {cost} points");
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                if (cost > 0)
                {
                    // One point and no fatigue left: the game would take the turn, so the pad orders nothing.
                    session.ConsumeActionPoints(session.Version, SessionCombatant.Hero, Round()!.ActionPoints - 1, CombatWorldOrNull()!);
                    session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = session.QueryHeroLife()!.Status.Fatigue - 1 });
                    PadTurnRequire(Round() is { ActionPoints: 1, Actor.IsHero: true } && session.QueryHeroLife()!.Status is { Fatigue: 1, IsActive: true }, $"{look}: one point and no strength: {State()}");
                    var turnNow = session.QueryCombatSubturnStarts();
                    await FromBag();
                    await Press(JoyButton.X);
                    PadTurnRequire(_pad.Layers.Top.Elements().Single(element => element.Id == "do " + PadBagPage.ThrowWord) is { Grey: true, Detail: PadTurnWords.FewPoints }, $"{look}: the menu says why there is no throw: {State()}");
                    await Picture($"{by}-{(fast ? "fast" : "normal")}-7-no-throw".ToLowerInvariant());
                    await Press(JoyButton.B); await PadHeldAsync(JoyButton.A, .5, Go);
                    PadTurnRequire(InventoryOpen && _gameCursorItem is null && Texts().Contains(PadTurnWords.FewPoints, StringComparison.Ordinal), $"{look}: A says it too: {State()}");
                    EndInventory(); await Go(4);
                    // From a slot the choice opens, and there A throws nothing.
                    PadTurnRequire(session.AssignHotkey(session.Version, 2, HotkeyEntry.ForItem(bomb)).Disposition == GameSessionDisposition.Changed, $"{look}: {bomb} lies on RB");
                    await Go(20);
                    PadTurnRequire(_pad._bar.Slots[2].Why?.Short == "few points", $"{look}: the slot is grey, '{_pad._bar.Slots[2].Why?.Short}': {State()}");
                    await Press(JoyButton.RightShoulder);
                    await Go(8);
                    PadTurnRequire(_gameCursorItem?.Item == bomb, $"{look}: the thing in hand: {State()}");
                    PadTurnRequire(_pad.Layers.Top is PadChoicePage && Texts().Contains(PadTurnWords.FewPoints, StringComparison.Ordinal), $"{look}: the choice says it: {State()}");
                    await Press(JoyButton.A); await Go(4);
                    PadTurnRequire(_gameCursorItem?.Item == bomb && HeroRunsHost()?.ThrowRun is null && session.QueryCombatSubturnStarts() == turnNow && Round() is { ActionPoints: 1 }, $"{look}: A throws nothing and the turn goes on: {State()}");
                    await Press(JoyButton.B);
                    session.ClearHotkey(session.Version, 2);
                    PadTurnRequire(session.QueryHeroGrid().Items.Any(item => item.Entity == bomb), $"{look}: from the slot it is in the bag again: {State()}");
                    session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                    await Go(8);
                    await End(look);
                    await MyTurn(look);
                    if (Round() is null) { if (!HeroInCombatMode) ToggleCombatMode(); await MyTurn(look); }
                }
                // A thing of the bag as the target of a spell and of a scroll, once for a rule mode.
                if (!fast) await PadBagChoiceInRoundAsync(look, session, Go, Press, Until, Picture, State, async () =>
                {
                    if (Round() is { Actor.IsHero: true }) await End(look);
                    await MyTurn(look);
                    if (Round() is null) { if (!HeroInCombatMode) ToggleCombatMode(); await MyTurn(look); }
                });
                var second = PadThrownThing(await TechSmokeDataAsync(), PadTurnRequire);
                PadTurnRequire(session.AssignHotkey(session.Version, 2, HotkeyEntry.ForItem(second)).Disposition == GameSessionDisposition.Changed, $"{look}: another one lies on RB");
                await FromBag();
                await Press(JoyButton.X);
                var told = _pad.Layers.Top.Elements().Single(element => element.Id == "do " + PadBagPage.ThrowWord);
                PadTurnRequire(told is { Grey: false } && told.Detail == (cost > 0 ? "2 points" : string.Empty), $"{look}: the menu tells what the throw takes, '{told.Detail}': {State()}");
                await Picture($"{by}-{(fast ? "fast" : "normal")}-7-throw-menu".ToLowerInvariant());
                await Press(JoyButton.A); await Go(8);
                PadTurnRequire(_pad.Layers.Top is PadChoicePage && _gameCursorItem?.Item == bomb, $"{look}: the choice for the throw: {State()}");
                for (var i = 0; i < 4; i++) await Push(1, 0);
                await Go(4);
                var hands = Round()!.ActionPoints;
                PadTurnRequire(_pad._choice.View?.Word == new PadTargetWord("Throw", true) && Texts().Contains("Takes", StringComparison.Ordinal) == cost > 0 && !Texts().Contains("You cannot", StringComparison.Ordinal), $"{look}: the plate tells the points: {State()}");
                await Picture($"{by}-{(fast ? "fast" : "normal")}-8-throw".ToLowerInvariant());
                PadTurnRequire(PadGroundUnderHud(), $"{look}: the area of the throw lies under the HUD: {State()}");
                _lastHeldThrowForSelfTest = null;
                await Press(JoyButton.A);
                // While he throws, the slot is refused, and the player is told.
                PadTurnRequire(await Until(() => ((ICursorItemPort)this).ThrowPlaying, 60), $"{look}: the swing plays: {State()}");
                await Press(JoyButton.RightShoulder);
                PadTurnRequire(_gameCursorItem is null && Texts().Contains("You cannot throw ", StringComparison.Ordinal), $"{look}: the slot says that it cannot be thrown: {State()}");
                PadTurnRequire(await Until(() => _lastHeldThrowForSelfTest is not null, 300) && !session.QueryHeroGrid().Items.Any(item => item.Entity == bomb), $"{look}: it is thrown: {State()}");
                PadTurnRequire(Round() is not { Actor.IsHero: true } now || now.ActionPoints == hands - cost, $"{look}: for {cost} of {hands} points: {State()}");
                // While it flies the game does not end the fight.
                PadTurnRequire(await Until(() => ProjectileHost().Count == 0 && HeroRunsHost()?.ThrowRun is null, 300), $"{look}: it lands: {State()}");
                session.ClearHotkey(session.Version, 2);
                // A miss lands on any cell around, also where the next fight lays a thing at his feet.
                if (!session.IsItemDestroyed(bomb))
                    PadTurnRequire(session.DestroyItem(session.Version, bomb, new Arcanum.Simulation.Items.ItemCondition(20, 0, 0, false)).Disposition == GameSessionDisposition.Changed
                        && session.QueryPlacedItems().All(placed => placed.Entity != bomb), $"{look}: the thrown thing goes: {State()}");
                GD.Print($"pad-turn {look}: the thrown {bomb} is gone: {session.IsItemDestroyed(bomb)}");
                // A slot takes another thing of its kind first, so none is left for the next fight.
                session.DestroyItem(session.Version, second, new Arcanum.Simulation.Items.ItemCondition(20, 0, 0, false));
                await Go(10);
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                if (Round() is not null) session.EndCombatRound(session.Version);
                if (HeroInCombatMode) ToggleCombatMode();
                await Go(8);
                PadTurnRequire(_pad.Layers.Top is PadWorldPage, $"{look}: after the fight the world: {State()}");
                done.Add($"{look}: {shaded} cells shaded, {turns} turns, {blows} blows, {nearer} times nearer, {string.Join(", ", used.Where(use => use.Key.Look == look).Select(use => $"{use.Key.Goal} {use.Value}"))}");
            }
            foreach (var (by, fast) in new[] { (RuleMode.Steamwoven, false), (RuleMode.Original, true), (RuleMode.Original, false), (RuleMode.Steamwoven, true) })
                PadTurnRequire(used.ContainsKey(($"{by} {(fast ? "fast" : "normal")}", HeroClickGoal.Pickup)), $"{by} fast={fast}: a thing is taken in the round, used {string.Join(", ", used)}");
            // The bodies and chests around are few, so one is asked once for a rule mode.
            foreach (var by in new[] { RuleMode.Steamwoven, RuleMode.Original })
                PadTurnRequire(used.Keys.Any(use => use.Goal == HeroClickGoal.UseContainer && use.Look.StartsWith(by.ToString(), StringComparison.Ordinal)), $"{by}: a body or a chest is searched in the round, used {string.Join(", ", used)}");
            await PadFightWithoutRoundsAsync(session, last, Go, Press, Until, Picture, State);
            done.Add("a fight without rounds");
            GD.Print("native-smoke pad-turn PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Done = done }));
        }
        finally
        {
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            _turnBasedSetting = turnBased;
            if (HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
            CancelAreaAttack(null); HeroRunsHost()?.LoseAll("SMOKE_PAD_TURN");
            for (var i = 0; i < 3; i++) { if (hotkeys[i].IsEmpty) session.ClearHotkey(session.Version, i); else session.AssignHotkey(session.Version, i, hotkeys[i]); }
            if (HeroConcealed) session.ToggleHeroConcealment(session.Version);
            session.SelectRules(rules);
            foreach (var life in lives) session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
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
