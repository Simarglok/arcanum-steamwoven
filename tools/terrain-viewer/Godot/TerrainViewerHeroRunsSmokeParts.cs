using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerHeroRuns.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-DEV-149: the chart cell the hero's walk goes to: the destination of its run on the table, else the route's own goal (an approach).</summary>
    internal CellCoord? HeroWalkGoal => HeroRunsHost()?.WalkDestination is { } destination && _worldActor.Session is AreaGridSession grid
        ? grid.Chart.ToChart(new AreaStepCell(destination.X, destination.Y)) : _worldRoute?.Target;
}
