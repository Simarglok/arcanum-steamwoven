using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-017: native observation of one whole interior (--area-map). The map is drawn at the actor's
// map-list arrival, a left click through the production ground-click seam sets a route goal some cells away
// over the whole-map step evidence, and frames walk the actor there on the map's own chart. The Crash Site
// smoke phases (pixel classes, cave, quick save, companions) belong to the exterior and do not run here.
public partial class TerrainViewerApp
{
}
