using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Presentation.Hud;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaFloaters.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal AreaFloaterLayer? FloatersForSelfTest => _floaters;
}
