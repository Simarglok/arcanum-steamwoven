using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaQuantity.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal InventoryMutationResult? LastQuantityMoveForSelfTest => _lastQuantityMove;
}
