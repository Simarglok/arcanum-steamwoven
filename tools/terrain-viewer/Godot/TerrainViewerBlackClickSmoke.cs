using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// A window narrower than 4:3: a click on the black above and below the picture presses nothing in every look, with the bars and without them. The hero does not answer it, no strip button is held, an open window
    /// stays, an item on the cursor stays there, also when a drag from the picture ends on the black, and nothing of the world is under the pointer. A right press on the strip itself closes the window as before.
    /// HD at full width without the bars has no black: there the world above the strips' screen counts as no strip. (ARC-UI-6566)
    /// </summary>
    private async Task CheckBlackAboveAndBelowAsync(AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        var wrong = new List<string>();
        foreach (var size in new[] { new Vector2I(1000, 900), new Vector2I(800, 1000) })
            foreach (var (look, screen, hd) in new[] { ("original", HdScreen.Full, false), ("4:3", HdScreen.Original, true), ("full", HdScreen.Full, true) })
            {
                await HdScreenAsync(panel, frames, (ok, why) => require(ok, $"[black {look} {size.X}x{size.Y}] {why}"), size, screen, hd);
                foreach (var hidden in new[] { false, true })
                {
                    if (hidden) await HdScreenBarsAsync(frames);
                    require(_interfaceWindows.Bar.Hidden == hidden && panel.Visible != hidden, $"[black {look} {size.X}x{size.Y}] F10 {(hidden ? "hides" : "shows")} the bars");
                    await CheckLookAsync($"[black {look} {size.X}x{size.Y} bars={(hidden ? "hidden" : "shown")}]", look == "full", hidden);
                    if (hidden) await HdScreenBarsAsync(frames);
                }
            }
        require(wrong.Count == 0, $"{wrong.Count} answers to a click on the black: {string.Join("; ", wrong)}");
        GD.Print("ARC-UI-6566 native-smoke black above and below PASS sizes=2 looks=3 bars=2");

        async Task CheckLookAsync(string tag, bool full, bool hidden)
        {
            var view = GetViewport().GetVisibleRect().Size;
            var (origin, scale) = AreaOverWorldScreen.Frame(view);
            var (top, bottom) = AreaOverWorldScreen.Edges(view);
            require(!full || top > 20 && view.Y - bottom > 20, $"{tag} the strips' screen leaves room above and below: {top}, {bottom} of {view.Y}");
            var middle = view.X / 2;
            // Over the strip buttons' own columns too, where a hit test that forgets the height would find one.
            var columns = new[] { middle, origin.X + 30 * scale, origin.X + 770 * scale };
            var above = full ? top / 2 : -20f;
            var below = full ? (bottom + view.Y) / 2 : view.Y + 20;
            var black = !full || !hidden;
            foreach (var (name, y) in new[] { ("above", above), ("below", below) })
            {
                // An open window: a right press on a strip closes it, one on the black does not.
                OpenLogbook();
                await frames(2);
                require(LogbookOpen, $"{tag} the logbook is open");
                await PressAsync(MouseButton.Right, new(middle, y), new(middle, y));
                Note(LogbookOpen, $"{tag} {name}: a right click closes the logbook");
                if (LogbookOpen) EndLogbook();
                await frames(2);
                if (!black) continue;

                foreach (var x in columns)
                {
                    var at = new Vector2(x, y);
                    var (route, before) = (_worldRouteClick, _worldActor.Session!.State);
                    _worldRouteClick = "black";
                    foreach (var button in new[] { MouseButton.Left, MouseButton.Right })
                    {
                        await PressAsync(button, at, null);
                        Note(_gameBar.Held is null && !AnyWindowOpen, $"{tag} {name} x={x}: a {button} press holds {_gameBar.Held}, window {AnyWindowOpen}");
                        await ReleaseAsync(button, at);
                    }
                    Note(_worldRouteClick == "black" && _worldActor.Session.State.CommittedCell == before.CommittedCell && _worldActor.Session.State.Phase == before.Phase, $"{tag} {name} x={x}: the world took the click: {_worldRouteClick}");
                    _worldRouteClick = route;
                }

                ToggleCombatMode();
                await frames(2);
                var facing = _worldActor.State.Facing;
                await PressAsync(MouseButton.Right, new(middle, y), new(middle, y));
                Note(HeroInCombatMode && _worldActor.State.Facing == facing, $"{tag} {name}: a right click changes the fight or the hero's facing");
                if (HeroInCombatMode) ToggleCombatMode();

                // Coins go back at any release over a bar, so they tell whether the black counts as one.
                if (_areaSession!.QueryGold() < 1) _areaSession.GiveGoldToHero(_areaSession.Version, 5);
                foreach (var (what, button, from) in new[] { ("a left click", MouseButton.Left, new Vector2(middle, y)), ("a right click", MouseButton.Right, new(middle, y)), ("a drag from the strip", MouseButton.Left, panel.ButtonCentreForSelfTest(AreaBarButton.Character)) })
                {
                    if (hidden && what == "a drag from the strip") continue;
                    require(HoldItemOnGameCursor(SessionHeroGrid.GoldEntity, "smoke") is null, $"{tag} the coins are on the cursor: {_heldThrowNotice}");
                    await PressAsync(button, from, new(middle, y));
                    Note(_gameCursorItem?.Item == SessionHeroGrid.GoldEntity, $"{tag} {name}: {what} takes the coins off the cursor");
                    PutBackGameCursorItem("smoke");
                    if (AnyWindowOpen) CloseOtherWindows();
                }

                GetViewport().PushInput(new InputEventMouseMotion { Position = new(middle, y), GlobalPosition = new(middle, y) }, inLocalCoords: true);
                await frames(1);
                var over = GetViewport().GuiGetHoveredControl();
                HoverAtForSelfTest(new(middle, y), overGui: over is not null);
                Note(!_hoverOverWorld, $"{tag} {name}: the world is under the pointer");
                HoverReleaseForSelfTest();
            }

            // A right click on the bar closes a target cursor in every look, with the bars and without them. (R6913-1)
            var bar = hidden ? _hiddenHotkeys!.View.WindowRectForSelfTest.GetCenter() : new Vector2(middle, bottom - 4 * scale);
            ArmLockpicksForBarSmoke();
            await frames(2);
            require(_lockpickArmed is not null, $"{tag} the lockpicks' cursor is open");
            await PressAsync(MouseButton.Right, bar, bar);
            Note(_lockpickArmed is null && TargetsMatchStack, $"{tag} a right click on the bar leaves the target cursor open");
            CancelTargetModes("smoke");

            if (hidden) return;
            OpenLogbook();
            await frames(2);
            var strip = new Vector2(middle, bottom - 4 * scale);
            await PressAsync(MouseButton.Right, strip, strip);
            require(!LogbookOpen, $"{tag} a right click on the bottom strip closes the logbook");
        }

        void Note(bool ok, string what) { if (!ok) { wrong.Add(what); GD.Print($"ARC-UI-6566 WRONG {what}"); } }

        void CloseOtherWindows() { if (SheetOpen) EndSheet(); }

        async Task PressAsync(MouseButton button, Vector2 at, Vector2? release)
        {
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right }, inLocalCoords: true);
            await frames(2);
            if (release is { } up) await ReleaseAsync(button, up);
        }

        async Task ReleaseAsync(MouseButton button, Vector2 at)
        {
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = button, Pressed = false, Position = at, GlobalPosition = at }, inLocalCoords: true);
            await frames(2);
        }
    }
}
