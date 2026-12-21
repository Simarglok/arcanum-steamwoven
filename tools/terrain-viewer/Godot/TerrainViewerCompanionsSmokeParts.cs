using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerCompanions.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // Native observation (ARC-WORLD-016) on the exterior: Virgil joins through his own dialog and the session party
    // port, then follows the PC to within 2 cells through the frames, is drawn on his new cell, waits when told to, and
    // his cell is session state. Frames run on simulated focus and test time, as the transition smoke does. Runs last
    // of the area stages, so the others see Virgil at T0.
    private async Task RunAreaFollowSmokeAsync()
    {
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        try
        {
            // A failed check prints its detail, then throws a closed code the smoke runner reports.
            static void Require(bool value, string why)
            {
                if (value) return;
                GD.Print("ARC-WORLD-016 follow smoke FAIL: " + why);
                throw new InvalidOperationException("AREA_FOLLOW_SMOKE_FAILED");
            }
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            Require(_areaTransitions?.CurrentMap == 1 && !InCave, "the exterior is published");
            var map = _areaTransitions!.Current;
            var host = _conversationHost!;
            var speaker = host.Speakers.Single(s => AreaCompanionRoster.For(s) is not null);
            var origin = map.Chart.ToChart(new(speaker.WorldX, speaker.WorldY));
            // Stand next to Virgil and talk: the first Direct replies walk his join (JO through the session party).
            AreaSmokePlace(map, AreaSmokeStandable(map, origin, 2));
            var companion = _areaCompanions!.Companions.Single();
            Require(companion.Standing == CompanionStanding.Free && companion.Grid.State.CommittedCell == origin, "Virgil starts free on his T0 cell");
            BeginConversation(speaker);
            var conversation = _conversationPanel!.Conversation ?? throw new InvalidOperationException("ARC-WORLD-016 follow smoke: no conversation");
            for (var i = 0; i < 64 && conversation.Phase == Arcanum.Scripting.Dialog.DialogConversationPhase.AwaitingSelection; i++)
            {
                var option = conversation.Options.FirstOrDefault(o => o.Block is null && o.Transition == Arcanum.Scripting.Dialog.DialogOptionTransition.Direct)
                    ?? conversation.Options.First(o => o.Block is null);
                conversation.Select(option.Token);
            }
            EndConversation();
            Require(_areaSession!.QueryCompanion(companion.Entity).Standing == CompanionStanding.Following, "the dialog joined him through the session: " + conversation.Phase);

            // ARC-WORLD-045: a negative reaction change by his leader arms his loyalty marks (his join dialog's AL may have armed the
            // alignment marks too); standing near the PC without a follow goal, his next AI tick runs the loyalty step, which clears
            // them all (his AI row warns at no reaction above −980).
            const CompanionLoyalty reactionMarks = CompanionLoyalty.CheckLeader | CompanionLoyalty.TestReaction;
            var state = host.State; var reactionBefore = state.Reaction(speaker.Index);
            var dropped = _areaSession.AdjustReaction(_areaSession.Version, companion.Entity, state.NpcFacts(), state.PcFacts, -5);
            Require(dropped.Disposition == GameSessionDisposition.Changed && (_areaSession.QueryCompanion(companion.Entity).Loyalty & reactionMarks) == reactionMarks,
                $"a leader's reaction drop arms him: {dropped.Disposition} {dropped.Failure} {_areaSession.QueryCompanion(companion.Entity)}");
            for (var i = 0; i < 8 && _areaSession.QueryCompanion(companion.Entity).Loyalty != CompanionLoyalty.None; i++) AreaSmokeFrame();
            Require(_areaSession.QueryCompanion(companion.Entity) is { Loyalty: CompanionLoyalty.None, Standing: CompanionStanding.Following } && !companion.FollowGoal,
                "the loyalty step ran on his AI tick and cleared his marks: " + _areaSession.QueryCompanion(companion.Entity));

            // The PC 12 cells away: frames bring Virgil within 2, settled, and draw him there.
            var far = AreaSmokeStandable(map, origin with { X = origin.X + 12 }, 3);
            AreaSmokePlace(map, far);
            companion = _areaCompanions!.Companions.Single();
            // The placement frames already run: rebound following from his T0 cell, he has started toward the PC.
            Require(companion.Standing == CompanionStanding.Following && companion.Grid.State.CommittedCell.X >= origin.X, "rebound following: " + group());
            var pc = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            for (var i = 0; i < 400 && (companion.Grid.State.Phase != MovementPhase.Settled
                || FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, pc) > FollowDistanceRules.Range); i++) AreaSmokeFrame();
            var cell = companion.Grid.State.CommittedCell;
            var plans = companion.Follow.Route.PlannedSegments;
            Require(FollowDistanceRules.Distance(cell, pc) <= FollowDistanceRules.Range && companion.Grid.State.Phase == MovementPhase.Settled,
                $"Virgil followed within 2: {cell} vs PC {pc}; {group()}");
            // ARC-WORLD-045 (decision D5): his follow goal lives on after he arrived, so the loyalty step does not run; the reaction
            // goes back to what it was before the check.
            Require(companion.FollowGoal && _areaSession.AdjustReaction(_areaSession.Version, companion.Entity, state.NpcFacts(), state.PcFacts, -5).Disposition
                == GameSessionDisposition.Changed, "armed again while his follow goal lives");
            for (var i = 0; i < 8; i++) AreaSmokeFrame();
            Require(_areaSession.QueryCompanion(companion.Entity).Loyalty == reactionMarks,
                "no loyalty step while his follow goal lives: " + _areaSession.QueryCompanion(companion.Entity));
            Require(_areaSession.SetReaction(_areaSession.Version, companion.Entity, state.NpcFacts(), state.PcFacts, reactionBefore).Disposition != GameSessionDisposition.Rejected
                && state.Reaction(speaker.Index) == reactionBefore, "his reaction restored");
            // Frame the PC (an earlier stage may have left the camera elsewhere), then observe the drawn submission.
            _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
            PublishWorldSelection();
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            var world = map.Chart.ToWorld(cell);
            Require(_canvas!.AreaVisibleCommands.Any(c => c.Identity == companion.Key && c.MapX == world.X && c.MapY == world.Y)
                && !_canvas.AreaVisibleCommands.Any(c => c.Identity == companion.Key && c.MapX == speaker.WorldX && c.MapY == speaker.WorldY),
                "his body is drawn on his new cell only: expected " + world + " drawn " + string.Join(",", _canvas.AreaVisibleCommands
                    .Where(c => c.Identity == companion.Key).Select(c => $"({c.MapX},{c.MapY}) dest {c.Destination.X},{c.Destination.Y}"))
                    + $" moving {AreaCompanionCommands()?.Count ?? -1} map {_areaCompanions?.Map.RuntimeMap} ready {_readyArea?.Snapshot.RuntimeMap} visible {_canvas.AreaVisibleCount}");
            // He is picked where he is drawn: the hover names him and a left click there talks (his follower entry).
            var drawn = _canvas.AreaVisibleCommands.First(c => c.Identity == companion.Key);
            var point = PickedScreenPoint(drawn);
            Require(point is not null, "the pick finds him on an opaque pixel of his drawn body");
            AreaSmokeClick(point!.Value);
            AreaSmokeFramesUntilConversation(); Require(ConversationOpen, "a click on his drawn body talks: " + _conversationNotice);
            EndConversation();
            var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_FOLLOW_CAPTURE");
            if (!string.IsNullOrWhiteSpace(capture))
            {
                using var image = GetViewport().GetTexture().GetImage();
                if (image.SavePng(capture) != Error.Ok) throw new InvalidOperationException("ARC-WORLD-016 follow smoke: capture failed");
            }
            // His cell is session state, and talking now uses where he stands.
            Require(RecordAreaCompanions("smoke"), "placement recorded");
            Require(_areaSession.QueryMapChange(new(1), AreaCompanionPlacement.Key(companion.Entity)) is { } value
                && AreaCompanionPlacement.Decode(value)?.World == new CellCoord((int)world.X, (int)world.Y), "the session holds his cell");
            Require(host.Nearest(map.Chart.ToWorld(pc).X, map.Chart.ToWorld(pc).Y, SpeakerCell) == speaker, "within talk reach where he stands");

            // ARC-WORLD-111: the PC 10 cells farther from his T0 cell (later stages need him away from it); on 50 ms frames (a whole-second frame ends each of his steps on a cell
            // centre) his run and walk after the PC are drawn with his own move cycle, never his T0 frame slid along. A pause is a
            // frame he stands before arriving.
            var walkFrames = new HashSet<AreaFrameKey>(); var walkingFrames = 0; var t0Frames = 0; var pauses = 0;
            var back = AreaSmokeStandable(map, origin with { X = origin.X + 22 }, 3);
            _areaSmokeTime = 0; _worldTestTime = SimulationTime.At(0);
            ConfigureAreaActor(map, back, NeighborDirection.XPlus);
            companion = _areaCompanions!.Companions.Single();
            var pcBack = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            Require(FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, pcBack) > FollowDistanceRules.Range + 2, "the PC stands away from him again");
            var fine = 0;
            for (var i = 1; i <= 2000 && (walkingFrames == 0 || companion.Grid.State.Phase != MovementPhase.Settled
                || FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, pcBack) > FollowDistanceRules.Range); i++)
            {
                fine = i;
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(i, 20));
                if (companion.Grid.State.Action == MovementAction.Idle)
                {
                    if (walkingFrames > 0 && FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, pcBack) > FollowDistanceRules.Range) pauses++;
                    continue;
                }
                if (AreaCompanionCommands()?.FirstOrDefault(c => c.Identity == companion.Key) is not { } walking) continue;
                walkingFrames++;
                if (walking.Frame.Policy == AreaBodyMoveArt.Policy) walkFrames.Add(walking.Frame); else t0Frames++;
            }
            _areaSmokeTime = fine / 20 + 1;
            Require(walkingFrames > 0 && t0Frames == 0 && walkFrames.Count >= 3,
                $"his walk is drawn with his move cycle: {walkFrames.Count} distinct frames over {walkingFrames} walking frames, {t0Frames} with his T0 frame, {pauses} pauses; "
                + string.Join(", ", _bodyMoves.Values.Select(m => $"{m.Status} {m.Detail}")));
            var stood = AreaCompanionCommands()?.FirstOrDefault(c => c.Identity == companion.Key);
            // Turned, he stands on frame 0 of his stand ART; facing as at T0, on his T0 frame.
            Require(stood is not null && (stood.Frame.Policy != AreaBodyMoveArt.Policy || stood.Frame.Frame == 0),
                $"he stands when he arrives: {stood?.Frame.Policy} frame {stood?.Frame.Frame}");
            GD.Print("ARC-WORLD-111 native-smoke follower walk PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Script = speaker.ScriptId, WalkingFrames = walkingFrames, DistinctFrames = walkFrames.Count, Pauses = pauses,
                Stood = stood!.Frame.Policy == AreaBodyMoveArt.Policy ? "stand ART" : "T0 frame",
                Moves = _bodyMoves.Values.Select(m => m.Detail).ToArray(), Parity = "NOT_VERIFIED" }));

            // ARC-WORLD-046: F4 (spread out) through the keyboard path sets his spread flag and steps him away from the PC; F3 (stay
            // close) clears it, and from beyond 4 cells he closes to 2 again. Then the portrait menu's wait makes him wait (his wait
            // index 6 schedules no wait timer, ARC-WORLD-045).
            void Press(Key key)
            {
                GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
                GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
            }
            long Apart() => FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
            void SettleOrder() { for (var i = 0; i < 120 && (companion.Follow.Ordered || companion.Grid.State.Phase != MovementPhase.Settled); i++) AreaSmokeFrame(); }
            GetViewport().GuiReleaseFocus();
            // The original sends on key up: the press alone arms F4 and sends nothing.
            GetViewport().PushInput(new InputEventKey { Keycode = Key.F4, PhysicalKeycode = Key.F4, Pressed = true });
            Require(!_areaSession.QueryCompanion(companion.Entity).SpreadOut, "F4's press alone sent nothing");
            GetViewport().PushInput(new InputEventKey { Keycode = Key.F4, PhysicalKeycode = Key.F4, Pressed = false });
            Require(_areaSession.QueryCompanion(companion.Entity).SpreadOut, "F4 spread him out: " + _companionNotice);
            // ARC-SCRIPT-1421 (OL8, CF4): with the map's AI host the newly set flag also starts goal 69 (0x436960); without one the project's step above stands in.
            if (AreaAiHostNow() is not null)
                Require(_areaSession.QueryGoals().RunsOf(companion.Entity).Any(run => run.Bottom.Goal == GoalType.SpreadOut), "F4 started goal 69 on him: " + _companionNotice);
            SettleOrder();
            var spread = Apart();
            for (var i = 0; i < 8; i++) AreaSmokeFrame();
            Require(Apart() == spread, $"spread out he holds at {spread} (start distance 7): {group()}");
            Press(Key.F3);
            Require(!_areaSession.QueryCompanion(companion.Entity).SpreadOut, "F3 called him close: " + _companionNotice);
            for (var i = 0; i < 120 && spread > FollowDistanceRules.StartDistance
                && (Apart() > FollowDistanceRules.Range || companion.Grid.State.Phase != MovementPhase.Settled); i++) AreaSmokeFrame();
            var close = Apart();
            Require(spread > FollowDistanceRules.StartDistance ? close <= FollowDistanceRules.Range : close == spread,
                $"staying close he came back from {spread} to {close}: {group()}");
            Require(_followerPortraits?.EntitiesForSelfTest.Contains(companion.Entity) == true, "his portrait is shown");
            // The production path with mouse presses: his portrait button opens the order menu, which must not take the world
            // window's focus (an embedded popup did, also without OS focus: that stops the PC's route and refuses the choice), and
            // its wait button chooses it. The GUI takes both presses: no world click and no PC move.
            var focusExits = _worldFocusExitSignals; var windowFocused = GetWindow().HasFocus();
            var lastClick = _worldRouteClick; var pcCell = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            async Task ClickAsync(Vector2? at, string what, MouseButton button = MouseButton.Left)
            {
                Require(at is not null, what + " is shown");
                foreach (var down in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = down, Position = at!.Value, GlobalPosition = at.Value });
                for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            // ARC-UI-1736 (FP5): the show/hide button hides the frames and shows them again; one follower has no arrows (they stand from seven).
            Require(_followerPortraits!.PanelForSelfTest() is { Shown: true, Count: 1, ToggleArt: 501, UpArt: null, DownArt: null }, "the panel is shown with the hide button and no arrows: " + _followerPortraits!.PanelForSelfTest());
            // ARC-UI-1785 (FP1, SZ11): the three buttons stand at the bars-drawn places (y 428; the arrows 415) while the bars show and at y 587 (arrows 574) with the bars hidden; the layout
            // follows the bars at once and the frame is where it was.
            Require(_gameBarPanel is not null, "the interface bars exist for the hidden-interface layout step");
            if (_gameBarPanel is { } barPanel)
            {
                var wasVisible = barPanel.Visible;
                var frameAt = _followerPortraits!.FrameForSelfTest(companion.Entity)!.Value.Rect.Position;
                foreach (var barsOn in new[] { true, false })
                {
                    barPanel.Visible = barsOn;
                    var toggleRect = _followerPortraits!.ButtonRectForSelfTest("toggle");
                    var wanted = AreaFollowerPanelRules.ToggleRectFor(barsOn);
                    Require(AreaGameBarPanel.BottomInset > 0 == barsOn, $"the bars' inset follows their visibility ({barsOn})");
                    var heightUnits = GetViewport().GetVisibleRect().Size.Y / _followerPortraits!.ScaleForSelfTest();
                    Require(toggleRect is { } rect && Math.Abs(rect.Position.Y - AreaFollowerPanelRules.AnchoredY(wanted.Y, heightUnits)) < 0.01f && wanted.Y == (barsOn ? 428 : 587) && (int)rect.Position.X == wanted.X, $"the show/hide button stands {(barsOn ? 172 : 13)} units above the bottom with the bars {(barsOn ? "drawn" : "hidden")}: {toggleRect}");
                    Require(_followerPortraits!.FrameForSelfTest(companion.Entity)!.Value.Rect.Position == frameAt, "the portrait frame does not move with the layout");
                }
                barPanel.Visible = wasVisible;
            }
            // ARC-UI-1817: with ARC_AREA_WINDOW_ART (the shared opt-in part of the window smokes) the panel's frames are checked in the window-art mode under test (the pack's frames or the Legacy art): the portrait frame (503), the hide
            // button (501) and the order menu's art (826), whose frame is painted whether or not the menu is open. The scroll arrows (506-509) stand from seven followers, so the renderer's own tests cover them.
            if (WindowArtSmokeRequested)
            {
                var panel = _followerPortraits;
                int[] arts = [AreaFollowerFrameLayout.FrameArt, AreaFollowerPanelRules.ShownArt, AreaFollowerPanelRules.MenuArt];
                await WindowArtSmokeAsync("followers", () => arts.Select(art => panel!.TextureForSelfTest(art)
                    ?? throw new InvalidOperationException($"ARC-UI-1817 follower panel art smoke: art {art} is no interface texture")).ToArray(),
                    arts, panel!.DeviceScale, () => panel!.Visible && panel.EntitiesForSelfTest.Count > 0, new Vector2I(1600, 1200)); // the bars' whole factor steps to 2 only from 1200 high
            }
            await ClickAsync(_followerPortraits!.ButtonCentreForSelfTest("toggle"), "the hide button");
            Require(_followerPortraits!.PanelForSelfTest() is { Shown: false, ToggleArt: 502 } && _followerPortraits!.EntitiesForSelfTest.Count == 0 && _followerPortraits.RightEdge == 0,
                "hiding removed the frame and set the show art: " + _followerPortraits!.PanelForSelfTest());
            Require(ReferenceEquals(_worldRouteClick, lastClick), "the GUI took the hide press");
            await ClickAsync(_followerPortraits!.ButtonCentreForSelfTest("toggle"), "the show button");
            Require(_followerPortraits!.PanelForSelfTest() is { Shown: true, ToggleArt: 501 } && _followerPortraits!.EntitiesForSelfTest.Contains(companion.Entity), "showing brought the frame back");
            // ARC-UI-1994: a modal window covers the frames (the HUD starts at the window's left edge) and its close brings them back with the HUD right of them again.
            Require(_hud is not null && _hud.LeftInsetForSelfTest() > 0 && Math.Abs(_hud.LeftInsetForSelfTest() - _followerPortraits!.RightEdge) < 0.5f, $"the HUD starts right of the frames: inset {_hud?.LeftInsetForSelfTest()} edge {_followerPortraits!.RightEdge}");
            OpenInventory();
            Require(AnyWindowOpen, "the inventory window opened for the HUD inset step");
            for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            RefreshFollowerPortraits();
            Require(_hud!.LeftInsetForSelfTest() == 0, "a modal window covering the frames took the HUD inset back to 0: " + _hud!.LeftInsetForSelfTest());
            EndInventory();
            for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            RefreshFollowerPortraits();
            Require(!AnyWindowOpen && _followerPortraits.RightEdge > 0 && Math.Abs(_hud!.LeftInsetForSelfTest() - _followerPortraits.RightEdge) < 0.5f,
                $"the modal's close put the HUD right of the frames again: inset {_hud!.LeftInsetForSelfTest()} edge {_followerPortraits.RightEdge}");
            // ARC-DEV-280 (B33): the original opens the menu on the right button's release over the portrait.
            await ClickAsync(_followerPortraits!.PortraitCentreForSelfTest(companion.Entity), "his portrait button", MouseButton.Right);
            Require(_followerPortraits.MenuShown, "a right click on his portrait opened the order menu");
            Require(_worldFocusExitSignals == focusExits && GetWindow().HasFocus() == windowFocused,
                $"the order menu kept the world window's focus (exits {focusExits}->{_worldFocusExitSignals}, focused {windowFocused}->{GetWindow().HasFocus()})");
            // ARC-UI-1736 (FP7, FP8): the menu stands at the frame's right edge and top, with the original's eight rows 18 pixels apart.
            var openMenu = _followerPortraits.MenuForSelfTest();
            var factor = _followerPortraits.ScaleForSelfTest();
            var frameTop = _followerPortraits.PortraitCentreForSelfTest(companion.Entity)!.Value.Y - AreaFollowerFrameLayout.Height * factor / 2;
            Require(openMenu is { Rows: 8 } && Math.Abs(openMenu.Value.Rect.Position.Y - frameTop) < 2,
                $"the menu has eight rows at the frame's top ({frameTop}): {openMenu}");
            var walkAt = _followerPortraits.MenuItemCentreForSelfTest(FollowerMenuItem.Walk)!.Value; var sheetAt = _followerPortraits.MenuItemCentreForSelfTest(FollowerMenuItem.CharacterSheet)!.Value;
            Require(Math.Abs(sheetAt.Y - walkAt.Y - 18 * 7 * factor) < 2, $"the rows stand 18 pixels apart: walk {walkAt} sheet {sheetAt} at factor {factor}");
            Require(_followerPortraits.MenuRowStateForSelfTest(FollowerMenuItem.Wait) == FollowerMenuRowState.Normal
                && _followerPortraits.MenuRowStateForSelfTest(FollowerMenuItem.CharacterSheet) == FollowerMenuRowState.Normal, "Wait and the sheet are normal for a follower in his mind");
            await ClickAsync(_followerPortraits.MenuItemCentreForSelfTest(FollowerMenuItem.Wait), "the menu's wait button");
            Require(!_followerPortraits.MenuShown && _worldFocusExitSignals == focusExits, "choosing closed the menu, still without a focus change");
            Require(ReferenceEquals(_worldRouteClick, lastClick) && ((AreaGridSession)_worldActor.Session!).State.CommittedCell == pcCell,
                $"the GUI took both presses (last world click '{_worldRouteClick}', was '{lastClick}')");
            Require(_areaSession.QueryCompanion(companion.Entity).Standing == CompanionStanding.Waiting && _areaSession.QueryWaitTimer(companion.Entity) is null,
                "the portrait's wait made him wait, with no wait timer: " + _companionNotice);
            Require(_followerPortraits?.EntitiesForSelfTest.Contains(companion.Entity) == false, "a waiting follower has no portrait (OL16)");
            cell = companion.Grid.State.CommittedCell;
            Require(RecordAreaCompanions("smoke orders"), "placement recorded after the orders");
            GD.Print("ARC-WORLD-046 native-smoke orders PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Script = speaker.ScriptId, SpreadDistance = spread, CloseDistance = close, Waited = true, WaitTimer = "none (index 6)",
                Menu = new { Path = "mouse: portrait button (right click), inline menu, wait button", WindowFocused = windowFocused, FocusExits = _worldFocusExitSignals - focusExits },
                Parity = "NOT_VERIFIED" }));

            // Waiting: the PC goes back to where Virgil started; he stays on his recorded cell.
            AreaSmokePlace(map, AreaSmokeStandable(map, origin, 2));
            companion = _areaCompanions!.Companions.Single();
            Require(companion.Grid.State.CommittedCell == cell && companion.Standing == CompanionStanding.Waiting, "rebound waiting on his recorded cell: " + group());
            var revision = _areaSession.Version.Revision;
            for (var i = 0; i < 40; i++) AreaSmokeFrame();
            Require(companion.Grid.State.CommittedCell == cell && companion.Standing == CompanionStanding.Waiting
                && FollowDistanceRules.Distance(cell, ((AreaGridSession)_worldActor.Session!).State.CommittedCell) > FollowDistanceRules.StartDistance,
                "a waiting Virgil stays although the PC is farther than 4");
            GD.Print("ARC-WORLD-045 native-smoke loyalty PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Script = speaker.ScriptId, StepClearedMarks = true, GoalGated = true, WaitTimer = "none (index 6)", Parity = "NOT_VERIFIED" }));
            // ARC-WORLD-067: the HUD names the PC side of the party rules; ARC-WORLD-075: a wiring check that out of combat mode his walk
            // passes critters (the walk through a critter itself is covered by the Core tests).
            RefreshAreaStatus();
            var side = _areaSession.QueryHero() is null ? "PC side: diagnostic profile" : "PC side: hero (";
            Require(_hud!.Text.Contains(side, StringComparison.Ordinal), $"the HUD names the PC side ('{side}')");
            Require(companion.PassesCritters && !_areaSession.QueryCombatMode(SessionCombatant.Critter(companion.Entity)),
                "out of combat mode Virgil's walk is set to pass critters");
            GD.Print("ARC-WORLD-075 native-smoke companion pass PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Script = speaker.ScriptId, PassesCritters = "wired", PcSide = PartySideLabel(), Parity = "NOT_VERIFIED" }));
            // ARC-RENDER-4174: the hero takes his body armour; his drawn body shows the art he wears now, also after a quick save and load.
            GD.Print($"ARC-RENDER-4174 follow {await WornCompanionStepAsync(_areaSession, companion.Entity, Require)}");
            GD.Print("ARC-WORLD-016 native-smoke follow PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Origin = new { speaker.WorldX, speaker.WorldY }, Pc = map.Chart.ToWorld(pc), Followed = world, Distance = FollowDistanceRules.Distance(cell, pc),
                Plans = plans, Session = revision, Parity = "NOT_VERIFIED" }));
            string group() => _areaCompanions?.Status() ?? "none";
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    // Native observation (ARC-WORLD-017), after the follow stage (Virgil waits on the exterior): following again, he goes
    // with the PC through the entrance onto the arrival cell, steps off it, is drawn and lit there and talks when clicked;
    // told to wait in the cave he stays there while the PC leaves, and the exterior has no T0 Virgil meanwhile; following
    // again he comes back out with the PC. Every transfer goes through the production use click (UseNextToTriggerAsync).
    private async Task RunAreaCompanionCaveSmokeAsync()
    {
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        try
        {
            static void Require(bool value, string why)
            {
                if (value) return;
                GD.Print("ARC-WORLD-017 cave smoke FAIL: " + why);
                throw new InvalidOperationException("AREA_COMPANION_CAVE_SMOKE_FAILED");
            }
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            Require(_areaTransitions?.CurrentMap == 1 && !InCave && _areaCompanions is { Companions.Count: 1 }, "the exterior with Virgil is published");
            var session = _areaSession!;
            var template = _companionTemplates.Single();
            var key = template.Key; var entity = template.Entity;
            var facts = AreaCompanionRoster.Facts(template.Facts, 0, 50, hero: session.QueryHeroPartySide());
            Require(session.UnwaitParty(session.Version, entity, facts, false).Disposition == GameSessionDisposition.Changed, "unwait on the exterior");
            string group() => _areaCompanions?.Status() ?? "none";
            AreaCompanion Virgil() => _areaCompanions!.Companions.Single();
            CellCoord Pc() => ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            void Settle()
            {
                for (var i = 0; i < 80 && (Virgil().Grid.State.Phase != MovementPhase.Settled || Virgil().Grid.State.CommittedCell == Pc()); i++) AreaSmokeFrame();
            }
            async Task<bool> Drawn(Arcanum.Data.Traversal.AreaStepCell? at)
            {
                PublishWorldSelection();
                for (var frame = 0; frame < 3; frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
                return _canvas!.AreaVisibleCommands.Any(c => c.Identity == key && (at is null || (c.MapX == at.Value.X && c.MapY == at.Value.Y)));
            }

            // In: he goes with the PC onto the arrival cell, then steps off it.
            var inbound = await UseNextToTriggerAsync(79);
            var caveMap = _areaTransitions!.Current;
            var arrival = caveMap.Chart.Spawn;
            Require(InCave && _areaCompanions is { Companions.Count: 1 } && Virgil().Template.Home.RuntimeMap == 1, "Virgil came into the cave: " + group());
            Require(AreaCompanionPlacement.Where(session, template.Home, entity) is { Map.RuntimeMap: 79, Placement: { } placed }
                && caveMap.Chart.ToChart(new(placed.World.X, placed.World.Y)) == arrival, "the session puts him on the cave arrival cell");
            Settle();
            var caveCell = Virgil().Grid.State.CommittedCell;
            Require(FollowDistanceRules.Distance(caveCell, Pc()) == 1 && Virgil().Grid.State.Phase == MovementPhase.Settled, "he stepped off the shared cell: " + group());
            var caveWorld = caveMap.Chart.ToWorld(caveCell);
            _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
            Require(await Drawn(caveWorld), "he is drawn on his cave cell: " + string.Join(",", _canvas!.AreaVisibleCommands.Where(c => c.Identity == key).Select(c => $"({c.MapX},{c.MapY})")));
            var drawn = _canvas.AreaVisibleCommands.First(c => c.Identity == key);
            var point = PickedScreenPoint(drawn);
            Require(point is not null, "the pick finds him in the cave");
            var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_CAVE_FOLLOW_CAPTURE");
            if (!string.IsNullOrWhiteSpace(capture))
            {
                using var image = GetViewport().GetTexture().GetImage();
                if (image.SavePng(capture) != Error.Ok) throw new InvalidOperationException("ARC-WORLD-017 cave smoke: capture failed");
            }
            AreaSmokeClick(point!.Value);
            AreaSmokeFramesUntilConversation(); Require(ConversationOpen, "a click on him in the cave talks: " + _conversationNotice);
            EndConversation();

            // Waiting in the cave: the PC leaves alone; he stays, and the exterior has no T0 Virgil.
            Require(session.WaitParty(session.Version, entity, AreaCompanionRoster.WaitFacts(template.Facts, session.QueryHeroPartySide())).Disposition == GameSessionDisposition.Changed
                && session.QueryWaitTimer(entity) is null, "wait in the cave, with no wait timer");
            // The smoke stands the PC next to the exit with a fresh session, which rebuilds the group from the session: his
            // cell is recorded first, as F7 or leaving the map would.
            Require(RecordAreaCompanions("smoke"), "placement recorded");
            await UseNextToTriggerAsync(1);
            Require(AreaCompanionPlacement.Where(session, template.Home, entity) is { Map.RuntimeMap: 79, Placement: { } stayed }
                && stayed.World == new CellCoord((int)caveWorld.X, (int)caveWorld.Y), "a waiting Virgil stays on his cave cell");
            Require(_areaCompanions is { Companions.Count: 0 } && _areaCompanions.Absent.Contains(key), "absent from the exterior: " + group());
            var t0 = template.Commands.First();
            _camera.ResetWorld(new GamepadLab.Core.Vec2(t0.Destination.X + t0.Destination.Width / 2d, t0.Destination.Y + t0.Destination.Height / 2d), WorldViewport, 1);
            Require(!await Drawn(null), "his T0 body is not drawn while he is away");
            Require(_conversationHost!.Nearest(template.Speaker.WorldX, template.Speaker.WorldY, SpeakerCell, SpeakerPresent) is null, "nobody to talk to on his T0 cell");
            Require(_areaCompanions!.OccupancyForPc().Moved.Contains(key), "his T0 record does not block");

            // Back in: he waits where he stood; following again, he comes out with the PC.
            await UseNextToTriggerAsync(79);
            Require(_areaCompanions is { Companions.Count: 1 } && Virgil().Grid.State.CommittedCell == caveCell && Virgil().Standing == CompanionStanding.Waiting,
                "he waited in the cave: " + group());
            Require(session.UnwaitParty(session.Version, entity, facts, false).Disposition == GameSessionDisposition.Changed, "unwait in the cave");
            var outbound = await UseNextToTriggerAsync(1);
            Require(_areaCompanions is { Companions.Count: 1, Absent.Count: 0 } && session.QueryMapChange(template.Home, AreaCompanionPlacement.MapKey(entity)) is null,
                "he came back out: " + group());
            Require(Virgil().Grid.State.CommittedCell == Pc(), "on the PC's arrival cell");
            Settle();
            var home = Virgil().Grid.State.CommittedCell;
            _camera.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
            var homeWorld = _areaTransitions!.Current.Chart.ToWorld(home);
            Require(FollowDistanceRules.Distance(home, Pc()) == 1 && await Drawn(homeWorld), "drawn next to the PC outside: " + group());
            GD.Print("ARC-WORLD-017 native-smoke cave PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Inbound = inbound, CaveArrival = caveMap.Chart.ToWorld(arrival), Cave = caveWorld, Outbound = outbound, Outside = homeWorld,
                Session = session.Version.Revision, Parity = "NOT_VERIFIED" }));
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    /// <summary>A screen point outside the HUD where <paramref name="command"/> draws an opaque pixel and the production
    /// pick answers its object, or null.</summary>
    private Vector2? PickedScreenPoint(AreaDrawCommand command)
    {
        var transform = AreaDrawItem.RasterTransform(GetViewport()); var size = GetViewport().GetVisibleRect().Size;
        var hud = _hud!.Rect;
        for (var y = 0; y < (int)size.Y; y += 2)
        for (var x = 0; x < (int)size.X; x += 2)
        {
            var point = new Vector2(x + .5f, y + .5f);
            if (!hud.HasPoint(point) && AreaAlphaAt(command, AreaFrames(), transform, x, y) != 0 && AreaObjectAtScreen(point) == command.Identity) return point;
        }
        return null;
    }

    /// <summary>A cell within <paramref name="range"/> of <paramref name="center"/> the PC can stand on (see <c>ApproachCell</c>).</summary>
    private CellCoord AreaSmokeStandable(AreaMapRuntime map, CellCoord center, int range)
    {
        var world = map.Chart.ToWorld(center);
        var probe = new AreaGridSession(map.Steps, SimulationTime.At(0), chart: map.Chart, start: map.Chart.Spawn);
        return ApproachCell(probe, world.X, world.Y, range) ?? throw new InvalidOperationException("ARC-WORLD-016 follow smoke: no standable cell near " + center);
    }
}
