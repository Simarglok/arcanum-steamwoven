using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerWispGlow.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal void SetWispGlow(bool on) { WispGlowOn = on; _canvas?.RefreshRelight(); }
}
