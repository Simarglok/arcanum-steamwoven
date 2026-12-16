using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Sound;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaContainerLoot.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>The container of the open See Contents window (null none), for the smoke.</summary>
    internal string? ContentsHolderForSelfTest => ContentsWindow ? _contentsHolder : null;
}
