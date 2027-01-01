using Arcanum.Presentation.Pad;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The touch screen for the pad's layers: it gives their fingers to <see cref="PadTouch"/> and keeps from the game what the engine (which makes a mouse of every finger) and Windows (which sends mouse events after a touch)
/// add as an echo. On a screen that is the original's a finger stays the mouse it is there. It draws nothing; it is a canvas layer only to be added as the others are.
/// </summary>
internal sealed partial class ViewerPadTouch : CanvasLayer
{
    private readonly ViewerPad _pad;
    private readonly PadTouch _touch;
    private readonly HashSet<int> _fingers = [];
    // The press of the left button was an echo that was kept back, so its release is too.
    private bool _heldBack, _clicks;

    public ViewerPadTouch(ViewerPad pad)
    {
        (Name, _pad) = ("PadTouch", pad);
        _touch = new(pad.Layers, (text, size, heavy) => pad.EnsureCanvas().Measure(text, size, heavy), () => pad.Hud.Stands && !pad.Layers.Top.Layer.CoversWorld ? pad.Hud.Elements : []);
    }

    // The nodes that come later in the tree are asked first.
    public override void _Input(InputEvent input) { if (Takes(input)) GetViewport().SetInputAsHandled(); }

    private bool Takes(InputEvent input)
    {
        if (_clicks) return false;
        // The page on screen takes fingers: the pad is in hand, and the page is not the original's.
        var plays = _pad.Plays && _pad.Client.WindowFocused && !_pad.Layers.LeavesInputToOriginal;
        switch (input)
        {
            case InputEventScreenTouch { Pressed: true } down when plays:
                Note(down.Position);
                _fingers.Add(down.Index);
                var at = Units(down.Position);
                _touch.Down(down.Index, at.X, at.Y, _pad.Controllers.PadFamily, _pad.Controllers.Settings.Preferences.Holds, _pad.ControllerNow);
                return true;
            case InputEventScreenDrag drag when _fingers.Contains(drag.Index):
                Note(drag.Position);
                at = Units(drag.Position);
                _touch.Move(drag.Index, at.X, at.Y);
                return true;
            case InputEventScreenTouch { Pressed: false } up when _fingers.Remove(up.Index):
                Note(up.Position);
                at = Units(up.Position);
                _touch.Up(up.Index, at.X, at.Y, up.Canceled || !plays);
                return true;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } when _heldBack:
                _heldBack = false;
                return true;
            case InputEventMouseButton { Pressed: true } press when plays && Echo(press):
                _heldBack |= press.ButtonIndex == MouseButton.Left;
                return true;
            case InputEventMouseMotion motion when plays && Echo(motion): return true;
            default: return false;
        }
    }

    private bool Echo(InputEvent mouse) => mouse.Device == InputEvent.DeviceIdEmulation || _pad.Controllers.Tracker.IsEcho(_pad.ControllerNow);

    private void Note(Vector2 at)
    {
        _pad.Client.PlayerActs();
        _pad.Controllers.Touched(_pad.ControllerNow, new Vec2(at.X, at.Y));
    }

    /// <summary>Once a frame, after the pad's own presses.</summary>
    internal void Play(double now)
    {
        // Before the bars and panels that were made since, so that none of them sees an echo.
        if (GetParent() is { } parent && GetIndex() != parent.GetChildCount() - 1) parent.MoveChild(this, -1);
        _touch.Play(_pad.Controllers.PadFamily, _pad.Controllers.Settings.Preferences.Holds, now, Click);
    }

    internal void Forget() { _touch.Forget(); _fingers.Clear(); }

    // The menus are the original's picture with the pad's prompts: there a finger clicks, all of it when it is lifted.
    private void Click(double x, double y)
    {
        var view = GetViewport();
        var (scale, left, top) = PadPicture.Place(view.GetVisibleRect().Size.X, view.GetVisibleRect().Size.Y);
        var at = new Vector2((float)(left + x * scale), (float)(top + y * scale));
        _clicks = true;
        try
        {
            view.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, inLocalCoords: true);
            foreach (var pressed in new[] { true, false })
                view.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, ButtonMask = pressed ? MouseButtonMask.Left : 0, Position = at, GlobalPosition = at }, inLocalCoords: true);
        }
        finally { _clicks = false; }
        // The click may have taken the light from the line the pad stands on.
        if (_pad.Plays) _pad.Client.LightMenuFocus();
    }

    private (double X, double Y) Units(Vector2 at)
    {
        var size = GetViewport().GetVisibleRect().Size;
        var (scale, left, top) = PadPicture.Place(size.X, size.Y);
        return ((at.X - left) / scale, (at.Y - top) / scale);
    }
}
