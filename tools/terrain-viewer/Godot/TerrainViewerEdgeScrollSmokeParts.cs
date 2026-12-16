using Arcanum.Input;
using Arcanum.World;
using Godot;
using GamepadLab.Core;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerEdgeScroll.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>Places the test pointer on the window (a position) or removes it (null); a placed pointer is inside the window.</summary>
    internal void WorldPointerForSelfTest(Vector2? position) { _worldPointer = position; if (position is not null) _pointerInWindow = true; }

    internal void ScrollLimitForSelfTest(int? distance) => _scrollLimitForSelfTest = distance;
}
