using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerItemAiming.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal (string Item, ulong Mask)? ItemAimingForSelfTest => _itemAiming is { } aim ? (aim.Item, aim.Mask) : null;

    private void OpenItemAiming(string item, AreaItemUseFacts facts) => ItemAimHost.Open(item, facts);
}
