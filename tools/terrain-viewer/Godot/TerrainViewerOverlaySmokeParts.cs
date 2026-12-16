using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerOverlay.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal PassabilityOverlayLayer? PassabilityOverlayLayerForSelfTest => _overlayLayer;

    internal IGridSession? WorldSessionForSelfTest => _worldActor.Session;
}
