using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-INPUT-1400: the log of every mouse button press the world sees (time, frame, device, position, event identity, gap to the
/// previous press), so a report (Ctrl+B) shows whether one physical press arrives as several events (the platform) or as one event
/// handled twice (the viewer). It only writes a line (presses and, since the debounce, releases, to show whether a release lies between two presses). A press of an automated run (a smoke
/// or a self-test pushes its own) is not logged.
/// </summary>
internal sealed class ViewerMousePresses
{
    private readonly MousePressTrace _pressTrace = new();
    private readonly MousePressDebounce _pressDebounce = new();

    // The owner's logs show the platform sending several distinct press events 0.1 to 20 ms apart (a spell cursor cast twice): a press of
    // a held button and a release of a released one are dropped (left, right, middle; not the wheel, not automated runs). No time window,
    // so a real click always passes. One array lookup per mouse button event, none per frame. Every node whose own _Input reads mouse buttons
    // asks this too (AreaHotkeyBarView.DuplicateMouseEvent), because Godot runs a child's _Input before the app's; the verdict is per event.
    // A lost release (focus out, a mode switch) would leave a button "down" and drop the next real press: the state is forgotten then.
    public void Reset() => _pressDebounce.Reset();

    /// <param name="automated">The run pushes its own presses.</param>
    public bool IsDuplicate(InputEvent input, bool automated)
    {
        if (automated || input is not InputEventMouseButton button) return false;
        var index = button.ButtonIndex switch { MouseButton.Left => 0, MouseButton.Right => 1, MouseButton.Middle => 2, _ => -1 };
        return index >= 0 && _pressDebounce.IsDuplicate(index, button.Pressed, button.GetInstanceId());
    }

    public void Trace(InputEvent input, MousePressTrace.Stage stage, bool automated)
    {
        if (automated || input is not InputEventMouseButton press) return;
        if (!press.Pressed)
        {
            if (press.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle)
                GD.Print($"ARC-INPUT-1400 release stage={stage} button={press.ButtonIndex} t={Time.GetTicksUsec() / 1000.0:F3}ms frame={Engine.GetProcessFrames()} id={press.GetInstanceId():X}");
            return;
        }
        GD.Print(_pressTrace.Note(new MousePressTrace.Press(stage, press.ButtonIndex.ToString(), (long)Time.GetTicksUsec(), (long)Engine.GetProcessFrames(), press.Device,
            press.Position.X, press.Position.Y, press.GetInstanceId(), press.DoubleClick, (int)press.ButtonMask)));
    }
}
