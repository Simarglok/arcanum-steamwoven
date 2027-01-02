using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Data.Written;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The native stage "pad-target" (only when named, with a hero, on a window that has every kind of target): the world with a simulated pad, whose events go the way of a real one. The hero turns to a thing by the stick,
    /// goes through his targets by the D-pad, drops one by B, talks, opens a door, takes a thing and searches a body by A, and is asked before he attacks somebody who is no foe. The word beside the name is what A then does; with
    /// the mouse in hand nothing of it shows. ARC_PAD_TARGET_CAPTURE=PREFIX (with a window) saves the pictures, ARC_PAD_TARGET_SIZE=WxH lays the game out for that size and ARC_PAD_TARGET_HD=1 draws its interface in HD.
    /// </summary>
    /// <param name="menuAlone">The stage "pad-target-menu" instead (<see cref="PadTargetMenuAsync"/>).</param>
    private async Task RunPadTargetStageAsync(bool menuAlone = false)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("pad-target smoke FAIL: " + why);
            throw new InvalidOperationException("PAD_TARGET_SMOKE_FAILED");
        }
        for (long until = 0; _areaSession?.QueryHero() is not null && !TalkMapActive && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid || _areaPortals is not { } portals
            || _inventoryHost is not { } inventory || _combatHost is not { } combat || !TalkMapActive)
        { GD.Print($"native-smoke pad-target NONE map={_readyMapName} (needs a hero and a whole map with its hosts)"); return; }
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var (focused, simulated, testTime, turnBased, ai, settings) = (_worldFocused, _worldFocusSimulationForSelfTest, _worldTestTime, _turnBasedSetting, _aiForSmoke, _gameSettings);
        var clock = 5000.0; const int pad = SimulatedPadId;
        var capture = System.Environment.GetEnvironmentVariable("ARC_PAD_TARGET_CAPTURE");
        var world = _pad._world;
        var (bars, palette, suspended, window) = (_gameBarForSelfTest, _hud?.Visible ?? false, SteamwovenHud.Suspended, GetWindow());
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var sized = System.Environment.GetEnvironmentVariable("ARC_PAD_TARGET_SIZE")?.Split('x').Select(int.Parse).ToArray();
        var done = new List<string>(); var costs = new List<string>();
        async Task Frames(int count) { for (var i = 0; i < count; i++) { clock += .02; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); } }
        async Task Send(InputEvent input) { GetViewport().PushInput(input); clock += .3; await Frames(2); }
        async Task Press(JoyButton button)
        {
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = true, Device = pad });
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = false, Device = pad });
        }
        IEnumerable<string> Texts() => _pad.Canvas is { Visible: true } canvas ? canvas.Marks.Where(mark => mark.Kind == PadMarkKind.Text).Select(mark => mark.Text) : [];
        async Task Picture(string name)
        {
            if (string.IsNullOrEmpty(capture)) return;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var path = System.IO.Path.GetFullPath($"{capture}-{name}.png");
            Require(image.SavePng(path) == Error.Ok, "saved " + path);
            GD.Print("pad-target capture " + path);
        }
        try
        {
            ResetControllersForSelfTest();
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused, _turnBasedSetting) = (() => clock, true, true, false);
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadLookForCaptures(PadPreferences.Default) }; ConfigureControllers();
            _gameBarForSelfTest = true;
            for (long until = 0; _gameBarPanel is not { Visible: true } && SmokeWaiting(ref until);) await Frames(1);
            if (!string.IsNullOrEmpty(capture) && _hud is not null) _hud.Visible = false;
            if (sized is [var wide, var high]) await HdScreenAsync(_gameBarPanel!, Frames, Require, new(wide, high), HdScreen.Full, System.Environment.GetEnvironmentVariable("ARC_PAD_TARGET_HD") == "1");
            for (long until = 0; _hoverNames is null && SmokeWaiting(ref until);) { await Frames(1); AdoptHoverNames(); }
            if (InventoryOpen) EndInventory();
            var rows = area.Snapshot.Objects.Where(o => o.Scope == AreaScope.Core && o is { WorldX: not null, WorldY: not null } && ((IObjectPressPort)this).Stands(o.Key)).ToArray();
            void Settle()
            {
                CancelTalkApproach("the stage goes on"); CancelInventoryApproach("the stage goes on"); CancelAreaAttack(null);
                if (ConversationOpen) EndConversation();
                if (InventoryOpen) EndInventory();
            }
            void Look() { ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1); }
            // Goes through the targets by the D-pad until this one has its plate.
            async Task<bool> Choose(AreaObjectKey key)
            {
                await Frames(2);
                // frames: each round is one press of the D-pad on its own clock, and a thing the pad never names must end the search
                for (var i = 0; i < 40 && world.Target?.Key != key && world.HasOthers; i++) await Press(JoyButton.DpadRight);
                return world.Target?.Key == key;
            }
            // The first of a kind that the hero can stand beside and that the pad names there.
            async Task<AreaObjectRecord> Find(string what, Func<AreaObjectRecord, bool> fits)
            {
                var tried = 0;
                foreach (var row in rows.Where(fits).Take(12))
                {
                    try { AreaSmokePlace(map, AreaSmokeStandable(map, SmokeChartCellOf(row), 3)); } catch (InvalidOperationException) { continue; }
                    Look(); tried++;
                    if (await Choose(row.Key)) return row;
                    GD.Print($"pad-target {what} {row.Key.SourceIndex} not named: hero {ActorCell()}, thing {SmokeChartCellOf(row)}, plays {_pad.Plays}, top {_pad.Layers.Top.GetType().Name}, {world.WhyForSelfTest(row.Key)}");
                }
                Require(false, $"{what}: one of {rows.Count(fits)} is named by the pad ({tried} tried)");
                throw new InvalidOperationException();
            }
            async Task Named(string what, AreaObjectKey key, string word)
            {
                Require(world.Target is { } target && target.Key == key, $"{what} is the target");
                Require(world.Word == new PadTargetWord(word, true), $"{what}: A says '{world.Word}', wanted '{word}': {_objectPress.WouldDo(key, new(Alt: HeroInCombatMode && combat.Target(session, key)?.Dead == true))}, window open {InventoryOpen}, target {PressedInventoryTarget(key)?.Kind}");
                var texts = Texts().ToArray();
                Require(texts.Contains(word) && (world.Target!.Name.Length == 0 || texts.Any(text => world.Target.Name.StartsWith(text.TrimEnd('…'), StringComparison.Ordinal))), $"{what}: name and word are drawn: {string.Join("|", texts)}");
                Require(world.Target!.Name.Length == 0 || world.Target.Name == HoverIndex()!.Name(key), $"{what}: the name is the one of the game");
                Require(PadRingFault(key) is null && _hoverKey is null, $"{what}: the original's ring marks it, and the pointer names nothing: {PadRingFault(key)}");
                var plate = _pad.Layers.Top.Elements().Where(element => element.Kind is PadElementKind.Label or PadElementKind.Panel).Select(element => element.Box).ToArray();
                var body = world.Target.Body;
                Require(plate.All(box => box.X >= body.Right || box.Right <= body.X || box.Y >= body.Bottom || box.Bottom <= body.Y), $"{what}: the plate does not cover the target");
                await Picture(what.Replace(' ', '-'));
                Require(plate.All(box => world.KeepInView.All(keep => box.X >= keep.Right || box.Right <= keep.X || box.Y >= keep.Bottom || box.Bottom <= keep.Y)),
                    $"{what}: the plate covers neither the hero nor a text over a head: plate {string.Join(" ", plate)}, target {body}, keeps {string.Join(" ", world.KeepInView)}, free {world.Free}");
                done.Add(what);
            }

            // What a frame costs there: the whole, the list of what is near, and the question what A would do.
            void Costs(string where, AreaObjectKey key)
            {
                double Median(Action what)
                {
                    var times = new double[200];
                    for (var i = 0; i < times.Length; i++) { var start = Stopwatch.GetTimestamp(); what(); times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
                    Array.Sort(times);
                    return Math.Round(times[times.Length / 2], 3);
                }
                var (frame, near) = (Median(() => _pad.FollowWorld(.01)), Median(() => world.ReadNearForSelfTest()));
                costs.Add($"{where}: frame {frame} ms, near {near} ms, word {Median(() => _objectPress.WouldDo(key, default))} ms");
            }

            bool Living(AreaObjectRecord o) => o.Type == AreaHoverIndex.NpcType && combat.Target(session, o.Key) is { Dead: false, Follower: false, Build.Combat: not null };
            await Press(JoyButton.Misc1);
            bool Talks(AreaObjectRecord o) => Living(o) && PresentSpeaker(o.Key) is { } speaker && !_conversationHost!.Greeters.Holds(speaker);
            if (menuAlone) { await PadTargetMenuAsync(new(map, Find, Choose, Send, Frames, Press, Picture, Settle, Require), Talks); return; }
            var talker = await Find("talker", Talks);
            await Named("talker", talker.Key, "Talk");
            Costs("talker", talker.Key);
            await PadRingsAsync(talker.Key, rows, async row =>
            {
                try { AreaSmokePlace(map, AreaSmokeStandable(map, SmokeChartCellOf(row), 3)); } catch (InvalidOperationException) { return false; }
                Look();
                return await Choose(row.Key);
            }, Frames, string.IsNullOrEmpty(capture) ? null : Picture, Require);
            done.Add("rings"); talker = await Find("talker", o => o.Key == talker.Key);

            // Another window of the same map takes the scene away and brings a new one: what the player dropped or chose stays so, while another map forgets it.
            await Press(JoyButton.B); await Press(JoyButton.DpadRight);
            Require(world.TargetByHandForSelfTest, "the D-pad chose a target");
            _pad.LeaveMap(windowMove: true); await Frames(2);
            Require(world.Target is not null && world.TargetByHandForSelfTest, "and a window move keeps it");
            Require(await Choose(talker.Key), "the talker is the target again");

            // Coins on the cursor wait for the place they are thrown at: the choice of a target stands there instead of the world's target, and B puts them back.
            Require(HoldItemOnGameCursor(SessionHeroGrid.GoldEntity, "pad-target") is null && _gameCursorItem is not null, "coins are on the cursor");
            await Frames(2);
            Require(_pad._choice.OpenForSelfTest is { For: PadChoiceFor.Throw } && _pad.Layers.Top.Layer.Id == PadPages.Choice, "the coins ask for their place: " + _pad.Layers.Top.Layer.Id);
            await Press(JoyButton.B); await Frames(2);
            Require(_gameCursorItem is null && ShownHeroRunsHost?.TalkRun is null && !ConversationOpen && world.Word.Text == "Talk", "the coins are back and the word too: " + world.Word);

            // B drops the target; it stays dropped until the hero moves, and the D-pad brings one back.
            await Press(JoyButton.B); await Frames(4);
            Require(world.Target is null && _pad.Canvas!.Marks.All(mark => mark.Kind != PadMarkKind.Ring) && _canvas!.AreaRing is null && _canvas.AreaHighlight is null, "B dropped the target");
            // The mouse: nothing of the pad stands there and its pointer works.
            Require(_pad.HidesPointer, "no pointer with the pad");
            await Press(JoyButton.DpadUp);
            Require(_pad.Names is not null, "the names lie over the world when the mouse comes");
            clock += 2.5; await Send(new InputEventMouseMotion { Position = new(400, 300), GlobalPosition = new(400, 300), Relative = new(40, 0) });
            Require(!_pad.HidesPointer && _pad.Canvas is { Visible: false } && world.Target is null, $"with the mouse nothing of the pad is drawn: device {_pad.Controllers.Device}, pointer hidden {_pad.HidesPointer}, canvas {_pad.Canvas?.Visible}, target {world.Target?.Name}");
            Require(_canvas!.AreaRing is null && _canvas.AreaHighlight is null, "and no ring");
            await Press(JoyButton.Misc1);
            Require(_pad.Names is null && _pad.Layers.Top is PadWorldPage && world.Target is null, "the names went with the pad and do not come back with it: " + _pad.Layers.Top.Layer.Id);

            // The stick: he walks toward the talker, faces him and keeps him when it is let go.
            Require(await Choose(talker.Key), "the D-pad brings the talker back");
            await Press(JoyButton.B);
            var origin = ActorCell();
            var before = _pad.Layers.Top.Elements().Count;
            // frames: each round is one try of another of the eight ways, on the stage's own clock
            for (var round = 0; round < 8 && world.Target is null; round++)
            {
                var (hero, there) = (_readyActor!.Destination, _hoverIndex!.Bodies.First(body => body.Identity == talker.Key).Destination);
                // A thing may stand in the straight way: then he goes round it, each round another way.
                var toward = new Vec2(there.X + there.Width / 2d - hero.X - hero.Width / 2d, (there.Y + there.Height - hero.Y - hero.Height));
                var turn = (round + 1) / 2 * (round % 2 == 0 ? 1 : -1) * Math.PI / 4;
                var way = new Vec2((toward.X * Math.Cos(turn) - toward.Y * Math.Sin(turn)) / toward.Length, (toward.X * Math.Sin(turn) + toward.Y * Math.Cos(turn)) / toward.Length);
                for (var i = 0; i < 3; i++) WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(++_areaSmokeTime));
                for (var i = 0; i < 6 && world.Target is null; i++)
                {
                    TickAreaClock(_talkSmokeHostMs += 100);
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(way) }, .1, true, SimulationTime.At(++_areaSmokeTime));
                    if (_stickHeld) Require(((IViewerPadWorldPort)this).HeroMotion == PadHeroMotion.Steered, "the stick steers him");
                    _pad.FollowWorld(.1);
                }
                AreaSmokeFrame();
                Require(((IViewerPadWorldPort)this).HeroMotion == PadHeroMotion.Stands, "as soon as it is let go he stands, also while he ends his step");
                for (var i = 0; i < 12; i++) AreaSmokeFrame();
                Look(); await Frames(1);
                GD.Print($"pad-target stick {way}: from {origin} to {ActorCell()}, faces {_worldActor.State.Facing}, gate open {_worldGate.IsOpen}, held {_stickHeld}, {world.WhyForSelfTest(talker.Key)}");
            }
            Require(before == 0 && world.Target is not null && ActorCell() != origin, "walking brings a target again");
            done.Add("stick");

            // The press of A while the stick is held: the hero goes to the talker, and a stick that is let go does not take that way from him.
            talker = await Find("talker", o => o.Key == talker.Key);
            void Tilt(Vec2 way) { TickAreaClock(_talkSmokeHostMs += 100); WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(way) }, .1, true, SimulationTime.At(++_areaSmokeTime)); }
            for (var i = 0; i < 3; i++) Tilt(default);
            Tilt(new(1, 0));
            Require(_stickHeld, "the stick steers him before the press");
            var pressed = ((IViewerPadWorldPort)this).PressByKey(talker.Key, default);
            Require(pressed == ObjectPressOutcome.Taken && !_stickHeld && ShownHeroRunsHost?.TalkRun is not null, $"the press takes him from the stick: {pressed}, held {_stickHeld}, {_conversationNotice}");
            Tilt(new(1, 0));
            Require(!_stickHeld && (ShownHeroRunsHost?.TalkRun is not null || ConversationOpen), "the stick is silent: " + _conversationNotice);
            Tilt(default);
            Require(ShownHeroRunsHost?.TalkRun is not null || ConversationOpen, "the stick let go leaves him his way: " + _conversationNotice);
            AreaSmokeFramesUntilConversation(400);
            Require(ConversationOpen && _conversationSpeaker?.Row.Key == talker.Key, "and he talks: " + _conversationNotice);
            Settle(); done.Add("press under the stick");

            // Talk.
            talker = await Find("talker", o => o.Key == talker.Key);
            await Press(JoyButton.A);
            Require(ShownHeroRunsHost?.TalkRun is not null || ConversationOpen, "A began the talk: " + _conversationNotice);
            AreaSmokeFramesUntilConversation(400);
            Require(ConversationOpen && _conversationSpeaker?.Row.Key == talker.Key, "his conversation opened: " + _conversationNotice);
            await Frames(2);
            Require(world.Target is null, "in a talk the world has no target");
            Settle(); await Frames(2);

            // In combat mode he is no foe: the question comes first and lets be at A and at B.
            talker = await Find("talker", o => o.Key == talker.Key);
            ToggleCombatMode(); await Frames(2);
            Require(HeroInCombatMode && await Choose(talker.Key), "combat mode, the talker still the target");
            await Named("no foe", talker.Key, "Attack");
            foreach (var answer in new[] { JoyButton.A, JoyButton.B })
            {
                await Press(JoyButton.A);
                Require(_pad.Layers.Top is PadQuestionPage && _pad.Layers.Focus == PadQuestionPage.Second && _attack is null, "the question stands before the attack");
                if (answer == JoyButton.A) await Picture("question");
                // The stick moves the focus and not the hero, also when it is still pushed after the answer.
                var stands = ActorCell();
                void Push(Vec2 way) { TickAreaClock(_talkSmokeHostMs += 100); WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(way) }, .1, true, SimulationTime.At(++_areaSmokeTime)); }
                for (var i = 0; i < 3; i++) Push(default);
                for (var i = 0; i < 4; i++) { Push(new(1, 0)); Require(!_stickHeld, "under the question the stick does not walk the hero"); }
                await Press(answer);
                Require(_pad.Layers.Top is PadWorldPage && _attack is null && world.Target?.Key == talker.Key, $"{answer} lets him be and keeps him the target");
                Push(new(1, 0));
                Require(!_stickHeld && ActorCell() == stands, "a stick that is still pushed walks him only after it was let go");
                Push(default);
            }
            ToggleCombatMode(); Settle();

            // The world as a whole: the target, the HUD and the pages.
            talker = await Find("talker", o => o.Key == talker.Key);
            await PadTouchWorldAsync(talker.Key, Frames, Settle, Require);
            talker = await Find("talker", o => o.Key == talker.Key);
            await PadWorldTogetherAsync(talker.Key, Choose, Send, Frames, Press, Picture, Require);
            done.Add("world and pages"); Settle();

            // The names of everything near.
            await PadNamesAsync(talker.Key, rows, row =>
            {
                try { AreaSmokePlace(map, AreaSmokeStandable(map, SmokeChartCellOf(row), 3)); } catch (InvalidOperationException) { return false; }
                Look(); return true;
            }, Frames, Press, Picture, Require);
            done.Add("names"); Settle();

            // A door: opened, it says so.
            var door = await Find("door", o => portals.TryGet(o.Key, out var portal) && portals.Frame(session, portal) == 0 && portals.Decide(session, portal) == AreaPortalUse.Opened);
            await Named("door", door.Key, "Open");
            Costs("door", door.Key);
            await Press(JoyButton.A);
            _ = portals.TryGet(door.Key, out var opened);
            for (var i = 0; i < 400 && portals.Frame(session, opened!) == 0; i++) AreaSmokeFrame();
            Require(portals.Frame(session, opened!) != 0, "A opened the door: " + _portalNotice);
            await Frames(8);
            if (world.Target?.Key == door.Key) Require(world.Word.Text == "Close", "an open door closes: " + world.Word);
            Settle();

            // A thing on the ground: one of the map, else one the hero drops.
            AreaObjectKey lying;
            bool OnGround(AreaObjectRecord o) => o.Type is >= 5 and <= 14 && AreaInventoryTargetOf(o.Key) is { Kind: AreaInventoryTargetKind.GroundItem };
            if (rows.Any(OnGround)) lying = (await Find("thing on the ground", OnGround)).Key;
            else
            {
                var thing = TechSmokeGive(await TechSmokeDataAsync(), 15100);
                Require(inventory.GridMoveItem(session, thing, _areaKitGridMove) is { } facts
                    && session.DropHeroItem(session.Version, thing, facts, inventory.ItemScripts(session), ItemTriggersNow()) is { Disposition: GameSessionDisposition.Changed, DeclinedBy: null }, "the hero drops the thing");
                SyncAreaInventory(); PublishWorldSelection();
                lying = _groundOnly.SingleOrDefault(pair => pair.Value.Entity == thing).Key;
                Require(await Choose(lying), "the thing on the ground is named by the pad");
            }
            await Named("thing on the ground", lying, "Take");
            await Press(JoyButton.A);
            for (var i = 0; i < 400 && AreaInventoryTargetOf(lying) is not null; i++) AreaSmokeFrame();
            Require(AreaInventoryTargetOf(lying) is null, "A took the thing: " + _inventoryStatus);
            SyncAreaInventory(); PublishWorldSelection(); await Frames(2);

            // A letter on the ground: A held takes and reads it, and its plate says so.
            var letter = await PadGiveWrittenAsync(WrittenSubtype.Note, Require, Frames);
            Require(inventory.GridMoveItem(session, letter, _areaKitGridMove) is { } letterFacts
                && session.DropHeroItem(session.Version, letter, letterFacts, inventory.ItemScripts(session), ItemTriggersNow()) is { Disposition: GameSessionDisposition.Changed, DeclinedBy: null }, "the hero drops the letter");
            SyncAreaInventory(); PublishWorldSelection();
            Require(await Choose(_groundOnly.SingleOrDefault(pair => pair.Value.Entity == letter).Key), "the letter on the ground is named by the pad");
            Require(Texts().Contains("Take, hold: Read") && Texts().Any(text => text.EndsWith(PadTargetPlate.TakeAndRead, StringComparison.Ordinal)), "the prompt and the plate tell of both: " + string.Join(" | ", Texts()));
            if (!string.IsNullOrEmpty(capture)) { await Frames(20); await Picture("paper"); }
            await Send(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true, Device = pad }); await Frames(40); await Send(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = false, Device = pad });
            for (long until = 0; !ReadingOpen && SmokeWaiting(ref until);) { AreaSmokeFrame(); await Frames(1); }
            Require(ReadingOpen && !session.QueryPlacedItems().Any(placed => placed.Entity == letter), "A held took the letter and reads it: " + _inventoryStatus);
            await Press(JoyButton.B); await Frames(4);
            Require(!ReadingOpen && _pad.Layers.Top is PadWorldPage && !_pad.Layers.Top.Elements().Any(element => element.Id == "given"), "after it comes the world, without a plate for what he took himself: " + _pad.Layers.Top.Layer.Id);
            SyncAreaInventory(); PublishWorldSelection(); await Frames(2);
            Require(world.Target?.Key != lying, "what was taken is no target any more");
            Settle();

            // A body: searched in combat mode and out of it.
            var victim = await Find("victim", o => Living(o) && o.Key != talker.Key);
            var target = combat.Target(session, victim.Key)!;
            Require(session.Kill(session.Version, target.Build.Combat!.Target).Outcome is not null, "somebody is killed");
            PublishWorldSelection();
            foreach (var fighting in new[] { true, false })
            {
                if (HeroInCombatMode != fighting) ToggleCombatMode();
                Require(await Choose(victim.Key), "the body is named by the pad");
                await Named(fighting ? "body in combat mode" : "body", victim.Key, "Search");
                Costs("body", victim.Key);
                await Press(JoyButton.A);
                Require(ShownHeroRunsHost?.UseRun is not null || InventoryOpen, $"A began the search, combat mode {fighting}: {_inventoryStatus}");
                Settle(); await Frames(2);
            }

            GD.Print("native-smoke pad-target PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Done = done, Costs = costs }));
        }
        finally
        {
            _gameBarForSelfTest = bars;
            if (_hud is not null) _hud.Visible = palette;
            if (sized is not null && _gameBarPanel is { } panel) await RestoreHdScreenAsync(panel, Frames, settings, suspended, mode, aspect, content, factor);
            CancelAreaAttack(null);
            if (HeroInCombatMode) ToggleCombatMode();
            if (ConversationOpen) EndConversation();
            if (InventoryOpen) EndInventory();
            _pad.LeaveMap(windowMove: false);
            _turnBasedSetting = turnBased; _aiForSmoke = ai; RetireAiHost(); _aiHostStamp = null;
            _gameSettings = settings;
            ReleaseSimulatedPadForSelfTest(); ResetControllersForSelfTest(); _worldFocusSimulationForSelfTest = simulated; _worldFocused = focused; RestoreWorldTestTime(testTime);
            await Frames(1);
        }
    }
}
