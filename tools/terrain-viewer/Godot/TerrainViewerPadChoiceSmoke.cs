using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private static void PadChoiceRequire(bool value, string why)
    {
        if (value) return;
        GD.Print("pad-choice smoke FAIL: " + why);
        throw new InvalidOperationException("PAD_CHOICE_SMOKE_FAILED");
    }

    // All that lies on the ground is drawn by the canvas of the HUD, under its plates, and none of it by the canvas of the pages above.
    private bool PadGroundUnderHud() => _pad is { Canvas: { Visible: true } above, Hud: { Stands: true, Canvas: { Visible: true } hud } } && hud.Layer < above.Layer && above.OnGround.Count == 0
        && hud.OnGround.Count > 0 && hud.OnGround.SequenceEqual(above.Marks.Where(PadPicture.OnGround));

    /// <summary>
    /// The native stage "pad-choice" (only when named, with a hero, on a window with people, a door and a chest): the choice of a target with the mouse and its keys, then with a simulated pad for a spell that harms, one that
    /// heals, one with an area, a wall, a thing in the hand, a used thing, lockpicks, a trap, a pocket and an order. Everything the pad lists is what the pointer's pick names there too, nothing is spent before A, a cast leaves the
    /// choice open and B drops it. ARC_PAD_CHOICE_CAPTURE=PREFIX (with a window) saves the pictures, ARC_PAD_CHOICE_SIZE=WxH lays the game out for that size and ARC_PAD_CHOICE_HD=1 draws its interface in HD.
    /// </summary>
    private async Task RunPadChoiceStageAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && !TalkMapActive && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (long until = 0; SpellRecordsNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || !TalkMapActive || SpellCasterNow() is not { } caster || SpellRecordsNow() is null || _readyArea is not { } area
            || _worldActor.Session is not AreaGridSession grid || _inventoryHost is null || _combatHost is not { } combat)
        { GD.Print($"native-smoke pad-choice NONE map={_readyMapName} (needs a hero, a whole map with its hosts and the spell data)"); return; }
        var mouse = PadChoiceMouse(session);
        var data = await TechSmokeDataAsync();
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var (focused, simulated, testTime, turnBased, ai, settings) = (_worldFocused, _worldFocusSimulationForSelfTest, _worldTestTime, _turnBasedSetting, _aiForSmoke, _gameSettings);
        var clock = 5000.0; const int pad = SimulatedPadId;
        var capture = System.Environment.GetEnvironmentVariable("ARC_PAD_CHOICE_CAPTURE");
        var choice = _pad._choice;
        var (bars, palette, suspended, window) = (_gameBarForSelfTest, _hud?.Visible ?? false, SteamwovenHud.Suspended, GetWindow());
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var sized = System.Environment.GetEnvironmentVariable("ARC_PAD_CHOICE_SIZE")?.Split('x').Select(int.Parse).ToArray();
        var (done, costs) = (new List<string>(), new List<string>());
        async Task Frames(int count) { for (var i = 0; i < count; i++) { clock += .02; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); } }
        async Task Send(InputEvent input) { GetViewport().PushInput(input); clock += .3; await Frames(2); }
        async Task Press(JoyButton button)
        {
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = true, Device = pad });
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = false, Device = pad });
        }
        async Task Stick(float x, float y)
        {
            GetViewport().PushInput(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = x, Device = pad });
            GetViewport().PushInput(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = -y, Device = pad });
            await Frames(1);
        }
        async Task Push(float x, float y) { await Stick(x, y); await Stick(0, 0); await Frames(1); }
        IEnumerable<string> Texts() => _pad.Canvas is { Visible: true } canvas ? canvas.Marks.Where(mark => mark.Kind == PadMarkKind.Text).Select(mark => mark.Text) : [];
        async Task Picture(string name)
        {
            if (string.IsNullOrEmpty(capture)) return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var path = System.IO.Path.GetFullPath($"{capture}-{name}.png");
            PadChoiceRequire(image.SavePng(path) == Error.Ok, "saved " + path);
            GD.Print("pad-choice capture " + path);
        }
        string Meant() => choice.AimForSelfTest switch { { Thing: { } thing } => $"{thing.Name} {thing.Key?.SourceIndex}", { Mark: { } mark } => $"{mark.X},{mark.Y}", _ => "nothing" };
        string State() => $"screen {_pad.Layers.Top.Layer.Id}, plays {_pad.Plays}, open {choice.OpenForSelfTest}, meant {Meant()}, things {string.Join(", ", choice.ThingsForSelfTest.Take(12).Select(t => $"{t.Name} {t.Key?.SourceIndex} {t.Side} {t.Steps}"))}, texts {string.Join("|", Texts())}, stack {StackText()}, notices {_spellNotice} / {_portalNotice} / {_inventoryStatus}";
        // The choice stands on the pad's canvas with its word, and nothing of the game was spent for it.
        async Task Opened(string what, PadChoiceFor kind, string? word)
        {
            // The gate of the world opens some frames after a window closed; until then it takes no press of any device.
            for (var i = 0; i < 40 && !_worldGate.IsOpen; i++) AreaSmokeFrame();
            await Frames(3);
            PadChoiceRequire(_pad.Layers.Top is PadChoicePage && choice.OpenForSelfTest?.For == kind, $"{what}: the choice of the pad is open: {State()}");
            PadChoiceRequire(word is null || Texts().Contains(word), $"{what}: A says '{word}': {State()}");
            PadChoiceRequire(choice.View is { } view && (view.Target is null) == choice.AimForSelfTest.None, $"{what}: somebody is meant or nobody: {State()}");
        }
        async Task<bool> Choose(AreaObjectKey key)
        {
            // frames: each round is one press of the D-pad on the stage's own clock, and a thing that is not in the list must end the search
            for (var i = 0; i < 80 && choice.AimForSelfTest.Thing?.Key != key; i++) await Press(JoyButton.DpadRight);
            return choice.AimForSelfTest.Thing?.Key == key;
        }
        void Settle()
        {
            CancelTargetModes("the stage goes on"); PutBackGameCursorItem("the stage goes on"); CancelSpellCast(null);
            CancelTalkApproach("the stage goes on"); CancelInventoryApproach("the stage goes on"); CancelAreaAttack(null); HeroRunsHost()?.LoseAll("SMOKE_PAD_CHOICE");
            if (ConversationOpen) EndConversation();
            if (InventoryOpen) EndInventory();
            for (var i = 0; i < 5; i++) AreaSmokeFrame();
        }
        // The warnings at the target are the answers of the cast itself: with one the cast begins nothing, without one it does.
        string? Warned() => Texts().FirstOrDefault(text => text is "No clear line" or PadChoicePage.TooFar or "Not enough strength for it" or "It would fail there");
        async Task Cast(string what, Func<Task>? by = null)
        {
            var (warned, count, runs) = (Warned(), _spellCasts, session.QuerySpellRuns().Runs.Select(run => run.Id).ToHashSet());
            await (by is null ? Press(JoyButton.A) : by());
            PadChoiceRequire(_spellCasts == count + 1 && _spellTargeting is not null && _pad.Layers.Top is PadChoicePage, $"{what}: A cast it and the choice stays open: " + State());
            PadChoiceRequire(session.QuerySpellRuns().Runs.Any(run => !runs.Contains(run.Id)) == warned is null, $"{what}: '{warned ?? "no warning"}' is what the cast answers: " + State());
        }
        void Look() { ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1); }
        try
        {
            ResetControllersForSelfTest();
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused, _turnBasedSetting, _aiForSmoke) = (() => clock, true, true, false, true);
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadPreferences.Default }; ConfigureControllers();
            _gameBarForSelfTest = true;
            for (long until = 0; _gameBarPanel is not { Visible: true } && SmokeWaiting(ref until);) await Frames(1);
            if (!string.IsNullOrEmpty(capture) && _hud is not null) _hud.Visible = false;
            if (sized is [var wide, var high]) await HdScreenAsync(_gameBarPanel!, Frames, PadChoiceRequire, new(wide, high), HdScreen.Full, System.Environment.GetEnvironmentVariable("ARC_PAD_CHOICE_HD") == "1");
            for (long until = 0; _hoverNames is null && SmokeWaiting(ref until);) { await Frames(1); AdoptHoverNames(); }
            for (long until = 0; (AreaTrapsNow() is null || AreaAiHostNow() is null) && SmokeWaiting(ref until);) await Frames(1);
            if (InventoryOpen) EndInventory();
            var rows = area.Snapshot.Objects.Where(o => o.Scope == AreaScope.Core && o is { WorldX: not null, WorldY: not null } && ((IObjectPressPort)this).Stands(o.Key)).ToArray();
            void Beside(AreaObjectRecord row, int reach) { AreaSmokePlace(map, AreaSmokeStandable(map, SmokeChartCellOf(row), reach)); Look(); }
            await Press(JoyButton.Misc1);

            // ---- a spell that harms ----
            bool Living(AreaObjectRecord o) => o.Type == AreaHoverIndex.NpcType && combat.Target(session, o.Key) is { Dead: false, Follower: false, Build.Combat: not null }
                && HoverIndex()!.Name(o.Key)?.Contains("Human", StringComparison.Ordinal) == true;
            const int harm = 33, heal = 60, strength = 15, area2 = 199, wall = 17;
            AreaObjectRecord? victim = null;
            foreach (var row in rows.Where(Living).Take(12))
            {
                try { Beside(row, 3); } catch (InvalidOperationException) { continue; }
                ActivateSpell(harm, null, alt: false, shift: false);
                await Frames(3);
                if (await Choose(row.Key))
                {
                    if (Warned() is null) { victim = row; break; }
                    if (!done.Contains("warned")) { await Picture("warned"); await Cast("warned"); done.Add("warned"); }
                }
                GD.Print($"pad-choice {row.Key.SourceIndex} is no target: {State()}"); Settle();
            }
            PadChoiceRequire(victim is not null && done.Contains("warned"), "a person to harm, and one who stands behind something");
            await Opened("harm", PadChoiceFor.Spell, "Cast");
            var before = session.Version.Revision; var casts = _spellCasts;
            PadChoiceNames(choice, "harm");
            PadChoiceRequire(await Choose(victim!.Key), "the D-pad goes to the person: " + State());
            PadChoiceRequire(PadRingFault(victim.Key) is null, "the original's rings are at the person: " + PadRingFault(victim.Key));
            PadChoiceRequire(Texts().Any(text => text.StartsWith("Resisted", StringComparison.Ordinal)), "the chance stands at the target: " + State());
            await Picture("harm");
            PadChoiceRequire(session.Version.Revision == before && _spellCasts == casts, "nothing is spent before A");
            var spares = _spellTargeting!.Mask;
            await Press(JoyButton.LeftShoulder);
            PadChoiceRequire(_spellTargeting?.Mask == SpellUiRules.AltPressed(spares, true) && Texts().Contains("Spare the party"), "LB does what Alt does: " + State());
            await Press(JoyButton.LeftShoulder);
            PadChoiceRequire(_spellTargeting?.Mask == spares, "and back");
            {
                double Median(Action what)
                {
                    var times = new double[60];
                    for (var i = 0; i < times.Length; i++) { var start = Stopwatch.GetTimestamp(); what(); times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
                    Array.Sort(times); return Math.Round(times[times.Length / 2], 3);
                }
                costs.Add($"frame {Median(() => _pad.FollowWorld(.01))} ms, list {Median(choice.ReadForSelfTest)} ms, {choice.ThingsForSelfTest.Count} things");
            }
            PadChoiceRequire(await Choose(victim.Key), "the person again: " + State());
            // A finger on him is the choice and A at once.
            var on = PadPointOf(victim.Key);
            PadChoiceRequire(on is not null, "the person can be touched");
            await Cast("harm", () => PadFingerAsync(on!.Value.X, on.Value.Y, Frames, () => PadChoiceRequire(_spellCasts == casts, "nothing is cast while the finger is down")));
            PadChoiceRequire(session.QuerySpellRuns().Runs.Any(run => run is not null && run.Target?.Id == SpellPickId(victim.Key)), "at the person who was meant");
            PadChoiceRequire(!PadPauseHeld, "the cast plays although the choice stays open");
            await Press(JoyButton.B);
            PadChoiceRequire(_spellTargeting is null && _pad.Layers.Top is PadWorldPage, "B drops the choice: " + State());
            Settle(); done.Add("harm");

            // ---- one that helps, at the hero himself ----
            ActivateSpell(heal, null, alt: false, shift: false);
            await Frames(3);
            PadChoiceRequire(_pad.Layers.Top is PadChoicePage && choice.AimForSelfTest.None && Texts().Any(text => text.EndsWith("nothing fits here", StringComparison.Ordinal)), "nobody is hurt, so healing finds nobody and says so: " + State());
            await Press(JoyButton.B);
            ActivateSpell(strength, null, alt: false, shift: false);
            await Opened("strength", PadChoiceFor.Spell, "Cast");
            PadChoiceNames(choice, "strength");
            PadChoiceRequire(choice.AimForSelfTest.Thing is { Key: null, Name: "Myself" }, "without a companion the hero himself is first for what helps: " + State());
            PadChoiceRequire(PadRingFault(TerrainCanvas.ActorSentinel) is null, "and the rings are at him: " + PadRingFault(TerrainCanvas.ActorSentinel));
            await Picture("strength");
            await Cast("strength");
            PadChoiceRequire(session.QuerySpellRuns().Runs.Any(run => run?.Target?.Id == SessionSpellCaster.Hero), "A casts it at the hero: " + State());
            Settle(); done.Add("strength");

            // ---- an area on the ground, cell by cell ----
            ActivateSpell(area2, null, alt: false, shift: false);
            await Opened("area", PadChoiceFor.Spell, "Cast");
            var from = choice.AimForSelfTest.Cell!.Value;
            await Push(1, 0);
            PadChoiceRequire(choice.AimForSelfTest.Mark == (from.X - 1, from.Y + 1), $"one push to the right moves the mark one cell from {from}: " + State());
            PadChoiceRequire(_canvas!.AreaRing is null && _canvas.AreaHighlight is null, "a cell of the ground has no ring");
            var cell = _pad._world.GroundBox(choice.AimForSelfTest.Mark!.Value);
            PadChoiceRequire(choice.View!.Area is [var square] && Math.Abs(square.Width - 5 * cell.Width) < .01 && Math.Abs(square.CentreX - cell.CentreX) < .01, "the area is five cells wide, by the spell's own record");
            await Picture("area");
            // Up and then to the right the area comes to the plates of the HUD in the corner, and lies under them.
            bool AtPlate() => choice.View!.Area.Any(lies => _pad.Hud.Elements.Any(plate => lies.X < plate.Box.Right && plate.Box.X < lies.Right && lies.Y < plate.Box.Bottom && plate.Box.Y < lies.Bottom));
            // frames: each round is one push of the stick on the stage's own clock, and a mark that meets no plate must end the search
            for (var i = 0; i < 50 && !AtPlate(); i++) await (i < 10 ? Push(0, 1) : Push(1, 0));
            await Picture("area-edge");
            PadChoiceRequire(AtPlate() && PadGroundUnderHud(), "the area lies under the plates of the HUD: " + State());
            // A finger on another cell brings the mark there, a second one casts it.
            var other = Enumerable.Range(1, 5).SelectMany(far => new[] { (X: from.X - far, Y: from.Y - far), (X: from.X + far, Y: from.Y + far), (X: from.X - far, Y: from.Y + far) }).Cast<(long X, long Y)?>().FirstOrDefault(at =>
                choice.AimForSelfTest.Mark != (at!.Value.X, at.Value.Y) && _pad._world.InView(new(at.Value.X, at.Value.Y)) && _pad._world.GroundBox(new(at.Value.X, at.Value.Y)) is var ground && _pad._world.SeenAt(ground.CentreX, ground.CentreY).Count == 0 && !_pad._world.HeroAt(ground.CentreX, ground.CentreY, from));
            PadChoiceRequire(other is not null, "a cell with nothing on it");
            var himself = _pad._world.HeroBox(from);
            var unspent = _spellCasts;
            await PadFingerAsync(himself.CentreX, himself.CentreY, Frames);
            PadChoiceRequire(_spellCasts == unspent, "what can go to the ground is not cast at the hero by one touch: " + State());
            var spot = _pad._world.GroundBox(new(other!.Value.X, other.Value.Y));
            await PadFingerAsync(spot.CentreX, spot.CentreY, Frames);
            PadChoiceRequire(_spellCasts == unspent && choice.AimForSelfTest.Mark == (other.Value.X, other.Value.Y), "the first finger brings the mark and casts nothing: " + State());
            var tile = choice.AimForSelfTest.Mark!.Value;
            await Cast("area", () => PadFingerAsync(spot.CentreX, spot.CentreY, Frames));
            PadChoiceRequire(session.QuerySpellRuns().Runs.Any(run => run.Spell == area2 && (run.TargetTile.X, run.TargetTile.Y) == ((uint)tile.X, (uint)tile.Y)), "at the cell of the mark");
            Settle(); done.Add("area");

            // ---- a wall: only the ground, a line of cells ----
            ActivateSpell(wall, null, alt: false, shift: false);
            await Opened("wall", PadChoiceFor.Spell, "Cast");
            PadChoiceRequire(choice.ThingsForSelfTest.Count == 0 && choice.AimForSelfTest.Mark is not null && choice.View!.Area.Count == 5, "a wall takes the ground alone and shows its five cells: " + State());
            from = choice.AimForSelfTest.Mark!.Value;
            await Press(JoyButton.DpadUp);
            PadChoiceRequire(choice.AimForSelfTest.Mark == (from.X - 1, from.Y - 1), "the D-pad moves the mark too: " + State());
            await Picture("wall");
            // The right stick moves the view away from the mark: it stays where the player sees it, and there the act goes.
            from = choice.AimForSelfTest.Mark!.Value;
            // frames: the view moves a step a frame on the stage's own clock, as the stick moves it, and a mark that does not follow must end the search
            for (var i = 0; i < 120 && choice.AimForSelfTest.Mark == from; i++) { _camera!.Pan(new(24, 0)); await Frames(1); }
            await Frames(2);
            PadChoiceRequire(choice.AimForSelfTest.Mark is { } seen && seen != from && _pad._world.InView(seen), $"the mark goes with the view from {from}: " + State());
            // Another window of the map: the list is made anew at once, and what is meant stays.
            from = choice.AimForSelfTest.Mark!.Value;
            _pad.LeaveMap(windowMove: true);
            PadChoiceRequire(choice.ListsAnewForSelfTest, "the old window is held no longer: " + State());
            await Frames(1);
            PadChoiceRequire(!choice.ListsAnewForSelfTest && choice.AimForSelfTest.Mark == from, $"a window move keeps the mark {from}: " + State());
            // The map goes and another comes: nothing of the choice is held, and it begins anew.
            _pad.LeaveMap(windowMove: false);
            PadChoiceRequire(choice.View is null && choice.OpenForSelfTest is null && choice.AimForSelfTest.None && choice.ThingsForSelfTest.Count == 0, "a map that is left takes the choice along: " + State());
            await Press(JoyButton.Misc1); await Frames(3);
            await Press(JoyButton.B); Settle(); done.Add("wall");

            // ---- the thing in the hand ----
            PadChoiceRequire(HoldItemOnGameCursor(SessionHeroGrid.GoldEntity, "pad-choice") is null || HoldItemOnGameCursor(TechSmokeGive(data, 15100), "pad-choice") is null, "a thing is on the cursor");
            await Opened("throw", PadChoiceFor.Throw, "Throw");
            PadChoiceRequire(await Choose(victim.Key), "somebody to throw at: " + State());
            PadChoiceRequire(Texts().Contains("Chance"), "the chance of the throw: " + State());
            PadChoiceRequire(PadPauseHeld, "the choice of the throw stops the world as the others do");
            await Picture("throw");
            await Press(JoyButton.B);
            PadChoiceRequire(_gameCursorItem is null && _pad.Layers.Top is PadWorldPage, "B puts it back: " + State());
            PadChoiceRequire(HoldItemOnGameCursor(TechSmokeGive(data, 15100), "pad-choice") is null, "another thing is on the cursor");
            await Frames(3);
            PadChoiceRequire(await Choose(victim.Key), "the same one: " + State());
            await Press(JoyButton.A);
            PadChoiceRequire(HeroRunsHost()?.ThrowRun is not null || _gameCursorItem is null, "A throws it: " + State());
            PadChoiceRequire(_pad.Layers.Top is PadWorldPage, "and the choice is over: " + State());
            Settle(); done.Add("throw");

            // ---- a thing of the bag whose use is a throw ----
            {
                var bomb = PadThrownThing(data, PadChoiceRequire);
                bool InBag() => session.QueryHeroGrid().Items.Any(item => item.Entity == bomb);
                async Task FromBag(string what)
                {
                    OpenInventory();
                    // frames: the page follows its window in the next ones
                    for (var i = 0; i < 40 && _pad.Layers.Top is not PadBagPage; i++) await Frames(1);
                    PadChoiceRequire(_pad.Layers.Top is PadBagPage, $"{what}: the bag on the pad: " + State());
                    _pad.Layers.SetFocus("bag " + bomb);
                    await Frames(2);
                    PadChoiceRequire(_pad.Layers.Focus == "bag " + bomb && _pad.Layers.Top.Word(PadLayer.Row(PadBagPage.Main, "Use", ControllerButtons.A), _pad.Layers.Focus) == PadBagPage.ThrowWord, $"{what}: A throws {bomb}: " + State());
                }
                await FromBag("menu");
                await Press(JoyButton.X);
                PadChoiceRequire(_pad.Layers.Top is PadShortListPage && _pad.Layers.Focus == "do " + PadBagPage.ThrowWord, "the menu begins with the throw: " + State());
                await Picture("bag-menu");
                var (revision, lay) = (session.Version.Revision, session.QueryHeroGrid().Items.Single(item => item.Entity == bomb).Slot);
                await Press(JoyButton.A);
                PadChoiceRequire(!InventoryOpen && _gameCursorItem?.Item == bomb, "the page closes and the thing is in hand: " + State());
                await Opened("bag throw", PadChoiceFor.Throw, "Throw");
                PadChoiceRequire(await Choose(victim.Key) && Texts().Contains("Chance"), "somebody to throw it at, with the chance: " + State());
                PadChoiceRequire(!Texts().Any(text => text.StartsWith("You cannot", StringComparison.Ordinal)), "nothing is told as refused: " + State());
                await Picture("bag-throw");
                await Press(JoyButton.B);
                PadChoiceRequire(_gameCursorItem is null && _pad.Layers.Top is PadWorldPage && session.Version.Revision == revision && session.QueryHeroGrid().Items.Single(item => item.Entity == bomb).Slot == lay,
                    $"B puts it back into cell {lay} and nothing is spent: " + State());
                await FromBag("throw");
                await Press(JoyButton.A);
                await Opened("bag throw", PadChoiceFor.Throw, "Throw");
                PadChoiceRequire(await Choose(victim.Key), "the same one: " + State());
                _lastHeldThrowForSelfTest = null;
                // Two presses in one frame: the first throws, and the second must not become another throw or a click in the world behind.
                IPadChoicePort thrown = choice;
                thrown.Press();
                PadChoiceRequire(HeroRunsHost()?.ThrowRun?.Bottom.Item == bomb, "A begins the throw: " + State());
                _worldRouteClick = "none";
                thrown.Press();
                PadChoiceRequire(_worldRouteClick == "none", $"the second press does nothing: {_worldRouteClick} " + State());
                await Frames(2);
                PadChoiceRequire(HeroRunsHost()?.ThrowRun?.Bottom.Item == bomb && _pad.Layers.Top is PadWorldPage, "A begins the throw and the choice is over: " + State());
                for (var i = 0; i < 200 && _lastHeldThrowForSelfTest is null; i++) AreaSmokeFrame();
                PadChoiceRequire(_lastHeldThrowForSelfTest is not null && !InBag() && _gameCursorItem is null, "it is thrown once and gone from the bag: " + State());
                Settle(); done.Add("bag throw");
            }

            // ---- a used thing that takes a place ----
            var device = TechSmokeGive(data, 15100);
            OpenInventory(); UseHeroItem(device, AreaItemUseSource.UseIcon, shift: false);
            await Opened("item", PadChoiceFor.Item, "Use");
            PadChoiceNames(choice, "item");
            await Push(0, -1); await Push(0, -1);
            PadChoiceRequire(choice.AimForSelfTest.Mark is not null && choice.View!.Area.Count == 1, "a thing without an area marks one cell: " + State());
            await Picture("item");
            await Press(JoyButton.A);
            PadChoiceRequire(_itemAiming is null && _pad.Layers.Top is PadWorldPage && (HeroRunsHost()?.ItemUseRun is not null || _itemAimLast is not null), "A uses it and closes the choice: " + State());
            Settle(); done.Add("item");

            // ---- lockpicks and a trap at a chest ----
            AreaObjectRecord? chest = null;
            var picks = TechSmokeGive(data, 15101);
            foreach (var row in rows.Where(o => o.Type == 2).Take(16))
            {
                try { Beside(row, 1); } catch (InvalidOperationException) { continue; }
                ArmLockpick(picks);
                await Frames(3);
                if (choice.ThingsForSelfTest.Any(thing => thing.Key == row.Key)) { chest = row; break; }
                Settle();
            }
            PadChoiceRequire(chest is not null, "a chest with a lock");
            await Opened("lock", PadChoiceFor.Lock, "Pick the lock");
            PadChoiceRequire(choice.ThingsForSelfTest.All(thing => ((IViewerPadChoicePort)this).LockOf(thing.Key!.Value) is not null), "only what has a lock is in the list: " + State());
            PadChoiceRequire(await Choose(chest!.Key), "the chest: " + State());
            PadChoiceRequire(Texts().Contains("Chance"), "the chance of the pick: " + State());
            PadChoiceRequire(!Texts().Contains("Takes"), "outside a round no points are told: " + State());
            await Picture("lock");
            await Press(JoyButton.A);
            PadChoiceRequire(_lockpickArmed is null && (HeroRunsHost()?.SkillRun is not null || _followerSkills.LastHandOver is not null) && _pad.Layers.Top is PadWorldPage, "A begins the pick: " + State());
            Settle(); done.Add("lock");

            var host = UseScriptHost(area.Snapshot)!;
            var trapped = new SessionMapId(CurrentAreaMap);
            PadChoiceRequire(session.ApplyChanges(session.Version, null, [new MapChangeEdit(trapped, MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(chest), AreaUseScriptHost.SlotProperty(ScrPoint.Use, "script")), 30001)]).Disposition
                == GameSessionDisposition.Changed, "the chest gets a trap");
            ActivateHotkey(HotkeyEntry.ForSkill(SkillBarButton.DisarmTraps), "smoke");
            await Opened("unknown trap", PadChoiceFor.Trap, null);
            PadChoiceRequire(choice.ThingsForSelfTest.All(thing => thing.Key != chest.Key), "a trap nobody knows of is not told: " + State());
            await Press(JoyButton.B);
            PadChoiceRequire(session.MarkTrapSpotted(session.Version, AreaUseScriptHost.Trapped(chest), host.TrapBaseline(chest)!.Value, TrapObserver.Player).Disposition == GameSessionDisposition.Changed, "it is found");
            // ---- the same in a round, where the plate tells the points ----
            var here = session.QueryActor().Cell;
            await PadChoiceInRoundAsync(session, map, chest, victim, harm, picks, Frames, Press, Push, Choose, Picture, Look, Settle, State);
            AreaSmokePlace(map, map.Chart.ToChart(new(here.X, here.Y))); Look();
            done.Add("round");

            ActivateHotkey(HotkeyEntry.ForSkill(SkillBarButton.DisarmTraps), "smoke");
            await Opened("trap", PadChoiceFor.Trap, "Disarm");
            PadChoiceRequire(await Choose(chest.Key) && Texts().Contains("Chance"), "the chest with its chance: " + State());
            await Picture("trap");
            _lastDisarm = null;
            await Press(JoyButton.A);
            PadChoiceRequire(_lastDisarm is not null && !DisarmArmed && _pad.Layers.Top is PadWorldPage, "A disarms: " + State());
            Settle(); done.Add("trap");

            // ---- a pocket ----
            foreach (var row in rows.Where(Living).Take(12))
            {
                try { Beside(row, 1); } catch (InvalidOperationException) { continue; }
                ArmPickPocket();
                await Frames(3);
                if (choice.ThingsForSelfTest.Any(thing => thing.Key == row.Key)) { victim = row; break; }
                Settle();
            }
            await Opened("pocket", PadChoiceFor.Pocket, "Pick the pocket");
            PadChoiceRequire(await Choose(victim.Key), "the victim: " + State());
            await Picture("pocket");
            await Press(JoyButton.A);
            PadChoiceRequire(InventoryOpen && !PickPocketArmed, "A opens the pocket: " + State());
            Settle(); done.Add("pocket");

            // ---- an order: no follower stands here, so the press only ends the choice ----
            var orderer = KnownObjects()!.CritterOf(victim.Key)!;
            foreach (var (type, word, acts) in new[] { (CompanionOrderType.WalkHere, "Go there", true), (CompanionOrderType.Attack, "Attack", false), (CompanionOrderType.Attack, "Attack", true) })
            {
                PadChoiceRequire(OpenOverlayMode(InterfaceMode.FollowerOrder, _ => _pendingOrder = null), "the order's mode");
                _pendingOrder = (acts ? "smoke:nobody" : orderer, type);
                await Frames(3);
                PadChoiceRequire(_pad.Layers.Top is PadChoicePage && choice.OpenForSelfTest?.For == (type == CompanionOrderType.Attack ? PadChoiceFor.Attack : PadChoiceFor.Walk), "the order asks for its target: " + State());
                PadChoiceRequire(type == CompanionOrderType.Attack ? choice.AimForSelfTest.Mark is null : choice.ThingsForSelfTest.Count == 0 && choice.AimForSelfTest.Mark is not null, "a walk to a place, an attack on somebody: " + State());
                var called = ((IFollowerSkillsPort)this).NameOf(orderer);
                PadChoiceRequire(acts || !called.StartsWith("NPC ", StringComparison.Ordinal) && Texts().Any(text => text.StartsWith(called + ": ", StringComparison.Ordinal)), $"the order names its follower {called}: {string.Join(" | ", Texts())}");
                await Picture(type == CompanionOrderType.Attack ? "order-attack" : "order-walk");
                if (acts)
                {
                    PadChoiceRequire(!choice.AimForSelfTest.None, $"{word}: something is meant: " + State());
                    // Two presses in one frame: the first ends the choice, and the second must not become a click in the world behind it.
                    _worldRouteClick = "none";
                    IPadChoicePort pressed = choice;
                    pressed.Press();
                    PadChoiceRequire(_pendingOrder is null && choice.View is not null, $"{word}: A gives the order, the frame is still the old one: " + State());
                    pressed.Press(); pressed.Step(1); pressed.MoveMark(NeighborDirection.XPlusYPlus); pressed.SpareParty(false);
                    PadChoiceRequire(_worldRouteClick == "none" && HeroRunsHost()?.TalkRun is null && !ConversationOpen, $"{word}: the second press does nothing: {_worldRouteClick} " + State());
                    await Frames(2);
                }
                else await Press(JoyButton.B);
                PadChoiceRequire(_pendingOrder is null && _pad.Layers.Top is PadWorldPage, $"{word}: the choice is over: " + State());
                Settle();
            }
            done.Add("orders");

            // ---- the original's rules tell no chance and no warning ----
            session.SelectRules(RuleMode.Original);
            try
            {
                ActivateSpell(harm, null, alt: false, shift: false);
                await Opened("original", PadChoiceFor.Spell, "Cast");
                PadChoiceRequire(!choice.AimForSelfTest.None && Warned() is null && choice.View!.Target!.Lines.All(line => !line.Text.StartsWith("Resisted", StringComparison.Ordinal)), "the original's rules tell nothing: " + State());
                await Picture("original");
            }
            finally { session.SelectRules(RuleMode.Steamwoven); }

            // ---- the mouse in hand again: the same cursor of the game, nothing of the pad ----
            clock += 2.5; await Send(new InputEventMouseMotion { Position = new(400, 300), GlobalPosition = new(400, 300), Relative = new(40, 0) });
            PadChoiceRequire(_spellTargeting is not null && _pad.Canvas is { Visible: false } && !_pad.HidesPointer && choice.View is null, "with the mouse the game's own cursor goes on: " + State());
            Settle(); done.Add("mouse");
            GD.Print("native-smoke pad-choice PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Mouse = mouse, Done = done, Costs = costs }));
        }
        finally
        {
            Settle();
            _gameBarForSelfTest = bars;
            if (_hud is not null) _hud.Visible = palette;
            if (sized is not null && _gameBarPanel is { } panel) await RestoreHdScreenAsync(panel, Frames, settings, suspended, mode, aspect, content, factor);
            _pad.LeaveMap(windowMove: false);
            _turnBasedSetting = turnBased; _aiForSmoke = ai; RetireAiHost(); _aiHostStamp = null;
            _gameSettings = settings;
            ReleaseSimulatedPadForSelfTest(); ResetControllersForSelfTest(); _worldFocusSimulationForSelfTest = simulated; _worldFocused = focused; RestoreWorldTestTime(testTime);
            await Frames(1);
        }
    }

    // Everything in the pad's list with a body on screen has a pixel at which the mouse's own cursor takes the same object, and so the pad offers nothing the mouse could not press.
    private void PadChoiceNames(ViewerPadChoice choice, string what)
    {
        var seen = 0;
        foreach (var thing in choice.ThingsForSelfTest)
        {
            if (thing.Key is not { } key || SpellPickId(key) is not { } id || (AreaMovingCommands()?.FirstOrDefault(body => body.Identity == key) ?? HoverIndex()!.Bodies.FirstOrDefault(body => body.Identity == key)) is not { } body) continue;
            var box = AreaDrawItem.RasterTransform(GetViewport()) * new Rect2(body.Destination.X, body.Destination.Y, body.Destination.Width, body.Destination.Height);
            var found = false;
            for (var y = box.Position.Y + 1; y < box.End.Y && !found; y += 3)
                for (var x = box.Position.X + 1; x < box.End.X && !found; x += 3)
                    found = _spellTargeting is not null ? SpellTargetAt(new(x, y)) is { Test.Passes: true } spell && spell.Object == id
                        : _itemAiming is { } aim && ItemAimPick(aim, new(x, y)) is { Test.Passes: true } pick && pick.Object?.Id == id;
            PadChoiceRequire(found, $"{what}: the mouse can press '{thing.Name}' {key.SourceIndex} too");
            seen++;
        }
        GD.Print($"pad-choice {what}: {seen} of {choice.ThingsForSelfTest.Count} in the list are what the mouse's cursor takes there");
    }

    // A thing of the game whose use is a throw, a grenade, in the hero's bag.
    private string PadThrownThing(AreaSchematicData data, Action<bool, string> require)
    {
        var session = _areaSession!;
        for (var number = 15000; number < 16000; number++)
        {
            if (data.Kind(number) is not { Type: SessionItemType.Generic }) continue;
            var item = TechSmokeGive(data, number);
            if (_inventoryHost!.UseFacts(session, item, _areaKitUse) is { CanUseBox: true, UseIsThrow: true, Wearable: false } && session.QueryHeroGrid().Items.Any(placed => placed.Entity == item))
            {
                GD.Print($"pad thrown thing {number} {item}");
                SyncAreaInventory();
                return item;
            }
            session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
        }
        require(false, "the game has a thing whose use is a throw");
        return string.Empty;
    }

    // A key as the keyboard sends it: Godot's own state of the keys and the client's input see it.
    private void PadChoiceKey(Key key, bool down)
    {
        using var input = new InputEventKey { Device = AutomatedPointerGate.TestDevice, Keycode = key, PhysicalKeycode = key, Location = key == Key.Alt ? KeyLocation.Left : KeyLocation.Unspecified, Pressed = down, ShiftPressed = down && key == Key.Shift, AltPressed = down && key == Key.Alt };
        Godot.Input.ParseInputEvent(input);
        Godot.Input.FlushBufferedEvents();
    }

    // Every spell that opens a cursor or is cast at once, activated under each state of Alt and Shift as the keyboard has them: which cursor opens with which mask, whether the hero is the target at once, and what Alt does while
    // the cursor is open. The expected answer is the rule's own for those keys, so the way from the keys to the rule is what is proved.
    private int PadChoiceMouse(GameSessionOwner session)
    {
        var records = SpellRecordsNow()!;
        var seen = 0;
        var kinds = new HashSet<string>();
        for (var spell = 0; spell < records.Length; spell++)
        {
            var record = records[spell];
            var begin = record.Areas.Length > 0 ? record.Areas[0].Targets : 0;
            if (!record.Data.Enabled || SpellUiRules.TargetsInventory(begin) || SpellUiRules.CastsAtOnce(begin)) continue;
            foreach (var (alt, shift) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                var expected = SpellUiRules.Activate(true, true, begin, record.Resist.Aggressive, alt, shift, session.QueryActionPointCheck(SessionCombatant.Hero, TurnBasedRules.CastSpellCost));
                // One spell of each different answer is enough to cast at the hero; the cursor itself is opened for all.
                if (expected.Kind == SpellActivationKind.CastAtPlayer && !kinds.Add($"at once {record.Resist.Aggressive}")) continue;
                if (alt) PadChoiceKey(Key.Alt, true);
                if (shift) PadChoiceKey(Key.Shift, true);
                var casts = _spellCasts;
                ActivateSpell(spell);
                var what = $"spell {spell}, Alt {alt}, Shift {shift}";
                PadChoiceRequire(_spellTargeting is { } open && open.Spell == spell && open.Mask == expected.Mask && open.Item is null, $"{what}: the cursor has the mask 0x{expected.Mask:X}, not 0x{_spellTargeting?.Mask ?? 0:X}: {_spellNotice}");
                PadChoiceRequire(_spellCasts - casts == (expected.Kind == SpellActivationKind.CastAtPlayer ? 1 : 0), $"{what}: cast at the hero at once only with Shift on a spell that may hit him ({expected.Kind}, {_spellCasts - casts} casts)");
                // Alt pressed and let go while the cursor is open.
                foreach (var down in alt ? new[] { false, true, false } : [true, false])
                {
                    PadChoiceKey(Key.Alt, down);
                    var mask = down ? SpellUiRules.AltPressed(expected.Mask, record.Resist.Aggressive) : SpellUiRules.AltReleased(expected.Mask, record.Resist.Aggressive);
                    PadChoiceRequire(_spellTargeting?.Mask == mask, $"{what}: Alt {(down ? "down" : "up")} makes the mask 0x{mask:X}, not 0x{_spellTargeting?.Mask ?? 0:X}");
                }
                if (shift) PadChoiceKey(Key.Shift, false);
                kinds.Add($"aggressive {record.Resist.Aggressive} alt {alt} shift {shift} {expected.Kind}");
                CancelSpellCast("the smoke goes on"); FinishGoalForPadChoice();
                seen++;
            }
        }
        PadChoiceRequire(seen > 200 && kinds.Count >= 8, $"the keys were tried on every kind of spell: {seen}, {string.Join("; ", kinds)}");
        GD.Print($"pad-choice mouse {seen} activations: {string.Join("; ", kinds.Order())}");
        return seen;
    }

    // A cast of the smoke leaves no goal behind that the next one would meet.
    private void FinishGoalForPadChoice() { for (var i = 0; i < 40 && HeroCast.Playing is not null; i++) AreaSmokeFrame(); }
}
