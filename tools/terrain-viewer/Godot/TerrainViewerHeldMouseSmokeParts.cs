using Arcanum.Simulation.Goals;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerHeldMouse.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>Repeats the polled mouse posted for a held left button (a smoke and the diagnostic line read it).</summary>
    internal int HeldMouseRepeats => _heldRepeats;

    internal void HeldMouseForSelfTest(bool? leftDown, ulong? clockMs, (Vector2 Point, bool OverGui)? pointer)
    {
        _leftDownForSelfTest = leftDown; _clockMsForSelfTest = clockMs; _heldPointerForSelfTest = pointer;
    }
}
