using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerDebugMode.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-DEV-064: a self-test raster oracle that checks the actor's guides turns them on without the debug mode.</summary>
    internal void ShowActorGuidesForSelfTest()
    {
        if (!SelfTestBootstrap) throw new InvalidOperationException("Actor guides without the debug mode are limited to the self-test bootstrap.");
        _canvas!.ShowActorGuides = true;
    }
}
