using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerOrderLine.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal AreaOrderLineView? OrderLineViewForSelfTest => _orderLineView is { Visible: true } ? _orderLineView : null;
}
