using Arcanum.Session.Launcher;
using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaTextFonts.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal AreaTextFonts? TextFontsForSelfTest { set => _textFontsForSelfTest = value; }
}
