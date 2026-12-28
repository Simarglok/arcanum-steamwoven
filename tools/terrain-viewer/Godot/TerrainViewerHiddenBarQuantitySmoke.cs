using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

// The quantity question over a bar F10 hid inside the item window (ledger IB3, R6394-2), a part of the still-picture step of the stage inv-ui: the window stands still and no diagnostic row shows in both
// rule modes; Steamwoven brings the bar back with the question, the Original rules ask unseen and the keypad and Enter answer; after the answer the bar is back until the window closes.
public partial class ViewerToolsApp
{
    private async Task HiddenBarQuantityAsync(string tag, string ammo, bool original)
    {
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        void Key(Key key) { foreach (var pressed in new[] { true, false }) GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed }); }
        var session = _areaSession!;
        var bar = _interfaceWindows.Bar;
        OpenBarterWindow(QuantityStillBarter());
        var panel = _barterPanel!;
        await Frames(3);
        Key(Godot.Key.F10);
        await Frames(3);
        QuantityStillRequire(bar.Hidden && !_gameBarPanel!.Visible && panel is { IsOpen: true, ArtMode: true }, $"{tag}: F10 hid the bar inside the window");
        var place = panel._area.GetGlobalRect();
        var cell = session.QueryHeroGrid().Items.First(held => held.Entity == ammo);
        var at = panel._area.ScreenPointForSelfTest(AreaInventoryGridArea.CellCentre(cell.Slot));
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        await Frames(8);
        foreach (var pressed in new[] { true, false })
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Right : 0 }, true);
        for (var frame = 0; frame < QuantityStillFrames; frame++)
        {
            await Frames(1);
            QuantityStillRequire(panel.Asking, $"{tag}: the stack asks how many (at {at}, over {GetViewport().GuiGetHoveredControl()?.GetPath()})");
            var seen = QuantityPaneForSelfTest?.IsVisibleInTree() == true;
            var alpha = 1f;
            for (Node? node = panel._quantity; node is CanvasItem item; node = node.GetParent()) alpha *= item.Modulate.A;
            QuantityStillRequire(panel._area.GetGlobalRect() == place, $"{tag}: the window stands still ({place} to {panel._area.GetGlobalRect()})");
            QuantityStillRequire(alpha == 0 && !panel._panel.IsAncestorOf(panel._quantity), $"{tag}: no diagnostic row shows (alpha {alpha})");
            QuantityStillRequire(bar.Hidden == original && seen == !original, $"{tag}: bar hidden {bar.Hidden}, pane seen {seen}");
        }
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using (var asked = GetViewport().GetTexture().GetImage()) QuantityStillSave(asked, tag);
        Key(Godot.Key.Kp3);
        QuantityStillRequire(panel.Quantity is { Count: 3 }, $"{tag}: the keypad counts ({panel.Quantity?.Count})");
        foreach (var hidden in new[] { !original, original })
        {
            Key(Godot.Key.F10);
            await Frames(2);
            QuantityStillRequire(bar.Hidden == hidden && (QuantityPaneForSelfTest?.IsVisibleInTree() ?? false) == !hidden, $"{tag}: F10 during the question hides or shows the pane (hidden {bar.Hidden})");
            QuantityStillRequire(panel is { Asking: true, Quantity.Count: 3 } && panel._area.GetGlobalRect() == place && !panel._panel.IsAncestorOf(panel._quantity), $"{tag}: F10 leaves the question, its count and the window");
            QuantityStillRequire(panel._quantityButtons.Any(button => button.HasFocus()), $"{tag}: the pad's focus stays on the question");
        }
        Key(Godot.Key.Backspace);
        Key(Godot.Key.Enter);
        await Frames(2);
        QuantityStillRequire(!panel.Asking && !bar.Hidden && session.QueryAmmo(ammo)?.Units == 25, $"{tag}: Enter answered 0 and the bar is back");
        CloseBarterByPlayer();
        await Frames(2);
        QuantityStillRequire(bar.Hidden, $"{tag}: the window's close hides the bar again");
        Key(Godot.Key.F10);
        await Frames(3);
        QuantityStillRequire(!bar.Hidden && _gameBarPanel!.Visible, $"{tag}: F10 shows the bar");
        GD.Print($"ARC-UI-6394 hidden bar quantity {tag} ok");
    }
}
