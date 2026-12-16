using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaHoverRing.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal (int Under, int Over) HoverRingArtsForSelfTest => _ringArts;
}
