using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-3928, a part of the bar toggle smoke (the bar hidden by F10): the slots stand in the hidden bar's window (ledger
    /// IB19) without the recent-action and light buttons; entering a slot describes it in the compact popup; its number key and a left
    /// click activate it; a right drag moves an entry and, released off the window, empties it; a left press on a gap stays off the world;
    /// F10 ends a drag, shows the bar's slots in its place and hides back. The entries are left as they were.</summary>
    private async Task RunAreaHiddenHotkeysSmokeAsync(Func<int, Task> frames, Func<Key, Task> key)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-3928 hidden hotkeys smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-3928 hidden hotkeys smoke: " + why); } }
        var session = _areaSession!;
        var kept = session.QueryHotkeys().Entries.ToArray();
        var concealed = HeroConcealed;
        void Motion(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        void Button(Vector2 at, MouseButton which, bool pressed)
        {
            Motion(at);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = which, Pressed = pressed, Position = at, GlobalPosition = at });
        }
        try
        {
            foreach (var slot in Enumerable.Range(0, HotkeyBarRules.Entries)) session.ClearHotkey(session.Version, slot);
            Require(session.AssignHotkey(session.Version, 4, HotkeyEntry.ForSkill(SkillBarButton.Prowling)).Disposition == GameSessionDisposition.Changed, "prowling goes on entry 4");
            await frames(3);
            Require(_interfaceWindows.Bar.Hidden && _hiddenHotkeys is { Visible: true } && _gameBarPanel is { Visible: false }, "the hidden bar's slots show over a hidden bar");
            var view = _hiddenHotkeys!.View;
            var size = GetViewport().GetVisibleRect().Size;
            var factor = AreaGameBarPanel.ScreenFactor(size);
            var origin = new Vector2(AreaGameBarPanel.ScreenLeft(size, factor), size.Y - Arcanum.Presentation.AreaGameBarLayout.ScreenHeight * factor);
            Vector2 At(float x, float y) => origin + new Vector2(x, y) * factor;
            var rect = view.WindowRectForSelfTest;
            Require(rect.Position.IsEqualApprox(At(HotkeyBarRules.HiddenX, HotkeyBarRules.HiddenY)), $"the window at (196, 563): {rect}");
            var slot4 = view.SlotCentreForSelfTest(4);
            Require(slot4.IsEqualApprox(At(HotkeyBarRules.SlotX[4] + 16, HotkeyBarRules.HiddenY + HotkeyBarRules.SlotTop + 16)), $"slot 4 at its place: {slot4}");
            Require(view.RecentButtonsForSelfTest() == 0, "no recent-action or light button");
            var artReady = _hotkeyBarContent is { ReadyCount: > 0 };
            Require(!artReady || view.SlotArtForSelfTest(4) is not null && view.IconForSelfTest(4) is not null && view.Background is not null, "the frame, the skill's icon and the strip's art draw");
            await CaptureHudAsync("f10-hidden-hotkeys", frames);

            var described = _hotkeyDescriptionsForSelfTest;
            _messageClockShiftForSelfTest += Arcanum.Presentation.AreaMessageLog.QuietMilliseconds + 1;
            Motion(At(40, 300)); Motion(slot4);
            await frames(2);
            Require(_hotkeyDescriptionsForSelfTest > described, "entering slot 4 describes it");
            var popup = _messagePopup.Up;
            Motion(At(40, 300));

            var activations = _hotkeyActivations;
            await key(Key.Key5);
            Require(_hotkeyActivations == activations + 1, "the key 5 activated entry 4: " + _hotkeyNotice);
            var clicks = _hotkeyBarClicksForSelfTest;
            slot4 = view.SlotCentreForSelfTest(4);
            Button(slot4, MouseButton.Left, true); Button(slot4, MouseButton.Left, false);
            await frames(2);
            Require(_hotkeyBarClicksForSelfTest == clicks + 1 && _hotkeyActivations == activations + 2, "a left click activated entry 4: " + _hotkeyNotice);

            // A right drag to slot 6, released on its band above the slot art (the hidden window's hit band).
            Button(view.SlotCentreForSelfTest(4), MouseButton.Right, true);
            Require(_hotkeyDrag is { Kind: HotkeyDragSourceKind.Entry, Entry: 4 }, "a right press on slot 4 starts a drag");
            await frames(2);
            RequireIconOnPointer(view, "hidden bar's slot", Require);
            Button(At(HotkeyBarRules.SlotX[6] + 16, HotkeyBarRules.HiddenY + 1), MouseButton.Right, false);
            await frames(2);
            Require(_hotkeyDrag is null && session.QueryHotkeys().Entries[4].IsEmpty && session.QueryHotkeys().Entries[6] == HotkeyEntry.ForSkill(SkillBarButton.Prowling),
                "the drag moved the entry to slot 6: " + _hotkeyNotice);
            Button(view.SlotCentreForSelfTest(6), MouseButton.Right, true);
            Button(At(300, 300), MouseButton.Right, false);
            await frames(2);
            Require(_hotkeyDrag is null && session.QueryHotkeys().Entries[6].IsEmpty, "a release off the window emptied the entry: " + _hotkeyNotice);

            // A window above the slots owns a release over them: a drag released there ends off the bar.
            Require(session.AssignHotkey(session.Version, 6, HotkeyEntry.ForSkill(SkillBarButton.Prowling)).Disposition == GameSessionDisposition.Changed
                && session.AssignHotkey(session.Version, 4, HotkeyEntry.ForSkill(SkillBarButton.PickPocket)).Disposition == GameSessionDisposition.Changed, "entries 4 and 6 filled");
            await frames(2);
            var over = new CanvasLayer { Layer = 4 };
            try
            {
                over.AddChild(new Control { Position = view.SlotCentreForSelfTest(6) - new Vector2(8, 8), Size = new(16, 16), MouseFilter = Control.MouseFilterEnum.Stop });
                Button(view.SlotCentreForSelfTest(4), MouseButton.Right, true);
                AddChild(over);
                Button(view.SlotCentreForSelfTest(6), MouseButton.Right, false);
                await frames(2);
                Require(_hotkeyDrag is null && session.QueryHotkeys().Entries[4].IsEmpty && session.QueryHotkeys().Entries[6] == HotkeyEntry.ForSkill(SkillBarButton.Prowling),
                    "a drag released under a window ended off the bar: " + _hotkeyNotice);
            }
            finally { over.QueueFree(); }
            session.ClearHotkey(session.Version, 6);
            await frames(2);

            // The window takes the pointer: a left press on a gap between slots starts no walk.
            var gap = At(HotkeyBarRules.SlotX[4] + 36, HotkeyBarRules.HiddenY + 20);
            var route = _worldRouteClick;
            Require(HiddenHotkeysCover(gap) && !HiddenHotkeysCover(At(300, 300)), "the window's rectangle takes the pointer");
            Button(gap, MouseButton.Left, true); Button(gap, MouseButton.Left, false);
            await frames(2);
            Require(!HeroWalking && _worldRouteClick == route, "a press on a gap stayed off the world: " + _worldRouteClick);

            Require(session.AssignHotkey(session.Version, 2, HotkeyEntry.ForSkill(SkillBarButton.Prowling)).Disposition == GameSessionDisposition.Changed, "prowling goes on entry 2");
            await frames(2);
            Button(view.SlotCentreForSelfTest(2), MouseButton.Right, true);
            await key(Key.F10);
            Require(_hotkeyDrag is null && !_hiddenHotkeys.Visible && _gameBarPanel is { Visible: true } && session.QueryHotkeys().Entries[2] == HotkeyEntry.ForSkill(SkillBarButton.Prowling),
                "F10 ended the drag and showed the bar");
            Require(!artReady || _hotkeyBarView!.IconForSelfTest(2) is not null, "the bar's slot 2 draws the entry");
            Button(At(300, 300), MouseButton.Right, false);
            await key(Key.F10);
            Require(_hiddenHotkeys.Visible && _gameBarPanel is { Visible: false } && _interfaceWindows.Bar.Hidden, "F10 hid the bar again, the slots stay");
            GD.Print($"ARC-UI-3928 native-smoke hidden-hotkeys PASS art={artReady} popup={popup}");
        }
        finally
        {
            Motion(GetViewport().GetVisibleRect().Size / 2);
            if (HeroConcealed != concealed) session.ToggleHeroConcealment(session.Version);
            foreach (var slot in Enumerable.Range(0, HotkeyBarRules.Entries))
            {
                session.ClearHotkey(session.Version, slot);
                if (!kept[slot].IsEmpty) session.AssignHotkey(session.Version, slot, kept[slot]);
            }
        }
    }
}
