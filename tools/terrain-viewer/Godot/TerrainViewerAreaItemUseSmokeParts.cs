using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaItemUse.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal (string Item, AreaItemUseGate Gate, AiItemUseStep? Step, string Message)? LastItemUseForSelfTest => _lastItemUse;

    internal InventoryMutationResult? LastGroundDropForSelfTest => _lastGroundDrop;
}
