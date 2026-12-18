using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-INPUT-1400: the log of every mouse button press the world sees (time, frame, device, position, event identity, gap to the
// previous press), so a report (Ctrl+B) shows whether one physical press arrives as several events (the platform) or as one event
// handled twice (the viewer). It only writes a line; no press is changed, delayed or dropped. A press of an automated run (a smoke
// or a self-test pushes its own) is not logged.
public partial class TerrainViewerApp
{
    private readonly MousePressTrace _pressTrace = new();
    private readonly MousePressDebounce _pressDebounce = new();

    // The owner's logs show the platform sending several distinct press events 0.1 to 20 ms apart (a spell cursor cast twice): the
    // later ones are dropped (a left or right or middle press only; the wheel and automated runs are untouched). One check per press, none per frame.
    private bool IsDuplicateMousePress(InputEvent input)
        => !AutomatedVisualRun && input is InputEventMouseButton { Pressed: true } press
           && press.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle
           && _pressDebounce.IsDuplicate(press.ButtonIndex.ToString(), (long)Time.GetTicksUsec());

    private void TraceMousePress(InputEvent input, MousePressTrace.Stage stage)
    {
        if (AutomatedVisualRun || input is not InputEventMouseButton { Pressed: true } press) return;
        GD.Print(_pressTrace.Note(new MousePressTrace.Press(stage, press.ButtonIndex.ToString(), (long)Time.GetTicksUsec(), (long)Engine.GetProcessFrames(), press.Device,
            press.Position.X, press.Position.Y, press.GetInstanceId(), press.DoubleClick, (int)press.ButtonMask)));
    }
}
