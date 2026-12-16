using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerLauncherHd.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>The self-test's way to give the folder the dialog would return.</summary>
    internal void LauncherHdPackFolderForSelfTest(string folder) => LauncherHdPackFolderChosen(folder);
}
