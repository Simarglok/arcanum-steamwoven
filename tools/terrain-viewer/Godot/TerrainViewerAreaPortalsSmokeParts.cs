using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Audio;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Sound;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaPortals.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>The use of a portal: the hero's use goal 38 starts (the same request as a click), which walks, opens or closes and charges as the goals decide.</summary>
    private void UsePortal(AreaPortal portal)
    {
        var request = HeroRequests.Apply(new ObjectClickRequest(portal.Entity));
        _portalNotice = request.Outcome == HeroRequestOutcome.Done ? $"{PortalName(portal)}: using, goal 38 started" : $"{PortalName(portal)}: the use was refused";
        RefreshAreaStatus();
    }
}
