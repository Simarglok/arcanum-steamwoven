using Arcanum.Presentation;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// ARC-DEV-287 (MIG13 tail T6): the hero pushed by a knockback (goal 43, goal-table.md Tail T6). The original moves a player character through the ordinary move 0x43E770 and the location change 0x444270: the
// location is written tile by tile, the tile's jump point and tile script run (a trap does not: it is inside the walk step), the facing and the sneak are untouched, the walk ends (the table's level-5 interrupt
// ended it before the first tile) and the view is not centred on the hero. Here the grid session relocates the actor onto each tile of the line (AreaGridSession.Relocate), the session learns the place at once,
// the tile's entry is queued for the frame's map-transfer step (the same queue as a walked step's), and the camera stays where it is until the hero's next step (TerrainCameraController.HoldWorld).
public partial class TerrainViewerApp
{
    /// <summary>ARC-RENDER-5593 (WO5): where in its tile the hero sees and is seen from: the rest of the step it walks and the pixel offset it carries.</summary>
    private (int X, int Y) HeroSightOffset(AreaGridSession walker)
    {
        var step = AreaCritterLights.StepOffset(walker.State.Anchor.U, walker.State.Anchor.V, walker.State.CommittedCell);
        return (step.X + _worldActor.Rest.X, step.Y + _worldActor.Rest.Y);
    }

    /// <summary>The viewer's side of the hero's pushed step (<see cref="AreaHeroPush"/>, the AI scene's <see cref="AreaAiScene.HeroPush"/>).</summary>
    private sealed class ViewerHeroPush(TerrainViewerApp app) : IAreaHeroPushLive
    {
        public DiagnosticGridActor Actor => app._worldActor;
        public bool TransferPending => app.AreaTransferPending;
        public void WriteLocation(AreaGridSession grid, CellCoord chart) => app.WriteHeroLocation(grid, chart);
        public void Entered(MapEntry entry)
        {
            if (app._mapTransfers is not null) app._mapEntered.Enqueue(entry);
        }
        public void Moved() => app._camera?.HoldWorld();
    }
}
